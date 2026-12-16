using Microsoft.AspNetCore.Mvc;
using multiple.datacenter.template.Common.Audit;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Domain.SystemEntities;
using multiple.datacenter.template.Dto.System;
using multiple.datacenter.template.IService.System;

namespace multiple.datacenter.template.Controllers
{
    /// <summary>
    /// 系统账套管理控制器（数据中心表 Sys_Tenant，不受当前请求账套切换影响）。
    /// 标准增删改查接口继承自 <see cref="BaseCrudController{TEntity, TSearchDto, TResultDto, TSaveDto}"/>
    /// 并受 <c>sys:tenant:*</c> 权限码保护；同时提供单个/批量启用禁用、独立数据库初始化/业务表同步及连接测试接口。
    /// </summary>
    [AuditLog("账套管理")]
    [CrudPermissionPrefix(PermissionCodes.SysTenantPrefix)]
    public class SysTenantController
        : BaseCrudController<SysTenant, SysTenantSearchDto, SysTenantResultDto, SysTenantSaveDto>
    {
        /// <summary>
        /// 系统账套业务服务。
        /// </summary>
        private readonly ISysTenantService _sysTenantService;

        /// <summary>
        /// 初始化系统账套管理控制器。
        /// </summary>
        /// <param name="sysTenantService">系统账套业务服务。</param>
        public SysTenantController(ISysTenantService sysTenantService)
            : base(sysTenantService)
        {
            _sysTenantService = sysTenantService;
        }

        /// <summary>
        /// 禁用指定账套（禁用后立即阻止该账套的登录与业务路由请求）。
        /// </summary>
        /// <param name="id">账套主键 ID。</param>
        /// <returns>禁用后的账套详情；记录不存在或已软删除时返回 404 状态。</returns>
        [RequirePermission(PermissionCodes.SysTenantDisable)]
        [AuditLog("账套管理", "禁用账套")]
        [HttpPost("{id:long}/disable")]
        [ProducesResponseType(typeof(SysTenantResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<SysTenantResultDto>> Disable(long id)
        {
            var updated = await _sysTenantService.SetEnabledAsync(id, isEnabled: false, HttpContext.RequestAborted);
            if (updated is null)
            {
                return NotFound(new { message = $"未找到 ID 为 {id} 的账套。" });
            }

            return Ok(updated);
        }

        /// <summary>
        /// 启用指定账套（启用后立即恢复该账套的登录与业务路由请求）。
        /// </summary>
        /// <param name="id">账套主键 ID。</param>
        /// <returns>启用后的账套详情；记录不存在或已软删除时返回 404 状态。</returns>
        [RequirePermission(PermissionCodes.SysTenantDisable)]
        [AuditLog("账套管理", "启用账套")]
        [HttpPost("{id:long}/enable")]
        [ProducesResponseType(typeof(SysTenantResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<SysTenantResultDto>> Enable(long id)
        {
            var updated = await _sysTenantService.SetEnabledAsync(id, isEnabled: true, HttpContext.RequestAborted);
            if (updated is null)
            {
                return NotFound(new { message = $"未找到 ID 为 {id} 的账套。" });
            }

            return Ok(updated);
        }

        /// <summary>
        /// 变更指定账套的启用/禁用状态。
        /// </summary>
        /// <param name="id">账套主键 ID。</param>
        /// <param name="input">状态变更入参。</param>
        /// <returns>更新后的账套详情；记录不存在或已软删除时返回 404 状态。</returns>
        [RequirePermission(PermissionCodes.SysTenantDisable)]
        [AuditLog("账套管理", "变更账套状态")]
        [HttpPost("{id:long}/status")]
        [ProducesResponseType(typeof(SysTenantResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<SysTenantResultDto>> SetStatus(
            long id,
            [FromBody] SysTenantStatusDto input)
        {
            var updated = await _sysTenantService.SetEnabledAsync(id, input.IsEnabled, HttpContext.RequestAborted);
            if (updated is null)
            {
                return NotFound(new { message = $"未找到 ID 为 {id} 的账套。" });
            }

            return Ok(updated);
        }

        /// <summary>
        /// 批量禁用账套。
        /// </summary>
        /// <param name="ids">待禁用的账套主键 ID 列表。</param>
        /// <returns>包含实际更新条数（<c>affectedCount</c>）的结果对象；入参为空时返回 400 状态。</returns>
        [RequirePermission(PermissionCodes.SysTenantDisable)]
        [AuditLog("账套管理", "批量禁用账套")]
        [HttpPost("disable/batch")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<ActionResult<object>> DisableBatch([FromBody] List<long> ids)
        {
            if (ids is null || ids.Count == 0)
            {
                return BadRequest(new { message = "请提供至少一个待禁用的账套主键 ID。" });
            }

            var affectedCount = await _sysTenantService.SetEnabledBatchAsync(
                ids,
                isEnabled: false,
                HttpContext.RequestAborted);
            return Ok(new { affectedCount });
        }

        /// <summary>
        /// 批量启用账套。
        /// </summary>
        /// <param name="ids">待启用的账套主键 ID 列表。</param>
        /// <returns>包含实际更新条数（<c>affectedCount</c>）的结果对象；入参为空时返回 400 状态。</returns>
        [RequirePermission(PermissionCodes.SysTenantDisable)]
        [AuditLog("账套管理", "批量启用账套")]
        [HttpPost("enable/batch")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<ActionResult<object>> EnableBatch([FromBody] List<long> ids)
        {
            if (ids is null || ids.Count == 0)
            {
                return BadRequest(new { message = "请提供至少一个待启用的账套主键 ID。" });
            }

            var affectedCount = await _sysTenantService.SetEnabledBatchAsync(
                ids,
                isEnabled: true,
                HttpContext.RequestAborted);
            return Ok(new { affectedCount });
        }

        /// <summary>
        /// 为指定账套创建物理数据库（若不存在）并同步全部业务实体表结构（幂等操作，可随时重复执行以同步新增业务表）。
        /// </summary>
        /// <param name="id">账套主键 ID。</param>
        /// <returns>初始化结果（含同步的业务表清单与完成时间）；记录不存在时返回 404 状态。</returns>
        [RequirePermission(PermissionCodes.SysTenantInit)]
        [AuditLog("账套管理", "初始化账套数据库")]
        [HttpPost("{id:long}/init")]
        [ProducesResponseType(typeof(SysTenantInitResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<SysTenantInitResultDto>> InitializeDatabase(long id)
        {
            var result = await _sysTenantService.InitializeDatabaseAsync(id, HttpContext.RequestAborted);
            if (result is null)
            {
                return NotFound(new { message = $"未找到 ID 为 {id} 的账套。" });
            }

            return Ok(result);
        }

        /// <summary>
        /// 测试指定账套独立数据库的连接连通性。
        /// </summary>
        /// <param name="id">账套主键 ID。</param>
        /// <returns>连通性测试结果与耗时；记录不存在时返回 404 状态。</returns>
        [RequirePermission(PermissionCodes.SysTenantInit)]
        [AuditLog("账套管理", "测试账套数据库连接")]
        [HttpPost("{id:long}/test-connection")]
        [ProducesResponseType(typeof(SysTenantConnectionTestResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<SysTenantConnectionTestResultDto>> TestConnection(long id)
        {
            var result = await _sysTenantService.TestConnectionAsync(id, HttpContext.RequestAborted);
            if (result is null)
            {
                return NotFound(new { message = $"未找到 ID 为 {id} 的账套。" });
            }

            return Ok(result);
        }

        /// <summary>
        /// 保存前测试目标数据库服务器连接连通性与账号密码有效性（支持默认服务器及新建/编辑时填写的其他服务器）。
        /// </summary>
        /// <param name="input">待探测的目标服务器、端口、数据库类型及数据库账号密码入参。</param>
        /// <returns>连通性测试结果与耗时。</returns>
        [RequirePermission(PermissionCodes.SysTenantInit)]
        [AuditLog("账套管理", "测试目标服务器连接")]
        [HttpPost("test-connection")]
        [ProducesResponseType(typeof(SysTenantConnectionTestResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<ActionResult<SysTenantConnectionTestResultDto>> TestServerConnection(
            [FromBody] SysTenantConnectionTestRequestDto input)
        {
            var result = await _sysTenantService.TestConnectionAsync(input, HttpContext.RequestAborted);
            return Ok(result);
        }
    }
}
