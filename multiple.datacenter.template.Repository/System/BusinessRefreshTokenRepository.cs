using SqlSugar;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Domain.SystemEntities;

namespace multiple.datacenter.template.Repository.System
{
    /// <summary>
    /// 业务用户刷新令牌仓储实现（自动路由到数据中心数据库）。
    /// </summary>
    public class BusinessRefreshTokenRepository : BaseRepository<BusinessRefreshToken>, IBusinessRefreshTokenRepository
    {
        /// <summary>
        /// 初始化 <see cref="BusinessRefreshTokenRepository"/> 实例。
        /// </summary>
        public BusinessRefreshTokenRepository(ISqlSugarClient db, ICurrentUser? currentUser = null)
            : base(db, currentUser)
        {
        }

        /// <inheritdoc />
        public Task<BusinessRefreshToken?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default)
        {
            var normalized = tokenHash.Trim();
            return GetFirstAsync(t => t.TokenHash == normalized, cancellationToken);
        }

        /// <inheritdoc />
        public async Task<bool> RevokeAsync(
            long id,
            string? revokedByIp = null,
            string? replacedByTokenHash = null,
            CancellationToken cancellationToken = default)
        {
            var now = DateTime.Now;
            var operatorId = CurrentUser?.UserId;

            var rows = await Db.Updateable<BusinessRefreshToken>()
                .SetColumns(t => new BusinessRefreshToken
                {
                    IsRevoked = true,
                    RevokedAt = now,
                    RevokedByIp = revokedByIp,
                    ReplacedByTokenHash = replacedByTokenHash,
                    UpdateBy = operatorId,
                    UpdateTime = now
                })
                .Where(t => t.Id == id && !t.IsDeleted && !t.IsRevoked)
                .ExecuteCommandAsync(cancellationToken);
            return rows > 0;
        }

        /// <inheritdoc />
        public Task<int> RevokeAllByUserIdAsync(
            long userId,
            string? revokedByIp = null,
            CancellationToken cancellationToken = default)
        {
            return RevokeAllByUserIdsAsync([userId], revokedByIp, cancellationToken);
        }

        /// <inheritdoc />
        public async Task<int> RevokeAllByUserIdsAsync(
            IEnumerable<long> userIds,
            string? revokedByIp = null,
            CancellationToken cancellationToken = default)
        {
            var idList = userIds.Distinct().ToList();
            if (idList.Count == 0)
            {
                return 0;
            }

            var now = DateTime.Now;
            var operatorId = CurrentUser?.UserId;
            return await Db.Updateable<BusinessRefreshToken>()
                .SetColumns(t => new BusinessRefreshToken
                {
                    IsRevoked = true,
                    RevokedAt = now,
                    RevokedByIp = revokedByIp,
                    UpdateBy = operatorId,
                    UpdateTime = now
                })
                .Where(t => !t.IsDeleted && !t.IsRevoked && idList.Contains(t.UserId))
                .ExecuteCommandAsync(cancellationToken);
        }
    }
}
