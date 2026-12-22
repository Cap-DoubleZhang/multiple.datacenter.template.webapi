using multiple.datacenter.template.Dto.Business.System;

namespace multiple.datacenter.template.IService.Business.System
{
    /// <summary>
    /// 业务权限管理服务接口：负责在当前业务账套下管理业务用户与角色、业务菜单的绑定关系及有效权限聚合。
    /// </summary>
    public interface IBusinessPermissionService
    {
        /// <summary>
        /// 获取指定业务用户在当前账套下的完整权限信息（角色、直授菜单、合并有效菜单树、全部权限码及按钮权限码）。
        /// </summary>
        Task<BusinessUserPermissionResultDto> GetUserPermissionsAsync(
            long businessUserId,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 为指定业务用户分配当前账套下的业务角色（全量覆盖 <c>Business_User_Role</c>）。
        /// </summary>
        Task<BusinessUserPermissionResultDto> AssignUserRolesAsync(
            long businessUserId,
            IEnumerable<long> roleIds,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 为指定业务用户直接分配当前账套下的业务菜单/按钮权限（全量覆盖 <c>Business_User_Menu</c>）。
        /// </summary>
        Task<BusinessUserPermissionResultDto> AssignUserMenusAsync(
            long businessUserId,
            IEnumerable<long> menuIds,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 判断指定业务用户在当前账套下是否具备指定权限标识。
        /// </summary>
        Task<bool> HasPermissionAsync(
            long businessUserId,
            string permissionCode,
            CancellationToken cancellationToken = default);
    }
}
