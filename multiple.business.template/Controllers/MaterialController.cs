using Microsoft.AspNetCore.Mvc;
using multiple.datacenter.template.Common.Audit;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Domain.BusinessEntities.BasicInformation;
using multiple.datacenter.template.Dto.Business.BasicInformation;
using multiple.datacenter.template.IService.Business.BasicInformation;

namespace multiple.business.template.Controllers
{
    /// <summary>
    /// 物料管理控制器。
    /// 标准增删改查接口继承自 <see cref="BaseCrudController{TEntity, TSearchDto, TResultDto, TSaveDto}"/>
    /// 并受 <c>business:material:*</c> 权限码保护，同时提供单个与批量禁用/启用接口。
    /// </summary>
    [AuditLog("物料管理")]
    [CrudPermissionPrefix(PermissionCodes.BusinessMaterialPrefix)]
    public class MaterialController : BaseCrudController<Material, MaterialSearchDto, MaterialResultDto, MaterialSaveDto>
    {
        /// <summary>
        /// 物料管理服务。
        /// </summary>
        private readonly IMaterialService _materialService;

        /// <summary>
        /// 初始化物料管理控制器。
        /// </summary>
        /// <param name="materialService">物料管理服务</param>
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
        [RequirePermission(PermissionCodes.BusinessMaterialDisable)]
        [AuditLog("物料管理", "禁用物料")]
        [HttpPost("{id:long}/disable")]
        [ProducesResponseType(typeof(MaterialResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<MaterialResultDto>> Disable(long id)
        {
            var updated = await _materialService.SetEnabledAsync(id, isEnabled: false, HttpContext.RequestAborted);
            if (updated is null)
            {
                return NotFound(new { message = $"未找到 ID 为 {id} 的物料。" });
            }

            return Ok(updated);
        }

        /// <summary>
        /// 启用指定物料。
        /// </summary>
        /// <param name="id">物料主键 ID</param>
        /// <returns>启用后的物料详情；记录不存在或已软删除时返回 404 状态</returns>
        [RequirePermission(PermissionCodes.BusinessMaterialDisable)]
        [AuditLog("物料管理", "启用物料")]
        [HttpPost("{id:long}/enable")]
        [ProducesResponseType(typeof(MaterialResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<MaterialResultDto>> Enable(long id)
        {
            var updated = await _materialService.SetEnabledAsync(id, isEnabled: true, HttpContext.RequestAborted);
            if (updated is null)
            {
                return NotFound(new { message = $"未找到 ID 为 {id} 的物料。" });
            }

            return Ok(updated);
        }

        /// <summary>
        /// 变更指定物料的启用/禁用状态。
        /// </summary>
        /// <param name="id">物料主键 ID</param>
        /// <param name="input">状态变更入参</param>
        /// <returns>更新后的物料详情；记录不存在或已软删除时返回 404 状态</returns>
        [RequirePermission(PermissionCodes.BusinessMaterialDisable)]
        [AuditLog("物料管理", "变更物料状态")]
        [HttpPost("{id:long}/status")]
        [ProducesResponseType(typeof(MaterialResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<MaterialResultDto>> SetStatus(
            long id,
            [FromBody] MaterialStatusDto input)
        {
            var updated = await _materialService.SetEnabledAsync(id, input.IsEnabled, HttpContext.RequestAborted);
            if (updated is null)
            {
                return NotFound(new { message = $"未找到 ID 为 {id} 的物料。" });
            }

            return Ok(updated);
        }

        /// <summary>
        /// 批量禁用物料。
        /// </summary>
        /// <param name="ids">待禁用的物料主键 ID 列表</param>
        /// <returns>包含实际更新条数（<c>affectedCount</c>）的结果对象；入参为空时返回 400 状态</returns>
        [RequirePermission(PermissionCodes.BusinessMaterialDisable)]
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
        [RequirePermission(PermissionCodes.BusinessMaterialDisable)]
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
