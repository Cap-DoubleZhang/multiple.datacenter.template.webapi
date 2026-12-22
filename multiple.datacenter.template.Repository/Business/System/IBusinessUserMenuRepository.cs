using multiple.datacenter.template.Domain.SystemEntities;

namespace multiple.datacenter.template.Repository.Business.System
{
    /// <summary>
    /// 业务用户与业务菜单直接关联仓储接口（业务账套表 <c>Business_User_Menu</c>）。
    /// </summary>
    public interface IBusinessUserMenuRepository : IBaseRepository<BusinessUserMenu>
    {
        /// <summary>
        /// 获取指定业务用户在当前账套下直接关联的全部未软删除业务菜单 ID（去重）。
        /// </summary>
        Task<List<long>> GetMenuIdsByUserIdAsync(long userId);

        /// <summary>
        /// 批量获取多个业务用户各自直接关联的未软删除业务菜单 ID 集合。
        /// </summary>
        Task<Dictionary<long, List<long>>> GetMenuIdsByUserIdsAsync(IEnumerable<long> userIds);

        /// <summary>
        /// 全量替换指定业务用户在当前账套下的直接菜单关联（在当前账套库事务内执行差异同步）。
        /// </summary>
        Task ReplaceUserMenusAsync(long userId, IEnumerable<long> menuIds);

        /// <summary>
        /// 按业务用户 ID 集合批量软删除对应的用户菜单关联记录。
        /// </summary>
        Task<int> SoftDeleteByUserIdsAsync(IEnumerable<long> userIds);

        /// <summary>
        /// 按业务菜单 ID 集合批量软删除对应的用户菜单关联记录。
        /// </summary>
        Task<int> SoftDeleteByMenuIdsAsync(IEnumerable<long> menuIds);
    }
}
