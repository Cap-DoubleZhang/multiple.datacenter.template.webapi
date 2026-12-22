using SqlSugar;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Domain.SystemEntities;

namespace multiple.datacenter.template.Repository.Business.System
{
    /// <summary>
    /// 业务角色仓储实现（自动路由到当前请求的业务账套数据库）。
    /// </summary>
    public class BusinessRoleRepository : BaseRepository<BusinessRole>, IBusinessRoleRepository
    {
        /// <summary>
        /// 初始化 <see cref="BusinessRoleRepository"/> 实例。
        /// </summary>
        /// <param name="db">SqlSugar 客户端实例（默认指向当前业务账套库）。</param>
        /// <param name="currentUser">当前请求操作人上下文，可选。</param>
        public BusinessRoleRepository(ISqlSugarClient db, ICurrentUser? currentUser = null)
            : base(db, currentUser)
        {
        }

        /// <inheritdoc />
        public Task<BusinessRole?> GetByRoleCodeAsync(string roleCode)
        {
            var normalized = roleCode.Trim();
            return GetFirstAsync(r => r.RoleCode == normalized);
        }

        /// <inheritdoc />
        public Task<bool> ExistsRoleCodeAsync(string roleCode, long? excludeId = null)
        {
            var normalized = roleCode.Trim();
            return excludeId.HasValue
                ? AnyAsync(r => r.RoleCode == normalized && r.Id != excludeId.Value)
                : AnyAsync(r => r.RoleCode == normalized);
        }

        /// <inheritdoc />
        public Task<List<BusinessRole>> GetByIdsAsync(IEnumerable<long> roleIds, bool onlyEnabled = false)
        {
            var idList = roleIds.Distinct().ToList();
            if (idList.Count == 0)
            {
                return Task.FromResult(new List<BusinessRole>());
            }

            var query = Db.Queryable<BusinessRole>()
                .Where(r => !r.IsDeleted && idList.Contains(r.Id));

            if (onlyEnabled)
            {
                query = query.Where(r => r.IsEnabled);
            }

            return query
                .OrderBy(r => r.SortOrder)
                .OrderByDescending(r => r.CreateTime)
                .ToListAsync();
        }
    }
}
