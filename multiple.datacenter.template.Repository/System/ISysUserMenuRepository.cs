using multiple.datacenter.template.Domain.SystemEntities;

namespace multiple.datacenter.template.Repository.System
{
    /// <summary>
    /// 用户菜单直接关联仓储接口（数据中心表），提供用户直授菜单关系的查询、事务差异替换及级联软删除能力。
    /// </summary>
    public interface ISysUserMenuRepository : IBaseRepository<SysUserMenu>
    {
        /// <summary>
        /// 获取指定用户直接关联的全部未软删除菜单 ID（去重）。
        /// </summary>
        /// <param name="userId">用户主键 ID。</param>
        /// <returns>该用户直接授权的菜单主键 ID 列表。</returns>
        Task<List<long>> GetMenuIdsByUserIdAsync(long userId);

        /// <summary>
        /// 批量获取多个用户各自直接关联的未软删除菜单 ID 集合。
        /// </summary>
        /// <param name="userIds">用户主键 ID 集合。</param>
        /// <returns>以用户 ID 为键、对应去重菜单 ID 列表为值的字典。</returns>
        Task<Dictionary<long, List<long>>> GetMenuIdsByUserIdsAsync(IEnumerable<long> userIds);

        /// <summary>
        /// 全量替换指定用户的直接菜单关联（在数据中心库事务内按差集软删除旧关联并新增缺失关联）。
        /// </summary>
        /// <param name="userId">目标用户主键 ID。</param>
        /// <param name="menuIds">替换后的目标菜单主键 ID 集合。</param>
        /// <returns>表示异步替换操作的任务。</returns>
        Task ReplaceUserMenusAsync(long userId, IEnumerable<long> menuIds);

        /// <summary>
        /// 按用户 ID 集合批量软删除对应的用户菜单关联记录。
        /// </summary>
        /// <param name="userIds">用户主键 ID 集合。</param>
        /// <returns>实际软删除的关联记录行数。</returns>
        Task<int> SoftDeleteByUserIdsAsync(IEnumerable<long> userIds);

        /// <summary>
        /// 按菜单 ID 集合批量软删除对应的用户菜单关联记录。
        /// </summary>
        /// <param name="menuIds">菜单主键 ID 集合。</param>
        /// <returns>实际软删除的关联记录行数。</returns>
        Task<int> SoftDeleteByMenuIdsAsync(IEnumerable<long> menuIds);
    }
}
