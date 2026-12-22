using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using SqlSugar;
using multiple.datacenter.template.Core;
using multiple.datacenter.template.Domain.SystemEntities;

namespace multiple.datacenter.template.Service.System
{
    /// <summary>
    /// 基于数据中心 <c>Sys_Tenant</c> 表与 <see cref="SqlSugarOptions.Tenants"/> 静态配置的动态账套连接提供器。
    /// 使用 <see cref="IMemoryCache"/> 缓存账套连接映射，并在账套变更或配置文件热更新时立即失效缓存，
    /// 避免在请求管线与 <see cref="ISqlSugarClient"/> 构造阶段反复查询数据库，同时彻底规避与 Scoped <see cref="ISqlSugarClient"/> 的循环依赖。
    /// </summary>
    public sealed class TenantConnectionProvider : ITenantConnectionProvider, IDisposable
    {
        /// <summary>
        /// 账套映射快照的默认缓存时长（5 分钟）。
        /// </summary>
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);

        /// <summary>
        /// 内存缓存键名称。
        /// </summary>
        private const string CacheKey = "sys_tenant_connection_registry";

        /// <summary>
        /// 进程内内存缓存实例。
        /// </summary>
        private readonly IMemoryCache _memoryCache;

        /// <summary>
        /// SqlSugar 配置监视器，用于热感知数据中心连接与静态账套配置变更。
        /// </summary>
        private readonly IOptionsMonitor<SqlSugarOptions> _optionsMonitor;

        /// <summary>
        /// 日志记录器。
        /// </summary>
        private readonly ILogger<TenantConnectionProvider> _logger;

        /// <summary>
        /// 保护缓存失效令牌源轮换的互斥锁。
        /// </summary>
        private readonly object _resetLock = new();

        /// <summary>
        /// 配置文件变更监听句柄，释放时取消订阅。
        /// </summary>
        private readonly IDisposable? _optionsChangeRegistration;

        /// <summary>
        /// 用于广播失效账套缓存的取消令牌源。
        /// </summary>
        private CancellationTokenSource _resetTokenSource = new();

        /// <summary>
        /// 缓存中的单条账套连接条目。
        /// </summary>
        private sealed class CachedTenantEntry
        {
            public required string TenantCode { get; init; }
            public required string TenantName { get; init; }
            public string? DatabaseName { get; init; }
            public required bool IsEnabled { get; init; }
            public DateTime? ExpireTime { get; init; }
            public required bool IsInitialized { get; init; }
            public required bool IsStatic { get; init; }
            public required ConnectionConfig ConnectionConfig { get; init; }
        }

        /// <summary>
        /// 初始化动态账套连接提供器实例。
        /// </summary>
        /// <param name="memoryCache">进程内内存缓存。</param>
        /// <param name="optionsMonitor">SqlSugar 配置监视器。</param>
        /// <param name="logger">日志记录器。</param>
        public TenantConnectionProvider(
            IMemoryCache memoryCache,
            IOptionsMonitor<SqlSugarOptions> optionsMonitor,
            ILogger<TenantConnectionProvider> logger)
        {
            _memoryCache = memoryCache;
            _optionsMonitor = optionsMonitor;
            _logger = logger;
            _optionsChangeRegistration = _optionsMonitor.OnChange(_ => InvalidateCache());
        }

        /// <inheritdoc />
        public TenantConnectionResolution Resolve(string? tenantId)
        {
            if (string.IsNullOrWhiteSpace(tenantId))
            {
                return TenantConnectionResolution.NotFound;
            }

            var registry = GetOrLoadRegistry();
            if (!registry.TryGetValue(tenantId.Trim(), out var entry))
            {
                return TenantConnectionResolution.NotFound;
            }

            // 每次解析实时判断过期时间，确保账套到期后无需等待缓存过期即可生效
            return BuildResolution(entry, DateTime.Now);
        }

        /// <inheritdoc />
        public bool IsAvailableTenant(string? tenantId)
        {
            return Resolve(tenantId).IsAvailable;
        }

        /// <inheritdoc />
        public int GetConfiguredTenantCount()
        {
            return GetOrLoadRegistry().Count;
        }

        /// <inheritdoc />
        public IReadOnlyList<TenantConnectionResolution> GetAvailableTenants(bool forceRefresh = false)
        {
            if (forceRefresh)
            {
                InvalidateCache();
            }

            var registry = GetOrLoadRegistry();
            var now = DateTime.Now;

            var results = new List<TenantConnectionResolution>(registry.Count);
            foreach (var entry in registry.Values)
            {
                var resolution = BuildResolution(entry, now);
                if (resolution.IsAvailable)
                {
                    results.Add(resolution);
                }
            }

            results.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.TenantId, b.TenantId));
            return results;
        }

        private static TenantConnectionResolution BuildResolution(CachedTenantEntry entry, DateTime now)
        {
            var isExpired = entry.ExpireTime.HasValue && entry.ExpireTime.Value <= now;
            return new TenantConnectionResolution
            {
                TenantId = entry.TenantCode,
                TenantName = entry.TenantName,
                IsFound = true,
                IsEnabled = entry.IsEnabled,
                IsExpired = isExpired,
                ExpireTime = entry.ExpireTime,
                IsInitialized = entry.IsInitialized,
                IsStatic = entry.IsStatic,
                DatabaseName = entry.DatabaseName,
                ConnectionConfig = entry.ConnectionConfig
            };
        }

        /// <inheritdoc />
        public void InvalidateCache()
        {
            CancellationTokenSource previous;
            lock (_resetLock)
            {
                previous = _resetTokenSource;
                _resetTokenSource = new CancellationTokenSource();
            }

            _memoryCache.Remove(CacheKey);

            try
            {
                previous.Cancel();
            }
            finally
            {
                previous.Dispose();
            }
        }

        /// <summary>
        /// 释放配置监听句柄与内部缓存失效令牌源。
        /// </summary>
        public void Dispose()
        {
            _optionsChangeRegistration?.Dispose();
            _resetTokenSource.Dispose();
        }

        /// <summary>
        /// 从内存缓存读取完整账套注册表；缓存未命中时回源合并静态配置与数据中心 <c>Sys_Tenant</c> 表。
        /// </summary>
        private Dictionary<string, CachedTenantEntry> GetOrLoadRegistry()
        {
            if (_memoryCache.TryGetValue(CacheKey, out Dictionary<string, CachedTenantEntry>? cached) &&
                cached is not null)
            {
                return cached;
            }

            var (registry, loadedFromDatabase) = LoadRegistrySnapshot();

            // 仅在数据中心账套表正常可读时写入常规缓存，避免数据中心尚未初始化或瞬时故障导致空结果长时间缓存
            if (loadedFromDatabase)
            {
                CancellationToken expirationToken;
                lock (_resetLock)
                {
                    expirationToken = _resetTokenSource.Token;
                }

                var entryOptions = new MemoryCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = CacheDuration
                };
                entryOptions.AddExpirationToken(new CancellationChangeToken(expirationToken));
                _memoryCache.Set(CacheKey, registry, entryOptions);
            }

            return registry;
        }

        /// <summary>
        /// 合并加载静态配置账套与数据中心 <c>Sys_Tenant</c> 表中的动态账套。
        /// </summary>
        private (Dictionary<string, CachedTenantEntry> Registry, bool LoadedFromDatabase) LoadRegistrySnapshot()
        {
            var options = _optionsMonitor.CurrentValue;
            var registry = new Dictionary<string, CachedTenantEntry>(StringComparer.OrdinalIgnoreCase);

            // 1. 先载入 appsettings.json 中配置的静态账套（向后兼容已有配置与集成测试）
            if (options.Tenants is { Count: > 0 })
            {
                foreach (var staticTenant in options.Tenants)
                {
                    if (string.IsNullOrWhiteSpace(staticTenant.TenantId) ||
                        string.IsNullOrWhiteSpace(staticTenant.ConnectionString))
                    {
                        continue;
                    }

                    var normalizedCode = staticTenant.TenantId.Trim();
                    var tenantName = string.IsNullOrWhiteSpace(staticTenant.TenantName)
                        ? normalizedCode
                        : staticTenant.TenantName.Trim();
                    registry[normalizedCode] = new CachedTenantEntry
                    {
                        TenantCode = normalizedCode,
                        TenantName = tenantName,
                        IsEnabled = true,
                        ExpireTime = null,
                        IsInitialized = true,
                        IsStatic = true,
                        ConnectionConfig = new ConnectionConfig
                        {
                            ConfigId = normalizedCode,
                            ConnectionString = staticTenant.ConnectionString.Trim(),
                            DbType = staticTenant.DbType ?? options.DbType,
                            IsAutoCloseConnection = options.IsAutoCloseConnection
                        }
                    };
                }
            }

            // 2. 再从数据中心库的 Sys_Tenant 表加载所有未软删除的动态账套（使用独立短连接避免循环依赖）
            try
            {
                var dataCenterConfig = options.BuildDataCenterConnectionConfig();
                using var db = new SqlSugarClient(dataCenterConfig);

                var tableName = SqlSugarSetup.GetTableName(typeof(SysTenant));
                if (!db.DbMaintenance.IsAnyTable(tableName, isCache: false))
                {
                    return (registry, false);
                }

                var tenants = db.Queryable<SysTenant>()
                    .Where(t => !t.IsDeleted)
                    .ToList();

                foreach (var tenant in tenants)
                {
                    if (string.IsNullOrWhiteSpace(tenant.TenantCode) ||
                        string.IsNullOrWhiteSpace(tenant.DatabaseName))
                    {
                        continue;
                    }

                    try
                    {
                        var target = new TenantDatabaseTarget
                        {
                            DatabaseName = tenant.DatabaseName,
                            UseCustomServer = tenant.UseCustomServer,
                            DbType = tenant.UseCustomServer
                                ? TenantConnectionStringBuilder.ParseEffectiveDbType(tenant.DbType, options)
                                : null,
                            DbServer = tenant.UseCustomServer ? tenant.DbServer : null,
                            DbPort = tenant.UseCustomServer ? tenant.DbPort : null,
                            DbUserName = tenant.UseCustomServer ? tenant.DbUserName : null,
                            DbPassword = tenant.UseCustomServer
                                ? TenantCredentialProtector.Unprotect(
                                    tenant.DbPasswordEncrypted,
                                    options.CredentialEncryptionKey)
                                : null
                        };

                        var connectionConfig = TenantConnectionStringBuilder.BuildTenantConnectionConfig(
                            options,
                            tenant.TenantCode,
                            target);

                        var normalizedCode = connectionConfig.ConfigId.ToString()!;
                        var tenantName = string.IsNullOrWhiteSpace(tenant.TenantName)
                            ? normalizedCode
                            : tenant.TenantName.Trim();
                        registry[normalizedCode] = new CachedTenantEntry
                        {
                            TenantCode = normalizedCode,
                            TenantName = tenantName,
                            DatabaseName = tenant.DatabaseName.Trim(),
                            IsEnabled = tenant.IsEnabled,
                            ExpireTime = tenant.ExpireTime,
                            IsInitialized = tenant.IsInitialized,
                            IsStatic = false,
                            ConnectionConfig = connectionConfig
                        };
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(
                            ex,
                            "跳过无法生成连接配置的账套记录：TenantCode={TenantCode}, DatabaseName={DatabaseName}, UseCustomServer={UseCustomServer}",
                            tenant.TenantCode,
                            tenant.DatabaseName,
                            tenant.UseCustomServer);
                    }
                }

                return (registry, true);
            }
            catch (Exception ex)
            {
                // 数据中心尚未建库或瞬时不可达时降级使用静态配置，不影响 /api/DataCenter/init 首次初始化
                _logger.LogDebug(ex, "从数据中心库读取动态账套表 Sys_Tenant 失败，已降级为静态配置账套列表。");
                return (registry, false);
            }
        }
    }
}
