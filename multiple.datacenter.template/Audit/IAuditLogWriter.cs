using multiple.datacenter.template.Domain.SystemEntities;

namespace multiple.datacenter.template.Audit
{
    /// <summary>
    /// 审计日志持久化写入器抽象。
    /// 独立于业务请求事务，确保业务失败回滚时审计日志仍能可靠落库，且写入异常不会影响主业务响应。
    /// </summary>
    public interface IAuditLogWriter
    {
        /// <summary>
        /// 异步写入一条审计日志记录。
        /// </summary>
        /// <param name="auditLog">待持久化的审计日志实体。</param>
        /// <param name="cancellationToken">用于取消异步写入操作的取消令牌。</param>
        /// <returns>表示异步写入操作的任务。</returns>
        Task WriteAsync(SysAuditLog auditLog, CancellationToken cancellationToken = default);
    }
}
