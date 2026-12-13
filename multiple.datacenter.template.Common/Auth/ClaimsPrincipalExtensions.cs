using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace multiple.datacenter.template.Common.Auth
{
    /// <summary>
    /// <see cref="ClaimsPrincipal"/> 身份声明读取扩展。
    /// </summary>
    public static class ClaimsPrincipalExtensions
    {
        /// <summary>
        /// 获取当前认证用户的数字主键 ID；解析失败或非正整数时返回 <c>null</c>。
        /// </summary>
        /// <param name="principal">当前请求的身份主体</param>
        /// <returns>解析成功且大于 0 的用户主键 ID；否则返回 <c>null</c></returns>
        public static long? GetUserId(this ClaimsPrincipal? principal)
        {
            if (principal is null)
            {
                return null;
            }

            // 优先读取系统自定义 user_id 声明，其次兼容标准 NameIdentifier 与 JWT sub 声明
            var rawId = principal.FindFirstValue(JwtClaimTypes.UserId)
                ?? principal.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? principal.FindFirstValue(JwtRegisteredClaimNames.Sub);

            // 仅接受严格大于 0 的 64 位整数作为有效主键，防止非法或伪造的非数字声明
            return long.TryParse(rawId, out var userId) && userId > 0
                ? userId
                : null;
        }

        /// <summary>
        /// 获取当前认证用户的登录名。
        /// </summary>
        /// <param name="principal">当前请求的身份主体</param>
        /// <returns>用户登录名；未认证或缺失对应声明时返回 <c>null</c></returns>
        public static string? GetUserLoginName(this ClaimsPrincipal? principal)
        {
            if (principal is null)
            {
                return null;
            }

            // 按“自定义登录名声明 -> 身份名称 -> JWT unique_name 声明”的优先级依次回退读取
            return principal.FindFirstValue(JwtClaimTypes.UserLoginName)
                ?? principal.Identity?.Name
                ?? principal.FindFirstValue(JwtRegisteredClaimNames.UniqueName);
        }

        /// <summary>
        /// 获取当前认证令牌绑定的账套（租户）ID。
        /// </summary>
        /// <param name="principal">当前请求的身份主体</param>
        /// <param name="tenantClaimType">存放租户 ID 的 Claim 类型，为空时默认使用 <see cref="JwtClaimTypes.DefaultTenantId"/></param>
        /// <returns>去除首尾空白后的账套（租户）ID；未绑定或为空白时返回 <c>null</c></returns>
        public static string? GetTenantId(
            this ClaimsPrincipal? principal,
            string? tenantClaimType = JwtClaimTypes.DefaultTenantId)
        {
            if (principal is null)
            {
                return null;
            }

            // 未显式指定声明键名时回退到系统默认租户键名，并去除键名首尾空白
            var claimType = string.IsNullOrWhiteSpace(tenantClaimType)
                ? JwtClaimTypes.DefaultTenantId
                : tenantClaimType.Trim();

            // 读取声明值并过滤纯空白内容，保证调用方仅需判断 null 即可区分是否指定了账套
            var value = principal.FindFirstValue(claimType);
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }

        /// <summary>
        /// 获取当前认证令牌中的令牌版本号；缺失、格式无效或非正数时返回 <c>null</c>。
        /// </summary>
        /// <param name="principal">当前请求的身份主体</param>
        /// <returns>大于 0 的令牌版本号；无效时返回 <c>null</c></returns>
        public static int? GetTokenVersion(this ClaimsPrincipal? principal)
        {
            if (principal is null)
            {
                return null;
            }

            // 令牌版本号必须为正整数，用于与用户表当前版本比对以实现强制下线与旧令牌即时失效
            var rawVersion = principal.FindFirstValue(JwtClaimTypes.TokenVersion);
            return int.TryParse(rawVersion, out var version) && version > 0
                ? version
                : null;
        }
    }
}
