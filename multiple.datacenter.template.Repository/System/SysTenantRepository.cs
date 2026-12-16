using SqlSugar;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Domain.SystemEntities;

namespace multiple.datacenter.template.Repository.System
{
    /// <summary>
    /// 系统账套仓储实现（自动路由到数据中心数据库）。
    /// </summary>
    public class SysTenantRepository : BaseRepository<SysTenant>, ISysTenantRepository
    {
        /// <summary>
        /// 初始化 <see cref="SysTenantRepository"/> 实例。
        /// </summary>
        /// <param name="db">SqlSugar 客户端实例（基类会自动切换至数据中心库）。</param>
        /// <param name="currentUser">当前请求操作人上下文，可选。</param>
        public SysTenantRepository(ISqlSugarClient db, ICurrentUser? currentUser = null)
            : base(db, currentUser)
        {
        }

        /// <inheritdoc />
        public Task<SysTenant?> GetByTenantCodeAsync(
            string tenantCode,
            CancellationToken cancellationToken = default)
        {
            var normalizedLower = tenantCode.Trim().ToLowerInvariant();
            return GetFirstAsync(t => t.TenantCode.ToLower() == normalizedLower, cancellationToken);
        }

        /// <inheritdoc />
        public Task<bool> ExistsTenantCodeAsync(
            string tenantCode,
            long? excludeId = null,
            CancellationToken cancellationToken = default)
        {
            var normalizedLower = tenantCode.Trim().ToLowerInvariant();
            return excludeId.HasValue
                ? AnyAsync(t => t.TenantCode.ToLower() == normalizedLower && t.Id != excludeId.Value, cancellationToken)
                : AnyAsync(t => t.TenantCode.ToLower() == normalizedLower, cancellationToken);
        }

        /// <inheritdoc />
        public Task<List<SysTenant>> GetByDatabaseNameAsync(
            string databaseName,
            long? excludeId = null,
            CancellationToken cancellationToken = default)
        {
            var normalizedLower = databaseName.Trim().ToLowerInvariant();
            return excludeId.HasValue
                ? QueryListAsync(
                    t => t.DatabaseName.ToLower() == normalizedLower && t.Id != excludeId.Value,
                    cancellationToken)
                : QueryListAsync(
                    t => t.DatabaseName.ToLower() == normalizedLower,
                    cancellationToken);
        }

        /// <inheritdoc />
        public Task<bool> ExistsDatabaseNameAsync(
            string databaseName,
            long? excludeId = null,
            CancellationToken cancellationToken = default)
        {
            var normalizedLower = databaseName.Trim().ToLowerInvariant();
            return excludeId.HasValue
                ? AnyAsync(t => t.DatabaseName.ToLower() == normalizedLower && t.Id != excludeId.Value, cancellationToken)
                : AnyAsync(t => t.DatabaseName.ToLower() == normalizedLower, cancellationToken);
        }

        /// <inheritdoc />
        public async Task<bool> UpdateEnabledStatusAsync(
            long id,
            bool isEnabled,
            CancellationToken cancellationToken = default)
        {
            var now = DateTime.Now;
            var operatorId = CurrentUser?.UserId;

            var rows = await Db.Updateable<SysTenant>()
                .SetColumns(t => new SysTenant
                {
                    IsEnabled = isEnabled,
                    UpdateBy = operatorId,
                    UpdateTime = now
                })
                .Where(t => t.Id == id && !t.IsDeleted)
                .ExecuteCommandAsync(cancellationToken);

            return rows > 0;
        }

        /// <inheritdoc />
        public async Task<int> UpdateEnabledStatusBatchAsync(
            IEnumerable<long> ids,
            bool isEnabled,
            CancellationToken cancellationToken = default)
        {
            var idList = ids.Distinct().ToList();
            if (idList.Count == 0)
            {
                return 0;
            }

            var now = DateTime.Now;
            var operatorId = CurrentUser?.UserId;

            return await Db.Updateable<SysTenant>()
                .SetColumns(t => new SysTenant
                {
                    IsEnabled = isEnabled,
                    UpdateBy = operatorId,
                    UpdateTime = now
                })
                .Where(t => idList.Contains(t.Id) && !t.IsDeleted)
                .ExecuteCommandAsync(cancellationToken);
        }

        /// <inheritdoc />
        public async Task<bool> MarkInitializedAsync(
            long id,
            DateTime initializedTime,
            CancellationToken cancellationToken = default)
        {
            var now = DateTime.Now;
            var operatorId = CurrentUser?.UserId;

            var rows = await Db.Updateable<SysTenant>()
                .SetColumns(t => new SysTenant
                {
                    IsInitialized = true,
                    InitializedTime = initializedTime,
                    UpdateBy = operatorId,
                    UpdateTime = now
                })
                .Where(t => t.Id == id && !t.IsDeleted)
                .ExecuteCommandAsync(cancellationToken);

            return rows > 0;
        }
    }
}
