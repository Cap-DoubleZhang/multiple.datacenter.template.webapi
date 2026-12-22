using System.Security.Claims;

namespace multiple.datacenter.template.Common.Auth
{
    /// <summary>
    /// 系统自定义 JWT Claim 键名常量。
    /// </summary>
    public static class JwtClaimTypes
    {
        /// <summary>
        /// 系统用户主键 ID。
        /// </summary>
        public const string UserId = "user_id";

        /// <summary>
        /// 系统用户登录名。
        /// </summary>
        public const string UserLoginName = "user_login_name";

        /// <summary>
        /// 系统用户显示昵称。
        /// </summary>
        public const string UserShowName = "user_show_name";

        /// <summary>
        /// 默认账套（租户）标识 Claim 键名，与 SqlSugar:TenantClaimType 默认值保持一致。
        /// </summary>
        public const string DefaultTenantId = "tenant_id";

        /// <summary>
        /// 用户令牌版本号 Claim 键名，用于在退出登录、禁用或修改密码后立即令旧令牌失效。
        /// </summary>
        public const string TokenVersion = "token_ver";

        /// <summary>
        /// 用户类型 Claim 键名（区分系统管理员与业务用户令牌）。
        /// </summary>
        public const string UserType = "user_type";

        /// <summary>
        /// 系统管理员用户类型标识。
        /// </summary>
        public const string SystemUserType = "sys";

        /// <summary>
        /// 业务用户类型标识。
        /// </summary>
        public const string BusinessUserType = "business";
    }

    /// <summary>
    /// 访问令牌签发请求参数。
    /// </summary>
    public sealed class JwtTokenIssueRequest
    {
        /// <summary>
        /// 用户主键 ID。
        /// </summary>
        public long UserId { get; set; }

        /// <summary>
        /// 用户登录名。
        /// </summary>
        public string UserLoginName { get; set; } = string.Empty;

        /// <summary>
        /// 用户显示昵称（可选）。
        /// </summary>
        public string? UserShowName { get; set; }

        /// <summary>
        /// 绑定的账套（租户）ID（可选，传入后会写入 JWT Claim 供多租户路由使用）。
        /// </summary>
        public string? TenantId { get; set; }

        /// <summary>
        /// 存放租户 ID 的 Claim 类型（为空时默认使用 <see cref="JwtClaimTypes.DefaultTenantId"/>）。
        /// </summary>
        public string? TenantClaimType { get; set; }

        /// <summary>
        /// 当前用户的令牌版本号（默认为 1）。
        /// </summary>
        public int TokenVersion { get; set; } = 1;

        /// <summary>
        /// 额外自定义 Claims（可选）。
        /// </summary>
        public IEnumerable<Claim>? AdditionalClaims { get; set; }
    }

    /// <summary>
    /// 访问令牌签发结果。
    /// </summary>
    public sealed class JwtTokenResult
    {
        /// <summary>
        /// JWT 访问令牌字符串。
        /// </summary>
        public string AccessToken { get; set; } = string.Empty;

        /// <summary>
        /// 令牌类型（固定为 Bearer）。
        /// </summary>
        public string TokenType { get; set; } = "Bearer";

        /// <summary>
        /// 令牌有效期（单位：秒）。
        /// </summary>
        public int ExpiresIn { get; set; }

        /// <summary>
        /// 令牌过期时间（本地时间，与系统其他时间字段保持一致）。
        /// </summary>
        public DateTime ExpiresAt { get; set; }

        /// <summary>
        /// 令牌唯一标识（对应 JWT jti Claim）。
        /// </summary>
        public string TokenId { get; set; } = string.Empty;
    }

    /// <summary>
    /// 刷新令牌签发结果。
    /// </summary>
    public sealed class RefreshTokenResult
    {
        /// <summary>
        /// 原始刷新令牌字符串（仅返回给客户端一次，服务端数据库仅存储其哈希值）。
        /// </summary>
        public string Token { get; set; } = string.Empty;

        /// <summary>
        /// 刷新令牌的 SHA-256 哈希值（用于持久化存储与检索）。
        /// </summary>
        public string TokenHash { get; set; } = string.Empty;

        /// <summary>
        /// 刷新令牌过期时间（本地时间）。
        /// </summary>
        public DateTime ExpiresAt { get; set; }
    }
}
