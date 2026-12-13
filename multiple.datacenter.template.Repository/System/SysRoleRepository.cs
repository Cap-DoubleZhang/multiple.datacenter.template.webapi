using SqlSugar;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Domain.SystemEntities;

namespace multiple.datacenter.template.Repository.System
{
    /// <summary>
    /// 系统角色仓储实现（自动路由到数据中心数据库）。
    /// </summary>
    public class SysRoleRepository : BaseRepository<SysRole>, ISysRoleRepository
    {
        /// <summary>
        /// 初始化 <see cref="SysRoleRepository"/> 实例。
        /// </summary>
        /// <param name="db">SqlSugar 客户端实例（基类会自动切换至数据中心库）。</param>
        /// <param name="currentUser">当前请求操作人上下文，可选。</param>
        public SysRoleRepository(ISqlSugarClient db, ICurrentUser? currentUser = null) : base(db, currentUser)
        {
        }

        /// <summary>
        /// 按角色编码查询未软删除的角色记录。
        /// </summary>
        /// <param name="roleCode">角色唯一编码（自动裁剪首尾空白字符）。</param>
        /// <returns>匹配的角色实体；若不存在则返回 <c>null</c>。</returns>
        public Task<SysRole?> GetByRoleCodeAsync(string roleCode)
        {
            // 去除编码首尾空格后按精确匹配检索未删除角色
            var normalized = roleCode.Trim();
            return GetFirstAsync(r => r.RoleCode == normalized);
        }

        /// <summary>
        /// 判断角色编码是否已存在（可排除指定角色 ID，用于更新场景下的唯一性校验）。
        /// </summary>
        /// <param name="roleCode">待检查的角色编码。</param>
        /// <param name="excludeId">需要排除的角色主键 ID；为 <c>null</c> 时不排除任何记录。</param>
        /// <returns>编码已占用返回 <c>true</c>，否则返回 <c>false</c>。</returns>
        public Task<bool> ExistsRoleCodeAsync(string roleCode, long? excludeId = null)
        {
            var normalized = roleCode.Trim();
            // 更新场景需排除自身主键，新增场景则校验全表未删除记录
            return excludeId.HasValue
                ? AnyAsync(r => r.RoleCode == normalized && r.Id != excludeId.Value)
                : AnyAsync(r => r.RoleCode == normalized);
        }

        /// <summary>
        /// 按主键集合查询未软删除的角色列表（按排序号升序、创建时间倒序排列）。
        /// </summary>
        /// <param name="roleIds">角色主键 ID 集合。</param>
        /// <param name="onlyEnabled">是否仅筛选启用状态的角色。</param>
        /// <returns>有序的角色实体列表；若输入集合为空则返回空列表。</returns>
        public Task<List<SysRole>> GetByIdsAsync(IEnumerable<long> roleIds, bool onlyEnabled = false)
        {
            // 去重并短路空集合，避免执行无效的 IN 查询
            var idList = roleIds.Distinct().ToList();
            if (idList.Count == 0)
            {
                return Task.FromResult(new List<SysRole>());
            }

            // 构造基础查询并按需追加启用状态过滤
            var query = Db.Queryable<SysRole>()
                .Where(r => !r.IsDeleted && idList.Contains(r.Id));

            if (onlyEnabled)
            {
                query = query.Where(r => r.IsEnabled);
            }

            // 先按显示排序号升序，同排序号按创建时间倒序排列
            return query
                .OrderBy(r => r.SortOrder)
                .OrderByDescending(r => r.CreateTime)
                .ToListAsync();
        }
    }
}
