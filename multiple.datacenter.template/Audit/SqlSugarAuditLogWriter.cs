using Microsoft.Extensions.Options;
using SqlSugar;
using multiple.datacenter.template.Core;
using multiple.datacenter.template.Domain.SystemEntities;

namespace multiple.datacenter.template.Audit
{
    /// <summary>
    /// 基于 SqlSugar 的数据中心审计日志持久化实现。
    /// 使用独立的数据中心连接写入 <c>Sys_Audit_Log</c>，避免与当前请求事务耦合导致异常回滚时丢失审计记录。
    /// </summary>
    public sealed class SqlSugarAuditLogWriter : IAuditLogWriter
    {
        /// <summary>
        /// SqlSugar 数据库连接配置监视器，用于动态获取最新的数据中心连接信息。
        /// </summary>
        private readonly IOptionsMonitor<SqlSugarOptions> _sqlSugarOptions;

        /// <summary>
        /// 日志记录器，用于在审计日志落库失败时输出降级告警信息。
        /// </summary>
        private readonly ILogger<SqlSugarAuditLogWriter> _logger;

        /// <summary>
        /// 初始化 <see cref="SqlSugarAuditLogWriter"/> 类的新实例。
        /// </summary>
        /// <param name="sqlSugarOptions">SqlSugar 配置监视器，提供数据中心数据库连接配置。</param>
        /// <param name="logger">用于记录异常降级日志的日志记录器。</param>
        public SqlSugarAuditLogWriter(
            IOptionsMonitor<SqlSugarOptions> sqlSugarOptions,
            ILogger<SqlSugarAuditLogWriter> logger)
        {
            _sqlSugarOptions = sqlSugarOptions;
            _logger = logger;
        }

        /// <summary>
        /// 使用独立的数据中心数据库连接将审计日志异步写入数据库，并在发生异常时降级记录应用日志而不向上抛出。
        /// </summary>
        /// <param name="auditLog">待落库的审计日志实体。</param>
        /// <param name="cancellationToken">用于取消数据库写入操作的取消令牌。</param>
        /// <returns>表示异步持久化操作的任务。</returns>
        public async Task WriteAsync(SysAuditLog auditLog, CancellationToken cancellationToken = default)
        {
            try
            {
                // 1. 兜底生成分布式雪花主键，避免调用方未预先分配主键时插入失败。
                if (auditLog.Id <= 0)
                {
                    auditLog.Id = SnowFlakeSingle.Instance.NextId();
                }

                // 2. 补齐基础审计字段默认值：强制未删除标记、默认创建人为操作用户、默认创建时间为当前服务器时间。
                auditLog.IsDeleted = false;
                auditLog.CreateBy ??= auditLog.UserId;
                if (auditLog.CreateTime == default)
                {
                    auditLog.CreateTime = DateTime.Now;
                }

                // 3. 每次写入均基于最新配置构造独立的数据中心 SqlSugarClient，
                //    与当前 HTTP 请求可能开启的业务租户连接及工作单元事务完全隔离，确保业务回滚时不丢失审计记录。
                var dataCenterConfig = _sqlSugarOptions.CurrentValue.BuildDataCenterConnectionConfig();
                using var db = new SqlSugarClient(dataCenterConfig);

                // 4. 异步执行单条插入并在 using 作用域结束时立即释放短期连接资源。
                await db.Insertable(auditLog).ExecuteCommandAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                // 5. 容错降级：审计日志落库失败（例如首次建表前、网络闪断或数据库临时不可用）绝不能破坏主接口响应，
                //    捕获所有异常并降级输出包含关键追踪上下文的结构化告警日志。
                _logger.LogWarning(
                    ex,
                    "Failed to persist audit log. TraceId={TraceId}, Method={HttpMethod}, Path={RequestPath}, Success={IsSuccess}, DurationMs={DurationMs}",
                    auditLog.TraceId,
                    auditLog.HttpMethod,
                    auditLog.RequestPath,
                    auditLog.IsSuccess,
                    auditLog.ExecutionDurationMs);
            }
        }
    }
}
