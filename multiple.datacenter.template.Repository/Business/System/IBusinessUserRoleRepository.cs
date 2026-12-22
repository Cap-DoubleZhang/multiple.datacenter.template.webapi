using multiple.datacenter.template.Domain.SystemEntities;

namespace multiple.datacenter.template.Repository.Business.System
{
    /// <summary>
    /// 业务用户与业务角色关联仓储接口（业务账套表 <c>Business_User_Role</c>）。
    /// </summary>
    public interface IBusinessUserRoleRepository : IBaseRepository<BusinessUserRole>
    {
        /// <summary>
        /// 获取指定业务用户在当前账套下关联的全部未软删除角色 ID（去重）。
        /// </summary>
        Task<List<long>> GetRoleIdsByUserIdAsync(long userId);

        /// <summary>
        /// 批量获取多个业务用户各自关联的未软删除业务角色 ID 集合。
        /// </summary>
        Task<Dictionary<long, List<long>>> GetRoleIdsByUserIdsAsync(IEnumerable<long> userIds);

        /// <summary>
        /// 获取指定业务角色关联的全部未软删除业务用户 ID（去重）。
        /// </summary>
        Task<List<long>> GetUserIdsByRoleIdAsync(long roleId);

        /// <summary>
        /// 全量替换指定业务用户在当前账套下的角色关联（在当前账套库事务内执行差异同步）。
        /// </summary>
        Task ReplaceUserRolesAsync(long userId, IEnumerable<long> roleIds);

        /// <summary>
        /// 按业务用户 ID 集合批量软删除对应的用户角色关联记录。
        /// </summary>
        Task<int> SoftDeleteByUserIdsAsync(IEnumerable<long> userIds);

        /// <summary>
        /// 按业务角色 ID 集合批量软删除对应的用户角色关联记录。
        /// </summary>
        Task<int> SoftDeleteByRoleIdsAsync(IEnumerable<long> roleIds);
    }
}
