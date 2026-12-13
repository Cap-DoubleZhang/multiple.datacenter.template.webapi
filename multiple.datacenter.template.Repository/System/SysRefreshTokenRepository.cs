using SqlSugar;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Domain.SystemEntities;

namespace multiple.datacenter.template.Repository.System
{
    /// <summary>
    /// 系统刷新令牌仓储实现（自动路由到数据中心数据库）。
    /// </summary>
    public class SysRefreshTokenRepository : BaseRepository<SysRefreshToken>, ISysRefreshTokenRepository
    {
        /// <summary>
        /// 初始化 <see cref="SysRefreshTokenRepository"/> 实例。
        /// </summary>
        /// <param name="db">SqlSugar 客户端实例（基类会自动切换至数据中心库）。</param>
        /// <param name="currentUser">当前请求操作人上下文，可选。</param>
        public SysRefreshTokenRepository(ISqlSugarClient db, ICurrentUser? currentUser = null)
            : base(db, currentUser)
        {
        }

        /// <summary>
        /// 按令牌哈希值异步查询未软删除的刷新令牌记录。
        /// </summary>
        /// <param name="tokenHash">刷新令牌的单向哈希值（自动去除首尾空白）。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>匹配的刷新令牌实体；若不存在则返回 <c>null</c>。</returns>
        public Task<SysRefreshToken?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default)
        {
            // 去除令牌哈希首尾空白后按精确哈希检索未删除记录
            var normalized = tokenHash.Trim();
            return GetFirstAsync(t => t.TokenHash == normalized, cancellationToken);
        }

        /// <summary>
        /// 异步吊销单个有效刷新令牌，并记录吊销时间、操作 IP、替代令牌哈希及修改审计信息。
        /// </summary>
        /// <param name="id">刷新令牌主键 ID。</param>
        /// <param name="revokedByIp">执行吊销操作的客户端 IP 地址，可选。</param>
        /// <param name="replacedByTokenHash">令牌轮换场景下指向的新令牌哈希，可选。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>成功吊销返回 <c>true</c>；若令牌不存在、已删除或已吊销则返回 <c>false</c>。</returns>
        public async Task<bool> RevokeAsync(
            long id,
            string? revokedByIp = null,
            string? replacedByTokenHash = null,
            CancellationToken cancellationToken = default)
        {
            // 统一使用同一次时间戳记录吊销时间与更新时间，保证审计一致性
            var now = DateTime.Now;
            var operatorId = CurrentUser?.UserId;

            // 仅对未删除且尚未吊销的令牌执行原子状态流转，防止并发重复吊销
            var rows = await Db.Updateable<SysRefreshToken>()
                .SetColumns(t => new SysRefreshToken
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

        /// <summary>
        /// 异步吊销指定用户的全部有效刷新令牌（常用于登出、改密、禁用账号或安全风控）。
        /// </summary>
        /// <param name="userId">目标用户主键 ID。</param>
        /// <param name="revokedByIp">执行吊销操作的客户端 IP 地址，可选。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>本次被吊销的刷新令牌数量。</returns>
        public Task<int> RevokeAllByUserIdAsync(
            long userId,
            string? revokedByIp = null,
            CancellationToken cancellationToken = default)
        {
            // 复用批量吊销逻辑，保持单用户与多用户吊销语义一致
            return RevokeAllByUserIdsAsync([userId], revokedByIp, cancellationToken);
        }

        /// <summary>
        /// 异步批量吊销多个用户的全部有效刷新令牌。
        /// </summary>
        /// <param name="userIds">目标用户主键 ID 集合。</param>
        /// <param name="revokedByIp">执行吊销操作的客户端 IP 地址，可选。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>实际被吊销的刷新令牌记录条数；若用户集合为空则直接返回 0。</returns>
        public async Task<int> RevokeAllByUserIdsAsync(
            IEnumerable<long> userIds,
            string? revokedByIp = null,
            CancellationToken cancellationToken = default)
        {
            // 去重并短路空集合，避免发送空的 IN 条件查询
            var idList = userIds.Distinct().ToList();
            if (idList.Count == 0)
            {
                return 0;
            }

            // 批量将目标用户下所有仍有效的刷新令牌置为已吊销并补全审计字段
            var now = DateTime.Now;
            var operatorId = CurrentUser?.UserId;
            return await Db.Updateable<SysRefreshToken>()
                .SetColumns(t => new SysRefreshToken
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
