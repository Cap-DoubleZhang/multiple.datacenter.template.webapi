using Autofac;
using Autofac.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.OpenApi.Models;
using Serilog;
using System.Net;
using System.Threading.RateLimiting;
using multiple.datacenter.template.Audit;
using multiple.datacenter.template.Common.Http;
using multiple.datacenter.template.Common.Json;
using multiple.datacenter.template.Core;
using multiple.datacenter.template.Core.HealthChecks;
using multiple.datacenter.template.Dto;
using multiple.datacenter.template.Extensions;
using multiple.datacenter.template.Filters;
using multiple.datacenter.template.Middleware;
using multiple.datacenter.template.Options;
using multiple.datacenter.template.ServiceExtensions;
using multiple.datacenter.template.ServiceExtensions.Auth;

// ============================================================================
// 一、应用宿主初始化与日志配置（Serilog）
// ============================================================================

var builder = WebApplication.CreateBuilder(args);

// 使用 Serilog 接管应用日志，从配置文件与 DI 服务读取日志级别、富化器与输出目标（控制台与按天滚动文件）。
builder.Host.UseSerilog((context, services, loggerConfiguration) =>
{
    loggerConfiguration
        .ReadFrom.Configuration(context.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext();
});

// ============================================================================
// 二、依赖注入容器（Autofac）与控制器激活器装配
// ============================================================================

// 使用 Autofac 替换默认容器工厂，统一管理仓储、业务服务、AOP 拦截器及控制器属性注入模块。
builder.Host
    .UseServiceProviderFactory(new AutofacServiceProviderFactory())
    .ConfigureContainer<ContainerBuilder>(containerBuilder =>
    {
        // 注册仓储、服务与缓存/事务等通用拦截器模块。
        containerBuilder.RegisterModule<AutofacModuleRegister>();
        // 为所有 MVC 控制器启用属性自动注入支持。
        containerBuilder.RegisterModule<AutofacPropertyModuleReg>();
    });

// 改用基于服务容器的控制器激活器，确保控制器实例及其属性依赖完全由 Autofac/DI 容器创建。
builder.Services.Replace(ServiceDescriptor.Transient<IControllerActivator, ServiceBasedControllerActivator>());

// ============================================================================
// 三、基础网络转发头、业务配置选项与审计持久化注册
// ============================================================================

// 注册可信反向代理转发头（X-Forwarded-For / X-Forwarded-Proto），避免直接盲信客户端伪造请求头。
builder.Services
    .AddOptions<ForwardedHeadersOptions>()
    .Configure<IConfiguration>((options, configuration) =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        // 限制最大代理跳数（默认 1 跳），防止多层伪造转发链。
        options.ForwardLimit = configuration.GetValue<int?>("ForwardedHeaders:ForwardLimit") ?? 1;

        // 仅信任配置白名单中的代理 IP 地址，忽略非法 IP 字符串。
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

// 注册数据中心管理接口访问控制配置（X-Init-Key 与开发环境匿名策略）。
builder.Services.Configure<DataCenterOptions>(
    builder.Configuration.GetSection(DataCenterOptions.SectionName));

// 注册审计日志采集配置与基于独立数据中心连接的持久化写入器。
builder.Services.Configure<AuditLogOptions>(
    builder.Configuration.GetSection(AuditLogOptions.SectionName));
builder.Services.AddSingleton<IAuditLogWriter, SqlSugarAuditLogWriter>();

// ============================================================================
// 四、接口限流策略注册（防登录暴力破解）
// ============================================================================

// 注册登录与刷新令牌接口限流策略（延迟从 DI IConfiguration 读取以兼容集成测试与外部配置覆盖）。
builder.Services.AddRateLimiter(_ => { });
builder.Services
    .AddOptions<Microsoft.AspNetCore.RateLimiting.RateLimiterOptions>()
    .Configure<IConfiguration>((options, configuration) =>
    {
        // 读取固定时间窗口的请求配额与窗口时长，并确保下限至少为 1。
        var loginPermitLimit = Math.Max(1, configuration.GetValue<int?>("RateLimiting:LoginPermitLimit") ?? 20);
        var loginWindowSeconds = Math.Max(1, configuration.GetValue<int?>("RateLimiting:LoginWindowSeconds") ?? 60);

        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        // 触发限流时遵循项目统一响应规范：返回 HTTP 200 及包含 code=429 与 traceId 的失败 JSON。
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

        // 按客户端真实 IP 分区应用固定窗口限流，超额请求直接拒绝（不排队等待）。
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
// 五、跨域资源共享（CORS）策略配置
// ============================================================================

// 从配置读取允许的前端源地址列表（默认放行本地 Vite 开发地址），去除空白、末尾斜杠并忽略大小写去重。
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

// ============================================================================
// 六、MVC 控制器、全局过滤器、JSON 序列化与参数校验统一响应
// ============================================================================

// 注册 Web API 控制器、统一响应包装过滤器与 CRUD 细粒度权限过滤器。
builder.Services.AddControllers(options =>
{
    options.Filters.Add<ApiResponseResultFilter>();
    options.Filters.AddService<CrudPermissionAuthorizationFilter>();
}).AddJsonOptions(options =>
{
    // 将所有 long / long? 序列化为字符串，避免前端 JS Number 超过 2^53 产生精度丢失；反序列化同时兼容字符串与数字。
    options.JsonSerializerOptions.Converters.Add(new LongToStringConverter());
    options.JsonSerializerOptions.Converters.Add(new NullableLongToStringConverter());
});

// 同步为 Minimal API / HttpResponse.WriteAsJsonAsync 配置相同的长整型转字符串转换器。
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new LongToStringConverter());
    options.SerializerOptions.Converters.Add(new NullableLongToStringConverter());
});

builder.Services.Configure<ApiBehaviorOptions>(options =>
{
    // 模型绑定或参数校验失败时，接管默认 400 ProblemDetails，返回统一失败结构（HTTP 200 + success=false + 字段错误明细 + traceId）。
    options.InvalidModelStateResponseFactory = context =>
    {
        // 提取所有包含校验错误的字段及其错误信息，空消息兜底为通用格式错误提示。
        var fieldErrors = context.ModelState
            .Where(kv => kv.Value?.Errors.Count > 0)
            .ToDictionary(
                kv => kv.Key,
                kv => kv.Value!.Errors
                    .Select(error => string.IsNullOrWhiteSpace(error.ErrorMessage)
                        ? "请求参数格式错误。"
                        : error.ErrorMessage)
                    .ToArray());

        // 汇总去重后的错误摘要拼装为顶层 message，便于前端直接弹出提示。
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
// 七、OpenAPI / Swagger 文档与 JWT 鉴权按钮配置
// ============================================================================

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    // 为接口文档自动套用统一 ApiResponse 包装结构，使文档返回值与实际响应一致。
    options.OperationFilter<ApiResponseOperationFilter>();

    // 加载控制器与 DTO 程序集生成的 XML 文档注释，自动在 Swagger UI 中展示接口与字段说明。
    var xmlAssemblies = new[]
    {
        typeof(Program).Assembly,
        typeof(PageSearchDto).Assembly
    };
    foreach (var assembly in xmlAssemblies)
    {
        var xmlPath = Path.Combine(AppContext.BaseDirectory, $"{assembly.GetName().Name}.xml");
        if (File.Exists(xmlPath))
        {
            options.IncludeXmlComments(xmlPath, includeControllerXmlComments: true);
        }
    }

    // 与全局 LongToStringConverter 保持一致，在 Swagger 文档 Schema 中将 long / long? 展示为字符串类型。
    options.MapType<long>(() => new OpenApiSchema { Type = "string", Format = "int64" });
    options.MapType<long?>(() => new OpenApiSchema { Type = "string", Format = "int64", Nullable = true });

    // 配置 Swagger UI 顶部 Authorize 按钮使用的 HTTP Bearer (JWT) 认证方案。
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Description = "请输入登录后返回的 JWT Token（无需手动加 Bearer 前缀，或输入 Bearer {token}）。",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT"
    });

    // 为文档中的接口默认附加 Bearer 安全引用声明。
    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});

// ============================================================================
// 八、认证鉴权、对象映射、数据库与健康检查服务注册
// ============================================================================

// 注册 JWT Bearer 身份认证与基于 RBAC 的细粒度权限授权体系。
builder.Services.AddJwtAuthentication(builder.Configuration);
builder.Services.AddRbacAuthorization();

// 配置 Mapster 全局实体与 DTO 映射规则。
MappingConfig.Configure();

// 注册 SqlSugar ORM、数据中心与多账套连接管理、工作单元以及当前请求的租户上下文服务。
builder.Services.AddSqlSugar(builder.Configuration);

// 注册健康检查与数据中心数据库连通性探针（用于 Docker / K8s 存活与就绪检查）。
builder.Services.AddHealthChecks()
    .AddCheck<DataCenterHealthCheck>("datacenter");

// ============================================================================
// 九、构建 WebApplication 并装配 HTTP 中间件管线（顺序敏感）
// ============================================================================

var app = builder.Build();

// 说明：数据中心建库与建表改为按需通过 POST /api/DataCenter/init 接口手动触发，应用启动时不主动连接数据库。

// 1. 尽早应用反向代理转发头，确保后续日志、限流、审计与登录记录均获取到真实客户端 IP 与协议。
app.UseForwardedHeaders();

// 2. 记录精简版 HTTP 请求摘要日志（耗时、状态码、路径等）。
app.UseSerilogRequestLogging();

// 3. 仅在开发环境暴露 Swagger JSON 与交互式调试界面。
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// 4. 启用跨域策略（必须位于异常处理、认证与租户中间件之前，确保预检 OPTIONS 与错误响应均附带 CORS 响应头）。
app.UseCors(corsPolicyName);

// 5. 审计日志中间件（位于全局异常捕获外层，完整记录请求参数、统一包装后的接口返回值、业务状态与异常详情）。
app.UseMiddleware<AuditLogMiddleware>();

// 6. 全局异常捕获中间件，拦截下游所有未处理异常并统一返回 { success: false, code, message, data, traceId }。
app.UseMiddleware<GlobalExceptionMiddleware>();

// 7. 为空响应体的 /api 错误状态码（如 404 NotFound / 405 MethodNotAllowed）补齐统一失败响应体，并统一返回 HTTP 200。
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

// 8. 启用接口速率限制中间件，拦截超额登录/刷新请求。
app.UseRateLimiter();

// 9. 启用身份认证中间件，解析 Authorization 请求头中的 JWT 并填充 HttpContext.User Claims。
app.UseAuthentication();

// 10. 租户上下文解析中间件：必须在 UseAuthentication 解析出 JWT Claims 之后、控制器执行之前运行，
//     确保 SqlSugarClient 与业务服务获取到当前请求对应的多账套数据库连接配置。
app.UseMiddleware<TenantContextMiddleware>();

// 11. 启用权限授权中间件，执行策略及角色/权限点校验。
app.UseAuthorization();

// ============================================================================
// 十、端点路由映射（健康检查与 Web API 控制器）及启动运行
// ============================================================================

// 映射健康检查端点（默认无需认证，输出 JSON 格式的总体状态及各检查项耗时明细，供容器编排与运维探活）。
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

// 映射所有属性路由 Web API 控制器。
app.MapControllers();

// 启动 Kestrel Web 服务器并开始监听处理请求。
app.Run();

/// <summary>
/// 暴露 Program 入口类型供集成测试（WebApplicationFactory&lt;Program&gt;）引用。
/// </summary>
public partial class Program
{
}
