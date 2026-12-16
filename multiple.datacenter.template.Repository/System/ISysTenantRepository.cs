using multiple.datacenter.template.Domain.SystemEntities;

namespace multiple.datacenter.template.Repository.System
{
    /// <summary>
    /// 系统账套仓储接口（数据中心表 Sys_Tenant）。
    /// </summary>
    public interface ISysTenantRepository : IBaseRepository<SysTenant>
    {
        /// <summary>
        /// 按账套编码查询未软删除的账套记录（忽略大小写）。
        /// </summary>
        /// <param name="tenantCode">账套编码。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>匹配的账套实体；不存在时返回 <c>null</c>。</returns>
        Task<SysTenant?> GetByTenantCodeAsync(
            string tenantCode,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 判断账套编码是否已被占用（忽略大小写，可排除指定主键 ID）。
        /// </summary>
        /// <param name="tenantCode">待检查的账套编码。</param>
        /// <param name="excludeId">需要排除的主键 ID；为 <c>null</c> 时不排除任何记录。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>编码已存在返回 <c>true</c>，否则返回 <c>false</c>。</returns>
        Task<bool> ExistsTenantCodeAsync(
            string tenantCode,
            long? excludeId = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 按数据库名查询所有未软删除的账套记录（忽略大小写，可排除指定主键 ID），用于结合目标服务器端点做跨服防重校验。
        /// </summary>
        /// <param name="databaseName">待查询的数据库名。</param>
        /// <param name="excludeId">需要排除的主键 ID；为 <c>null</c> 时不排除任何记录。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>同名数据库账套列表。</returns>
        Task<List<SysTenant>> GetByDatabaseNameAsync(
            string databaseName,
            long? excludeId = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 判断账套数据库名是否已被占用（忽略大小写，可排除指定主键 ID）。
        /// </summary>
        /// <param name="databaseName">待检查的数据库名。</param>
        /// <param name="excludeId">需要排除的主键 ID；为 <c>null</c> 时不排除任何记录。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>数据库名已存在返回 <c>true</c>，否则返回 <c>false</c>。</returns>
        Task<bool> ExistsDatabaseNameAsync(
            string databaseName,
            long? excludeId = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 局部更新单个账套的启用/禁用状态并记录修改人与修改时间。
        /// </summary>
        /// <param name="id">账套主键 ID。</param>
        /// <param name="isEnabled">目标启用状态。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>受影响行数大于 0 返回 <c>true</c>，否则返回 <c>false</c>。</returns>
        Task<bool> UpdateEnabledStatusAsync(
            long id,
            bool isEnabled,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 批量局部更新多个账套的启用/禁用状态并记录修改人与修改时间。
        /// </summary>
        /// <param name="ids">目标账套主键 ID 集合。</param>
        /// <param name="isEnabled">目标启用状态。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>实际受影响的记录条数。</returns>
        Task<int> UpdateEnabledStatusBatchAsync(
            IEnumerable<long> ids,
            bool isEnabled,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 将指定账套标记为已完成数据库初始化并更新最近初始化时间。
        /// </summary>
        /// <param name="id">账套主键 ID。</param>
        /// <param name="initializedTime">初始化完成时间。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>更新成功返回 <c>true</c>，否则返回 <c>false</c>。</returns>
        Task<bool> MarkInitializedAsync(
            long id,
            DateTime initializedTime,
            CancellationToken cancellationToken = default);
    }
}
