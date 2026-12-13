namespace multiple.datacenter.template.Options
{
    /// <summary>
    /// 审计日志配置项（对应 appsettings.json 中的 AuditLog 节点）。
    /// </summary>
    public sealed class AuditLogOptions
    {
        /// <summary>
        /// 配置文件中审计日志配置节的名称。
        /// </summary>
        public const string SectionName = "AuditLog";

        /// <summary>
        /// 是否启用接口审计日志（默认 true）
        /// </summary>
        public bool Enabled { get; set; } = true;

        /// <summary>
        /// 是否记录 GET 查询类请求（默认 true；高并发场景可设为 false 仅记录写操作或显式标记 [AuditLog] 的接口）
        /// </summary>
        public bool RecordGetRequests { get; set; } = true;

        /// <summary>
        /// 是否记录请求参数（路由、查询与请求体，默认 true）
        /// </summary>
        public bool RecordRequestParams { get; set; } = true;

        /// <summary>
        /// 是否记录接口返回值（默认 true）
        /// </summary>
        public bool RecordResponseResult { get; set; } = true;

        /// <summary>
        /// 请求参数最大落库字符长度（超出自动截断，默认 8192）
        /// </summary>
        public int MaxRequestLength { get; set; } = 8192;

        /// <summary>
        /// 接口返回值最大落库字符长度（超出自动截断，默认 8192）
        /// </summary>
        public int MaxResponseLength { get; set; } = 8192;

        /// <summary>
        /// 异常详情最大落库字符长度（超出自动截断，默认 4000）
        /// </summary>
        public int MaxExceptionLength { get; set; } = 4000;

        /// <summary>
        /// 需要纳入审计的路径前缀列表（为空时表示不限前缀；默认仅审计 /api）
        /// </summary>
        public string[] IncludedPathPrefixes { get; set; } = ["/api"];

        /// <summary>
        /// 忽略审计的路径前缀列表（默认排除健康检查与 Swagger 文档）
        /// </summary>
        public string[] ExcludedPathPrefixes { get; set; } = ["/health", "/swagger"];

        /// <summary>
        /// 需要自动脱敏的敏感字段关键词列表（忽略大小写，按字段名包含匹配）
        /// </summary>
        public string[] SensitiveFields { get; set; } =
        [
            "password",
            "pwd",
            "secret",
            "token",
            "accessToken",
            "refreshToken",
            "authorization",
            "apiKey",
            "initKey",
            "credential",
            "privateKey"
        ];
    }
}
