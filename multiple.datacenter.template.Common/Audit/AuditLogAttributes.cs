namespace multiple.datacenter.template.Common.Audit
{
    /// <summary>
    /// 声明接口的审计日志元信息（模块名、操作名及是否记录请求参数与返回值）。
    /// 可标记在控制器或具体 Action 方法上；方法级配置优先于控制器级配置。
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
    public sealed class AuditLogAttribute : Attribute
    {
        /// <summary>
        /// 初始化 <see cref="AuditLogAttribute"/> 实例，模块名与操作名由审计日志中间件按默认规则自动推断。
        /// </summary>
        public AuditLogAttribute()
        {
        }

        /// <summary>
        /// 使用指定业务模块名称初始化 <see cref="AuditLogAttribute"/> 实例。
        /// </summary>
        /// <param name="module">业务模块名称（例如：用户管理、角色管理）</param>
        public AuditLogAttribute(string module)
        {
            Module = module;
        }

        /// <summary>
        /// 使用指定业务模块名称与具体操作名称初始化 <see cref="AuditLogAttribute"/> 实例。
        /// </summary>
        /// <param name="module">业务模块名称（例如：用户管理、角色管理）</param>
        /// <param name="operation">具体操作名称（例如：用户登录、新增用户）</param>
        public AuditLogAttribute(string module, string operation)
        {
            Module = module;
            Operation = operation;
        }

        /// <summary>
        /// 业务模块名称（例如：用户管理、角色管理、菜单管理）
        /// </summary>
        public string? Module { get; set; }

        /// <summary>
        /// 具体操作名称（例如：用户登录、新增用户、分配角色）
        /// </summary>
        public string? Operation { get; set; }

        /// <summary>
        /// 是否记录请求参数（默认 true）
        /// </summary>
        public bool RecordRequestParams { get; set; } = true;

        /// <summary>
        /// 是否记录接口返回值（默认 true）
        /// </summary>
        public bool RecordResponseResult { get; set; } = true;
    }

    /// <summary>
    /// 忽略审计日志特性。
    /// 标记在控制器或 Action 方法上时，该接口不会写入审计日志（如审计日志自身的查询接口）。
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
    public sealed class IgnoreAuditLogAttribute : Attribute
    {
    }
}
