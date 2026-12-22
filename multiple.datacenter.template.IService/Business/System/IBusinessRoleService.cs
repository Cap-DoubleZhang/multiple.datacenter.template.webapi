using multiple.datacenter.template.Domain.SystemEntities;
using multiple.datacenter.template.Dto.Business.System;
using multiple.datacenter.template.Dto.System;

namespace multiple.datacenter.template.IService.Business.System
{
    /// <summary>
    /// 业务角色服务接口（业务账套表 <c>Business_Role</c>）。
    /// </summary>
    public interface IBusinessRoleService
        : IBaseService<BusinessRole, BusinessRoleSearchDto, BusinessRoleResultDto, BusinessRoleSaveDto>
    {
        /// <summary>
        /// 获取指定业务角色已绑定的菜单信息（包含菜单 ID 列表、平铺列表与树形结构）。
        /// </summary>
        Task<BusinessRoleMenuResultDto> GetRoleMenusAsync(long roleId);

        /// <summary>
        /// 为指定业务角色分配业务菜单（全量覆盖 <c>Business_Role_Menu</c> 关联）。
        /// </summary>
        Task<BusinessRoleMenuResultDto> AssignMenusAsync(long roleId, IEnumerable<long> menuIds);

        /// <summary>
        /// 获取指定业务角色下已绑定的业务用户列表（跨库关联数据中心 <c>Business_User</c>）。
        /// </summary>
        Task<List<BusinessUserResultDto>> GetRoleUsersAsync(long roleId);
    }
}
