using Microsoft.AspNetCore.Mvc;
using multiple.datacenter.template.Common.Audit;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Domain.BusinessEntities.BasicInformation;
using multiple.datacenter.template.Domain.SystemEntities;
using multiple.datacenter.template.Dto.Business.BasicInformation;
using multiple.datacenter.template.Dto.System;
using multiple.datacenter.template.IService;
using multiple.datacenter.template.IService.Business.BasicInformation;
using multiple.datacenter.template.IService.System;

namespace multiple.business.template.Controllers
{
    public class MaterialController : BaseCrudController<Material, MaterialSearchDto, MaterialResultDto, MaterialSaveDto>
    {
        /// <summary>
        /// 业务用户服务。
        /// </summary>
        private readonly IMaterialService _materialService;

        public MaterialController(IMaterialService materialService)
            : base(materialService)
        {
            _materialService = materialService;
        }

        /// <summary>
        /// 禁用指定物料。
        /// </summary>
        /// <param name="id">物料主键 ID</param>
        /// <returns>禁用后的物料详情；记录不存在或已软删除时返回 404 状态</returns>
        [RequirePermission(PermissionCodes.SysBusinessUserDisable)]
        [AuditLog("物料管理", "禁用物料")]
        [HttpPost("{id:long}/disable")]
        [ProducesResponseType(typeof(BusinessUserResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<BusinessUserResultDto>> Disable(long id)
        {
            var updated = await _materialService.SetEnabledAsync(id, isEnabled: false, HttpContext.RequestAborted);
            if (updated is null)
            {
                return NotFound(new { message = $"未找到 ID 为 {id} 的业务用户。" });
            }

            return Ok(updated);
        }

        /// <summary>
        /// 启用指定物料。
        /// </summary>
        /// <param name="id">物料主键 ID</param>
        /// <returns>启用后的物料详情；记录不存在或已软删除时返回 404 状态</returns>
        [RequirePermission(PermissionCodes.SysBusinessUserDisable)]
        [AuditLog("物料管理", "启用物料")]
        [HttpPost("{id:long}/enable")]
        [ProducesResponseType(typeof(BusinessUserResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<BusinessUserResultDto>> Enable(long id)
        {
            var updated = await _materialService.SetEnabledAsync(id, isEnabled: true, HttpContext.RequestAborted);
            if (updated is null)
            {
                return NotFound(new { message = $"未找到 ID 为 {id} 的业务用户。" });
            }

            return Ok(updated);
        }

        /// <summary>
        /// 变更指定物料的启用/禁用状态。
        /// </summary>
        /// <param name="id">物料主键 ID</param>
        /// <param name="input">状态变更入参</param>
        /// <returns>更新后的物料详情；记录不存在或已软删除时返回 404 状态</returns>
        [RequirePermission(PermissionCodes.SysBusinessUserDisable)]
        [AuditLog("物料管理", "变更物料状态")]
        [HttpPost("{id:long}/status")]
        [ProducesResponseType(typeof(BusinessUserResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<BusinessUserResultDto>> SetStatus(
            long id,
            [FromBody] BusinessUserStatusDto input)
        {
            var updated = await _materialService.SetEnabledAsync(id, input.IsEnabled, HttpContext.RequestAborted);
            if (updated is null)
            {
                return NotFound(new { message = $"未找到 ID 为 {id} 的业务用户。" });
            }

            return Ok(updated);
        }

        /// <summary>
        /// 批量禁用物料。
        /// </summary>
        /// <param name="ids">待禁用的物料主键 ID 列表</param>
        /// <returns>包含实际更新条数（<c>affectedCount</c>）的结果对象；入参为空时返回 400 状态</returns>
        [RequirePermission(PermissionCodes.SysBusinessUserDisable)]
        [AuditLog("物料管理", "批量禁用物料")]
        [HttpPost("disable/batch")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<ActionResult<object>> DisableBatch([FromBody] List<long> ids)
        {
            if (ids is null || ids.Count == 0)
            {
                return BadRequest(new { message = "请提供至少一个待禁用的主键 ID。" });
            }

            var affectedCount = await _materialService.SetEnabledBatchAsync(
                ids,
                isEnabled: false,
                HttpContext.RequestAborted);
            return Ok(new { affectedCount });
        }

        /// <summary>
        /// 批量启用物料。
        /// </summary>
        /// <param name="ids">待启用的物料主键 ID 列表</param>
        /// <returns>包含实际更新条数（<c>affectedCount</c>）的结果对象；入参为空时返回 400 状态</returns>
        [RequirePermission(PermissionCodes.SysBusinessUserDisable)]
        [AuditLog("物料管理", "批量启用物料")]
        [HttpPost("enable/batch")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<ActionResult<object>> EnableBatch([FromBody] List<long> ids)
        {
            if (ids is null || ids.Count == 0)
            {
                return BadRequest(new { message = "请提供至少一个待启用的主键 ID。" });
            }

            var affectedCount = await _materialService.SetEnabledBatchAsync(
                ids,
                isEnabled: true,
                HttpContext.RequestAborted);
            return Ok(new { affectedCount });
        }
    }
}
