namespace multiple.datacenter.template.Common.Audit
{
    /// <summary>
    /// 在 <see cref="Microsoft.AspNetCore.Http.HttpContext.Items"/> 中传递审计上下文数据的键常量。
    /// </summary>
    public static class AuditLogHttpContextKeys
    {
        /// <summary>
        /// 由全局异常处理中间件写入的未处理异常对象键，供审计日志中间件记录异常堆栈详情。
        /// </summary>
        public const string Exception = "__AuditLog_UnhandledException";
    }
}
