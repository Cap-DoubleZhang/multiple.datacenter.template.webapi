using System.Diagnostics;
using Microsoft.AspNetCore.Http;

namespace multiple.datacenter.template.Common.Http
{
    /// <summary>
    /// <see cref="HttpContext"/> 通用扩展方法。
    /// </summary>
    public static class HttpContextExtensions
    {
        /// <summary>
        /// 解析客户端真实 IP 地址。
        /// 依赖 ASP.NET Core <c>UseForwardedHeaders</c> 中间件校验可信反向代理并回填 <see cref="ConnectionInfo.RemoteIpAddress"/>，
        /// 避免直接盲信可被客户端伪造的 <c>X-Forwarded-For</c> / <c>X-Real-IP</c> 请求头。
        /// </summary>
        /// <param name="context">当前 HTTP 上下文</param>
        /// <returns>客户端 IP 字符串；无法获取时返回 null</returns>
        public static string? ResolveClientIp(this HttpContext? context)
        {
            if (context is null)
            {
                return null;
            }

            // 读取经 ForwardedHeaders 中间件校验并还原后的远端连接地址
            var remoteIp = context.Connection.RemoteIpAddress;
            if (remoteIp is null)
            {
                return null;
            }

            // 双栈监听环境下将 IPv4 映射的 IPv6 地址（如 ::ffff:127.0.0.1）规范化为标准 IPv4 字符串
            if (remoteIp.IsIPv4MappedToIPv6)
            {
                remoteIp = remoteIp.MapToIPv4();
            }

            return remoteIp.ToString();
        }

        /// <summary>
        /// 解析当前请求的链路追踪 ID（优先取 W3C <see cref="Activity.TraceId"/>，回退为 <see cref="HttpContext.TraceIdentifier"/>）。
        /// </summary>
        /// <param name="context">当前 HTTP 上下文（可为 <c>null</c>）</param>
        /// <returns>非空的链路追踪标识字符串</returns>
        public static string ResolveTraceId(this HttpContext? context)
        {
            // 优先采用分布式追踪上下文的 W3C TraceId，便于跨服务与 APM 日志关联
            var activityId = Activity.Current?.TraceId.ToString();
            if (!string.IsNullOrWhiteSpace(activityId))
            {
                return activityId;
            }

            // 未启用 Activity 或处于非请求线程时，依次回退至 Kestrel 请求标识或新生成的 GUID
            return context?.TraceIdentifier ?? Guid.NewGuid().ToString("N");
        }
    }
}
