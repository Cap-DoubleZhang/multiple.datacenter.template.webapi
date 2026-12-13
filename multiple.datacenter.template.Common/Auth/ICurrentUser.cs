using System.Security.Claims;
using Microsoft.AspNetCore.Http;

namespace multiple.datacenter.template.Common.Auth
{
    /// <summary>
    /// 当前请求登录用户上下文抽象，用于审计字段自动填充、权限校验与业务层读取操作人信息。
    /// </summary>
    public interface ICurrentUser
    {
        /// <summary>
        /// 当前请求是否已通过身份认证。
        /// </summary>
        bool IsAuthenticated { get; }

        /// <summary>
        /// 当前登录用户主键 ID（未登录时为 null）。
        /// </summary>
        long? UserId { get; }

        /// <summary>
        /// 当前登录用户登录名（未登录时为 null）。
        /// </summary>
        string? UserLoginName { get; }

        /// <summary>
        /// 当前登录用户角色编码列表。
        /// </summary>
        IReadOnlyList<string> Roles { get; }

        /// <summary>
        /// 当前登录用户是否拥有超级管理员角色。
        /// </summary>
        bool IsSuperAdmin { get; }
    }

    /// <summary>
    /// 基于 <see cref="IHttpContextAccessor"/> 的 <see cref="ICurrentUser"/> 默认实现。
    /// </summary>
    public sealed class CurrentUser : ICurrentUser
    {
        /// <summary>
        /// HTTP 上下文访问器，用于按请求动态读取当前 <see cref="ClaimsPrincipal"/>。
        /// </summary>
        private readonly IHttpContextAccessor _httpContextAccessor;

        /// <summary>
        /// 初始化 <see cref="CurrentUser"/> 实例。
        /// </summary>
        /// <param name="httpContextAccessor">ASP.NET Core HTTP 上下文访问器</param>
        public CurrentUser(IHttpContextAccessor httpContextAccessor)
        {
            _httpContextAccessor = httpContextAccessor;
        }

        /// <summary>
        /// 当前 HTTP 请求关联的身份主体（非 HTTP 作用域或未初始化时返回 <c>null</c>）。
        /// </summary>
        private ClaimsPrincipal? Principal => _httpContextAccessor.HttpContext?.User;

        /// <inheritdoc />
        public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;

        /// <inheritdoc />
        public long? UserId => Principal.GetUserId();

        /// <inheritdoc />
        public string? UserLoginName => Principal.GetUserLoginName();

        /// <inheritdoc />
        /// <remarks>从 <see cref="ClaimTypes.Role"/> 声明中过滤空白项并按忽略大小写规则去重。</remarks>
        public IReadOnlyList<string> Roles => Principal is null
            ? Array.Empty<string>()
            : Principal.FindAll(ClaimTypes.Role)
                .Select(c => c.Value)
                .Where(v => !string.IsNullOrWhiteSpace(v))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

        /// <inheritdoc />
        /// <remarks>按忽略大小写方式匹配 <see cref="PermissionCodes.SuperAdminRoleCode"/>。</remarks>
        public bool IsSuperAdmin => Roles.Any(r =>
            string.Equals(r, PermissionCodes.SuperAdminRoleCode, StringComparison.OrdinalIgnoreCase));
    }
}
