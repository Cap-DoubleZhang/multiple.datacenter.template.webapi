using SqlSugar;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Domain.SystemEntities;

namespace multiple.datacenter.template.Repository.Business.System
{
    /// <summary>
    /// 业务菜单仓储实现（自动路由到当前请求的业务账套数据库）。
    /// </summary>
    public class BusinessMenuRepository : BaseRepository<BusinessMenu>, IBusinessMenuRepository
    {
        /// <summary>
        /// 初始化 <see cref="BusinessMenuRepository"/> 实例。
        /// </summary>
        /// <param name="db">SqlSugar 客户端实例（默认指向当前业务账套库）。</param>
        /// <param name="currentUser">当前请求操作人上下文，可选。</param>
        public BusinessMenuRepository(ISqlSugarClient db, ICurrentUser? currentUser = null) : base(db, currentUser)
        {
        }

        /// <summary>
        /// 按菜单编码查询未软删除的业务菜单记录。
        /// </summary>
        /// <param name="menuCode">菜单唯一编码（自动裁剪首尾空白字符）。</param>
        /// <returns>匹配的菜单实体；不存在时返回 <c>null</c>。</returns>
        public Task<BusinessMenu?> GetByMenuCodeAsync(string menuCode)
        {
            var normalized = menuCode.Trim();
            return GetFirstAsync(m => m.MenuCode == normalized);
        }

        /// <summary>
        /// 判断指定菜单编码是否已存在（可排除指定菜单 ID，用于更新场景下的唯一性校验）。
        /// </summary>
        /// <param name="menuCode">待校验的菜单编码。</param>
        /// <param name="excludeId">需要排除的菜单主键 ID；为 <c>null</c> 时不排除任何记录。</param>
        /// <returns>编码已占用返回 <c>true</c>，否则返回 <c>false</c>。</returns>
        public Task<bool> ExistsMenuCodeAsync(string menuCode, long? excludeId = null)
        {
            var normalized = menuCode.Trim();
            return excludeId.HasValue
                ? AnyAsync(m => m.MenuCode == normalized && m.Id != excludeId.Value)
                : AnyAsync(m => m.MenuCode == normalized);
        }

        /// <summary>
        /// 判断指定父菜单下是否存在未软删除的子菜单。
        /// </summary>
        /// <param name="parentId">父菜单主键 ID。</param>
        /// <returns>存在子菜单返回 <c>true</c>，否则返回 <c>false</c>。</returns>
        public Task<bool> HasChildrenAsync(long parentId)
        {
            return AnyAsync(m => m.ParentId == parentId);
        }

        /// <summary>
        /// 判断指定菜单主键集合是否存在位于集合之外的未软删除子菜单。
        /// </summary>
        /// <param name="parentIds">待检查的菜单主键 ID 集合（如批量删除的目标菜单集合）。</param>
        /// <returns>若存在父节点在集合内但自身不在集合内的未删除菜单则返回 <c>true</c>，否则返回 <c>false</c>。</returns>
        public Task<bool> HasExternalChildrenAsync(IEnumerable<long> parentIds)
        {
            var idList = parentIds.Distinct().ToList();
            if (idList.Count == 0)
            {
                return Task.FromResult(false);
            }

            return Db.Queryable<BusinessMenu>()
                .Where(m => !m.IsDeleted && idList.Contains(m.ParentId) && !idList.Contains(m.Id))
                .AnyAsync();
        }

        /// <summary>
        /// 按主键集合查询未软删除的菜单列表（按排序号升序、主键升序排列）。
        /// </summary>
        /// <param name="menuIds">菜单主键 ID 集合。</param>
        /// <param name="onlyEnabled">是否仅筛选启用状态的菜单。</param>
        /// <returns>有序的菜单实体列表；若输入集合为空则返回空列表。</returns>
        public Task<List<BusinessMenu>> GetByIdsAsync(IEnumerable<long> menuIds, bool onlyEnabled = false)
        {
            var idList = menuIds.Distinct().ToList();
            if (idList.Count == 0)
            {
                return Task.FromResult(new List<BusinessMenu>());
            }

            var query = Db.Queryable<BusinessMenu>()
                .Where(m => !m.IsDeleted && idList.Contains(m.Id));

            if (onlyEnabled)
            {
                query = query.Where(m => m.IsEnabled);
            }

            return query
                .OrderBy(m => m.SortOrder)
                .OrderBy(m => m.Id)
                .ToListAsync();
        }

        /// <summary>
        /// 获取全部未软删除的业务菜单列表（按排序号升序、主键升序排列）。
        /// </summary>
        /// <param name="onlyEnabled">是否仅筛选启用状态的菜单。</param>
        /// <returns>有序的菜单实体列表。</returns>
        public Task<List<BusinessMenu>> GetAllOrderedAsync(bool onlyEnabled = false)
        {
            var query = Db.Queryable<BusinessMenu>()
                .Where(m => !m.IsDeleted);

            if (onlyEnabled)
            {
                query = query.Where(m => m.IsEnabled);
            }

            return query
                .OrderBy(m => m.SortOrder)
                .OrderBy(m => m.Id)
                .ToListAsync();
        }
    }
}
