using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using multiple.datacenter.template.Common.Audit;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Dto.Business.System;
using multiple.datacenter.template.IService.Business.System;

namespace multiple.business.template.Controllers
{
    /// <summary>
    /// 业务权限管理控制器（基于当前请求账套，管理业务用户与业务角色、业务菜单之间的权限绑定与查询）。
    /// </summary>
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    [AuditLog("业务权限")]
    public class BusinessPermissionController : ControllerBase
    {
        private readonly IBusinessPermissionService _businessPermissionService;
        private readonly ICurrentUser _currentUser;

        /// <summary>
        /// 初始化业务权限管理控制器。
        /// </summary>
        /// <param name="businessPermissionService">业务权限管理服务</param>
        /// <param name="currentUser">当前登录用户上下文</param>
        public BusinessPermissionController(
            IBusinessPermissionService businessPermissionService,
            ICurrentUser currentUser)
        {
            _businessPermissionService = businessPermissionService;
            _currentUser = currentUser;
        }

        /// <summary>
        /// 获取当前登录业务用户在当前账套下的综合权限与菜单树。
        /// </summary>
        /// <returns>当前业务用户的角色、菜单树、全部权限码及按钮权限码</returns>
        [AuditLog("业务权限", "查询当前用户业务权限")]
        [HttpGet("me")]
        [ProducesResponseType(typeof(BusinessUserPermissionResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        public async Task<ActionResult<BusinessUserPermissionResultDto>> GetMyPermissions()
        {
            if (!_currentUser.UserId.HasValue)
            {
                return Unauthorized(new { message = "未识别当前登录用户信息。" });
            }

            var result = await _businessPermissionService.GetUserPermissionsAsync(
                _currentUser.UserId.Value,
                HttpContext.RequestAborted);
            return Ok(result);
        }

        /// <summary>
        /// 查询指定业务用户在当前账套下的综合权限与菜单绑定信息。
        /// </summary>
        /// <param name="userId">业务用户主键 ID（对应数据中心库 Business_User.Id）</param>
        /// <returns>该业务用户的角色、直授菜单、合并有效菜单树及权限标识</returns>
        [RequirePermission(PermissionCodes.BusinessPermissionList)]
        [AuditLog("业务权限", "查询业务用户权限")]
        [HttpGet("users/{userId:long}")]
        [ProducesResponseType(typeof(BusinessUserPermissionResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<BusinessUserPermissionResultDto>> GetUserPermissions(long userId)
        {
            var result = await _businessPermissionService.GetUserPermissionsAsync(userId, HttpContext.RequestAborted);
            return Ok(result);
        }

        /// <summary>
        /// 为指定业务用户分配当前账套下的业务角色（全量覆盖 <c>Business_User_Role</c>）。
        /// </summary>
        /// <param name="userId">业务用户主键 ID</param>
        /// <param name="input">业务角色 ID 列表入参</param>
        /// <returns>更新后的业务用户综合权限结果</returns>
        [RequirePermission(PermissionCodes.BusinessPermissionAssignRole)]
        [AuditLog("业务权限", "分配业务用户角色")]
        [HttpPost("users/{userId:long}/roles")]
        [ProducesResponseType(typeof(BusinessUserPermissionResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<BusinessUserPermissionResultDto>> AssignUserRoles(
            long userId,
            [FromBody] AssignBusinessRolesDto input)
        {
            var result = await _businessPermissionService.AssignUserRolesAsync(
                userId,
                input.RoleIds,
                HttpContext.RequestAborted);
            return Ok(result);
        }

        /// <summary>
        /// 为指定业务用户直接分配当前账套下的业务菜单/按钮权限（全量覆盖 <c>Business_User_Menu</c>）。
        /// </summary>
        /// <param name="userId">业务用户主键 ID</param>
        /// <param name="input">业务菜单 ID 列表入参</param>
        /// <returns>更新后的业务用户综合权限结果</returns>
        [RequirePermission(PermissionCodes.BusinessPermissionAssignMenu)]
        [AuditLog("业务权限", "分配业务用户菜单")]
        [HttpPost("users/{userId:long}/menus")]
        [ProducesResponseType(typeof(BusinessUserPermissionResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<BusinessUserPermissionResultDto>> AssignUserMenus(
            long userId,
            [FromBody] AssignBusinessMenusDto input)
        {
            var result = await _businessPermissionService.AssignUserMenusAsync(
                userId,
                input.MenuIds,
                HttpContext.RequestAborted);
            return Ok(result);
        }
    }
}
