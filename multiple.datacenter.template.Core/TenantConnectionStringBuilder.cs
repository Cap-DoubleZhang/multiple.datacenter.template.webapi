using SqlSugar;
using System.Data.Common;
using System.Text.RegularExpressions;
using multiple.datacenter.template.Common.Tenancy;

namespace multiple.datacenter.template.Core
{
    /// <summary>
    /// 账套目标数据库连接参数模型（用于构造同服默认连接或跨服自定义服务器连接）。
    /// </summary>
    public sealed class TenantDatabaseTarget
    {
        /// <summary>
        /// 账套独立数据库名称。
        /// </summary>
        public required string DatabaseName { get; init; }

        /// <summary>
        /// 是否使用其他自定义数据库服务器（<c>false</c>-沿用数据中心服务器，<c>true</c>-使用指定服务器与独立账号密码）。
        /// </summary>
        public bool UseCustomServer { get; init; }

        /// <summary>
        /// 自定义服务器的数据库类型；为空时继承数据中心配置 <see cref="SqlSugarOptions.DbType"/>。
        /// </summary>
        public DbType? DbType { get; init; }

        /// <summary>
        /// 自定义数据库服务器地址（IP、主机名、SQL Server 实例名或 SQLite 目录路径）。
        /// </summary>
        public string? DbServer { get; init; }

        /// <summary>
        /// 自定义数据库服务器端口（为空时使用对应数据库的默认端口）。
        /// </summary>
        public int? DbPort { get; init; }

        /// <summary>
        /// 自定义数据库登录账号。
        /// </summary>
        public string? DbUserName { get; init; }

        /// <summary>
        /// 自定义数据库登录密码（仅在内存中用于建连，禁止明文落库或对外返回）。
        /// </summary>
        public string? DbPassword { get; init; }
    }

    /// <summary>
    /// 账套数据库连接字符串构造与标识校验器。
    /// 支持沿用数据中心默认服务器自动派生连接串，也支持指向其他独立数据库服务器并注入独立数据库账号密码。
    /// </summary>
    public static class TenantConnectionStringBuilder
    {
        /// <summary>
        /// 账套编码格式正则：必须以字母或数字开头，仅允许字母、数字、下划线与连字符，长度 1~64。
        /// </summary>
        private static readonly Regex TenantCodeRegex = new(
            "^[A-Za-z0-9][A-Za-z0-9_-]{0,63}$",
            RegexOptions.Compiled);

        /// <summary>
        /// 数据库名称格式正则：必须以字母、数字或下划线开头，仅允许字母、数字、下划线与连字符，长度 1~64，防止连接串注入与路径穿越。
        /// </summary>
        private static readonly Regex DatabaseNameRegex = new(
            "^[A-Za-z0-9_][A-Za-z0-9_-]{0,63}$",
            RegexOptions.Compiled);

        /// <summary>
        /// 覆盖自定义服务器连接参数时需要清除的全部同义键集合。
        /// </summary>
        private static readonly string[] CustomOverrideKeys =
        [
            "Data Source", "DataSource", "Server", "Address", "Addr", "Network Address", "Host", "Port",
            "Initial Catalog", "Database", "Schema",
            "User ID", "UserID", "UID", "User", "Username",
            "Password", "PWD", "Pass",
            "Integrated Security", "Trusted_Connection"
        ];

        /// <summary>
        /// 校验并规范化账套编码。
        /// </summary>
        /// <param name="tenantCode">原始账套编码。</param>
        /// <returns>裁剪首尾空白后的合法账套编码。</returns>
        /// <exception cref="ArgumentException">编码为空、格式不合法或命中数据中心保留标识时抛出。</exception>
        public static string ValidateAndNormalizeTenantCode(string? tenantCode)
        {
            var normalized = tenantCode?.Trim();
            if (string.IsNullOrWhiteSpace(normalized))
            {
                throw new ArgumentException("账套编码不能为空。", nameof(tenantCode));
            }

            if (string.Equals(normalized, TenancyConstants.DataCenterConfigId, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException(
                    $"账套编码不能使用系统保留标识 '{TenancyConstants.DataCenterConfigId}'。",
                    nameof(tenantCode));
            }

            if (!TenantCodeRegex.IsMatch(normalized))
            {
                throw new ArgumentException(
                    "账套编码仅支持字母、数字、下划线和连字符，必须以字母或数字开头，且长度不超过 64。",
                    nameof(tenantCode));
            }

            return normalized;
        }

        /// <summary>
        /// 解析可选的数据库类型名称；为空时继承数据中心默认数据库类型。
        /// </summary>
        /// <param name="dbTypeName">数据库类型名称（如 SqlServer / MySql / PostgreSQL / Sqlite）。</param>
        /// <param name="options">数据中心 SqlSugar 配置。</param>
        /// <returns>解析后的 <see cref="DbType"/> 枚举值。</returns>
        /// <exception cref="ArgumentException">提供的数据库类型名称无法识别时抛出。</exception>
        public static DbType ParseEffectiveDbType(string? dbTypeName, SqlSugarOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);

            if (string.IsNullOrWhiteSpace(dbTypeName))
            {
                return options.DbType;
            }

            var trimmed = dbTypeName.Trim();
            if (int.TryParse(trimmed, out _) ||
                !Enum.TryParse<DbType>(trimmed, ignoreCase: true, out var parsed) ||
                !Enum.IsDefined(typeof(DbType), parsed))
            {
                throw new ArgumentException(
                    $"不支持的数据库类型 '{trimmed}'，可选值示例：SqlServer、MySql、PostgreSQL、Sqlite、Oracle、Dm。",
                    nameof(dbTypeName));
            }

            return parsed;
        }

        /// <summary>
        /// 校验并规范化自定义数据库服务器地址。
        /// </summary>
        /// <param name="dbServer">自定义服务器地址（网络库为主机/IP/实例名，SQLite 为目录路径）。</param>
        /// <param name="effectiveDbType">生效的数据库类型。</param>
        /// <returns>规范化后的服务器地址。</returns>
        public static string ValidateAndNormalizeCustomServer(string? dbServer, DbType effectiveDbType)
        {
            var normalized = dbServer?.Trim();
            if (string.IsNullOrWhiteSpace(normalized))
            {
                throw new ArgumentException("选择其他数据库服务器时，服务器地址不能为空。", nameof(dbServer));
            }

            if (normalized.Length > 256)
            {
                throw new ArgumentException("数据库服务器地址长度不能超过 256。", nameof(dbServer));
            }

            if (ContainsControlOrDelimiter(normalized, allowQuotesAndEquals: effectiveDbType == DbType.Sqlite))
            {
                throw new ArgumentException("数据库服务器地址包含非法字符。", nameof(dbServer));
            }

            if (effectiveDbType == DbType.Sqlite)
            {
                if (normalized.IndexOfAny(Path.GetInvalidPathChars()) >= 0 ||
                    string.Equals(normalized, ":memory:", StringComparison.OrdinalIgnoreCase))
                {
                    throw new ArgumentException("SQLite 自定义服务器路径格式不合法，请填写有效目录路径。", nameof(dbServer));
                }
            }

            return normalized;
        }

        /// <summary>
        /// 校验自定义数据库端口号。
        /// </summary>
        /// <param name="dbPort">数据库端口号（可选）。</param>
        /// <param name="effectiveDbType">生效的数据库类型。</param>
        public static void ValidateCustomPort(int? dbPort, DbType effectiveDbType)
        {
            if (!dbPort.HasValue)
            {
                return;
            }

            if (effectiveDbType == DbType.Sqlite)
            {
                throw new ArgumentException("SQLite 文件型数据库不支持配置端口号。", nameof(dbPort));
            }

            if (dbPort.Value is < 1 or > 65535)
            {
                throw new ArgumentException("数据库端口号必须在 1 到 65535 之间。", nameof(dbPort));
            }
        }

        /// <summary>
        /// 校验并规范化自定义数据库登录账号。
        /// </summary>
        /// <param name="dbUserName">数据库登录账号。</param>
        /// <param name="effectiveDbType">生效的数据库类型。</param>
        /// <returns>规范化后的账号；SQLite 未填写时返回 <c>null</c>。</returns>
        public static string? ValidateAndNormalizeCustomUserName(string? dbUserName, DbType effectiveDbType)
        {
            var normalized = dbUserName?.Trim();
            if (string.IsNullOrWhiteSpace(normalized))
            {
                if (effectiveDbType == DbType.Sqlite)
                {
                    return null;
                }

                throw new ArgumentException("选择其他数据库服务器时，数据库账号不能为空。", nameof(dbUserName));
            }

            if (normalized.Length > 128)
            {
                throw new ArgumentException("数据库账号长度不能超过 128。", nameof(dbUserName));
            }

            if (ContainsControlChars(normalized))
            {
                throw new ArgumentException("数据库账号包含非法控制字符。", nameof(dbUserName));
            }

            return normalized;
        }

        /// <summary>
        /// 校验自定义数据库登录密码。
        /// </summary>
        /// <param name="dbPassword">数据库登录密码明文。</param>
        /// <param name="effectiveDbType">生效的数据库类型。</param>
        /// <param name="isRequired">对于网络型数据库是否强制要求非空（新增时为 <c>true</c>，修改留空沿用旧密文时为 <c>false</c>）。</param>
        public static void ValidateCustomPassword(string? dbPassword, DbType effectiveDbType, bool isRequired)
        {
            if (string.IsNullOrEmpty(dbPassword))
            {
                if (isRequired && effectiveDbType != DbType.Sqlite)
                {
                    throw new ArgumentException("选择其他数据库服务器时，数据库密码不能为空。", nameof(dbPassword));
                }

                return;
            }

            if (dbPassword.Length > 256)
            {
                throw new ArgumentException("数据库密码长度不能超过 256。", nameof(dbPassword));
            }

            if (ContainsControlChars(dbPassword))
            {
                throw new ArgumentException("数据库密码包含非法控制字符。", nameof(dbPassword));
            }
        }

        /// <summary>
        /// 校验并规范化账套数据库名称，并确保在同服场景下不与数据中心数据库同名。
        /// </summary>
        /// <param name="databaseName">原始数据库名称。</param>
        /// <param name="options">数据中心 SqlSugar 配置。</param>
        /// <returns>裁剪首尾空白后的合法数据库名称。</returns>
        /// <exception cref="ArgumentException">数据库名为空、包含非法字符或与数据中心库同名时抛出。</exception>
        public static string ValidateAndNormalizeDatabaseName(string? databaseName, SqlSugarOptions options)
        {
            return ValidateAndNormalizeDatabaseName(databaseName, options, isSameServerAsDataCenter: true);
        }

        /// <summary>
        /// 校验并规范化账套数据库名称，按目标是否与数据中心同服决定是否拦截与数据中心库同名。
        /// </summary>
        /// <param name="databaseName">原始数据库名称。</param>
        /// <param name="options">数据中心 SqlSugar 配置。</param>
        /// <param name="isSameServerAsDataCenter">目标账套是否部署在与数据中心相同的数据库服务器上。</param>
        /// <returns>裁剪首尾空白后的合法数据库名称。</returns>
        /// <exception cref="ArgumentException">数据库名为空、包含非法字符或同服场景下与数据中心库同名时抛出。</exception>
        public static string ValidateAndNormalizeDatabaseName(
            string? databaseName,
            SqlSugarOptions options,
            bool isSameServerAsDataCenter)
        {
            ArgumentNullException.ThrowIfNull(options);

            var normalized = databaseName?.Trim();
            if (string.IsNullOrWhiteSpace(normalized))
            {
                throw new ArgumentException("账套数据库名不能为空。", nameof(databaseName));
            }

            if (!DatabaseNameRegex.IsMatch(normalized))
            {
                throw new ArgumentException(
                    "账套数据库名仅支持字母、数字、下划线和连字符，必须以字母、数字或下划线开头，且长度不超过 64。",
                    nameof(databaseName));
            }

            if (isSameServerAsDataCenter)
            {
                var dataCenterDbName = ExtractDataCenterDatabaseName(options);
                if (!string.IsNullOrWhiteSpace(dataCenterDbName) &&
                    string.Equals(normalized, dataCenterDbName, StringComparison.OrdinalIgnoreCase))
                {
                    throw new ArgumentException(
                        $"账套数据库名 '{normalized}' 不能与数据中心数据库同名。",
                        nameof(databaseName));
                }
            }

            return normalized;
        }

        /// <summary>
        /// 生成数据中心服务器规范化端点键（用于跨账套数据库名冲突判定与同服判定）。
        /// </summary>
        /// <param name="options">数据中心 SqlSugar 配置。</param>
        /// <returns>规范化端点键（如 <c>sqlserver|127.0.0.1:1433</c> 或 <c>sqlite|c:\data</c>）。</returns>
        public static string BuildDataCenterServerEndpointKey(SqlSugarOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);

            if (string.IsNullOrWhiteSpace(options.ConnectionString))
            {
                return $"{options.DbType.ToString().ToLowerInvariant()}|default";
            }

            try
            {
                var builder = new DbConnectionStringBuilder
                {
                    ConnectionString = options.ConnectionString.Trim()
                };

                if (options.DbType == DbType.Sqlite)
                {
                    var source = GetFirstStringValue(builder, "Data Source", "DataSource", "Filename")?.Trim();
                    if (string.IsNullOrWhiteSpace(source) ||
                        string.Equals(source, ":memory:", StringComparison.OrdinalIgnoreCase))
                    {
                        return "sqlite|:memory:";
                    }

                    var dir = Path.GetDirectoryName(source);
                    return NormalizeSqliteEndpointKey(string.IsNullOrWhiteSpace(dir) ? "." : dir);
                }

                var server = GetFirstStringValue(
                    builder,
                    "Data Source",
                    "DataSource",
                    "Server",
                    "Host",
                    "Address",
                    "Addr",
                    "Network Address")?.Trim() ?? string.Empty;

                var portText = GetFirstStringValue(builder, "Port")?.Trim();
                int? port = int.TryParse(portText, out var parsedPort) ? parsedPort : null;

                return NormalizeNetworkEndpointKey(options.DbType, server, port);
            }
            catch
            {
                return $"{options.DbType.ToString().ToLowerInvariant()}|default";
            }
        }

        /// <summary>
        /// 生成目标账套服务器的规范化端点键；沿用默认服务器时返回数据中心端点键。
        /// </summary>
        /// <param name="options">数据中心 SqlSugar 配置。</param>
        /// <param name="useCustomServer">是否使用自定义服务器。</param>
        /// <param name="customDbType">自定义数据库类型（可空）。</param>
        /// <param name="dbServer">自定义服务器地址。</param>
        /// <param name="dbPort">自定义服务器端口。</param>
        /// <returns>规范化端点键。</returns>
        public static string BuildServerEndpointKey(
            SqlSugarOptions options,
            bool useCustomServer,
            DbType? customDbType,
            string? dbServer,
            int? dbPort)
        {
            ArgumentNullException.ThrowIfNull(options);

            if (!useCustomServer)
            {
                return BuildDataCenterServerEndpointKey(options);
            }

            var effectiveDbType = customDbType ?? options.DbType;
            var normalizedServer = dbServer?.Trim() ?? string.Empty;
            if (effectiveDbType == DbType.Sqlite)
            {
                return NormalizeSqliteEndpointKey(normalizedServer);
            }

            return NormalizeNetworkEndpointKey(effectiveDbType, normalizedServer, dbPort);
        }

        /// <summary>
        /// 判断目标账套是否与数据中心位于同一数据库服务器（含 SQLite 同目录）。
        /// </summary>
        public static bool IsSameServerAsDataCenter(
            SqlSugarOptions options,
            bool useCustomServer,
            DbType? customDbType,
            string? dbServer,
            int? dbPort)
        {
            if (!useCustomServer)
            {
                return true;
            }

            var dataCenterKey = BuildDataCenterServerEndpointKey(options);
            var targetKey = BuildServerEndpointKey(options, useCustomServer: true, customDbType, dbServer, dbPort);
            return string.Equals(dataCenterKey, targetKey, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 基于数据中心服务器配置与账套数据库名自动生成目标账套的连接字符串（默认同服模式）。
        /// </summary>
        /// <param name="options">数据中心 SqlSugar 配置。</param>
        /// <param name="databaseName">目标账套数据库名称。</param>
        /// <returns>指向目标账套独立数据库的完整连接字符串。</returns>
        public static string BuildConnectionString(SqlSugarOptions options, string databaseName)
        {
            return BuildConnectionString(
                options,
                new TenantDatabaseTarget
                {
                    DatabaseName = databaseName,
                    UseCustomServer = false
                });
        }

        /// <summary>
        /// 基于数据中心配置与目标账套服务器参数生成完整数据库连接字符串（支持默认同服与自定义其他服务器）。
        /// </summary>
        /// <param name="options">数据中心 SqlSugar 配置。</param>
        /// <param name="target">目标账套数据库与服务器配置。</param>
        /// <returns>指向目标账套独立数据库的完整连接字符串。</returns>
        public static string BuildConnectionString(SqlSugarOptions options, TenantDatabaseTarget target)
        {
            ArgumentNullException.ThrowIfNull(options);
            ArgumentNullException.ThrowIfNull(target);

            if (!target.UseCustomServer)
            {
                return BuildDefaultServerConnectionString(options, target.DatabaseName);
            }

            var effectiveDbType = target.DbType ?? options.DbType;
            var normalizedServer = ValidateAndNormalizeCustomServer(target.DbServer, effectiveDbType);
            ValidateCustomPort(target.DbPort, effectiveDbType);
            var normalizedUser = ValidateAndNormalizeCustomUserName(target.DbUserName, effectiveDbType);
            ValidateCustomPassword(target.DbPassword, effectiveDbType, isRequired: true);

            var sameAsDataCenter = IsSameServerAsDataCenter(
                options,
                useCustomServer: true,
                effectiveDbType,
                normalizedServer,
                target.DbPort);
            var normalizedDbName = ValidateAndNormalizeDatabaseName(
                target.DatabaseName,
                options,
                isSameServerAsDataCenter: sameAsDataCenter);

            return BuildCustomServerConnectionStringInternal(
                options,
                effectiveDbType,
                normalizedServer,
                target.DbPort,
                normalizedUser,
                target.DbPassword,
                normalizedDbName);
        }

        /// <summary>
        /// 基于数据中心服务器配置、账套编码与数据库名构造 SqlSugar 连接配置对象（默认同服模式）。
        /// </summary>
        /// <param name="options">数据中心 SqlSugar 配置。</param>
        /// <param name="tenantCode">账套唯一编码（用作 <see cref="ConnectionConfig.ConfigId"/>）。</param>
        /// <param name="databaseName">账套独立数据库名。</param>
        /// <returns>可直接供 <see cref="SqlSugarClient"/> 使用的账套连接配置。</returns>
        public static ConnectionConfig BuildTenantConnectionConfig(
            SqlSugarOptions options,
            string tenantCode,
            string databaseName)
        {
            return BuildTenantConnectionConfig(
                options,
                tenantCode,
                new TenantDatabaseTarget
                {
                    DatabaseName = databaseName,
                    UseCustomServer = false
                });
        }

        /// <summary>
        /// 基于数据中心配置、账套编码与目标服务器参数构造 SqlSugar 连接配置对象（支持跨服与自定义账号密码）。
        /// </summary>
        /// <param name="options">数据中心 SqlSugar 配置。</param>
        /// <param name="tenantCode">账套唯一编码（用作 <see cref="ConnectionConfig.ConfigId"/>）。</param>
        /// <param name="target">目标账套数据库与服务器配置。</param>
        /// <returns>可直接供 <see cref="SqlSugarClient"/> 使用的账套连接配置。</returns>
        public static ConnectionConfig BuildTenantConnectionConfig(
            SqlSugarOptions options,
            string tenantCode,
            TenantDatabaseTarget target)
        {
            ArgumentNullException.ThrowIfNull(options);
            ArgumentNullException.ThrowIfNull(target);

            var normalizedCode = ValidateAndNormalizeTenantCode(tenantCode);
            var effectiveDbType = target.UseCustomServer ? (target.DbType ?? options.DbType) : options.DbType;
            var connectionString = BuildConnectionString(options, target);

            return new ConnectionConfig
            {
                ConfigId = normalizedCode,
                ConnectionString = connectionString,
                DbType = effectiveDbType,
                IsAutoCloseConnection = options.IsAutoCloseConnection
            };
        }

        /// <summary>
        /// 构造用于保存前服务器连通性探活的 SqlSugar 连接配置（网络数据库连接到系统库或服务器本身，避免因目标账套库尚未建库而误报失败）。
        /// </summary>
        /// <param name="options">数据中心 SqlSugar 配置。</param>
        /// <param name="target">待探测的目标服务器与认证参数。</param>
        /// <returns>可直接用于连通性探活的 <see cref="ConnectionConfig"/>。</returns>
        public static ConnectionConfig BuildServerProbeConnectionConfig(
            SqlSugarOptions options,
            TenantDatabaseTarget target)
        {
            ArgumentNullException.ThrowIfNull(options);
            ArgumentNullException.ThrowIfNull(target);

            var effectiveDbType = target.UseCustomServer ? (target.DbType ?? options.DbType) : options.DbType;
            string? probeDatabase = effectiveDbType switch
            {
                DbType.SqlServer => "master",
                DbType.PostgreSQL => "postgres",
                DbType.MySql or DbType.MySqlConnector => null,
                DbType.Sqlite => string.IsNullOrWhiteSpace(target.DatabaseName) ? "probe_placeholder" : target.DatabaseName.Trim(),
                _ => null
            };

            string connectionString;
            if (!target.UseCustomServer)
            {
                if (string.IsNullOrWhiteSpace(options.ConnectionString))
                {
                    throw new InvalidOperationException("数据中心数据库连接字符串未配置。");
                }

                if (effectiveDbType == DbType.Sqlite)
                {
                    var dbName = string.IsNullOrWhiteSpace(target.DatabaseName)
                        ? "probe_placeholder"
                        : ValidateAndNormalizeDatabaseName(target.DatabaseName, options, isSameServerAsDataCenter: true);
                    connectionString = BuildDefaultServerConnectionString(options, dbName);
                }
                else
                {
                    var builder = new DbConnectionStringBuilder
                    {
                        ConnectionString = options.ConnectionString.Trim()
                    };
                    ApplyDatabaseName(builder, effectiveDbType, probeDatabase);
                    connectionString = builder.ConnectionString;
                }
            }
            else
            {
                var normalizedServer = ValidateAndNormalizeCustomServer(target.DbServer, effectiveDbType);
                ValidateCustomPort(target.DbPort, effectiveDbType);
                var normalizedUser = ValidateAndNormalizeCustomUserName(target.DbUserName, effectiveDbType);
                ValidateCustomPassword(target.DbPassword, effectiveDbType, isRequired: true);

                if (effectiveDbType == DbType.Sqlite && !string.IsNullOrWhiteSpace(target.DatabaseName))
                {
                    var sameAsDc = IsSameServerAsDataCenter(
                        options,
                        useCustomServer: true,
                        effectiveDbType,
                        normalizedServer,
                        target.DbPort);
                    probeDatabase = ValidateAndNormalizeDatabaseName(
                        target.DatabaseName,
                        options,
                        isSameServerAsDataCenter: sameAsDc);
                }

                connectionString = BuildCustomServerConnectionStringInternal(
                    options,
                    effectiveDbType,
                    normalizedServer,
                    target.DbPort,
                    normalizedUser,
                    target.DbPassword,
                    probeDatabase);
            }

            return new ConnectionConfig
            {
                ConfigId = "tenant_probe",
                ConnectionString = connectionString,
                DbType = effectiveDbType,
                IsAutoCloseConnection = options.IsAutoCloseConnection
            };
        }

        /// <summary>
        /// 从 SQLite 连接字符串中提取数据库文件路径；非文件模式（如 <c>:memory:</c>）返回 <c>null</c>。
        /// </summary>
        /// <param name="connectionString">SQLite 连接字符串。</param>
        /// <returns>数据库文件路径；无法提取或为内存库时返回 <c>null</c>。</returns>
        public static string? TryExtractSqliteFilePath(string? connectionString)
        {
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                return null;
            }

            try
            {
                var builder = new DbConnectionStringBuilder
                {
                    ConnectionString = connectionString.Trim()
                };
                var source = GetFirstStringValue(builder, "Data Source", "DataSource", "Filename")?.Trim();
                if (string.IsNullOrWhiteSpace(source) ||
                    string.Equals(source, ":memory:", StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }

                return source;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// 从数据中心连接字符串中提取数据中心库名（SQLite 返回去除扩展名后的文件名），用于防止同服账套库与数据中心库同名冲突。
        /// </summary>
        /// <param name="options">数据中心 SqlSugar 配置。</param>
        /// <returns>数据中心数据库名；无法解析时返回 <c>null</c>。</returns>
        public static string? ExtractDataCenterDatabaseName(SqlSugarOptions options)
        {
            if (string.IsNullOrWhiteSpace(options.ConnectionString))
            {
                return null;
            }

            try
            {
                var builder = new DbConnectionStringBuilder
                {
                    ConnectionString = options.ConnectionString.Trim()
                };

                if (options.DbType == DbType.Sqlite)
                {
                    var source = GetFirstStringValue(builder, "Data Source", "DataSource", "Filename")?.Trim();
                    if (string.IsNullOrWhiteSpace(source) ||
                        string.Equals(source, ":memory:", StringComparison.OrdinalIgnoreCase))
                    {
                        return null;
                    }

                    return Path.GetFileNameWithoutExtension(source);
                }

                return GetFirstStringValue(builder, "Initial Catalog", "Database", "Schema")?.Trim();
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// 构造默认同服模式下的连接字符串（复用数据中心服务器地址、端口与账号密码，仅替换目标数据库名）。
        /// </summary>
        private static string BuildDefaultServerConnectionString(SqlSugarOptions options, string databaseName)
        {
            if (string.IsNullOrWhiteSpace(options.ConnectionString))
            {
                throw new InvalidOperationException("数据中心数据库连接字符串未配置。");
            }

            var normalizedDbName = ValidateAndNormalizeDatabaseName(
                databaseName,
                options,
                isSameServerAsDataCenter: true);
            var builder = new DbConnectionStringBuilder
            {
                ConnectionString = options.ConnectionString.Trim()
            };

            switch (options.DbType)
            {
                case DbType.Sqlite:
                {
                    var currentSource = GetFirstStringValue(builder, "Data Source", "DataSource", "Filename");
                    RemoveKeys(builder, "Data Source", "DataSource", "Filename");

                    string targetPath;
                    if (!string.IsNullOrWhiteSpace(currentSource) &&
                        !string.Equals(currentSource.Trim(), ":memory:", StringComparison.OrdinalIgnoreCase))
                    {
                        var dir = Path.GetDirectoryName(currentSource.Trim());
                        targetPath = !string.IsNullOrWhiteSpace(dir)
                            ? Path.Combine(dir, $"{normalizedDbName}.db")
                            : $"{normalizedDbName}.db";
                    }
                    else
                    {
                        targetPath = $"{normalizedDbName}.db";
                    }

                    builder["Data Source"] = targetPath;
                    break;
                }
                default:
                {
                    ApplyDatabaseName(builder, options.DbType, normalizedDbName);
                    break;
                }
            }

            return builder.ConnectionString;
        }

        /// <summary>
        /// 构造自定义其他服务器模式下的连接字符串。
        /// </summary>
        private static string BuildCustomServerConnectionStringInternal(
            SqlSugarOptions options,
            DbType effectiveDbType,
            string normalizedServer,
            int? dbPort,
            string? normalizedUser,
            string? dbPassword,
            string? databaseName)
        {
            if (effectiveDbType == DbType.Sqlite)
            {
                var builder = options.DbType == DbType.Sqlite && !string.IsNullOrWhiteSpace(options.ConnectionString)
                    ? new DbConnectionStringBuilder { ConnectionString = options.ConnectionString.Trim() }
                    : new DbConnectionStringBuilder();

                RemoveKeys(builder, "Data Source", "DataSource", "Filename");
                var fileName = $"{databaseName ?? "tenant"}.db";
                builder["Data Source"] = Path.Combine(normalizedServer, fileName);
                return builder.ConnectionString;
            }

            // 同数据库引擎时继承数据中心连接串的附加驱动参数（如 Encrypt / TrustServerCertificate / MultipleActiveResultSets），
            // 并彻底剥离原服务器、端口、库名与认证信息；跨引擎时创建干净的连接串模板并补充安全默认参数。
            DbConnectionStringBuilder connBuilder;
            if (effectiveDbType == options.DbType && !string.IsNullOrWhiteSpace(options.ConnectionString))
            {
                connBuilder = new DbConnectionStringBuilder
                {
                    ConnectionString = options.ConnectionString.Trim()
                };
                RemoveKeys(connBuilder, CustomOverrideKeys);
            }
            else
            {
                connBuilder = new DbConnectionStringBuilder();
                switch (effectiveDbType)
                {
                    case DbType.SqlServer:
                        connBuilder["MultipleActiveResultSets"] = true;
                        connBuilder["Encrypt"] = true;
                        connBuilder["TrustServerCertificate"] = true;
                        break;
                    case DbType.MySql:
                    case DbType.MySqlConnector:
                        connBuilder["CharSet"] = "utf8mb4";
                        break;
                }
            }

            switch (effectiveDbType)
            {
                case DbType.SqlServer:
                {
                    connBuilder["Data Source"] = dbPort.HasValue && !normalizedServer.Contains(',')
                        ? $"{normalizedServer},{dbPort.Value}"
                        : normalizedServer;
                    ApplyDatabaseName(connBuilder, effectiveDbType, databaseName);
                    connBuilder["User ID"] = normalizedUser!;
                    connBuilder["Password"] = dbPassword!;
                    break;
                }
                case DbType.MySql:
                case DbType.MySqlConnector:
                {
                    connBuilder["Server"] = normalizedServer;
                    if (dbPort.HasValue)
                    {
                        connBuilder["Port"] = dbPort.Value;
                    }

                    ApplyDatabaseName(connBuilder, effectiveDbType, databaseName);
                    connBuilder["Uid"] = normalizedUser!;
                    connBuilder["Pwd"] = dbPassword!;
                    break;
                }
                case DbType.PostgreSQL:
                {
                    connBuilder["Host"] = normalizedServer;
                    if (dbPort.HasValue)
                    {
                        connBuilder["Port"] = dbPort.Value;
                    }

                    ApplyDatabaseName(connBuilder, effectiveDbType, databaseName);
                    connBuilder["Username"] = normalizedUser!;
                    connBuilder["Password"] = dbPassword!;
                    break;
                }
                default:
                {
                    connBuilder["Server"] = normalizedServer;
                    if (dbPort.HasValue)
                    {
                        connBuilder["Port"] = dbPort.Value;
                    }

                    ApplyDatabaseName(connBuilder, effectiveDbType, databaseName);
                    connBuilder["User ID"] = normalizedUser!;
                    connBuilder["Password"] = dbPassword!;
                    break;
                }
            }

            return connBuilder.ConnectionString;
        }

        /// <summary>
        /// 按数据库类型写入或清除连接字符串中的数据库名键。
        /// </summary>
        private static void ApplyDatabaseName(DbConnectionStringBuilder builder, DbType dbType, string? databaseName)
        {
            RemoveKeys(builder, "Initial Catalog", "Database");
            if (string.IsNullOrWhiteSpace(databaseName))
            {
                return;
            }

            if (dbType == DbType.SqlServer)
            {
                builder["Initial Catalog"] = databaseName;
            }
            else
            {
                builder["Database"] = databaseName;
            }
        }

        /// <summary>
        /// 规范化 SQLite 目录端点键。
        /// </summary>
        private static string NormalizeSqliteEndpointKey(string directoryPath)
        {
            if (string.IsNullOrWhiteSpace(directoryPath))
            {
                return "sqlite|.";
            }

            try
            {
                var full = Path.GetFullPath(directoryPath.Trim())
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    .ToLowerInvariant();
                return $"sqlite|{full}";
            }
            catch
            {
                return $"sqlite|{directoryPath.Trim().ToLowerInvariant()}";
            }
        }

        /// <summary>
        /// 规范化网络型数据库服务器端点键（统一主机小写与默认端口表示，便于跨配置等价比较）。
        /// </summary>
        private static string NormalizeNetworkEndpointKey(DbType dbType, string server, int? port)
        {
            var host = server.Trim();
            var effectivePort = port;

            // 兼容 SQL Server "host,port" 写法
            if (dbType == DbType.SqlServer && !effectivePort.HasValue)
            {
                var commaIndex = host.LastIndexOf(',');
                if (commaIndex > 0 && int.TryParse(host[(commaIndex + 1)..].Trim(), out var embeddedPort))
                {
                    host = host[..commaIndex].Trim();
                    effectivePort = embeddedPort;
                }
            }

            // 仅对无命名实例（不含 '\'）的常规主机补齐对应引擎默认端口，使 "127.0.0.1" 与 "127.0.0.1:1433" 等价
            if (!effectivePort.HasValue && !host.Contains('\\'))
            {
                effectivePort = GetDefaultPort(dbType);
            }

            var typeKey = dbType.ToString().ToLowerInvariant();
            var hostKey = host.ToLowerInvariant();
            return effectivePort.HasValue
                ? $"{typeKey}|{hostKey}:{effectivePort.Value}"
                : $"{typeKey}|{hostKey}";
        }

        /// <summary>
        /// 获取常见关系型数据库的默认监听端口。
        /// </summary>
        private static int? GetDefaultPort(DbType dbType)
        {
            return dbType switch
            {
                DbType.SqlServer => 1433,
                DbType.MySql or DbType.MySqlConnector => 3306,
                DbType.PostgreSQL => 5432,
                DbType.Oracle => 1521,
                DbType.Dm => 5236,
                _ => null
            };
        }

        /// <summary>
        /// 检查字符串是否包含控制字符或连接串分隔符。
        /// </summary>
        private static bool ContainsControlOrDelimiter(string value, bool allowQuotesAndEquals)
        {
            foreach (var ch in value)
            {
                if (ch is ';' or '\r' or '\n' or '\0')
                {
                    return true;
                }

                if (!allowQuotesAndEquals && ch is '\'' or '"' or '=')
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 检查字符串是否包含换行符或空字符等控制字符。
        /// </summary>
        private static bool ContainsControlChars(string value)
        {
            foreach (var ch in value)
            {
                if (ch is '\r' or '\n' or '\0')
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 按候选键顺序提取连接字符串构建器中的首个非空字符串值。
        /// </summary>
        private static string? GetFirstStringValue(DbConnectionStringBuilder builder, params string[] keys)
        {
            foreach (var key in keys)
            {
                if (builder.TryGetValue(key, out var value) && value is not null)
                {
                    var text = Convert.ToString(value);
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        return text;
                    }
                }
            }

            return null;
        }

        /// <summary>
        /// 忽略大小写从连接字符串构建器中移除指定键集合，避免同义键冲突。
        /// </summary>
        private static void RemoveKeys(DbConnectionStringBuilder builder, params string[] keys)
        {
            foreach (var key in keys)
            {
                if (builder.ContainsKey(key))
                {
                    builder.Remove(key);
                }
            }
        }
    }
}
