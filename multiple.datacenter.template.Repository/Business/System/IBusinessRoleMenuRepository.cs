using multiple.datacenter.template.Domain.SystemEntities;

namespace multiple.datacenter.template.Repository.Business.System
{
    /// <summary>
    /// 业务角色与业务菜单关联仓储接口（业务账套表 <c>Business_Role_Menu</c>）。
    /// </summary>
    public interface IBusinessRoleMenuRepository : IBaseRepository<BusinessRoleMenu>
    {
        /// <summary>
        /// 获取指定业务角色关联的全部未软删除业务菜单 ID（去重）。
        /// </summary>
        Task<List<long>> GetMenuIdsByRoleIdAsync(long roleId);

        /// <summary>
        /// 批量获取多个业务角色各自关联的未软删除业务菜单 ID 集合。
        /// </summary>
        Task<Dictionary<long, List<long>>> GetMenuIdsByRoleIdsAsync(IEnumerable<long> roleIds);

        /// <summary>
        /// 全量替换指定业务角色的菜单关联（在当前账套库事务内执行差异同步）。
        /// </summary>
        Task ReplaceRoleMenusAsync(long roleId, IEnumerable<long> menuIds);

        /// <summary>
        /// 按业务角色 ID 集合批量软删除对应的角色菜单关联记录。
        /// </summary>
        Task<int> SoftDeleteByRoleIdsAsync(IEnumerable<long> roleIds);

        /// <summary>
        /// 按业务菜单 ID 集合批量软删除对应的角色菜单关联记录。
        /// </summary>
        Task<int> SoftDeleteByMenuIdsAsync(IEnumerable<long> menuIds);
    }
}
