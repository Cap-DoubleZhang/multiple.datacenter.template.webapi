using multiple.datacenter.template.Domain.SystemEntities;

namespace multiple.datacenter.template.Repository.System
{
    /// <summary>
    /// 系统刷新令牌仓储接口（数据中心表），定义刷新令牌的哈希检索与单条/批量吊销契约。
    /// </summary>
    public interface ISysRefreshTokenRepository : IBaseRepository<SysRefreshToken>
    {
        /// <summary>
        /// 按令牌哈希值异步查询未软删除的刷新令牌记录。
        /// </summary>
        /// <param name="tokenHash">刷新令牌的单向哈希值（实现中会自动去除首尾空白字符）。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>匹配的刷新令牌实体；若不存在则返回 <c>null</c>。</returns>
        Task<SysRefreshToken?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default);

        /// <summary>
        /// 异步吊销单个未吊销的刷新令牌（支持在令牌轮换时记录替代的新令牌哈希）。
        /// </summary>
        /// <param name="id">待吊销刷新令牌的主键 ID。</param>
        /// <param name="revokedByIp">执行吊销操作的客户端 IP 地址，可选。</param>
        /// <param name="replacedByTokenHash">令牌轮换后生成的新刷新令牌哈希，用于链路追踪与重放检测，可选。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>吊销成功（受影响行数大于 0）返回 <c>true</c>；记录不存在或已吊销返回 <c>false</c>。</returns>
        Task<bool> RevokeAsync(
            long id,
            string? revokedByIp = null,
            string? replacedByTokenHash = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 异步吊销指定用户的全部有效（未软删除且未吊销）刷新令牌。
        /// </summary>
        /// <param name="userId">目标用户主键 ID。</param>
        /// <param name="revokedByIp">执行吊销操作的客户端 IP 地址，可选。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>本次被吊销的刷新令牌数量。</returns>
        Task<int> RevokeAllByUserIdAsync(
            long userId,
            string? revokedByIp = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 异步批量吊销多个用户的全部有效（未软删除且未吊销）刷新令牌。
        /// </summary>
        /// <param name="userIds">目标用户主键 ID 集合。</param>
        /// <param name="revokedByIp">执行吊销操作的客户端 IP 地址，可选。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>本次实际被吊销的刷新令牌总数。</returns>
        Task<int> RevokeAllByUserIdsAsync(
            IEnumerable<long> userIds,
            string? revokedByIp = null,
            CancellationToken cancellationToken = default);
    }
}
