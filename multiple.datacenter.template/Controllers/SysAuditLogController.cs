using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using multiple.datacenter.template.Common.Audit;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Dto;
using multiple.datacenter.template.Dto.System;
using multiple.datacenter.template.IService.System;

namespace multiple.datacenter.template.Controllers
{
    /// <summary>
    /// 系统审计日志管理控制器（数据中心表 Sys_Audit_Log，不受账套切换影响）。
    /// 提供受 <c>sys:audit-log:*</c> 权限码保护的分页查询、单条详情查询与历史日志清理接口。
    /// </summary>
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    [AuditLog("审计日志")]
    public class SysAuditLogController : ControllerBase
    {
        /// <summary>
        /// 系统审计日志业务服务。
        /// </summary>
        private readonly ISysAuditLogService _auditLogService;

        /// <summary>
        /// 初始化系统审计日志管理控制器。
        /// </summary>
        /// <param name="auditLogService">系统审计日志业务服务</param>
        public SysAuditLogController(ISysAuditLogService auditLogService)
        {
            _auditLogService = auditLogService;
        }

        /// <summary>
        /// 分页条件查询系统审计日志（按创建时间倒序）。
        /// </summary>
        /// <param name="search">分页与筛选条件</param>
        /// <returns>包含总记录数与当前页审计日志列表的分页结果</returns>
        [IgnoreAuditLog]
        [RequirePermission(PermissionCodes.SysAuditLogList)]
        [HttpGet]
        [ProducesResponseType(typeof(PagedResultDto<SysAuditLogResultDto>), StatusCodes.Status200OK)]
        public async Task<ActionResult<PagedResultDto<SysAuditLogResultDto>>> QueryPage([FromQuery] SysAuditLogSearchDto search)
        {
            var result = await _auditLogService.QueryPageAsync(search, HttpContext.RequestAborted);
            return Ok(result);
        }

        /// <summary>
        /// 根据主键 ID 查询单条审计日志详情（含完整请求参数、接口返回值与异常堆栈）。
        /// </summary>
        /// <param name="id">审计日志主键 ID</param>
        /// <returns>查询成功时返回审计日志详情；记录不存在时返回 404 状态</returns>
        [IgnoreAuditLog]
        [RequirePermission(PermissionCodes.SysAuditLogList)]
        [HttpGet("{id:long}")]
        [ProducesResponseType(typeof(SysAuditLogResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<SysAuditLogResultDto>> GetById(long id)
        {
            var item = await _auditLogService.GetByIdAsync(id, HttpContext.RequestAborted);
            // 未找到对应主键的审计日志时返回 404
            if (item is null)
            {
                return NotFound(new { message = $"未找到 ID 为 {id} 的审计日志。" });
            }

            return Ok(item);
        }

        /// <summary>
        /// 清理早于指定保留天数的历史审计日志。
        /// </summary>
        /// <param name="input">清理策略（保留天数）</param>
        /// <returns>包含已删除日志条数及截止时间等信息的清理结果</returns>
        [AuditLog("审计日志", "清理历史审计日志")]
        [RequirePermission(PermissionCodes.SysAuditLogDelete)]
        [HttpPost("cleanup")]
        [ProducesResponseType(typeof(SysAuditLogCleanupResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<ActionResult<SysAuditLogCleanupResultDto>> Cleanup([FromBody] SysAuditLogCleanupDto input)
        {
            var result = await _auditLogService.CleanupAsync(input.RetainDays, HttpContext.RequestAborted);
            return Ok(result);
        }
    }
}
