using Microsoft.AspNetCore.Mvc;
using multiple.datacenter.template.Common.Audit;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Domain.SystemEntities;
using multiple.datacenter.template.Dto.System;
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
        /// 初始化业务用户管理控制器。
        /// </summary>
        /// <param name="businessUserService">业务用户服务</param>
        public BusinessUserController(IBusinessUserService businessUserService)
            : base(businessUserService)
        {
            _businessUserService = businessUserService;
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
    }
}
