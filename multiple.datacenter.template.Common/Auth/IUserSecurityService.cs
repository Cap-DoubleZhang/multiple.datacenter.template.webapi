namespace multiple.datacenter.template.Common.Auth
{
    /// <summary>
    /// 用户实时安全快照（用于 JWT 令牌版本校验与 RBAC 权限码鉴权缓存）。
    /// </summary>
    public sealed class UserSecuritySnapshot
    {
        /// <summary>
        /// 用户主键 ID。
        /// </summary>
        public long UserId { get; set; }

        /// <summary>
        /// 该用户记录是否存在且未被软删除。
        /// </summary>
        public bool Exists { get; set; }

        /// <summary>
        /// 该用户账号当前是否处于启用状态（未被禁用）。
        /// </summary>
        public bool IsEnabled { get; set; }

        /// <summary>
        /// 用户当前有效的令牌版本号，用于与 JWT 中的 <c>token_ver</c> 声明比对。
        /// </summary>
        public int TokenVersion { get; set; }

        /// <summary>
        /// 用户当前拥有的角色编码集合（忽略大小写）。
        /// </summary>
        public IReadOnlySet<string> RoleCodes { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// 用户当前拥有的权限标识（PermCode）集合（包含角色授权与用户直授权限，忽略大小写）。
        /// </summary>
        public IReadOnlySet<string> Permissions { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// 当前用户是否拥有超级管理员或业务账套管理员角色。
        /// </summary>
        public bool IsSuperAdmin =>
            RoleCodes.Contains(PermissionCodes.SuperAdminRoleCode) ||
            RoleCodes.Contains(PermissionCodes.BusinessAdminRoleCode);
    }

    /// <summary>
    /// 用户安全状态与权限缓存服务接口。
    /// 统一为 JWT 令牌有效性校验与接口权限鉴权提供带缓存的读取与即时失效能力。
    /// </summary>
    public interface IUserSecurityService
    {
        /// <summary>
        /// 获取指定用户的实时安全快照（优先命中缓存）。
        /// </summary>
        /// <param name="userId">用户主键 ID</param>
        /// <param name="cancellationToken">异步取消令牌</param>
        /// <returns>包含账号状态、令牌版本号、角色编码与权限集合的安全快照</returns>
        Task<UserSecuritySnapshot> GetSecuritySnapshotAsync(long userId, CancellationToken cancellationToken = default);

        /// <summary>
        /// 清除指定用户的权限与安全缓存。
        /// </summary>
        /// <param name="userId">需要失效缓存的用户主键 ID</param>
        void InvalidateUser(long userId);

        /// <summary>
        /// 批量清除多个用户的权限与安全缓存。
        /// </summary>
        /// <param name="userIds">需要失效缓存的用户主键 ID 集合</param>
        void InvalidateUsers(IEnumerable<long> userIds);

        /// <summary>
        /// 清除全部用户的权限与安全缓存（角色/菜单权限变更时调用）。
        /// </summary>
        void InvalidateAll();
    }
}
