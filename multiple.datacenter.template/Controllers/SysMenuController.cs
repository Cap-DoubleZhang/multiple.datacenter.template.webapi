using Microsoft.AspNetCore.Mvc;
using multiple.datacenter.template.Common.Audit;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Domain.SystemEntities;
using multiple.datacenter.template.Dto.System;
using multiple.datacenter.template.IService.System;

namespace multiple.datacenter.template.Controllers
{
    /// <summary>
    /// 系统菜单管理控制器（数据中心表 Sys_Menu，不受账套切换影响）。
    /// 提供受 <c>sys:menu:*</c> 权限码保护的标准 CRUD 接口以及树形菜单查询接口。
    /// </summary>
    [AuditLog("菜单管理")]
    [CrudPermissionPrefix(PermissionCodes.SysMenuPrefix)]
    public class SysMenuController
        : BaseCrudController<SysMenu, SysMenuSearchDto, SysMenuResultDto, SysMenuSaveDto>
    {
        /// <summary>
        /// 系统菜单业务服务。
        /// </summary>
        private readonly ISysMenuService _sysMenuService;

        /// <summary>
        /// 初始化系统菜单管理控制器。
        /// </summary>
        /// <param name="sysMenuService">系统菜单业务服务</param>
        public SysMenuController(ISysMenuService sysMenuService)
            : base(sysMenuService)
        {
            _sysMenuService = sysMenuService;
        }

        /// <summary>
        /// 获取系统完整菜单树。
        /// </summary>
        /// <param name="onlyEnabled">是否仅返回启用状态的菜单（默认 <see langword="false"/>）</param>
        /// <returns>按父子层级组织好的系统菜单树列表</returns>
        [RequirePermission(PermissionCodes.SysMenuList)]
        [AuditLog("菜单管理", "查询菜单树")]
        [HttpGet("tree")]
        [ProducesResponseType(typeof(List<SysMenuTreeDto>), StatusCodes.Status200OK)]
        public async Task<ActionResult<List<SysMenuTreeDto>>> GetMenuTree([FromQuery] bool onlyEnabled = false)
        {
            var tree = await _sysMenuService.GetMenuTreeAsync(onlyEnabled);
            return Ok(tree);
        }
    }
}
