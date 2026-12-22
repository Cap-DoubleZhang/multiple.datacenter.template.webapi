using multiple.datacenter.template.Domain.SystemEntities;

namespace multiple.datacenter.template.Repository.System
{
    /// <summary>
    /// 业务用户刷新令牌仓储接口（数据中心表 <c>Business_Refresh_Token</c>）。
    /// </summary>
    public interface IBusinessRefreshTokenRepository : IBaseRepository<BusinessRefreshToken>
    {
        /// <summary>
        /// 按令牌哈希值异步查询未软删除的业务刷新令牌记录。
        /// </summary>
        Task<BusinessRefreshToken?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default);

        /// <summary>
        /// 异步吊销单个未吊销的业务刷新令牌（支持记录轮换替代令牌哈希）。
        /// </summary>
        Task<bool> RevokeAsync(
            long id,
            string? revokedByIp = null,
            string? replacedByTokenHash = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 异步吊销指定业务用户的全部有效刷新令牌。
        /// </summary>
        Task<int> RevokeAllByUserIdAsync(
            long userId,
            string? revokedByIp = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 异步批量吊销多个业务用户的全部有效刷新令牌。
        /// </summary>
        Task<int> RevokeAllByUserIdsAsync(
            IEnumerable<long> userIds,
            string? revokedByIp = null,
            CancellationToken cancellationToken = default);
    }
}
