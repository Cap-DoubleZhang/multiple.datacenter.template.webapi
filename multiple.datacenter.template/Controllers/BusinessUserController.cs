using Microsoft.AspNetCore.Mvc;
using multiple.datacenter.template.Common.Audit;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Domain.SystemEntities;
using multiple.datacenter.template.Dto.Business.System;
using multiple.datacenter.template.Dto.System;
using multiple.datacenter.template.IService.Business.System;
using multiple.datacenter.template.IService.System;

namespace multiple.datacenter.template.Controllers
{
    /// <summary>
    /// 业务用户管理控制器（数据中心表 Business_User，不受账套切换影响）。
    /// 标准增删改查接口继承自 <see cref="BaseCrudController{TEntity, TSearchDto, TResultDto, TSaveDto}"/>
    /// 并受 <c>sys:business-user:*</c> 权限码保护，同时提供单个与批量禁用/启用接口。
    /// </summary>
    [AuditLog("业务用户管理")]
    [CrudPermissionPrefix(PermissionCodes.SysBusinessUserPrefix)]
    public class BusinessUserController
        : BaseCrudController<BusinessUser, BusinessUserSearchDto, BusinessUserResultDto, BusinessUserSaveDto>
    {
        /// <summary>
        /// 业务用户服务。
        /// </summary>
        private readonly IBusinessUserService _businessUserService;

        /// <summary>
        /// 业务权限服务（用于在数据中心库为业务用户绑定业务角色与业务菜单）。
        /// </summary>
        private readonly IBusinessPermissionService _businessPermissionService;

        /// <summary>
        /// 初始化业务用户管理控制器。
        /// </summary>
        /// <param name="businessUserService">业务用户服务</param>
        /// <param name="businessPermissionService">业务权限服务</param>
        public BusinessUserController(
            IBusinessUserService businessUserService,
            IBusinessPermissionService businessPermissionService)
            : base(businessUserService)
        {
            _businessUserService = businessUserService;
            _businessPermissionService = businessPermissionService;
        }

        /// <summary>
        /// 禁用指定业务用户。
        /// </summary>
        /// <param name="id">业务用户主键 ID</param>
        /// <returns>禁用后的用户详情；记录不存在或已软删除时返回 404 状态</returns>
        [RequirePermission(PermissionCodes.SysBusinessUserDisable)]
        [AuditLog("业务用户管理", "禁用业务用户")]
        [HttpPost("{id:long}/disable")]
        [ProducesResponseType(typeof(BusinessUserResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<BusinessUserResultDto>> Disable(long id)
        {
            var updated = await _businessUserService.SetEnabledAsync(id, isEnabled: false, HttpContext.RequestAborted);
            if (updated is null)
            {
                return NotFound(new { message = $"未找到 ID 为 {id} 的业务用户。" });
            }

            return Ok(updated);
        }

        /// <summary>
        /// 启用指定业务用户。
        /// </summary>
        /// <param name="id">业务用户主键 ID</param>
        /// <returns>启用后的用户详情；记录不存在或已软删除时返回 404 状态</returns>
        [RequirePermission(PermissionCodes.SysBusinessUserDisable)]
        [AuditLog("业务用户管理", "启用业务用户")]
        [HttpPost("{id:long}/enable")]
        [ProducesResponseType(typeof(BusinessUserResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<BusinessUserResultDto>> Enable(long id)
        {
            var updated = await _businessUserService.SetEnabledAsync(id, isEnabled: true, HttpContext.RequestAborted);
            if (updated is null)
            {
                return NotFound(new { message = $"未找到 ID 为 {id} 的业务用户。" });
            }

            return Ok(updated);
        }

        /// <summary>
        /// 变更指定业务用户的启用/禁用状态。
        /// </summary>
        /// <param name="id">业务用户主键 ID</param>
        /// <param name="input">状态变更入参</param>
        /// <returns>更新后的用户详情；记录不存在或已软删除时返回 404 状态</returns>
        [RequirePermission(PermissionCodes.SysBusinessUserDisable)]
        [AuditLog("业务用户管理", "变更业务用户状态")]
        [HttpPost("{id:long}/status")]
        [ProducesResponseType(typeof(BusinessUserResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<BusinessUserResultDto>> SetStatus(
            long id,
            [FromBody] BusinessUserStatusDto input)
        {
            var updated = await _businessUserService.SetEnabledAsync(id, input.IsEnabled, HttpContext.RequestAborted);
            if (updated is null)
            {
                return NotFound(new { message = $"未找到 ID 为 {id} 的业务用户。" });
            }

            return Ok(updated);
        }

        /// <summary>
        /// 批量禁用业务用户。
        /// </summary>
        /// <param name="ids">待禁用的业务用户主键 ID 列表</param>
        /// <returns>包含实际更新条数（<c>affectedCount</c>）的结果对象；入参为空时返回 400 状态</returns>
        [RequirePermission(PermissionCodes.SysBusinessUserDisable)]
        [AuditLog("业务用户管理", "批量禁用业务用户")]
        [HttpPost("disable/batch")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<ActionResult<object>> DisableBatch([FromBody] List<long> ids)
        {
            if (ids is null || ids.Count == 0)
            {
                return BadRequest(new { message = "请提供至少一个待禁用的主键 ID。" });
            }

            var affectedCount = await _businessUserService.SetEnabledBatchAsync(
                ids,
                isEnabled: false,
                HttpContext.RequestAborted);
            return Ok(new { affectedCount });
        }

        /// <summary>
        /// 批量启用业务用户。
        /// </summary>
        /// <param name="ids">待启用的业务用户主键 ID 列表</param>
        /// <returns>包含实际更新条数（<c>affectedCount</c>）的结果对象；入参为空时返回 400 状态</returns>
        [RequirePermission(PermissionCodes.SysBusinessUserDisable)]
        [AuditLog("业务用户管理", "批量启用业务用户")]
        [HttpPost("enable/batch")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<ActionResult<object>> EnableBatch([FromBody] List<long> ids)
        {
            if (ids is null || ids.Count == 0)
            {
                return BadRequest(new { message = "请提供至少一个待启用的主键 ID。" });
            }

            var affectedCount = await _businessUserService.SetEnabledBatchAsync(
                ids,
                isEnabled: true,
                HttpContext.RequestAborted);
            return Ok(new { affectedCount });
        }

        /// <summary>
        /// 查询指定业务用户的业务角色、菜单树与权限集合。
        /// </summary>
        /// <param name="id">业务用户主键 ID</param>
        [RequirePermission(PermissionCodes.SysBusinessUserList)]
        [AuditLog("业务用户管理", "查询业务用户权限")]
        [HttpGet("{id:long}/permissions")]
        [ProducesResponseType(typeof(BusinessUserPermissionResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<BusinessUserPermissionResultDto>> GetBusinessPermissions(long id)
        {
            var result = await _businessPermissionService.GetUserPermissionsAsync(id, HttpContext.RequestAborted);
            return Ok(result);
        }

        /// <summary>
        /// 为指定业务用户分配业务角色（全量覆盖 <c>Business_User_Role</c>）。
        /// </summary>
        /// <param name="id">业务用户主键 ID</param>
        /// <param name="input">业务角色 ID 列表入参</param>
        [RequirePermission(PermissionCodes.SysBusinessUserUpdate)]
        [AuditLog("业务用户管理", "分配业务用户角色")]
        [HttpPost("{id:long}/roles")]
        [ProducesResponseType(typeof(BusinessUserPermissionResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<BusinessUserPermissionResultDto>> AssignBusinessRoles(
            long id,
            [FromBody] AssignBusinessRolesDto input)
        {
            var result = await _businessPermissionService.AssignUserRolesAsync(
                id,
                input.RoleIds,
                HttpContext.RequestAborted);
            return Ok(result);
        }

        /// <summary>
        /// 为指定业务用户直接分配业务菜单/按钮权限（全量覆盖 <c>Business_User_Menu</c>）。
        /// </summary>
        /// <param name="id">业务用户主键 ID</param>
        /// <param name="input">业务菜单 ID 列表入参</param>
        [RequirePermission(PermissionCodes.SysBusinessUserUpdate)]
        [AuditLog("业务用户管理", "分配业务用户菜单")]
        [HttpPost("{id:long}/menus")]
        [ProducesResponseType(typeof(BusinessUserPermissionResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<BusinessUserPermissionResultDto>> AssignBusinessMenus(
            long id,
            [FromBody] AssignBusinessMenusDto input)
        {
            var result = await _businessPermissionService.AssignUserMenusAsync(
                id,
                input.MenuIds,
                HttpContext.RequestAborted);
            return Ok(result);
        }
    }
}
