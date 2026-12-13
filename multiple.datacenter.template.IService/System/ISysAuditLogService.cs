using multiple.datacenter.template.Dto;
using multiple.datacenter.template.Dto.System;

namespace multiple.datacenter.template.IService.System
{
    /// <summary>
    /// 系统审计日志服务接口（提供只读分页查询、详情查询与历史日志清理能力）。
    /// </summary>
    /// <remarks>
    /// 审计日志记录系统关键写操作与安全事件，归属于数据中心数据库；
    /// 仅开放查询与按保留天数清理能力，不支持对外编辑或单条删除，以保证审计追踪的不可篡改性。
    /// </remarks>
    public interface ISysAuditLogService
    {
        /// <summary>
        /// 分页条件查询系统审计日志（按创建时间倒序）。
        /// </summary>
        /// <param name="search">审计日志分页与多维度筛选条件（如模块、操作人、状态、时间范围等）。</param>
        /// <param name="cancellationToken">异步取消令牌。</param>
        /// <returns>包含当前页审计日志列表及总记录数的分页结果。</returns>
        Task<PagedResultDto<SysAuditLogResultDto>> QueryPageAsync(
            SysAuditLogSearchDto search,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 根据主键 ID 查询单条审计日志详情。
        /// </summary>
        /// <param name="id">审计日志主键 ID。</param>
        /// <param name="cancellationToken">异步取消令牌。</param>
        /// <returns>找到对应记录时返回审计日志详情 DTO，否则返回 <see langword="null"/>。</returns>
        Task<SysAuditLogResultDto?> GetByIdAsync(
            long id,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 清理早于指定保留天数的历史审计日志。
        /// </summary>
        /// <param name="retainDays">日志保留天数（早于当前时间减去该天数的历史记录将被清理）。</param>
        /// <param name="cancellationToken">异步取消令牌。</param>
        /// <returns>历史审计日志清理结果，包含清理截止时间及实际删除条数等统计信息。</returns>
        Task<SysAuditLogCleanupResultDto> CleanupAsync(
            int retainDays,
            CancellationToken cancellationToken = default);
    }
}
