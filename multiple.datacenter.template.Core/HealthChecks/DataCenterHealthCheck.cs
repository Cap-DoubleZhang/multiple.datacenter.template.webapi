using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using SqlSugar;

namespace multiple.datacenter.template.Core.HealthChecks
{
    /// <summary>
    /// 数据中心数据库健康检查，用于容器/负载均衡探活（<c>/health</c>）。
    /// </summary>
    /// <remarks>
    /// 通过创建独立短生命周期的 <see cref="SqlSugarClient"/> 验证数据中心库连接连通性，
    /// 并附带数据库类型与已配置账套数量等诊断信息，避免探活逻辑干扰正常请求的连接或事务状态。
    /// </remarks>
    public sealed class DataCenterHealthCheck : IHealthCheck
    {
        /// <summary>
        /// SqlSugar 配置监视器，用于实时获取热更新后的连接字符串与租户列表。
        /// </summary>
        private readonly IOptionsMonitor<SqlSugarOptions> _optionsMonitor;

        /// <summary>
        /// 运行时账套连接提供器，用于统计数据中心动态账套与静态账套总数。
        /// </summary>
        private readonly ITenantConnectionProvider? _tenantConnectionProvider;

        /// <summary>
        /// 初始化数据中心数据库健康检查器。
        /// </summary>
        /// <param name="optionsMonitor">SqlSugar 配置监视器。</param>
        /// <param name="tenantConnectionProvider">可选的账套连接提供器。</param>
        public DataCenterHealthCheck(
            IOptionsMonitor<SqlSugarOptions> optionsMonitor,
            ITenantConnectionProvider? tenantConnectionProvider = null)
        {
            _optionsMonitor = optionsMonitor;
            _tenantConnectionProvider = tenantConnectionProvider;
        }

        /// <summary>
        /// 执行数据中心数据库连接连通性检查。
        /// </summary>
        /// <param name="context">ASP.NET Core 健康检查执行上下文。</param>
        /// <param name="cancellationToken">异步取消令牌。</param>
        /// <returns>包含健康状态（Healthy/Unhealthy）、提示消息及诊断元数据字典的检查结果。</returns>
        public Task<HealthCheckResult> CheckHealthAsync(
            HealthCheckContext context,
            CancellationToken cancellationToken = default)
        {
            // 读取最新配置快照，确保修改连接串后无需重启即可反映到探活结果
            var options = _optionsMonitor.CurrentValue;
            try
            {
                // 使用独立短生命周期客户端检测数据中心库连通性，避免污染请求级 Scoped 客户端
                var config = options.BuildDataCenterConnectionConfig();
                using var db = new SqlSugarClient(config);
                var isValid = db.Ado.IsValidConnection();

                // 组装基础诊断信息（不包含敏感连接字符串），便于运维快速确认数据库类型与租户规模
                var configuredTenants = _tenantConnectionProvider?.GetConfiguredTenantCount()
                    ?? options.Tenants?.Count
                    ?? 0;
                var data = new Dictionary<string, object>
                {
                    ["dbType"] = options.DbType.ToString(),
                    ["configuredTenants"] = configuredTenants
                };

                return Task.FromResult(isValid
                    ? HealthCheckResult.Healthy("数据中心数据库连接正常。", data)
                    : HealthCheckResult.Unhealthy("数据中心数据库连接不可用。", data: data));
            }
            catch (Exception ex)
            {
                // 捕获建连或认证异常并降级为 Unhealthy 响应，确保探活接口稳定输出结构化状态
                return Task.FromResult(
                    HealthCheckResult.Unhealthy("数据中心数据库健康检查失败。", ex));
            }
        }
    }
}
