using SqlSugar;
using multiple.datacenter.template.Common.Tenancy;

namespace multiple.datacenter.template.Domain.SystemEntities
{
    /// <summary>
    /// 系统操作审计日志表（数据中心表）。
    /// 记录接口操作信息、请求参数（路由/查询/请求体）、接口返回值、执行耗时及异常详情，用于安全审计与问题追溯。
    /// </summary>
    [Tenant(TenancyConstants.DataCenterConfigId)]
    [SugarTable("Sys_Audit_Log", "系统审计日志表")]
    [SugarIndex("IX_Sys_Audit_Log_CreateTime", nameof(CreateTime), OrderByType.Desc)]
    [SugarIndex("IX_Sys_Audit_Log_TraceId", nameof(TraceId), OrderByType.Asc)]
    [SugarIndex("IX_Sys_Audit_Log_UserId", nameof(UserId), OrderByType.Asc)]
    [SugarIndex("IX_Sys_Audit_Log_TenantId", nameof(TenantId), OrderByType.Asc)]
    public class SysAuditLog : EntityExtend
    {
        /// <summary>
        /// 链路追踪 ID（与统一响应中的 traceId 对应）
        /// </summary>
        [SugarColumn(ColumnDescription = "链路追踪ID", Length = 64, IsNullable = true)]
        public string? TraceId { get; set; }

        /// <summary>
        /// 当前请求所属租户（账套）ID
        /// </summary>
        [SugarColumn(ColumnDescription = "租户ID", Length = 64, IsNullable = true)]
        public string? TenantId { get; set; }

        /// <summary>
        /// 操作人用户 ID（匿名请求为空）
        /// </summary>
        [SugarColumn(ColumnDescription = "操作人用户ID", IsNullable = true)]
        public long? UserId { get; set; }

        /// <summary>
        /// 操作人登录名
        /// </summary>
        [SugarColumn(ColumnDescription = "操作人登录名", Length = 64, IsNullable = true)]
        public string? UserLoginName { get; set; }

        /// <summary>
        /// 操作模块名称
        /// </summary>
        [SugarColumn(ColumnDescription = "操作模块", Length = 100, IsNullable = true)]
        public string? Module { get; set; }

        /// <summary>
        /// 操作名称/描述
        /// </summary>
        [SugarColumn(ColumnDescription = "操作名称", Length = 200, IsNullable = true)]
        public string? Operation { get; set; }

        /// <summary>
        /// 控制器名称
        /// </summary>
        [SugarColumn(ColumnDescription = "控制器名称", Length = 128, IsNullable = true)]
        public string? ControllerName { get; set; }

        /// <summary>
        /// Action 方法名称
        /// </summary>
        [SugarColumn(ColumnDescription = "方法名称", Length = 128, IsNullable = true)]
        public string? ActionName { get; set; }

        /// <summary>
        /// HTTP 请求方法（GET/POST/PUT/DELETE 等）
        /// </summary>
        [SugarColumn(ColumnDescription = "HTTP方法", Length = 16, IsNullable = false)]
        public string HttpMethod { get; set; } = string.Empty;

        /// <summary>
        /// 请求路径（不含查询字符串）
        /// </summary>
        [SugarColumn(ColumnDescription = "请求路径", Length = 512, IsNullable = false)]
        public string RequestPath { get; set; } = string.Empty;

        /// <summary>
        /// URL 查询字符串（脱敏后）
        /// </summary>
        [SugarColumn(ColumnDescription = "查询字符串", Length = 2000, IsNullable = true)]
        public string? QueryString { get; set; }

        /// <summary>
        /// 请求参数 JSON（包含路由参数、查询参数与请求体，已脱敏并按上限截断）
        /// </summary>
        [SugarColumn(ColumnDescription = "请求参数", ColumnDataType = StaticConfig.CodeFirst_BigString, IsNullable = true)]
        public string? RequestParams { get; set; }

        /// <summary>
        /// 接口返回值（JSON 或内容摘要，已脱敏并按上限截断）
        /// </summary>
        [SugarColumn(ColumnDescription = "接口返回值", ColumnDataType = StaticConfig.CodeFirst_BigString, IsNullable = true)]
        public string? ResponseResult { get; set; }

        /// <summary>
        /// HTTP 响应状态码
        /// </summary>
        [SugarColumn(ColumnDescription = "HTTP状态码")]
        public int HttpStatusCode { get; set; }

        /// <summary>
        /// 业务状态码（对应 ApiResponse.Code）
        /// </summary>
        [SugarColumn(ColumnDescription = "业务状态码", IsNullable = true)]
        public int? BusinessCode { get; set; }

        /// <summary>
        /// 操作是否成功
        /// </summary>
        [SugarColumn(ColumnDescription = "是否成功")]
        public bool IsSuccess { get; set; }

        /// <summary>
        /// 失败消息或异常摘要
        /// </summary>
        [SugarColumn(ColumnDescription = "失败消息", Length = 2000, IsNullable = true)]
        public string? ErrorMessage { get; set; }

        /// <summary>
        /// 未处理异常堆栈详情
        /// </summary>
        [SugarColumn(ColumnDescription = "异常详情", ColumnDataType = StaticConfig.CodeFirst_BigString, IsNullable = true)]
        public string? ExceptionDetail { get; set; }

        /// <summary>
        /// 客户端真实 IP 地址
        /// </summary>
        [SugarColumn(ColumnDescription = "客户端IP", Length = 64, IsNullable = true)]
        public string? ClientIp { get; set; }

        /// <summary>
        /// 客户端 User-Agent
        /// </summary>
        [SugarColumn(ColumnDescription = "客户端UserAgent", Length = 512, IsNullable = true)]
        public string? UserAgent { get; set; }

        /// <summary>
        /// 接口执行耗时（毫秒）
        /// </summary>
        [SugarColumn(ColumnDescription = "执行耗时(毫秒)")]
        public long ExecutionDurationMs { get; set; }
    }
}
