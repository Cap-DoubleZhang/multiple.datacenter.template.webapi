using System.ComponentModel.DataAnnotations;

namespace multiple.datacenter.template.Dto.System
{
    /// <summary>
    /// 系统审计日志分页查询条件
    /// </summary>
    public class SysAuditLogSearchDto : PageSearchDto
    {
        /// <summary>
        /// 关键字（模糊匹配模块、操作名称、请求路径、操作人登录名、链路追踪 ID 或错误消息）
        /// </summary>
        public string? Keyword { get; set; }

        /// <summary>
        /// 链路追踪 ID（精确匹配）
        /// </summary>
        public string? TraceId { get; set; }

        /// <summary>
        /// 租户（账套）ID（精确匹配）
        /// </summary>
        public string? TenantId { get; set; }

        /// <summary>
        /// 操作人用户 ID
        /// </summary>
        public long? UserId { get; set; }

        /// <summary>
        /// 操作人登录名（模糊匹配）
        /// </summary>
        public string? UserLoginName { get; set; }

        /// <summary>
        /// 操作模块（模糊匹配）
        /// </summary>
        public string? Module { get; set; }

        /// <summary>
        /// 操作名称（模糊匹配）
        /// </summary>
        public string? Operation { get; set; }

        /// <summary>
        /// HTTP 请求方法（如 GET/POST/PUT/DELETE）
        /// </summary>
        public string? HttpMethod { get; set; }

        /// <summary>
        /// 请求路径（模糊匹配）
        /// </summary>
        public string? RequestPath { get; set; }

        /// <summary>
        /// 操作是否成功
        /// </summary>
        public bool? IsSuccess { get; set; }

        /// <summary>
        /// 客户端 IP（模糊匹配）
        /// </summary>
        public string? ClientIp { get; set; }

        /// <summary>
        /// 最小执行耗时（毫秒，用于排查慢请求）
        /// </summary>
        public long? MinDurationMs { get; set; }

        /// <summary>
        /// 开始时间（包含）
        /// </summary>
        public DateTime? StartTime { get; set; }

        /// <summary>
        /// 结束时间（包含）
        /// </summary>
        public DateTime? EndTime { get; set; }
    }

    /// <summary>
    /// 系统审计日志返回结果
    /// </summary>
    public class SysAuditLogResultDto : EntityExtendDto
    {
        /// <summary>
        /// 链路追踪 ID
        /// </summary>
        public string? TraceId { get; set; }

        /// <summary>
        /// 所属租户（账套）ID
        /// </summary>
        public string? TenantId { get; set; }

        /// <summary>
        /// 操作人用户 ID
        /// </summary>
        public long? UserId { get; set; }

        /// <summary>
        /// 操作人登录名
        /// </summary>
        public string? UserLoginName { get; set; }

        /// <summary>
        /// 操作模块名称
        /// </summary>
        public string? Module { get; set; }

        /// <summary>
        /// 操作名称/描述
        /// </summary>
        public string? Operation { get; set; }

        /// <summary>
        /// 控制器名称
        /// </summary>
        public string? ControllerName { get; set; }

        /// <summary>
        /// Action 方法名称
        /// </summary>
        public string? ActionName { get; set; }

        /// <summary>
        /// HTTP 请求方法
        /// </summary>
        public string HttpMethod { get; set; } = string.Empty;

        /// <summary>
        /// 请求路径
        /// </summary>
        public string RequestPath { get; set; } = string.Empty;

        /// <summary>
        /// URL 查询字符串（脱敏后）
        /// </summary>
        public string? QueryString { get; set; }

        /// <summary>
        /// 请求参数 JSON（包含路由参数、查询参数与请求体，已脱敏）
        /// </summary>
        public string? RequestParams { get; set; }

        /// <summary>
        /// 接口返回值（JSON 或内容摘要，已脱敏）
        /// </summary>
        public string? ResponseResult { get; set; }

        /// <summary>
        /// HTTP 响应状态码
        /// </summary>
        public int HttpStatusCode { get; set; }

        /// <summary>
        /// 业务状态码（对应 ApiResponse.Code）
        /// </summary>
        public int? BusinessCode { get; set; }

        /// <summary>
        /// 操作是否成功
        /// </summary>
        public bool IsSuccess { get; set; }

        /// <summary>
        /// 失败消息或异常摘要
        /// </summary>
        public string? ErrorMessage { get; set; }

        /// <summary>
        /// 未处理异常堆栈详情
        /// </summary>
        public string? ExceptionDetail { get; set; }

        /// <summary>
        /// 客户端真实 IP 地址
        /// </summary>
        public string? ClientIp { get; set; }

        /// <summary>
        /// 客户端 User-Agent
        /// </summary>
        public string? UserAgent { get; set; }

        /// <summary>
        /// 接口执行耗时（毫秒）
        /// </summary>
        public long ExecutionDurationMs { get; set; }
    }

    /// <summary>
    /// 清理历史审计日志入参
    /// </summary>
    public class SysAuditLogCleanupDto
    {
        /// <summary>
        /// 保留最近天数（将删除早于该天数的日志，范围 0~3650，默认 30 天；0 表示清理当前时间之前的全部历史日志）
        /// </summary>
        [Range(0, 3650, ErrorMessage = "保留天数必须在 0 到 3650 之间")]
        public int RetainDays { get; set; } = 30;
    }

    /// <summary>
    /// 清理历史审计日志结果
    /// </summary>
    public class SysAuditLogCleanupResultDto
    {
        /// <summary>
        /// 实际删除的日志条数
        /// </summary>
        public int DeletedCount { get; set; }

        /// <summary>
        /// 清理截止时间（早于该时间的日志已删除）
        /// </summary>
        public DateTime CutoffTime { get; set; }
    }
}
