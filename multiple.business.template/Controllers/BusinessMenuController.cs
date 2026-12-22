using Microsoft.AspNetCore.Mvc;
using multiple.datacenter.template.Common.Audit;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Domain.SystemEntities;
using multiple.datacenter.template.Dto.Business.System;
using multiple.datacenter.template.IService.Business.System;

namespace multiple.business.template.Controllers
{
    /// <summary>
    /// 业务菜单管理控制器（业务账套表 <c>Business_Menu</c>，按当前请求账套动态路由）。
    /// 提供受 <c>business:menu:*</c> 权限码保护的标准 CRUD 接口以及树形菜单查询接口。
    /// </summary>
    [AuditLog("业务菜单")]
    [CrudPermissionPrefix(PermissionCodes.BusinessMenuPrefix)]
    public class BusinessMenuController
        : BaseCrudController<BusinessMenu, BusinessMenuSearchDto, BusinessMenuResultDto, BusinessMenuSaveDto>
    {
        /// <summary>
        /// 业务菜单服务。
        /// </summary>
        private readonly IBusinessMenuService _businessMenuService;

        /// <summary>
        /// 初始化业务菜单管理控制器。
        /// </summary>
        /// <param name="businessMenuService">业务菜单服务</param>
        public BusinessMenuController(IBusinessMenuService businessMenuService)
            : base(businessMenuService)
        {
            _businessMenuService = businessMenuService;
        }

        /// <summary>
        /// 获取当前账套的完整业务菜单树。
        /// </summary>
        /// <param name="onlyEnabled">是否仅返回启用状态的菜单（默认 <see langword="false"/>）</param>
        /// <returns>按父子层级组织好的业务菜单树列表</returns>
        [RequirePermission(PermissionCodes.BusinessMenuList)]
        [AuditLog("业务菜单", "查询业务菜单树")]
        [HttpGet("tree")]
        [ProducesResponseType(typeof(List<BusinessMenuTreeDto>), StatusCodes.Status200OK)]
        public async Task<ActionResult<List<BusinessMenuTreeDto>>> GetMenuTree([FromQuery] bool onlyEnabled = false)
        {
            var tree = await _businessMenuService.GetMenuTreeAsync(onlyEnabled);
            return Ok(tree);
        }
    }
}
