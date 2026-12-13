using multiple.datacenter.template.Domain.SystemEntities;

namespace multiple.datacenter.template.Repository.System
{
    /// <summary>
    /// 系统用户仓储接口（数据中心表），定义用户账号检索、登录统计更新及令牌版本控制契约。
    /// </summary>
    public interface ISysUserRepository : IBaseRepository<SysUser>
    {
        /// <summary>
        /// 按登录名查询未软删除的用户记录。
        /// </summary>
        /// <param name="userLoginName">用户登录名（实现中会自动去除首尾空白字符）。</param>
        /// <returns>匹配的用户实体；若不存在则返回 <c>null</c>。</returns>
        Task<SysUser?> GetByLoginNameAsync(string userLoginName);

        /// <summary>
        /// 判断登录名是否已存在（可排除指定用户 ID，用于编辑更新时的唯一性校验）。
        /// </summary>
        /// <param name="userLoginName">待检查的用户登录名。</param>
        /// <param name="excludeId">需要排除的用户主键 ID；为 <c>null</c> 时检查全部未删除用户。</param>
        /// <returns>登录名已存在返回 <c>true</c>，否则返回 <c>false</c>。</returns>
        Task<bool> ExistsLoginNameAsync(string userLoginName, long? excludeId = null);

        /// <summary>
        /// 按主键集合查询未软删除的用户列表（按创建时间倒序排列）。
        /// </summary>
        /// <param name="userIds">用户主键 ID 集合。</param>
        /// <returns>匹配的用户实体列表。</returns>
        Task<List<SysUser>> GetByIdsAsync(IEnumerable<long> userIds);

        /// <summary>
        /// 更新用户登录统计信息（累计登录次数、最近登录时间、最近登录 IP）。
        /// </summary>
        /// <param name="id">用户主键 ID。</param>
        /// <param name="loginTimes">更新后的累计登录次数。</param>
        /// <param name="lastLoginTime">本次登录时间。</param>
        /// <param name="lastLoginIp">本次登录的客户端 IP 地址，可选。</param>
        /// <returns>更新成功返回 <c>true</c>，否则返回 <c>false</c>。</returns>
        Task<bool> UpdateLoginInfoAsync(long id, int loginTimes, DateTime lastLoginTime, string? lastLoginIp);

        /// <summary>
        /// 原子递增单个用户的令牌版本号，使该用户所有历史签发的访问令牌立即失效。
        /// </summary>
        /// <param name="id">用户主键 ID。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>递增成功返回 <c>true</c>，否则返回 <c>false</c>。</returns>
        Task<bool> IncrementTokenVersionAsync(long id, CancellationToken cancellationToken = default);

        /// <summary>
        /// 批量原子递增多个用户的令牌版本号，使这些用户的历史访问令牌立即失效。
        /// </summary>
        /// <param name="ids">目标用户主键 ID 集合。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>实际更新的用户记录数。</returns>
        Task<int> IncrementTokenVersionBatchAsync(IEnumerable<long> ids, CancellationToken cancellationToken = default);

        /// <summary>
        /// 在单次原子更新中修改用户密码哈希并同步递增令牌版本号，强制旧会话下线。
        /// </summary>
        /// <param name="id">用户主键 ID。</param>
        /// <param name="passwordHash">已加密的新密码哈希值。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>更新成功返回 <c>true</c>，否则返回 <c>false</c>。</returns>
        Task<bool> UpdatePasswordAndBumpTokenVersionAsync(
            long id,
            string passwordHash,
            CancellationToken cancellationToken = default);
    }
}
