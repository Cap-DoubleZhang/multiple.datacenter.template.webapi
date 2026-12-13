using multiple.datacenter.template.Domain.SystemEntities;

namespace multiple.datacenter.template.Repository.System
{
    /// <summary>
    /// 角色菜单关联仓储接口（数据中心表），提供角色与菜单多对多关系的查询、事务差异替换及级联软删除能力。
    /// </summary>
    public interface ISysRoleMenuRepository : IBaseRepository<SysRoleMenu>
    {
        /// <summary>
        /// 获取指定角色关联的全部未软删除菜单 ID（去重）。
        /// </summary>
        /// <param name="roleId">角色主键 ID。</param>
        /// <returns>该角色已授权的菜单主键 ID 列表。</returns>
        Task<List<long>> GetMenuIdsByRoleIdAsync(long roleId);

        /// <summary>
        /// 批量获取多个角色各自关联的未软删除菜单 ID 集合。
        /// </summary>
        /// <param name="roleIds">角色主键 ID 集合。</param>
        /// <returns>以角色 ID 为键、对应去重菜单 ID 列表为值的字典。</returns>
        Task<Dictionary<long, List<long>>> GetMenuIdsByRoleIdsAsync(IEnumerable<long> roleIds);

        /// <summary>
        /// 全量替换指定角色的菜单关联（在数据中心库事务内按差集软删除旧关联并新增缺失关联）。
        /// </summary>
        /// <param name="roleId">目标角色主键 ID。</param>
        /// <param name="menuIds">替换后的目标菜单主键 ID 集合。</param>
        /// <returns>表示异步替换操作的任务。</returns>
        Task ReplaceRoleMenusAsync(long roleId, IEnumerable<long> menuIds);

        /// <summary>
        /// 按角色 ID 集合批量软删除对应的角色菜单关联记录。
        /// </summary>
        /// <param name="roleIds">角色主键 ID 集合。</param>
        /// <returns>实际软删除的关联记录行数。</returns>
        Task<int> SoftDeleteByRoleIdsAsync(IEnumerable<long> roleIds);

        /// <summary>
        /// 按菜单 ID 集合批量软删除对应的角色菜单关联记录。
        /// </summary>
        /// <param name="menuIds">菜单主键 ID 集合。</param>
        /// <returns>实际软删除的关联记录行数。</returns>
        Task<int> SoftDeleteByMenuIdsAsync(IEnumerable<long> menuIds);
    }
}
