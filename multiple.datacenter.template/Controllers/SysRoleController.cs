using Microsoft.AspNetCore.Mvc;
using multiple.datacenter.template.Common.Audit;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Domain.SystemEntities;
using multiple.datacenter.template.Dto.System;
using multiple.datacenter.template.IService.System;

namespace multiple.datacenter.template.Controllers
{
    /// <summary>
    /// 系统角色管理控制器（数据中心表 Sys_Role，不受账套切换影响）。
    /// 提供受 <c>sys:role:*</c> 权限码保护的标准 CRUD 接口以及角色-菜单关联、角色下用户查询接口。
    /// </summary>
    [AuditLog("角色管理")]
    [CrudPermissionPrefix(PermissionCodes.SysRolePrefix)]
    public class SysRoleController
        : BaseCrudController<SysRole, SysRoleSearchDto, SysRoleResultDto, SysRoleSaveDto>
    {
        /// <summary>
        /// 系统角色业务服务。
        /// </summary>
        private readonly ISysRoleService _sysRoleService;

        /// <summary>
        /// 初始化系统角色管理控制器。
        /// </summary>
        /// <param name="sysRoleService">系统角色业务服务</param>
        public SysRoleController(ISysRoleService sysRoleService)
            : base(sysRoleService)
        {
            _sysRoleService = sysRoleService;
        }

        /// <summary>
        /// 获取指定角色已关联的菜单（包含菜单 ID 列表、平铺列表与菜单树）。
        /// </summary>
        /// <param name="id">角色主键 ID</param>
        /// <returns>指定角色的菜单关联结果</returns>
        [RequirePermission(PermissionCodes.SysRoleList)]
        [AuditLog("角色管理", "查询角色菜单")]
        [HttpGet("{id:long}/menus")]
        [ProducesResponseType(typeof(SysRoleMenuResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<SysRoleMenuResultDto>> GetRoleMenus(long id)
        {
            var result = await _sysRoleService.GetRoleMenusAsync(id);
            return Ok(result);
        }

        /// <summary>
        /// 为指定角色分配菜单（全量覆盖 Sys_Role_Menu 关联）。
        /// </summary>
        /// <param name="id">角色主键 ID</param>
        /// <param name="input">菜单 ID 列表入参</param>
        /// <returns>更新后的角色菜单关联结果</returns>
        [RequirePermission(PermissionCodes.SysRoleAssignMenu)]
        [AuditLog("角色管理", "分配角色菜单")]
        [HttpPost("{id:long}/menus")]
        [ProducesResponseType(typeof(SysRoleMenuResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<SysRoleMenuResultDto>> AssignMenus(long id, [FromBody] AssignMenusDto input)
        {
            var result = await _sysRoleService.AssignMenusAsync(id, input.MenuIds);
            return Ok(result);
        }

        /// <summary>
        /// 获取指定角色下已关联的用户列表。
        /// </summary>
        /// <param name="id">角色主键 ID</param>
        /// <returns>已绑定该角色的系统用户列表</returns>
        [RequirePermission(PermissionCodes.SysRoleList)]
        [AuditLog("角色管理", "查询角色用户")]
        [HttpGet("{id:long}/users")]
        [ProducesResponseType(typeof(List<SysUserResultDto>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<List<SysUserResultDto>>> GetRoleUsers(long id)
        {
            var users = await _sysRoleService.GetRoleUsersAsync(id);
            return Ok(users);
        }
    }
}
