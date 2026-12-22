using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SqlSugar;
using System.Reflection;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Common.Tenancy;
using multiple.datacenter.template.Core.UnitOfWork;

namespace multiple.datacenter.template.Core
{
    /// <summary>
    /// SqlSugar 注册入口，负责配置绑定、客户端生命周期、审计拦截和多租户连接选择。
    /// </summary>
    /// <remarks>
    /// 支持“数据中心库 + 多账套业务库”混合架构：系统实体固定路由至数据中心连接，业务实体按当前请求账套动态路由。
    /// </remarks>
    public static class SqlSugarSetup
    {
        /// <summary>
        /// 数据中心数据库在 SqlSugar 多库配置中的固定标识。
        /// SystemEntities 下的实体始终路由到此连接，不受当前请求账套影响。
        /// </summary>
        public const string DataCenterConfigId = TenancyConstants.DataCenterConfigId;

        /// <summary>
        /// 数据中心实体所在的命名空间前缀（对应 Domain/SystemEntities 文件夹）。
        /// </summary>
        public const string SystemEntitiesNamespace = TenancyConstants.SystemEntitiesNamespace;

        /// <summary>
        /// 业务账套实体所在的命名空间前缀（对应 Domain/BusinessEntities 文件夹）。
        /// </summary>
        public const string BusinessEntitiesNamespace = TenancyConstants.BusinessEntitiesNamespace;

        /// <summary>
        /// 注册 SqlSugar 和当前请求的租户（账套）上下文。
        /// SqlSugarClient 使用 Scoped 生命周期，同时挂载数据中心连接与当前账套连接，
        /// 保证同一请求内共享连接和事务，不同请求之间不会发生串库。
        /// </summary>
        /// <param name="services">依赖注入服务集合。</param>
        /// <param name="configuration">应用配置，默认读取 SqlSugar 节点。</param>
        /// <returns>配置完成后的依赖注入服务集合，支持链式调用。</returns>
        public static IServiceCollection AddSqlSugar(
            this IServiceCollection services,
            IConfiguration configuration)
        {
            // 启动时校验配置，避免运行到第一个数据库请求时才发现连接配置错误。
            services
                .AddOptions<SqlSugarOptions>()
                .Bind(configuration.GetSection(SqlSugarOptions.SectionName))
                .Validate(
                    options => !string.IsNullOrWhiteSpace(options.ConnectionString),
                    "SqlSugar:ConnectionString is required.")
                .Validate(AreTenantsValid, "Every SqlSugar tenant requires TenantId and ConnectionString.")
                .Validate(
                    HaveUniqueTenantIds,
                    "SqlSugar tenant ids must be unique.")
                .Validate(
                    HasNoReservedTenantId,
                    $"SqlSugar tenant id cannot use reserved value '{DataCenterConfigId}'.")
                .Validate(
                    options => options.SnowflakeWorkerId is >= 0 and <= 31,
                    "SqlSugar:SnowflakeWorkerId must be between 0 and 31.")
                .ValidateOnStart();

            // 按配置初始化雪花算法节点 ID，避免多实例部署时发生主键冲突。
            var configuredWorkerId = configuration.GetValue<int?>($"{SqlSugarOptions.SectionName}:SnowflakeWorkerId") ?? 1;
            if (configuredWorkerId is >= 0 and <= 31)
            {
                SnowFlakeSingle.WorkId = configuredWorkerId;
            }

            // 当前请求的账套 ID 保存在 Scoped 上下文中，供 SqlSugarClient 工厂读取。
            services.TryAddScoped<ITenantContext, TenantContext>();

            // 默认注册静态账套连接提供器；服务层会注册接入数据中心 Sys_Tenant 表的动态实现覆盖之。
            services.TryAddSingleton<ITenantConnectionProvider, OptionsTenantConnectionProvider>();

            // 每个请求创建一个 SqlSugarClient，同时包含当前账套连接（若已指定）与数据中心连接。
            services.AddScoped<ISqlSugarClient>(CreateClient);

            // 注册工作单元，支持跨仓储原子事务编排。
            services.TryAddScoped<IUnitOfWork, SqlSugarUnitOfWork>();

            return services;
        }

        /// <summary>
        /// 判断实体类型是否属于数据中心表。
        /// 规则：位于 <see cref="SystemEntitiesNamespace"/> 命名空间下，或显式标记了 <c>[Tenant(DataCenterConfigId)]</c>。
        /// </summary>
        /// <param name="entityType">待判定的领域实体类型。</param>
        /// <returns>属于数据中心实体时返回 <see langword="true"/>，否则返回 <see langword="false"/>。</returns>
        public static bool IsDataCenterEntity(Type entityType)
        {
            // 1. 优先按命名空间约定判定：Domain.SystemEntities 及其子命名空间下的实体默认归属数据中心库
            if (entityType.Namespace is not null &&
                (string.Equals(entityType.Namespace, SystemEntitiesNamespace, StringComparison.Ordinal) ||
                 entityType.Namespace.StartsWith(SystemEntitiesNamespace + ".", StringComparison.Ordinal)))
            {
                return true;
            }

            // 2. 回退检查实体类型或其基类是否显式标注了指向数据中心的 [Tenant] 特性
            var tenantAttr = entityType
                .GetCustomAttributes(typeof(TenantAttribute), inherit: true)
                .OfType<TenantAttribute>()
                .FirstOrDefault();

            return tenantAttr is not null &&
                string.Equals(tenantAttr.configId?.ToString(), DataCenterConfigId, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 从多租户 <see cref="ISqlSugarClient"/> 中获取数据中心数据库连接。
        /// </summary>
        /// <param name="db">当前请求作用域内的 SqlSugar 客户端。</param>
        /// <returns>绑定到数据中心数据库的 <see cref="ISqlSugarClient"/> 实例。</returns>
        public static ISqlSugarClient GetDataCenterDb(this ISqlSugarClient db)
        {
            return db.AsTenant().GetConnection(DataCenterConfigId);
        }

        /// <summary>
        /// 根据全局配置构造数据中心数据库连接配置对象。
        /// </summary>
        /// <param name="options">SqlSugar 全局配置项。</param>
        /// <returns>指向数据中心数据库的 <see cref="ConnectionConfig"/>。</returns>
        public static ConnectionConfig BuildDataCenterConnectionConfig(this SqlSugarOptions options)
        {
            return new ConnectionConfig
            {
                ConfigId = DataCenterConfigId,
                ConnectionString = options.ConnectionString.Trim(),
                DbType = options.DbType,
                IsAutoCloseConnection = options.IsAutoCloseConnection
            };
        }

        /// <summary>
        /// 根据账套 ID 构造单个 SqlSugar 连接配置（兼容既有调用）。
        /// </summary>
        /// <param name="options">SqlSugar 配置项。</param>
        /// <param name="tenantId">当前账套 ID；为空时使用数据中心数据库。</param>
        /// <returns>对应账套或数据中心数据库的 <see cref="ConnectionConfig"/>。</returns>
        public static ConnectionConfig BuildConnectionConfig(
            this SqlSugarOptions options,
            string? tenantId)
        {
            var tenant = options.FindTenant(tenantId);

            // 一旦明确指定账套，就必须找到对应配置，不能静默回退到数据中心库，防止跨库误写。
            if (!string.IsNullOrWhiteSpace(tenantId) && tenant is null)
            {
                throw new InvalidOperationException(
                    $"SqlSugar tenant '{tenantId}' is not configured.");
            }

            // 未指定账套时返回数据中心默认连接配置
            if (tenant is null)
            {
                return options.BuildDataCenterConnectionConfig();
            }

            // 构造账套专属连接配置，未单独配置 DbType 时继承全局数据库类型
            return new ConnectionConfig
            {
                ConfigId = tenant.TenantId.Trim(),
                ConnectionString = tenant.ConnectionString.Trim(),
                DbType = tenant.DbType ?? options.DbType,
                IsAutoCloseConnection = options.IsAutoCloseConnection
            };
        }

        /// <summary>
        /// 构造当前请求的连接配置集合：
        /// 未指定账套时仅挂载数据中心连接；已指定账套时将账套连接置于首位作为默认业务库，同时挂载数据中心连接供系统表路由使用。
        /// </summary>
        /// <param name="options">SqlSugar 全局配置项。</param>
        /// <param name="tenantId">当前请求解析出的账套（租户）ID，可为空。</param>
        /// <returns>供 <see cref="SqlSugarClient"/> 初始化使用的多连接配置列表。</returns>
        public static List<ConnectionConfig> BuildConnectionConfigs(
            this SqlSugarOptions options,
            string? tenantId)
        {
            // 始终准备数据中心连接，保证系统用户、角色、菜单、审计日志等操作在任意账套下均可访问
            var dataCenterConfig = options.BuildDataCenterConnectionConfig();

            if (string.IsNullOrWhiteSpace(tenantId))
            {
                return [dataCenterConfig];
            }

            // SqlSugar 默认将集合首项作为当前默认连接，因此把账套库放首位、数据中心库放次位
            var tenantConfig = options.BuildConnectionConfig(tenantId);
            return [tenantConfig, dataCenterConfig];
        }

        /// <summary>
        /// 扫描指定程序集中所有数据中心实体类型（位于 <see cref="SystemEntitiesNamespace"/> 命名空间或标记数据中心租户特性）。
        /// </summary>
        /// <param name="entityAssembly">领域实体所在程序集。</param>
        /// <param name="baseEntityType">可选基类约束（例如 <c>EntityExtend</c>）；为空时不限制基类。</param>
        /// <returns>按类型名称字典序排列的数据中心实体类型数组。</returns>
        public static Type[] GetDataCenterEntityTypes(Assembly entityAssembly, Type? baseEntityType = null)
        {
            // 过滤出非抽象具体类、满足基类约束且命中数据中心路由规则的实体，按名称排序保证建表顺序确定
            return entityAssembly
                .GetTypes()
                .Where(t =>
                    t.IsClass &&
                    !t.IsAbstract &&
                    (baseEntityType is null || baseEntityType.IsAssignableFrom(t)) &&
                    IsDataCenterEntity(t))
                .OrderBy(t => t.Name, StringComparer.Ordinal)
                .ToArray();
        }

        /// <summary>
        /// 判断实体类型是否属于业务账套表。
        /// 规则：位于 <see cref="BusinessEntitiesNamespace"/> 命名空间及其子命名空间下，且未显式路由至数据中心库。
        /// </summary>
        /// <param name="entityType">待判定的领域实体类型。</param>
        /// <returns>属于业务实体时返回 <see langword="true"/>，否则返回 <see langword="false"/>。</returns>
        public static bool IsBusinessEntity(Type entityType)
        {
            return entityType.Namespace is not null &&
                (string.Equals(entityType.Namespace, BusinessEntitiesNamespace, StringComparison.Ordinal) ||
                 entityType.Namespace.StartsWith(BusinessEntitiesNamespace + ".", StringComparison.Ordinal)) &&
                !IsDataCenterEntity(entityType);
        }

        /// <summary>
        /// 扫描指定程序集中所有位于 <see cref="BusinessEntitiesNamespace"/>（对应 Domain/BusinessEntities）下的业务实体类型。
        /// </summary>
        /// <param name="entityAssembly">领域实体所在程序集。</param>
        /// <param name="baseEntityType">可选基类约束（例如 <c>EntityExtend</c>）；为空时不限制基类。</param>
        /// <returns>按类型名称字典序排列的业务实体类型数组。</returns>
        public static Type[] GetTenantBusinessEntityTypes(Assembly entityAssembly, Type? baseEntityType = null)
        {
            return entityAssembly
                .GetTypes()
                .Where(t =>
                    t.IsClass &&
                    !t.IsAbstract &&
                    (baseEntityType is null || (t != baseEntityType && baseEntityType.IsAssignableFrom(t))) &&
                    IsBusinessEntity(t))
                .OrderBy(t => t.Name, StringComparer.Ordinal)
                .ToArray();
        }

        /// <summary>
        /// 获取实体类对应的数据库表名（优先读取 <see cref="SugarTable"/> 特性，未配置时回退为类名）。
        /// </summary>
        /// <param name="entityType">领域实体类型。</param>
        /// <returns>映射后的数据库物理表名。</returns>
        public static string GetTableName(Type entityType)
        {
            var sugarTable = entityType
                .GetCustomAttributes(typeof(SugarTable), inherit: true)
                .OfType<SugarTable>()
                .FirstOrDefault();

            return !string.IsNullOrWhiteSpace(sugarTable?.TableName)
                ? sugarTable.TableName
                : entityType.Name;
        }

        /// <summary>
        /// 使用 CodeFirst 初始化数据中心数据库中的所有系统表。
        /// </summary>
        /// <param name="serviceProvider">应用根或作用域服务提供器，用于读取 <see cref="SqlSugarOptions"/>。</param>
        /// <param name="entityTypes">待初始化建表的数据中心实体类型数组。</param>
        public static void InitializeDataCenterTables(
            this IServiceProvider serviceProvider,
            params Type[] entityTypes)
        {
            if (entityTypes.Length == 0)
            {
                return;
            }

            // 读取数据中心连接配置并创建独立短生命周期客户端，先建库（若不存在）再按实体同步表结构
            var options = serviceProvider
                .GetRequiredService<IOptions<SqlSugarOptions>>()
                .Value;
            var dataCenterConfig = options.BuildDataCenterConnectionConfig();

            using var db = new SqlSugarClient(dataCenterConfig);
            db.DbMaintenance.CreateDatabase();
            db.CodeFirst.InitTables(entityTypes);
        }

        /// <summary>
        /// 为指定账套连接创建独立物理数据库，并按业务实体清单执行 CodeFirst 建表/表结构同步。
        /// </summary>
        /// <param name="tenantConfig">目标账套的 SqlSugar 连接配置。</param>
        /// <param name="entityTypes">待初始化的业务实体类型数组（为空时仅建库并验证连接）。</param>
        /// <returns>本次同步完成的业务表名列表。</returns>
        public static List<string> InitializeTenantDatabase(
            ConnectionConfig tenantConfig,
            params Type[] entityTypes)
        {
            ArgumentNullException.ThrowIfNull(tenantConfig);

            // 若为文件型 SQLite 数据库，先确保父目录存在
            if (tenantConfig.DbType == DbType.Sqlite)
            {
                var sqlitePath = TenantConnectionStringBuilder.TryExtractSqliteFilePath(tenantConfig.ConnectionString);
                if (!string.IsNullOrWhiteSpace(sqlitePath))
                {
                    var dir = Path.GetDirectoryName(sqlitePath);
                    if (!string.IsNullOrWhiteSpace(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }
                }
            }

            using var db = new SqlSugarClient(tenantConfig);
            db.DbMaintenance.CreateDatabase();

            // 确保目标数据库实际可连通（对 SQLite 无业务表时同时触发物理文件创建）
            if (!db.Ado.IsValidConnection())
            {
                throw new InvalidOperationException($"无法连接到新建的账套数据库 '{tenantConfig.ConfigId}'。");
            }

            if (entityTypes.Length > 0)
            {
                db.CodeFirst.InitTables(entityTypes);
            }

            return entityTypes
                .Select(GetTableName)
                .ToList();
        }

        /// <summary>
        /// 创建当前请求使用的 <see cref="ISqlSugarClient"/>，并为每个连接挂载审计字段自动填充、SQL 日志和异常日志拦截器。
        /// </summary>
        /// <param name="serviceProvider">当前请求作用域内的服务提供器。</param>
        /// <returns>已完成多库连接装配与 AOP 拦截器挂载的 <see cref="ISqlSugarClient"/> 实例。</returns>
        private static ISqlSugarClient CreateClient(IServiceProvider serviceProvider)
        {
            // 1. 读取热更新配置、当前请求账套上下文、当前登录用户（可选）及专用日志记录器
            // 使用 IOptionsMonitor 可以读取配置热更新后的最新值。
            var options = serviceProvider
                .GetRequiredService<IOptionsMonitor<SqlSugarOptions>>()
                .CurrentValue;
            // 账套上下文由 TenantContextMiddleware 在进入控制器前写入。
            var tenantContext = serviceProvider.GetRequiredService<ITenantContext>();
            var currentUser = serviceProvider.GetService<ICurrentUser>();
            var logger = serviceProvider
                .GetRequiredService<ILoggerFactory>()
                .CreateLogger("SqlSugar");

            // 2. 构造当前请求的连接列表（首项为默认业务库，同时始终包含数据中心库）
            var dataCenterConfig = options.BuildDataCenterConnectionConfig();
            List<ConnectionConfig> connectionConfigs;
            if (string.IsNullOrWhiteSpace(tenantContext.TenantId))
            {
                connectionConfigs = [dataCenterConfig];
            }
            else
            {
                var tenantProvider = serviceProvider.GetService<ITenantConnectionProvider>();
                if (tenantProvider is not null)
                {
                    var resolution = tenantProvider.Resolve(tenantContext.TenantId);
                    if (!resolution.IsFound)
                    {
                        throw new InvalidOperationException(
                            $"SqlSugar tenant '{tenantContext.TenantId}' is not configured.");
                    }

                    if (resolution.IsExpired)
                    {
                        throw new InvalidOperationException(
                            $"SqlSugar tenant '{tenantContext.TenantId}' has expired.");
                    }

                    if (!resolution.IsEnabled || resolution.ConnectionConfig is null)
                    {
                        throw new InvalidOperationException(
                            $"SqlSugar tenant '{tenantContext.TenantId}' is disabled.");
                    }

                    connectionConfigs = [resolution.ConnectionConfig, dataCenterConfig];
                }
                else
                {
                    connectionConfigs = options.BuildConnectionConfigs(tenantContext.TenantId);
                }
            }

            var client = new SqlSugarClient(connectionConfigs, db =>
            {
                // 3. 遍历当前客户端挂载的每一个连接，分别注册数据审计拦截、SQL 调试日志与异常日志钩子
                foreach (var config in connectionConfigs)
                {
                    var configId = config.ConfigId;
                    var connection = db.GetConnection(configId);

                    // 统一审计字段自动填充：新增时补齐 CreateBy/CreateTime（不覆盖业务已显式指定的值），更新时刷新 UpdateBy/UpdateTime
                    connection.Aop.DataExecuting = (oldValue, entityInfo) =>
                    {
                        var operatorId = currentUser?.UserId;
                        if (entityInfo.OperationType == DataFilterType.InsertByObject)
                        {
                            if (entityInfo.PropertyName == "CreateBy" && oldValue is null && operatorId.HasValue)
                            {
                                entityInfo.SetValue(operatorId.Value);
                            }
                            else if (entityInfo.PropertyName == "CreateTime" &&
                                     (oldValue is null || (oldValue is DateTime dt && dt == default)))
                            {
                                entityInfo.SetValue(DateTime.Now);
                            }
                        }
                        else if (entityInfo.OperationType == DataFilterType.UpdateByObject)
                        {
                            if (entityInfo.PropertyName == "UpdateBy" && operatorId.HasValue)
                            {
                                entityInfo.SetValue(operatorId.Value);
                            }
                            else if (entityInfo.PropertyName == "UpdateTime")
                            {
                                entityInfo.SetValue(DateTime.Now);
                            }
                        }
                    };

                    // 仅在配置开启 EnableSqlLog 时记录执行 SQL（Debug 级别），避免生产环境产生过多日志与敏感参数泄漏风险
                    if (options.EnableSqlLog)
                    {
                        connection.Aop.OnLogExecuting = (sql, _) =>
                            logger.LogDebug(
                                "SqlSugar [{ConfigId}] executing: {Sql}",
                                configId,
                                sql);
                    }

                    // 记录数据库执行期异常及所属连接标识，便于多租户场景快速定位故障库
                    connection.Aop.OnError = exception =>
                        logger.LogError(
                            exception,
                            "SqlSugar [{ConfigId}] executed with an error.",
                            configId);
                }
            });

            return client;
        }

        /// <summary>
        /// 校验每个账套都必须配置非空的租户 ID 和连接字符串。
        /// </summary>
        /// <param name="options">待校验的 SqlSugar 配置项。</param>
        /// <returns>全部账套配置合法时返回 <see langword="true"/>，否则返回 <see langword="false"/>。</returns>
        private static bool AreTenantsValid(SqlSugarOptions options)
        {
            return options.Tenants is not null && options.Tenants.All(tenant =>
                !string.IsNullOrWhiteSpace(tenant.TenantId) &&
                !string.IsNullOrWhiteSpace(tenant.ConnectionString));
        }

        /// <summary>
        /// 校验账套 ID 不重复（忽略首尾空白与大小写），避免运行时选错连接。
        /// </summary>
        /// <param name="options">待校验的 SqlSugar 配置项。</param>
        /// <returns>不存在重复账套 ID 时返回 <see langword="true"/>，否则返回 <see langword="false"/>。</returns>
        private static bool HaveUniqueTenantIds(SqlSugarOptions options)
        {
            return options.Tenants is not null && options.Tenants
                .Select(tenant => tenant.TenantId.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Count() == options.Tenants.Count;
        }

        /// <summary>
        /// 校验账套 ID 不与数据中心保留标识 <see cref="DataCenterConfigId"/> 冲突。
        /// </summary>
        /// <param name="options">待校验的 SqlSugar 配置项。</param>
        /// <returns>无保留字冲突时返回 <see langword="true"/>，否则返回 <see langword="false"/>。</returns>
        private static bool HasNoReservedTenantId(SqlSugarOptions options)
        {
            return options.Tenants is null || options.Tenants.All(tenant =>
                !string.Equals(tenant.TenantId.Trim(), DataCenterConfigId, StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>
    /// 对应 appsettings.json 中的 SqlSugar 配置节点。
    /// </summary>
    public sealed class SqlSugarOptions
    {
        /// <summary>
        /// 配置节点名称。
        /// </summary>
        public const string SectionName = "SqlSugar";

        /// <summary>
        /// 默认数据库类型；租户未单独指定时使用。
        /// </summary>
        public DbType DbType { get; set; } = DbType.SqlServer;

        /// <summary>
        /// 默认数据库连接字符串；未指定租户时使用。
        /// </summary>
        public string ConnectionString { get; set; } = string.Empty;

        /// <summary>
        /// 雪花算法工作节点 ID（范围 0~31），多实例集群部署时需为每个节点分配不同值。
        /// </summary>
        public int SnowflakeWorkerId { get; set; } = 1;

        /// <summary>
        /// 是否在操作完成后自动关闭数据库连接。
        /// </summary>
        public bool IsAutoCloseConnection { get; set; } = true;

        /// <summary>
        /// 是否输出 SqlSugar 执行的 SQL；建议只在开发环境开启。
        /// </summary>
        public bool EnableSqlLog { get; set; }

        /// <summary>
        /// 租户请求头名称，在请求未携带认证 Claim 时作为回退方案。
        /// </summary>
        public string TenantHeaderName { get; set; } = "X-Tenant-Id";

        /// <summary>
        /// 存放租户 ID 的 Claim 名称；优先于请求头读取。
        /// </summary>
        public string? TenantClaimType { get; set; } = "tenant_id";

        /// <summary>
        /// 自定义账套数据库密码的 AES-256-GCM 加密主密钥（生产环境务必通过环境变量或密钥托管服务覆盖）。
        /// </summary>
        public string? CredentialEncryptionKey { get; set; }

        /// <summary>
        /// 已配置的租户连接列表。
        /// </summary>
        public List<TenantConnectionOptions> Tenants { get; set; } = [];

        /// <summary>
        /// 按租户 ID 查找连接配置，忽略大小写。
        /// </summary>
        /// <param name="tenantId">租户 ID。</param>
        /// <returns>找到时返回租户配置，否则返回 null。</returns>
        public TenantConnectionOptions? FindTenant(string? tenantId)
        {
            if (string.IsNullOrWhiteSpace(tenantId))
            {
                return null;
            }

            return Tenants?.FirstOrDefault(tenant =>
                string.Equals(
                    tenant.TenantId,
                    tenantId.Trim(),
                    StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// 判断租户 ID 是否已在配置中注册。
        /// </summary>
        /// <param name="tenantId">待检查的租户（账套）唯一标识。</param>
        /// <returns>若已在 <see cref="Tenants"/> 中配置则返回 <see langword="true"/>，否则返回 <see langword="false"/>。</returns>
        public bool IsKnownTenant(string tenantId)
        {
            return FindTenant(tenantId) is not null;
        }
    }

    /// <summary>
    /// 单个租户的数据库连接配置。
    /// </summary>
    public sealed class TenantConnectionOptions
    {
        /// <summary>
        /// 租户唯一标识。
        /// </summary>
        public string TenantId { get; set; } = string.Empty;

        /// <summary>
        /// 租户（账套）展示名称；为空时默认使用 <see cref="TenantId"/>。
        /// </summary>
        public string? TenantName { get; set; }

        /// <summary>
        /// 租户使用的数据库类型；为空时继承全局 DbType。
        /// </summary>
        public DbType? DbType { get; set; }

        /// <summary>
        /// 租户独立数据库的连接字符串。
        /// </summary>
        public string ConnectionString { get; set; } = string.Empty;
    }
}
