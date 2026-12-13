using SqlSugar;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Domain.SystemEntities;

namespace multiple.datacenter.template.Repository.System
{
    /// <summary>
    /// 系统审计日志仓储实现（自动路由到数据中心数据库）。
    /// </summary>
    public class SysAuditLogRepository : BaseRepository<SysAuditLog>, ISysAuditLogRepository
    {
        /// <summary>
        /// 初始化 <see cref="SysAuditLogRepository"/> 实例。
        /// </summary>
        /// <param name="db">SqlSugar 客户端实例（基类会自动切换至数据中心库）。</param>
        /// <param name="currentUser">当前请求操作人上下文，可选。</param>
        public SysAuditLogRepository(ISqlSugarClient db, ICurrentUser? currentUser = null)
            : base(db, currentUser)
        {
        }

        /// <summary>
        /// 物理删除创建时间严格早于指定截止时间的历史审计日志。
        /// </summary>
        /// <param name="beforeTime">清理截止时间（仅删除早于该时刻的记录）。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>实际物理删除的记录条数。</returns>
        public Task<int> DeleteBeforeAsync(DateTime beforeTime, CancellationToken cancellationToken = default)
        {
            // 审计日志清理采用物理删除以释放存储空间，不经过软删除逻辑
            return Db.Deleteable<SysAuditLog>()
                .Where(log => log.CreateTime < beforeTime)
                .ExecuteCommandAsync(cancellationToken);
        }
    }
}
