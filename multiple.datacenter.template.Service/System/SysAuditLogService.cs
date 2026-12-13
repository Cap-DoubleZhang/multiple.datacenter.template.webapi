using Mapster;
using SqlSugar;
using System.Linq.Expressions;
using multiple.datacenter.template.Domain.SystemEntities;
using multiple.datacenter.template.Dto;
using multiple.datacenter.template.Dto.System;
using multiple.datacenter.template.IService.System;
using multiple.datacenter.template.Repository.System;

namespace multiple.datacenter.template.Service.System
{
    /// <summary>
    /// 系统审计日志服务实现（操作数据中心库中的 Sys_Audit_Log 表）
    /// </summary>
    public class SysAuditLogService : ISysAuditLogService
    {
        /// <summary>
        /// 系统审计日志仓储实例。
        /// </summary>
        private readonly ISysAuditLogRepository _auditLogRepository;

        /// <summary>
        /// 初始化系统审计日志服务实例。
        /// </summary>
        /// <param name="auditLogRepository">系统审计日志仓储</param>
        public SysAuditLogService(ISysAuditLogRepository auditLogRepository)
        {
            _auditLogRepository = auditLogRepository;
        }

        /// <summary>
        /// 异步分页查询系统审计日志，默认按创建时间倒序排列。
        /// </summary>
        /// <param name="search">审计日志多条件查询入参 DTO</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>审计日志分页结果 DTO</returns>
        public async Task<PagedResultDto<SysAuditLogResultDto>> QueryPageAsync(
            SysAuditLogSearchDto search,
            CancellationToken cancellationToken = default)
        {
            // 1. 规范化分页参数，防止非法页码或超大单页查询
            var pageIndex = search.PageIndex < 1 ? 1 : search.PageIndex;
            var pageSize = search.PageSize < 1 ? 20 : Math.Min(search.PageSize, 200);

            // 2. 构造动态筛选表达式并按日志产生时间倒序执行分页查询
            var predicate = BuildQueryExpression(search);
            var (items, totalCount) = await _auditLogRepository.QueryPageAsync(
                pageIndex,
                pageSize,
                predicate,
                log => log.CreateTime,
                isAsc: false,
                cancellationToken);

            // 3. 映射为对外 DTO 并封装分页响应
            return new PagedResultDto<SysAuditLogResultDto>
            {
                Items = items.Adapt<List<SysAuditLogResultDto>>(),
                TotalCount = totalCount,
                PageIndex = pageIndex,
                PageSize = pageSize
            };
        }

        /// <summary>
        /// 根据主键 ID 异步查询单条系统审计日志详情。
        /// </summary>
        /// <param name="id">审计日志主键 ID</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>存在时返回审计日志详情 DTO，不存在时返回 <c>null</c></returns>
        public async Task<SysAuditLogResultDto?> GetByIdAsync(
            long id,
            CancellationToken cancellationToken = default)
        {
            var entity = await _auditLogRepository.GetByIdAsync(id, cancellationToken);
            return entity is null ? null : entity.Adapt<SysAuditLogResultDto>();
        }

        /// <summary>
        /// 异步清理超过指定保留天数的历史审计日志。
        /// </summary>
        /// <param name="retainDays">日志保留天数，取值范围 0 到 3650 天（0 表示清理当前时刻之前的全部日志）</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>包含实际删除条数与清理截止时间的清理结果 DTO</returns>
        public async Task<SysAuditLogCleanupResultDto> CleanupAsync(
            int retainDays,
            CancellationToken cancellationToken = default)
        {
            // 1. 校验保留天数边界，防止误传负数或超出合理年限的数值
            if (retainDays is < 0 or > 3650)
            {
                throw new ArgumentOutOfRangeException(nameof(retainDays), "保留天数必须在 0 到 3650 之间。");
            }

            // 2. 计算清理时间截止点并删除早于该时间点的历史日志
            var cutoffTime = DateTime.Now.AddDays(-retainDays);
            var deletedCount = await _auditLogRepository.DeleteBeforeAsync(cutoffTime, cancellationToken);

            return new SysAuditLogCleanupResultDto
            {
                DeletedCount = deletedCount,
                CutoffTime = cutoffTime
            };
        }

        /// <summary>
        /// 根据审计日志查询 DTO 动态拼接 SqlSugar 筛选条件表达式。
        /// </summary>
        /// <param name="search">审计日志查询条件 DTO</param>
        /// <returns>组合后的 <see cref="SysAuditLog"/> 筛选条件表达式</returns>
        private static Expression<Func<SysAuditLog, bool>> BuildQueryExpression(SysAuditLogSearchDto search)
        {
            var exp = Expressionable.Create<SysAuditLog>();

            // 1. 综合关键字模糊匹配：覆盖模块、操作名、请求路径、登录名、链路追踪号与错误信息
            if (!string.IsNullOrWhiteSpace(search.Keyword))
            {
                var keyword = search.Keyword.Trim();
                exp.And(log =>
                    (log.Module != null && log.Module.Contains(keyword)) ||
                    (log.Operation != null && log.Operation.Contains(keyword)) ||
                    log.RequestPath.Contains(keyword) ||
                    (log.UserLoginName != null && log.UserLoginName.Contains(keyword)) ||
                    (log.TraceId != null && log.TraceId.Contains(keyword)) ||
                    (log.ErrorMessage != null && log.ErrorMessage.Contains(keyword)));
            }

            // 2. 精确维度筛选：链路 TraceId、租户 ID 与用户 ID
            if (!string.IsNullOrWhiteSpace(search.TraceId))
            {
                var traceId = search.TraceId.Trim();
                exp.And(log => log.TraceId == traceId);
            }

            if (!string.IsNullOrWhiteSpace(search.TenantId))
            {
                var tenantId = search.TenantId.Trim();
                exp.And(log => log.TenantId == tenantId);
            }

            if (search.UserId.HasValue)
            {
                exp.And(log => log.UserId == search.UserId.Value);
            }

            // 3. 业务与请求属性筛选：登录名、模块、操作名、规范化大写 HTTP 方法、请求路径、成功状态与客户端 IP
            if (!string.IsNullOrWhiteSpace(search.UserLoginName))
            {
                var loginName = search.UserLoginName.Trim();
                exp.And(log => log.UserLoginName != null && log.UserLoginName.Contains(loginName));
            }

            if (!string.IsNullOrWhiteSpace(search.Module))
            {
                var module = search.Module.Trim();
                exp.And(log => log.Module != null && log.Module.Contains(module));
            }

            if (!string.IsNullOrWhiteSpace(search.Operation))
            {
                var operation = search.Operation.Trim();
                exp.And(log => log.Operation != null && log.Operation.Contains(operation));
            }

            if (!string.IsNullOrWhiteSpace(search.HttpMethod))
            {
                var method = search.HttpMethod.Trim().ToUpperInvariant();
                exp.And(log => log.HttpMethod == method);
            }

            if (!string.IsNullOrWhiteSpace(search.RequestPath))
            {
                var path = search.RequestPath.Trim();
                exp.And(log => log.RequestPath.Contains(path));
            }

            if (search.IsSuccess.HasValue)
            {
                exp.And(log => log.IsSuccess == search.IsSuccess.Value);
            }

            if (!string.IsNullOrWhiteSpace(search.ClientIp))
            {
                var clientIp = search.ClientIp.Trim();
                exp.And(log => log.ClientIp != null && log.ClientIp.Contains(clientIp));
            }

            // 4. 性能与时间区间筛选：最小耗时阈值（慢请求排查）及起止时间闭区间
            if (search.MinDurationMs.HasValue)
            {
                exp.And(log => log.ExecutionDurationMs >= search.MinDurationMs.Value);
            }

            if (search.StartTime.HasValue)
            {
                exp.And(log => log.CreateTime >= search.StartTime.Value);
            }

            if (search.EndTime.HasValue)
            {
                exp.And(log => log.CreateTime <= search.EndTime.Value);
            }

            return exp.ToExpression();
        }
    }
}
