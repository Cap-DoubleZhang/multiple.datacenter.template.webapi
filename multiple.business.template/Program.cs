using Autofac;
using Autofac.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Scalar.AspNetCore;
using Serilog;
using System.Net;
using System.Threading.RateLimiting;
using multiple.business.template.Controllers;
using multiple.datacenter.template.Audit;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Common.Http;
using multiple.datacenter.template.Common.Json;
using multiple.datacenter.template.Core;
using multiple.datacenter.template.Core.HealthChecks;
using multiple.datacenter.template.Filters;
using multiple.datacenter.template.Middleware;
using multiple.datacenter.template.Options;
using multiple.datacenter.template.Service.Business.System;
using multiple.datacenter.template.ServiceExtensions;
using multiple.datacenter.template.ServiceExtensions.Auth;

// ============================================================================
// 一、业务端 Web API 宿主初始化与日志配置（Serilog）
// ============================================================================

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((context, services, loggerConfiguration) =>
{
    loggerConfiguration
        .ReadFrom.Configuration(context.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext();
});

// ============================================================================
// 二、依赖注入容器（Autofac）：注册业务服务并启用面向 BusinessUser 的安全快照实现
// ============================================================================

builder.Host
    .UseServiceProviderFactory(new AutofacServiceProviderFactory())
    .ConfigureContainer<ContainerBuilder>(containerBuilder =>
    {
        containerBuilder.RegisterModule<AutofacModuleRegister>();

        // 业务端使用基于数据中心 Business_User + 当前账套 Business_Role/Business_Menu 的实时权限缓存实现
        containerBuilder.RegisterType<BusinessUserSecurityService>()
            .As<IUserSecurityService>()
            .SingleInstance();

        // 仅为当前业务 Web API 程序集的控制器启用属性注入
        var controllerBaseType = typeof(ControllerBase);
        containerBuilder.RegisterAssemblyTypes(typeof(MaterialController).Assembly)
            .Where(t => controllerBaseType.IsAssignableFrom(t) && t != controllerBaseType)
            .PropertiesAutowired();
    });

builder.Services.Replace(ServiceDescriptor.Transient<IControllerActivator, ServiceBasedControllerActivator>());

// ============================================================================
// 三、转发头、审计日志与登录限流配置
// ============================================================================

builder.Services
    .AddOptions<ForwardedHeadersOptions>()
    .Configure<IConfiguration>((options, configuration) =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = configuration.GetValue<int?>("ForwardedHeaders:ForwardLimit") ?? 1;

        var knownProxies = configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>();
        if (knownProxies is { Length: > 0 })
        {
            foreach (var proxy in knownProxies)
            {
                if (IPAddress.TryParse(proxy?.Trim(), out var ip))
                {
                    options.KnownProxies.Add(ip);
                }
            }
        }
    });

builder.Services.Configure<AuditLogOptions>(
    builder.Configuration.GetSection(AuditLogOptions.SectionName));
builder.Services.AddSingleton<IAuditLogWriter, SqlSugarAuditLogWriter>();

builder.Services.AddRateLimiter(_ => { });
builder.Services
    .AddOptions<Microsoft.AspNetCore.RateLimiting.RateLimiterOptions>()
    .Configure<IConfiguration>((options, configuration) =>
    {
        var loginPermitLimit = Math.Max(1, configuration.GetValue<int?>("RateLimiting:LoginPermitLimit") ?? 20);
        var loginWindowSeconds = Math.Max(1, configuration.GetValue<int?>("RateLimiting:LoginWindowSeconds") ?? 60);

        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.OnRejected = async (context, cancellationToken) =>
        {
            var httpContext = context.HttpContext;
            if (httpContext.Response.HasStarted)
            {
                return;
            }

            httpContext.Response.StatusCode = StatusCodes.Status200OK;
            httpContext.Response.ContentType = "application/json; charset=utf-8";
            await httpContext.Response.WriteAsJsonAsync(
                ApiResponse.Fail(
                    ApiResponse.GetDefaultErrorMessage(StatusCodes.Status429TooManyRequests),
                    StatusCodes.Status429TooManyRequests,
                    traceId: httpContext.ResolveTraceId()),
                cancellationToken);
        };

        options.AddPolicy("LoginPolicy", httpContext =>
        {
            var clientIp = httpContext.ResolveClientIp() ?? "unknown";
            return RateLimitPartition.GetFixedWindowLimiter(
                partitionKey: clientIp,
                factory: _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = loginPermitLimit,
                    Window = TimeSpan.FromSeconds(loginWindowSeconds),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0
                });
        });
    });

// ============================================================================
// 四、CORS 跨域与 MVC 控制器（仅暴露业务端控制器）
// ============================================================================

const string corsPolicyName = "DefaultCorsPolicy";
var allowedOrigins = (builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? ["http://localhost:5173"])
    .Where(origin => !string.IsNullOrWhiteSpace(origin))
    .Select(origin => origin.Trim().TrimEnd('/'))
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .ToArray();

builder.Services.AddCors(options =>
{
    options.AddPolicy(corsPolicyName, policy =>
    {
        policy
            .WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

builder.Services
    .AddControllers(options =>
    {
        options.Filters.Add<ApiResponseResultFilter>();
        options.Filters.AddService<CrudPermissionAuthorizationFilter>();
    })
    .ConfigureApplicationPartManager(apm =>
    {
        // 避免引用 multiple.datacenter.template 程序集后意外暴露数据中心管理端控制器
        apm.ApplicationParts.Clear();
        apm.ApplicationParts.Add(new AssemblyPart(typeof(MaterialController).Assembly));
    })
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new LongToStringConverter());
        options.JsonSerializerOptions.Converters.Add(new NullableLongToStringConverter());
    });

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new LongToStringConverter());
    options.SerializerOptions.Converters.Add(new NullableLongToStringConverter());
});

builder.Services.Configure<ApiBehaviorOptions>(options =>
{
    options.InvalidModelStateResponseFactory = context =>
    {
        var fieldErrors = context.ModelState
            .Where(kv => kv.Value?.Errors.Count > 0)
            .ToDictionary(
                kv => kv.Key,
                kv => kv.Value!.Errors
                    .Select(error => string.IsNullOrWhiteSpace(error.ErrorMessage)
                        ? "请求参数格式错误。"
                        : error.ErrorMessage)
                    .ToArray());

        var summaryMessage = fieldErrors.Values
            .SelectMany(messages => messages)
            .Distinct()
            .ToArray();

        var message = summaryMessage.Length > 0
            ? string.Join("；", summaryMessage)
            : ApiResponse.GetDefaultErrorMessage(StatusCodes.Status400BadRequest);

        return new OkObjectResult(
            ApiResponse.Fail(
                message,
                StatusCodes.Status400BadRequest,
                fieldErrors,
                context.HttpContext.ResolveTraceId()));
    };
});

// ============================================================================
// 五、OpenAPI / Scalar、认证鉴权、Mapster、SqlSugar 多账套与健康检查
// ============================================================================

builder.Services.AddOpenApi();
builder.Services.AddJwtAuthentication(builder.Configuration);
builder.Services.AddRbacAuthorization();
MappingConfig.Configure();
builder.Services.AddSqlSugar(builder.Configuration);
builder.Services.AddHealthChecks()
    .AddCheck<DataCenterHealthCheck>("datacenter");

// ============================================================================
// 六、构建并装配 HTTP 中间件管线
// ============================================================================

var app = builder.Build();

app.UseForwardedHeaders();
app.UseSerilogRequestLogging();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.UseCors(corsPolicyName);
app.UseMiddleware<AuditLogMiddleware>();
app.UseMiddleware<GlobalExceptionMiddleware>();

app.UseStatusCodePages(async statusCodeContext =>
{
    var httpContext = statusCodeContext.HttpContext;
    if (!httpContext.Request.Path.StartsWithSegments("/api") || httpContext.Response.HasStarted)
    {
        return;
    }

    var originalStatusCode = httpContext.Response.StatusCode;
    var message = ApiResponse.GetDefaultErrorMessage(originalStatusCode);
    httpContext.Response.StatusCode = StatusCodes.Status200OK;
    httpContext.Response.ContentType = "application/json; charset=utf-8";
    await httpContext.Response.WriteAsJsonAsync(
        ApiResponse.Fail(message, originalStatusCode, traceId: httpContext.ResolveTraceId()));
});

app.UseRateLimiter();
app.UseAuthentication();
app.UseMiddleware<TenantContextMiddleware>();
app.UseAuthorization();

app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = async (context, report) =>
    {
        context.Response.ContentType = "application/json; charset=utf-8";
        var payload = new
        {
            status = report.Status.ToString(),
            totalDurationMs = Math.Round(report.TotalDuration.TotalMilliseconds, 2),
            checks = report.Entries.ToDictionary(
                e => e.Key,
                e => new
                {
                    status = e.Value.Status.ToString(),
                    description = e.Value.Description,
                    durationMs = Math.Round(e.Value.Duration.TotalMilliseconds, 2),
                    data = e.Value.Data
                })
        };
        await context.Response.WriteAsJsonAsync(payload);
    }
});

app.MapControllers();
app.Run();

namespace multiple.business.template
{
    /// <summary>
    /// 业务端 Web API 入口标记类型，供集成测试（<c>WebApplicationFactory&lt;BusinessApiMarker&gt;</c>）引用。
    /// </summary>
    public sealed class BusinessApiMarker
    {
    }
}
