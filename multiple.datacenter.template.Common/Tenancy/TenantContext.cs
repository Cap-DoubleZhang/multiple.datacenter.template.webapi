namespace multiple.datacenter.template.Common.Tenancy
{
    /// <summary>
    /// 保存当前请求或作用域选中的租户。
    /// 该对象注册为 Scoped，隔离不同请求的租户状态。
    /// </summary>
    public interface ITenantContext
    {
        /// <summary>
        /// 当前租户 ID；为 null 时表示使用默认数据库。
        /// </summary>
        string? TenantId { get; set; }
    }

    /// <summary>
    /// <see cref="ITenantContext"/> 的默认实现。
    /// </summary>
    public sealed class TenantContext : ITenantContext
    {
        /// <inheritdoc />
        public string? TenantId { get; set; }
    }
}
