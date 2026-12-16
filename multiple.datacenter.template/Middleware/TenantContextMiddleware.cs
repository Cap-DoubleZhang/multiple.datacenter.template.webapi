using Microsoft.Extensions.Options;
using System.Security.Claims;
using multiple.datacenter.template.Common.Http;
using multiple.datacenter.template.Common.Tenancy;
using multiple.datacenter.template.Core;

namespace multiple.datacenter.template.Middleware
{
    /// <summary>
    /// 从认证 Claim 或请求头解析当前租户，并写入 Scoped 租户上下文。
    /// 后续创建 SqlSugarClient 时会读取该上下文并选择对应数据库。
    /// </summary>
    public sealed class TenantContextMiddleware
    {
        /// <summary>
        /// 请求管道中的下一个中间件委托。
        /// </summary>
        private readonly RequestDelegate _next;

        /// <summary>
        /// SqlSugar 多租户配置监控器，用于热读取 Claim 类型与请求头名称。
        /// </summary>
        private readonly IOptionsMonitor<SqlSugarOptions> _options;

        /// <summary>
        /// 运行时账套连接提供器，统一校验数据中心动态账套与静态配置账套的存在性、启用状态及有效期。
        /// </summary>
        private readonly ITenantConnectionProvider _tenantConnectionProvider;

        /// <summary>
        /// 初始化租户上下文解析中间件。
        /// </summary>
        /// <param name="next">请求管道中的下一个中间件委托</param>
        /// <param name="options">SqlSugar 多租户配置监控器</param>
        /// <param name="tenantConnectionProvider">运行时账套连接提供器</param>
        public TenantContextMiddleware(
            RequestDelegate next,
            IOptionsMonitor<SqlSugarOptions> options,
            ITenantConnectionProvider tenantConnectionProvider)
        {
            _next = next;
            _options = options;
            _tenantConnectionProvider = tenantConnectionProvider;
        }

        /// <summary>
        /// 解析并校验当前请求的目标账套（租户）标识，校验通过后写入作用域级 <see cref="ITenantContext"/> 并放行至下游管道。
        /// </summary>
        /// <param name="context">当前 HTTP 请求上下文</param>
        /// <param name="tenantContext">当前请求作用域内的租户上下文实例</param>
        /// <returns>表示异步中间件执行过程的任务</returns>
        public async Task InvokeAsync(HttpContext context, ITenantContext tenantContext)
        {
            // 1. 每次请求读取最新配置，支持 appsettings.json 与数据中心动态账套热更新
            var options = _options.CurrentValue;
            var tenantId = ResolveTenantId(context, options);

            // 2. 明确指定了账套时，统一校验账套存在性、启用状态与有效期，避免落错业务数据库或访问已停用账套
            if (tenantId is not null)
            {
                var resolution = _tenantConnectionProvider.Resolve(tenantId);
                if (!resolution.IsFound)
                {
                    await WriteFailureAsync(
                        context,
                        $"未配置的账套 '{tenantId}'。",
                        StatusCodes.Status400BadRequest);
                    return;
                }

                if (resolution.IsExpired)
                {
                    await WriteFailureAsync(
                        context,
                        $"账套 '{resolution.TenantId}' 已过期。",
                        StatusCodes.Status403Forbidden);
                    return;
                }

                if (!resolution.IsEnabled)
                {
                    await WriteFailureAsync(
                        context,
                        $"账套 '{resolution.TenantId}' 已被禁用。",
                        StatusCodes.Status403Forbidden);
                    return;
                }

                tenantId = resolution.TenantId;
            }

            // 3. 将合法租户（或 null 表示走默认账套）写入当前请求作用域，供 SqlSugarClient 工厂读取
            tenantContext.TenantId = tenantId;
            await _next(context);
        }

        /// <summary>
        /// 按项目统一响应规范输出短路失败 JSON。
        /// </summary>
        private static async Task WriteFailureAsync(HttpContext context, string message, int businessCode)
        {
            context.Response.StatusCode = StatusCodes.Status200OK;
            context.Response.ContentType = "application/json; charset=utf-8";
            await context.Response.WriteAsJsonAsync(
                ApiResponse.Fail(
                    message,
                    businessCode,
                    traceId: context.ResolveTraceId()));
        }

        /// <summary>
        /// 按安全优先级从当前 HTTP 请求中提取租户标识：优先读取已认证用户的租户 Claim，缺失时回退至指定请求头。
        /// </summary>
        /// <param name="context">当前 HTTP 请求上下文</param>
        /// <param name="options">当前生效的 SqlSugar 多租户配置</param>
        /// <returns>解析并去除首尾空白后的租户标识；未提供时返回 <see langword="null"/></returns>
        private static string? ResolveTenantId(
            HttpContext context,
            SqlSugarOptions options)
        {
            // 1. 优先使用认证令牌中的租户 Claim，防止已登录客户端通过伪造请求头越权切换账套
            if (!string.IsNullOrWhiteSpace(options.TenantClaimType))
            {
                var claimValue = context.User.FindFirstValue(options.TenantClaimType);
                if (!string.IsNullOrWhiteSpace(claimValue))
                {
                    return claimValue.Trim();
                }
            }

            // 2. 匿名请求或令牌未携带租户 Claim 时，回退读取约定请求头，方便登录选账套与本地调试
            if (context.Request.Headers.TryGetValue(options.TenantHeaderName, out var headerValues))
            {
                var headerValue = headerValues.FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(headerValue))
                {
                    return headerValue.Trim();
                }
            }

            // 3. 未指定租户时返回 null，交由下游使用默认账套配置
            return null;
        }
    }
}
