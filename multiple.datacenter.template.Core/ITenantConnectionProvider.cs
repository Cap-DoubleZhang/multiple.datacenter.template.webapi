using Microsoft.Extensions.Options;
using SqlSugar;

namespace multiple.datacenter.template.Core
{
    /// <summary>
    /// 账套连接解析结果，统一描述账套的存在性、启停/过期状态与目标连接配置。
    /// </summary>
    public sealed class TenantConnectionResolution
    {
        /// <summary>
        /// 未找到对应账套时的共享空结果实例。
        /// </summary>
        public static TenantConnectionResolution NotFound { get; } = new()
        {
            IsFound = false,
            IsEnabled = false,
            IsExpired = false
        };

        /// <summary>
        /// 规范化后的账套唯一标识（编码）。
        /// </summary>
        public string TenantId { get; init; } = string.Empty;

        /// <summary>
        /// 是否存在该账套（来自数据中心 <c>Sys_Tenant</c> 表或静态配置文件）。
        /// </summary>
        public bool IsFound { get; init; }

        /// <summary>
        /// 该账套是否处于启用状态。
        /// </summary>
        public bool IsEnabled { get; init; }

        /// <summary>
        /// 该账套是否已超过到期时间。
        /// </summary>
        public bool IsExpired { get; init; }

        /// <summary>
        /// 是否来源于 <c>appsettings.json</c> 静态配置节点。
        /// </summary>
        public bool IsStatic { get; init; }

        /// <summary>
        /// 账套对应的独立数据库名称（静态配置账套可为空）。
        /// </summary>
        public string? DatabaseName { get; init; }

        /// <summary>
        /// 解析出的 SqlSugar 连接配置对象。
        /// </summary>
        public ConnectionConfig? ConnectionConfig { get; init; }

        /// <summary>
        /// 当前账套是否可正常接入路由与登录（存在、已启用且未过期）。
        /// </summary>
        public bool IsAvailable => IsFound && IsEnabled && !IsExpired && ConnectionConfig is not null;
    }

    /// <summary>
    /// 运行时账套连接提供器抽象，统一聚合数据中心动态账套与静态配置文件账套。
    /// </summary>
    public interface ITenantConnectionProvider
    {
        /// <summary>
        /// 按账套编码解析账套状态与数据库连接配置。
        /// </summary>
        /// <param name="tenantId">账套编码（忽略首尾空白与大小写）。</param>
        /// <returns>解析结果对象；未提供或不存在时返回 <see cref="TenantConnectionResolution.NotFound"/>。</returns>
        TenantConnectionResolution Resolve(string? tenantId);

        /// <summary>
        /// 判断指定账套是否存在且处于可正常访问状态（启用且未过期）。
        /// </summary>
        /// <param name="tenantId">账套编码。</param>
        /// <returns>可用返回 <see langword="true"/>，否则返回 <see langword="false"/>。</returns>
        bool IsAvailableTenant(string? tenantId);

        /// <summary>
        /// 获取当前系统中已注册的账套总数（数据中心未删除账套与静态配置账套去重合计）。
        /// </summary>
        /// <returns>已配置账套数量。</returns>
        int GetConfiguredTenantCount();

        /// <summary>
        /// 立即清除进程内账套连接缓存，使新增、修改、启停或删除操作实时生效。
        /// </summary>
        void InvalidateCache();
    }

    /// <summary>
    /// 基于 <see cref="SqlSugarOptions"/> 静态配置的默认账套连接提供器。
    /// 当应用接入数据中心动态账套表时，由服务层注册的动态实现覆盖此默认注册。
    /// </summary>
    public sealed class OptionsTenantConnectionProvider : ITenantConnectionProvider
    {
        /// <summary>
        /// SqlSugar 配置监视器。
        /// </summary>
        private readonly IOptionsMonitor<SqlSugarOptions> _optionsMonitor;

        /// <summary>
        /// 初始化基于静态配置的默认账套连接提供器。
        /// </summary>
        /// <param name="optionsMonitor">SqlSugar 配置监视器。</param>
        public OptionsTenantConnectionProvider(IOptionsMonitor<SqlSugarOptions> optionsMonitor)
        {
            _optionsMonitor = optionsMonitor;
        }

        /// <inheritdoc />
        public TenantConnectionResolution Resolve(string? tenantId)
        {
            if (string.IsNullOrWhiteSpace(tenantId))
            {
                return TenantConnectionResolution.NotFound;
            }

            var options = _optionsMonitor.CurrentValue;
            var tenant = options.FindTenant(tenantId);
            if (tenant is null)
            {
                return TenantConnectionResolution.NotFound;
            }

            var normalizedCode = tenant.TenantId.Trim();
            return new TenantConnectionResolution
            {
                TenantId = normalizedCode,
                IsFound = true,
                IsEnabled = true,
                IsExpired = false,
                IsStatic = true,
                ConnectionConfig = new ConnectionConfig
                {
                    ConfigId = normalizedCode,
                    ConnectionString = tenant.ConnectionString.Trim(),
                    DbType = tenant.DbType ?? options.DbType,
                    IsAutoCloseConnection = options.IsAutoCloseConnection
                }
            };
        }

        /// <inheritdoc />
        public bool IsAvailableTenant(string? tenantId)
        {
            return Resolve(tenantId).IsAvailable;
        }

        /// <inheritdoc />
        public int GetConfiguredTenantCount()
        {
            return _optionsMonitor.CurrentValue.Tenants?.Count ?? 0;
        }

        /// <inheritdoc />
        public void InvalidateCache()
        {
            // 静态实现直接读取 IOptionsMonitor.CurrentValue，无需额外缓存清理。
        }
    }
}
