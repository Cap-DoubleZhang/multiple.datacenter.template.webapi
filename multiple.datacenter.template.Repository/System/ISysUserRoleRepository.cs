using multiple.datacenter.template.Domain.SystemEntities;

namespace multiple.datacenter.template.Repository.System
{
    /// <summary>
    /// 用户角色关联仓储接口（数据中心表），提供用户与角色多对多关系的双向查询、事务差异替换及级联软删除能力。
    /// </summary>
    public interface ISysUserRoleRepository : IBaseRepository<SysUserRole>
    {
        /// <summary>
        /// 获取指定用户关联的全部未软删除角色 ID（去重）。
        /// </summary>
        /// <param name="userId">用户主键 ID。</param>
        /// <returns>该用户拥有的角色主键 ID 列表。</returns>
        Task<List<long>> GetRoleIdsByUserIdAsync(long userId);

        /// <summary>
        /// 批量获取多个用户各自关联的未软删除角色 ID 集合。
        /// </summary>
        /// <param name="userIds">用户主键 ID 集合。</param>
        /// <returns>以用户 ID 为键、对应去重角色 ID 列表为值的字典。</returns>
        Task<Dictionary<long, List<long>>> GetRoleIdsByUserIdsAsync(IEnumerable<long> userIds);

        /// <summary>
        /// 获取指定角色关联的全部未软删除用户 ID（去重）。
        /// </summary>
        /// <param name="roleId">角色主键 ID。</param>
        /// <returns>绑定该角色的用户主键 ID 列表。</returns>
        Task<List<long>> GetUserIdsByRoleIdAsync(long roleId);

        /// <summary>
        /// 全量替换指定用户的角色关联（在数据中心库事务内按差集软删除旧关联并新增缺失关联）。
        /// </summary>
        /// <param name="userId">目标用户主键 ID。</param>
        /// <param name="roleIds">替换后的目标角色主键 ID 集合。</param>
        /// <returns>表示异步替换操作的任务。</returns>
        Task ReplaceUserRolesAsync(long userId, IEnumerable<long> roleIds);

        /// <summary>
        /// 按用户 ID 集合批量软删除对应的用户角色关联记录。
        /// </summary>
        /// <param name="userIds">用户主键 ID 集合。</param>
        /// <returns>实际软删除的关联记录行数。</returns>
        Task<int> SoftDeleteByUserIdsAsync(IEnumerable<long> userIds);

        /// <summary>
        /// 按角色 ID 集合批量软删除对应的用户角色关联记录。
        /// </summary>
        /// <param name="roleIds">角色主键 ID 集合。</param>
        /// <returns>实际软删除的关联记录行数。</returns>
        Task<int> SoftDeleteByRoleIdsAsync(IEnumerable<long> roleIds);
    }
}
