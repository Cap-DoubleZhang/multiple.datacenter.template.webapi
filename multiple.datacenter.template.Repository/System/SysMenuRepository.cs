using SqlSugar;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Domain.SystemEntities;

namespace multiple.datacenter.template.Repository.System
{
    /// <summary>
    /// 系统菜单仓储实现（自动路由到数据中心数据库）。
    /// </summary>
    public class SysMenuRepository : BaseRepository<SysMenu>, ISysMenuRepository
    {
        /// <summary>
        /// 初始化 <see cref="SysMenuRepository"/> 实例。
        /// </summary>
        /// <param name="db">SqlSugar 客户端实例（基类会自动切换至数据中心库）。</param>
        /// <param name="currentUser">当前请求操作人上下文，可选。</param>
        public SysMenuRepository(ISqlSugarClient db, ICurrentUser? currentUser = null) : base(db, currentUser)
        {
        }

        /// <summary>
        /// 按菜单编码查询未软删除的菜单记录。
        /// </summary>
        /// <param name="menuCode">菜单唯一编码（自动裁剪首尾空白字符）。</param>
        /// <returns>匹配的菜单实体；不存在时返回 <c>null</c>。</returns>
        public Task<SysMenu?> GetByMenuCodeAsync(string menuCode)
        {
            // 规范化输入编码，避免首尾空格导致匹配失败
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
            // 根据是否传入排除主键分别构造唯一性判断条件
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
            // 去重并短路空集合，避免无意义的数据库查询
            var idList = parentIds.Distinct().ToList();
            if (idList.Count == 0)
            {
                return Task.FromResult(false);
            }

            // 检查是否存在挂靠在目标集合下、但未被一并纳入删除集合的外部子节点，防止产生孤儿菜单
            return Db.Queryable<SysMenu>()
                .Where(m => !m.IsDeleted && idList.Contains(m.ParentId) && !idList.Contains(m.Id))
                .AnyAsync();
        }

        /// <summary>
        /// 按主键集合查询未软删除的菜单列表（按排序号升序、主键升序排列）。
        /// </summary>
        /// <param name="menuIds">菜单主键 ID 集合。</param>
        /// <param name="onlyEnabled">是否仅筛选启用状态的菜单。</param>
        /// <returns>有序的菜单实体列表；若输入集合为空则返回空列表。</returns>
        public Task<List<SysMenu>> GetByIdsAsync(IEnumerable<long> menuIds, bool onlyEnabled = false)
        {
            // 去重并短路空集合，防止生成空的 IN 条件
            var idList = menuIds.Distinct().ToList();
            if (idList.Count == 0)
            {
                return Task.FromResult(new List<SysMenu>());
            }

            // 构造基础查询并按需过滤启用状态
            var query = Db.Queryable<SysMenu>()
                .Where(m => !m.IsDeleted && idList.Contains(m.Id));

            if (onlyEnabled)
            {
                query = query.Where(m => m.IsEnabled);
            }

            // 按显示排序号及主键升序输出，保证菜单树构建顺序稳定
            return query
                .OrderBy(m => m.SortOrder)
                .OrderBy(m => m.Id)
                .ToListAsync();
        }

        /// <summary>
        /// 获取全部未软删除的菜单列表（按排序号升序、主键升序排列）。
        /// </summary>
        /// <param name="onlyEnabled">是否仅筛选启用状态的菜单。</param>
        /// <returns>有序的菜单实体列表。</returns>
        public Task<List<SysMenu>> GetAllOrderedAsync(bool onlyEnabled = false)
        {
            // 构造未软删除的全量菜单查询，按需追加启用状态过滤
            var query = Db.Queryable<SysMenu>()
                .Where(m => !m.IsDeleted);

            if (onlyEnabled)
            {
                query = query.Where(m => m.IsEnabled);
            }

            // 按排序号与主键升序返回，确保同级节点顺序一致
            return query
                .OrderBy(m => m.SortOrder)
                .OrderBy(m => m.Id)
                .ToListAsync();
        }
    }
}
