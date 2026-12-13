using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Common.Http;

namespace multiple.datacenter.template.ServiceExtensions.Auth
{
    /// <summary>
    /// JWT Bearer 认证与令牌签发服务注册入口。
    /// </summary>
    /// <remarks>
    /// 集中完成 JWT 配置绑定与启动校验、令牌签发器注册、Bearer 令牌验证参数配置，
    /// 以及实时用户安全状态校验和统一格式的 401/403 JSON 响应封装。
    /// </remarks>
    public static class JwtAuthenticationSetup
    {
        /// <summary>
        /// 注册 <see cref="JwtOptions"/> 配置校验、<see cref="IJwtTokenService"/> 签发服务以及 ASP.NET Core JWT Bearer 认证中间件。
        /// 认证通过后会结合 <see cref="IUserSecurityService"/> 实时校验用户启用状态与令牌版本号，确保退出登录、禁用或改密后旧令牌立即失效。
        /// </summary>
        /// <param name="services">ASP.NET Core 依赖注入服务集合。</param>
        /// <param name="configuration">应用配置根对象，用于读取 <see cref="JwtOptions.SectionName"/> 配置节。</param>
        /// <returns>配置完成后的服务集合，支持链式调用。</returns>
        public static IServiceCollection AddJwtAuthentication(
            this IServiceCollection services,
            IConfiguration configuration)
        {
            // 1. 绑定 JwtOptions 并在应用启动阶段执行强校验，避免密钥长度不足或配置缺失到运行时才暴露
            services
                .AddOptions<JwtOptions>()
                .Bind(configuration.GetSection(JwtOptions.SectionName))
                .Validate(
                    options => !string.IsNullOrWhiteSpace(options.Issuer),
                    "Jwt:Issuer is required.")
                .Validate(
                    options => !string.IsNullOrWhiteSpace(options.Audience),
                    "Jwt:Audience is required.")
                .Validate(
                    options => Encoding.UTF8.GetByteCount(options.SecretKey ?? string.Empty) >= JwtOptions.MinSecretKeyBytes,
                    $"Jwt:SecretKey must be at least {JwtOptions.MinSecretKeyBytes} bytes in UTF-8.")
                .Validate(
                    options => options.AccessTokenExpireMinutes > 0,
                    "Jwt:AccessTokenExpireMinutes must be greater than 0.")
                .Validate(
                    options => options.RefreshTokenExpireDays > 0,
                    "Jwt:RefreshTokenExpireDays must be greater than 0.")
                .Validate(
                    options => options.ClockSkewSeconds >= 0,
                    "Jwt:ClockSkewSeconds cannot be negative.")
                .ValidateOnStart();

            // 2. 以单例模式注册 JWT 签发服务（无状态，内部按需读取配置选项）
            services.TryAddSingleton<IJwtTokenService, JwtTokenService>();

            // 3. 将 JWT Bearer 设为默认的身份认证、质询（Challenge）与通用认证方案
            services
                .AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
                    options.DefaultScheme = JwtBearerDefaults.AuthenticationScheme;
                })
                .AddJwtBearer();

            // 4. 通过命名选项延迟配置 JwtBearerOptions，复用已校验的 IOptions<JwtOptions>
            services
                .AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
                .Configure<IOptions<JwtOptions>>((bearerOptions, jwtOptionsAccessor) =>
                {
                    var jwtOptions = jwtOptionsAccessor.Value;
                    var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SecretKey));

                    // 保留原始令牌到认证属性中，并开启签发者、受众、签名密钥及有效期的完整校验
                    bearerOptions.SaveToken = true;
                    bearerOptions.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuer = true,
                        ValidIssuer = jwtOptions.Issuer.Trim(),
                        ValidateAudience = true,
                        ValidAudience = jwtOptions.Audience.Trim(),
                        ValidateIssuerSigningKey = true,
                        IssuerSigningKey = signingKey,
                        ValidateLifetime = true,
                        ClockSkew = TimeSpan.FromSeconds(jwtOptions.ClockSkewSeconds)
                    };

                    // 5. 挂载 JWT 认证生命周期事件：二次安全校验与统一业务响应格式输出
                    bearerOptions.Events = new JwtBearerEvents
                    {
                        OnTokenValidated = async context =>
                        {
                            // 校验令牌 Claims 中是否包含合法的用户主键标识
                            var userId = context.Principal.GetUserId();
                            if (!userId.HasValue)
                            {
                                context.Fail("令牌中缺少有效的用户标识。");
                                return;
                            }

                            // 若容器未注册实时安全服务（例如精简测试宿主），则跳过服务端状态二次校验
                            var securityService = context.HttpContext.RequestServices
                                .GetService<IUserSecurityService>();
                            if (securityService is null)
                            {
                                return;
                            }

                            // 读取用户实时安全快照（优先命中内存缓存，权限或状态变更时自动失效）
                            var snapshot = await securityService.GetSecuritySnapshotAsync(
                                userId.Value,
                                context.HttpContext.RequestAborted);

                            // 拦截已软删除或不存在的用户账号
                            if (!snapshot.Exists)
                            {
                                context.Fail("当前登录用户不存在或已被删除。");
                                return;
                            }

                            // 拦截已被管理员禁用的账号
                            if (!snapshot.IsEnabled)
                            {
                                context.Fail("当前账号已被禁用，请重新登录。");
                                return;
                            }

                            // 比对令牌版本号：用户主动登出、修改密码或被重置密码后会递增版本号，使旧令牌立即失效
                            var tokenVersion = context.Principal.GetTokenVersion();
                            if (tokenVersion.HasValue && tokenVersion.Value != snapshot.TokenVersion)
                            {
                                context.Fail("登录状态已失效，请重新登录。");
                            }
                        },
                        OnChallenge = async context =>
                        {
                            // 接管默认 WWW-Authenticate 空响应，改由统一 ApiResponse 信封返回未认证提示
                            context.HandleResponse();

                            if (context.Response.HasStarted)
                            {
                                return;
                            }

                            // 遵循项目统一约定：HTTP 状态码保持 200，在业务码字段中返回 401
                            var isExpired = context.AuthenticateFailure is SecurityTokenExpiredException;
                            context.Response.StatusCode = StatusCodes.Status200OK;
                            context.Response.ContentType = "application/json; charset=utf-8";

                            // 优先区分令牌过期与 OnTokenValidated 中抛出的明确业务失败消息，避免暴露底层安全异常细节
                            var message = isExpired
                                ? "登录令牌已过期，请重新登录。"
                                : !string.IsNullOrWhiteSpace(context.AuthenticateFailure?.Message) &&
                                  context.AuthenticateFailure is not SecurityTokenException
                                    ? context.AuthenticateFailure.Message
                                    : "未提供有效令牌或身份校验失败，请先登录。";

                            await context.Response.WriteAsJsonAsync(
                                ApiResponse.Fail(
                                    message,
                                    StatusCodes.Status401Unauthorized,
                                    traceId: context.HttpContext.ResolveTraceId()));
                        },
                        OnForbidden = async context =>
                        {
                            // 响应头已发送时无法再改写输出流，直接返回避免抛异常
                            if (context.Response.HasStarted)
                            {
                                return;
                            }

                            // 已认证但缺少目标权限时，以 HTTP 200 + 业务码 403 返回统一 JSON 响应
                            context.Response.StatusCode = StatusCodes.Status200OK;
                            context.Response.ContentType = "application/json; charset=utf-8";

                            await context.Response.WriteAsJsonAsync(
                                ApiResponse.Fail(
                                    "当前账号无权访问该资源。",
                                    StatusCodes.Status403Forbidden,
                                    traceId: context.HttpContext.ResolveTraceId()));
                        }
                    };
                });

            return services;
        }
    }
}
