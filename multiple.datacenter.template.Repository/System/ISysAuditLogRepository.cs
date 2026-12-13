using multiple.datacenter.template.Domain.SystemEntities;

namespace multiple.datacenter.template.Repository.System
{
    /// <summary>
    /// 系统审计日志仓储接口（数据中心表），提供审计日志的持久化与历史清理能力。
    /// </summary>
    public interface ISysAuditLogRepository : IBaseRepository<SysAuditLog>
    {
        /// <summary>
        /// 物理删除创建时间严格早于指定时间的历史审计日志，用于日志归档与存储容量清理。
        /// </summary>
        /// <param name="beforeTime">清理截止时间（<c>CreateTime &lt; beforeTime</c> 的记录将被物理删除）。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>实际物理删除的审计日志条数。</returns>
        Task<int> DeleteBeforeAsync(DateTime beforeTime, CancellationToken cancellationToken = default);
    }
}
