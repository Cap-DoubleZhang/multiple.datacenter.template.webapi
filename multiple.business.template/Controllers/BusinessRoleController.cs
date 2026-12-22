using Microsoft.AspNetCore.Mvc;
using multiple.datacenter.template.Common.Audit;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Domain.SystemEntities;
using multiple.datacenter.template.Dto.Business.System;
using multiple.datacenter.template.Dto.System;
using multiple.datacenter.template.IService.Business.System;

namespace multiple.business.template.Controllers
{
    /// <summary>
    /// 业务角色管理控制器（业务账套表 <c>Business_Role</c>，按当前请求账套动态路由）。
    /// 提供受 <c>business:role:*</c> 权限码保护的标准 CRUD 接口以及角色-菜单绑定、角色下业务用户查询接口。
    /// </summary>
    [AuditLog("业务角色")]
    [CrudPermissionPrefix(PermissionCodes.BusinessRolePrefix)]
    public class BusinessRoleController
        : BaseCrudController<BusinessRole, BusinessRoleSearchDto, BusinessRoleResultDto, BusinessRoleSaveDto>
    {
        private readonly IBusinessRoleService _businessRoleService;

        /// <summary>
        /// 初始化业务角色管理控制器。
        /// </summary>
        /// <param name="businessRoleService">业务角色服务</param>
        public BusinessRoleController(IBusinessRoleService businessRoleService)
            : base(businessRoleService)
        {
            _businessRoleService = businessRoleService;
        }

        /// <summary>
        /// 获取指定业务角色已绑定的菜单（包含菜单 ID 列表、平铺列表与菜单树）。
        /// </summary>
        /// <param name="id">业务角色主键 ID</param>
        /// <returns>业务角色菜单关联结果</returns>
        [RequirePermission(PermissionCodes.BusinessRoleList)]
        [AuditLog("业务角色", "查询业务角色菜单")]
        [HttpGet("{id:long}/menus")]
        [ProducesResponseType(typeof(BusinessRoleMenuResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<BusinessRoleMenuResultDto>> GetRoleMenus(long id)
        {
            var result = await _businessRoleService.GetRoleMenusAsync(id);
            return Ok(result);
        }

        /// <summary>
        /// 为指定业务角色分配业务菜单（全量覆盖 <c>Business_Role_Menu</c> 关联）。
        /// </summary>
        /// <param name="id">业务角色主键 ID</param>
        /// <param name="input">业务菜单 ID 列表入参</param>
        /// <returns>更新后的业务角色菜单关联结果</returns>
        [RequirePermission(PermissionCodes.BusinessRoleAssignMenu)]
        [AuditLog("业务角色", "分配业务角色菜单")]
        [HttpPost("{id:long}/menus")]
        [ProducesResponseType(typeof(BusinessRoleMenuResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<BusinessRoleMenuResultDto>> AssignMenus(
            long id,
            [FromBody] AssignBusinessMenusDto input)
        {
            var result = await _businessRoleService.AssignMenusAsync(id, input.MenuIds);
            return Ok(result);
        }

        /// <summary>
        /// 获取指定业务角色下已绑定的业务用户列表。
        /// </summary>
        /// <param name="id">业务角色主键 ID</param>
        /// <returns>已绑定该角色的业务用户列表</returns>
        [RequirePermission(PermissionCodes.BusinessRoleList)]
        [AuditLog("业务角色", "查询业务角色用户")]
        [HttpGet("{id:long}/users")]
        [ProducesResponseType(typeof(List<BusinessUserResultDto>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<List<BusinessUserResultDto>>> GetRoleUsers(long id)
        {
            var users = await _businessRoleService.GetRoleUsersAsync(id);
            return Ok(users);
        }
    }
}
