using multiple.datacenter.template.Domain.SystemEntities;

namespace multiple.datacenter.template.Repository.System
{
    /// <summary>
    /// 业务用户仓储接口（数据中心表），定义登录名检索、唯一性校验及启停状态局部更新契约。
    /// </summary>
    public interface IBusinessUserRepository : IBaseRepository<BusinessUser>
    {
        /// <summary>
        /// 按登录名查询未软删除的业务用户记录。
        /// </summary>
        /// <param name="userLoginName">用户登录名（实现中会自动去除首尾空白字符）。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>匹配的用户实体；若不存在则返回 <c>null</c>。</returns>
        Task<BusinessUser?> GetByLoginNameAsync(string userLoginName, CancellationToken cancellationToken = default);

        /// <summary>
        /// 判断登录名是否已存在（可排除指定用户 ID，用于编辑更新时的唯一性校验）。
        /// </summary>
        /// <param name="userLoginName">待检查的用户登录名。</param>
        /// <param name="excludeId">需要排除的用户主键 ID；为 <c>null</c> 时检查全部未删除用户。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>登录名已存在返回 <c>true</c>，否则返回 <c>false</c>。</returns>
        Task<bool> ExistsLoginNameAsync(
            string userLoginName,
            long? excludeId = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 局部更新单个业务用户的启用/禁用状态并记录修改审计信息。
        /// </summary>
        /// <param name="id">用户主键 ID。</param>
        /// <param name="isEnabled">目标启用状态（<c>true</c>-启用，<c>false</c>-禁用）。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>更新成功返回 <c>true</c>；记录不存在或已软删除返回 <c>false</c>。</returns>
        Task<bool> UpdateEnabledStatusAsync(
            long id,
            bool isEnabled,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 批量局部更新多个业务用户的启用/禁用状态并记录修改审计信息。
        /// </summary>
        /// <param name="ids">目标用户主键 ID 集合。</param>
        /// <param name="isEnabled">目标启用状态（<c>true</c>-启用，<c>false</c>-禁用）。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>实际更新的用户记录数。</returns>
        Task<int> UpdateEnabledStatusBatchAsync(
            IEnumerable<long> ids,
            bool isEnabled,
            CancellationToken cancellationToken = default);
        /// <summary>
        /// 按主键集合批量查询未软删除的业务用户列表。
        /// </summary>
        /// <param name="ids">业务用户主键 ID 集合。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>匹配的业务用户实体列表。</returns>
        Task<List<BusinessUser>> GetByIdsAsync(
            IEnumerable<long> ids,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 递增指定业务用户的令牌版本号（用于退出登录、改密或禁用后立即令旧令牌失效）。
        /// </summary>
        Task<bool> IncrementTokenVersionAsync(long id, CancellationToken cancellationToken = default);

        /// <summary>
        /// 记录业务用户成功登录时间、客户端 IP 并累加登录次数。
        /// </summary>
        Task<bool> UpdateLoginInfoAsync(
            long id,
            string? clientIp,
            CancellationToken cancellationToken = default);
    }
}
