using Mapster;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SqlSugar;
using System.Diagnostics;
using System.Linq.Expressions;
using multiple.datacenter.template.Core;
using multiple.datacenter.template.Domain;
using multiple.datacenter.template.Domain.SystemEntities;
using multiple.datacenter.template.Dto;
using multiple.datacenter.template.Dto.System;
using multiple.datacenter.template.IService.System;
using multiple.datacenter.template.Repository.System;

namespace multiple.datacenter.template.Service.System
{
    /// <summary>
    /// 系统账套服务实现（操作数据中心库中的 <c>Sys_Tenant</c> 表）。
    /// 支持账套的新建、条件查询、修改、启停、软删除、自动/手动建库与业务表同步以及连接连通性测试；
    /// 支持默认沿用数据中心服务器或指向其他独立数据库服务器（数据库密码采用 AES-256-GCM 加密落库），
    /// 变更后实时失效运行时多租户缓存。
    /// </summary>
    public class SysTenantService
        : BaseService<SysTenant, SysTenantSearchDto, SysTenantResultDto, SysTenantSaveDto>,
          ISysTenantService
    {
        /// <summary>
        /// 系统账套仓储。
        /// </summary>
        private readonly ISysTenantRepository _sysTenantRepository;

        /// <summary>
        /// SqlSugar 配置监视器，用于读取数据中心数据库类型、服务器连接串及凭证加密密钥。
        /// </summary>
        private readonly IOptionsMonitor<SqlSugarOptions> _sqlSugarOptions;

        /// <summary>
        /// 运行时账套连接提供器，用于在账套增删改启停后立即失效内存缓存。
        /// </summary>
        private readonly ITenantConnectionProvider _tenantConnectionProvider;

        /// <summary>
        /// 日志记录器。
        /// </summary>
        private readonly ILogger<SysTenantService> _logger;

        /// <summary>
        /// 初始化系统账套服务实例。
        /// </summary>
        /// <param name="sysTenantRepository">系统账套仓储。</param>
        /// <param name="sqlSugarOptions">SqlSugar 配置监视器。</param>
        /// <param name="tenantConnectionProvider">运行时账套连接提供器。</param>
        /// <param name="logger">日志记录器。</param>
        public SysTenantService(
            ISysTenantRepository sysTenantRepository,
            IOptionsMonitor<SqlSugarOptions> sqlSugarOptions,
            ITenantConnectionProvider tenantConnectionProvider,
            ILogger<SysTenantService> logger)
            : base(sysTenantRepository)
        {
            _sysTenantRepository = sysTenantRepository;
            _sqlSugarOptions = sqlSugarOptions;
            _tenantConnectionProvider = tenantConnectionProvider;
            _logger = logger;
        }

        /// <inheritdoc />
        public override IEnumerable<SysTenantResultDto> QueryList()
        {
            var list = base.QueryList().ToList();
            EnrichTenantMetadata(list);
            return list;
        }

        /// <inheritdoc />
        public override async Task<List<SysTenantResultDto>> QueryListAsync(
            CancellationToken cancellationToken = default)
        {
            var list = await base.QueryListAsync(cancellationToken);
            EnrichTenantMetadata(list);
            return list;
        }

        /// <inheritdoc />
        public override async Task<PagedResultDto<SysTenantResultDto>> QueryPageAsync(
            SysTenantSearchDto search,
            CancellationToken cancellationToken = default)
        {
            var page = await base.QueryPageAsync(search, cancellationToken);
            EnrichTenantMetadata(page.Items);
            return page;
        }

        /// <inheritdoc />
        public override async Task<SysTenantResultDto?> GetByIdAsync(
            long id,
            CancellationToken cancellationToken = default)
        {
            var dto = await base.GetByIdAsync(id, cancellationToken);
            if (dto is not null)
            {
                EnrichTenantMetadata([dto]);
            }

            return dto;
        }

        /// <summary>
        /// 新建账套：校验账套编码、目标服务器参数与同服数据库名唯一性，可选自动创建独立数据库并同步全部业务实体表，
        /// 持久化至数据中心 <c>Sys_Tenant</c> 表后立即刷新运行时账套路由缓存。
        /// </summary>
        /// <param name="input">新建账套入参 DTO。</param>
        /// <param name="cancellationToken">异步取消令牌。</param>
        /// <returns>新建完成后的账套详情 DTO。</returns>
        public override async Task<SysTenantResultDto> CreateAsync(
            SysTenantSaveDto input,
            CancellationToken cancellationToken = default)
        {
            // 1. 执行参数格式、服务器配置、保留字与唯一性前置校验
            await ValidateCreateAsync(input);

            var options = _sqlSugarOptions.CurrentValue;
            var entity = await MapToCreateEntityAsync(input);

            // 2. 若开启自动初始化，则在入库前先建库并同步业务实体表，避免建库失败留下孤儿账套记录
            if (input.AutoInitializeDatabase)
            {
                var target = BuildTargetFromEntity(entity, options);
                var tenantConfig = TenantConnectionStringBuilder.BuildTenantConnectionConfig(
                    options,
                    entity.TenantCode,
                    target);
                var businessEntityTypes = SqlSugarSetup.GetTenantBusinessEntityTypes(
                    typeof(EntityExtend).Assembly,
                    typeof(EntityExtend));

                SqlSugarSetup.InitializeTenantDatabase(tenantConfig, businessEntityTypes);
                entity.IsInitialized = true;
                entity.InitializedTime = DateTime.Now;
            }

            // 3. 写入数据中心 Sys_Tenant 表并立即失效运行时账套缓存
            await _sysTenantRepository.InsertAsync(entity, cancellationToken);
            _tenantConnectionProvider.InvalidateCache();

            var result = entity.Adapt<SysTenantResultDto>();
            EnrichTenantMetadata([result]);
            return result;
        }

        /// <summary>
        /// 更新账套信息并立即刷新运行时多租户缓存。
        /// </summary>
        /// <param name="id">账套主键 ID。</param>
        /// <param name="input">更新入参 DTO。</param>
        /// <param name="cancellationToken">异步取消令牌。</param>
        /// <returns>更新后的账套详情 DTO；记录不存在时返回 <c>null</c>。</returns>
        public override async Task<SysTenantResultDto?> UpdateAsync(
            long id,
            SysTenantSaveDto input,
            CancellationToken cancellationToken = default)
        {
            var updated = await base.UpdateAsync(id, input, cancellationToken);
            if (updated is null)
            {
                return null;
            }

            _tenantConnectionProvider.InvalidateCache();
            EnrichTenantMetadata([updated]);
            return updated;
        }

        /// <summary>
        /// 软删除单个账套元数据并立即失效运行时缓存（为防止数据误删，不自动删除物理数据库）。
        /// </summary>
        /// <param name="id">账套主键 ID。</param>
        /// <param name="cancellationToken">异步取消令牌。</param>
        /// <returns>删除成功返回 <c>true</c>，否则返回 <c>false</c>。</returns>
        public override async Task<bool> DeleteAsync(
            long id,
            CancellationToken cancellationToken = default)
        {
            var deleted = await base.DeleteAsync(id, cancellationToken);
            if (deleted)
            {
                _tenantConnectionProvider.InvalidateCache();
            }

            return deleted;
        }

        /// <summary>
        /// 批量软删除账套元数据并立即失效运行时缓存（不删除物理数据库）。
        /// </summary>
        /// <param name="ids">账套主键 ID 集合。</param>
        /// <param name="cancellationToken">异步取消令牌。</param>
        /// <returns>实际软删除的账套条数。</returns>
        public override async Task<int> DeleteBatchAsync(
            IEnumerable<long> ids,
            CancellationToken cancellationToken = default)
        {
            var deletedCount = await base.DeleteBatchAsync(ids, cancellationToken);
            if (deletedCount > 0)
            {
                _tenantConnectionProvider.InvalidateCache();
            }

            return deletedCount;
        }

        /// <inheritdoc />
        public async Task<SysTenantResultDto?> SetEnabledAsync(
            long id,
            bool isEnabled,
            CancellationToken cancellationToken = default)
        {
            var updated = await _sysTenantRepository.UpdateEnabledStatusAsync(id, isEnabled, cancellationToken);
            if (!updated)
            {
                return null;
            }

            _tenantConnectionProvider.InvalidateCache();
            return await GetByIdAsync(id, cancellationToken);
        }

        /// <inheritdoc />
        public async Task<int> SetEnabledBatchAsync(
            IEnumerable<long> ids,
            bool isEnabled,
            CancellationToken cancellationToken = default)
        {
            var idList = (ids ?? []).Distinct().ToList();
            if (idList.Count == 0)
            {
                return 0;
            }

            if (idList.Any(id => id <= 0))
            {
                throw new ArgumentException("账套 ID 必须为正整数。", nameof(ids));
            }

            var affected = await _sysTenantRepository.UpdateEnabledStatusBatchAsync(
                idList,
                isEnabled,
                cancellationToken);
            if (affected > 0)
            {
                _tenantConnectionProvider.InvalidateCache();
            }

            return affected;
        }

        /// <inheritdoc />
        public async Task<SysTenantInitResultDto?> InitializeDatabaseAsync(
            long id,
            CancellationToken cancellationToken = default)
        {
            var tenant = await _sysTenantRepository.GetByIdAsync(id, cancellationToken);
            if (tenant is null)
            {
                return null;
            }

            var options = _sqlSugarOptions.CurrentValue;
            var target = BuildTargetFromEntity(tenant, options);
            var tenantConfig = TenantConnectionStringBuilder.BuildTenantConnectionConfig(
                options,
                tenant.TenantCode,
                target);
            var businessEntityTypes = SqlSugarSetup.GetTenantBusinessEntityTypes(
                typeof(EntityExtend).Assembly,
                typeof(EntityExtend));

            var initializedTables = SqlSugarSetup.InitializeTenantDatabase(tenantConfig, businessEntityTypes);
            var initializedAt = DateTime.Now;

            await _sysTenantRepository.MarkInitializedAsync(id, initializedAt, cancellationToken);
            _tenantConnectionProvider.InvalidateCache();

            return new SysTenantInitResultDto
            {
                TenantId = tenant.Id,
                TenantCode = tenant.TenantCode,
                DatabaseName = tenant.DatabaseName,
                UseCustomServer = tenant.UseCustomServer,
                DbType = tenantConfig.DbType.ToString(),
                DbServer = tenant.UseCustomServer ? tenant.DbServer : null,
                DbPort = tenant.UseCustomServer ? tenant.DbPort : null,
                InitializedTables = initializedTables,
                InitializedAt = initializedAt
            };
        }

        /// <inheritdoc />
        public async Task<SysTenantConnectionTestResultDto?> TestConnectionAsync(
            long id,
            CancellationToken cancellationToken = default)
        {
            var tenant = await _sysTenantRepository.GetByIdAsync(id, cancellationToken);
            if (tenant is null)
            {
                return null;
            }

            var options = _sqlSugarOptions.CurrentValue;
            var target = BuildTargetFromEntity(tenant, options);
            var tenantConfig = TenantConnectionStringBuilder.BuildTenantConnectionConfig(
                options,
                tenant.TenantCode,
                target);

            var stopwatch = Stopwatch.StartNew();
            var connected = false;
            string message;

            try
            {
                // 对于文件型 SQLite，若物理库文件尚未创建，则直接返回未初始化提示，避免探活时意外生成空文件
                if (tenantConfig.DbType == DbType.Sqlite)
                {
                    var sqlitePath = TenantConnectionStringBuilder.TryExtractSqliteFilePath(
                        tenantConfig.ConnectionString);
                    if (!string.IsNullOrWhiteSpace(sqlitePath) && !File.Exists(sqlitePath))
                    {
                        stopwatch.Stop();
                        return new SysTenantConnectionTestResultDto
                        {
                            TenantId = tenant.Id,
                            TenantCode = tenant.TenantCode,
                            DatabaseName = tenant.DatabaseName,
                            UseCustomServer = tenant.UseCustomServer,
                            DbType = tenantConfig.DbType.ToString(),
                            DbServer = tenant.UseCustomServer ? tenant.DbServer : null,
                            DbPort = tenant.UseCustomServer ? tenant.DbPort : null,
                            Connected = false,
                            Message = "账套数据库尚未初始化创建，请先执行初始化操作。",
                            ElapsedMs = stopwatch.ElapsedMilliseconds
                        };
                    }
                }

                using var db = new SqlSugarClient(tenantConfig);
                connected = db.Ado.IsValidConnection();
                message = connected ? "账套数据库连接正常。" : "账套数据库连接不可用。";
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "测试账套数据库连接失败：TenantId={TenantId}, TenantCode={TenantCode}, DatabaseName={DatabaseName}, UseCustomServer={UseCustomServer}, DbServer={DbServer}",
                    tenant.Id,
                    tenant.TenantCode,
                    tenant.DatabaseName,
                    tenant.UseCustomServer,
                    tenant.DbServer);
                message = "账套数据库连接测试失败，请检查目标数据库服务器地址、账号密码或先执行初始化。";
            }
            finally
            {
                stopwatch.Stop();
            }

            return new SysTenantConnectionTestResultDto
            {
                TenantId = tenant.Id,
                TenantCode = tenant.TenantCode,
                DatabaseName = tenant.DatabaseName,
                UseCustomServer = tenant.UseCustomServer,
                DbType = tenantConfig.DbType.ToString(),
                DbServer = tenant.UseCustomServer ? tenant.DbServer : null,
                DbPort = tenant.UseCustomServer ? tenant.DbPort : null,
                Connected = connected,
                Message = message,
                ElapsedMs = stopwatch.ElapsedMilliseconds
            };
        }

        /// <inheritdoc />
        public async Task<SysTenantConnectionTestResultDto> TestConnectionAsync(
            SysTenantConnectionTestRequestDto input,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(input);

            var options = _sqlSugarOptions.CurrentValue;
            var plainPassword = input.DbPassword;

            // 编辑已有跨服账套时，若未重新填写密码且传入了 TenantId，则自动复用已加密保存的密码
            if (input.UseCustomServer && string.IsNullOrEmpty(plainPassword) && input.TenantId.HasValue)
            {
                var existing = await _sysTenantRepository.GetByIdAsync(input.TenantId.Value, cancellationToken);
                if (existing is not null &&
                    existing.UseCustomServer &&
                    !string.IsNullOrWhiteSpace(existing.DbPasswordEncrypted))
                {
                    plainPassword = TenantCredentialProtector.Unprotect(
                        existing.DbPasswordEncrypted,
                        options.CredentialEncryptionKey);
                }
            }

            DbType? customDbType = input.UseCustomServer
                ? TenantConnectionStringBuilder.ParseEffectiveDbType(input.DbType, options)
                : null;

            var target = new TenantDatabaseTarget
            {
                DatabaseName = input.DatabaseName?.Trim() ?? string.Empty,
                UseCustomServer = input.UseCustomServer,
                DbType = customDbType,
                DbServer = input.UseCustomServer ? input.DbServer : null,
                DbPort = input.UseCustomServer ? input.DbPort : null,
                DbUserName = input.UseCustomServer ? input.DbUserName : null,
                DbPassword = input.UseCustomServer ? plainPassword : null
            };

            var probeConfig = TenantConnectionStringBuilder.BuildServerProbeConnectionConfig(options, target);
            var stopwatch = Stopwatch.StartNew();
            var connected = false;
            string message;

            try
            {
                if (probeConfig.DbType == DbType.Sqlite)
                {
                    var sqlitePath = TenantConnectionStringBuilder.TryExtractSqliteFilePath(probeConfig.ConnectionString);
                    if (!string.IsNullOrWhiteSpace(sqlitePath) && File.Exists(sqlitePath))
                    {
                        using var db = new SqlSugarClient(probeConfig);
                        connected = db.Ado.IsValidConnection();
                        message = connected ? "SQLite 账套数据库连接正常。" : "SQLite 账套数据库连接不可用。";
                    }
                    else
                    {
                        var dir = string.IsNullOrWhiteSpace(sqlitePath) ? null : Path.GetDirectoryName(sqlitePath);
                        var fullDir = string.IsNullOrWhiteSpace(dir) ? AppContext.BaseDirectory : Path.GetFullPath(dir);
                        var root = Path.GetPathRoot(fullDir);
                        if (!string.IsNullOrWhiteSpace(root) && Directory.Exists(root))
                        {
                            connected = true;
                            message = "SQLite 目标目录可访问，保存并初始化时将自动创建账套数据库文件。";
                        }
                        else
                        {
                            connected = false;
                            message = "SQLite 目标目录所在路径不可访问，请检查目录路径配置。";
                        }
                    }
                }
                else
                {
                    using var db = new SqlSugarClient(probeConfig);
                    connected = db.Ado.IsValidConnection();
                    message = connected ? "目标数据库服务器连接成功，账号密码验证通过。" : "目标数据库服务器连接不可用。";
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "保存前探测目标数据库服务器失败：UseCustomServer={UseCustomServer}, DbType={DbType}, DbServer={DbServer}, DbPort={DbPort}",
                    input.UseCustomServer,
                    probeConfig.DbType,
                    input.DbServer,
                    input.DbPort);
                message = "目标数据库服务器连接失败，请检查服务器地址、端口、网络连通性及数据库账号密码。";
            }
            finally
            {
                stopwatch.Stop();
            }

            return new SysTenantConnectionTestResultDto
            {
                TenantId = input.TenantId ?? 0,
                TenantCode = string.Empty,
                DatabaseName = input.DatabaseName?.Trim() ?? string.Empty,
                UseCustomServer = input.UseCustomServer,
                DbType = probeConfig.DbType.ToString(),
                DbServer = input.UseCustomServer ? input.DbServer?.Trim() : null,
                DbPort = input.UseCustomServer ? input.DbPort : null,
                Connected = connected,
                Message = message,
                ElapsedMs = stopwatch.ElapsedMilliseconds
            };
        }

        /// <summary>
        /// 构造账套分页查询动态筛选表达式（支持关键字、账套编码、账套名称、数据库名、是否自定义服务器、启停状态与初始化状态）。
        /// </summary>
        protected override Expression<Func<SysTenant, bool>>? BuildQueryExpression(SysTenantSearchDto search)
        {
            var exp = Expressionable.Create<SysTenant>();

            if (!string.IsNullOrWhiteSpace(search.Keyword))
            {
                var keyword = search.Keyword.Trim();
                exp.And(t =>
                    t.TenantCode.Contains(keyword) ||
                    t.TenantName.Contains(keyword) ||
                    t.DatabaseName.Contains(keyword) ||
                    (t.DbServer != null && t.DbServer.Contains(keyword)) ||
                    (t.ContactName != null && t.ContactName.Contains(keyword)) ||
                    (t.ContactPhone != null && t.ContactPhone.Contains(keyword)));
            }

            if (!string.IsNullOrWhiteSpace(search.TenantCode))
            {
                var code = search.TenantCode.Trim();
                exp.And(t => t.TenantCode.Contains(code));
            }

            if (!string.IsNullOrWhiteSpace(search.TenantName))
            {
                var name = search.TenantName.Trim();
                exp.And(t => t.TenantName.Contains(name));
            }

            if (!string.IsNullOrWhiteSpace(search.DatabaseName))
            {
                var dbName = search.DatabaseName.Trim();
                exp.And(t => t.DatabaseName.Contains(dbName));
            }

            if (search.IsEnabled.HasValue)
            {
                exp.And(t => t.IsEnabled == search.IsEnabled.Value);
            }

            if (search.IsInitialized.HasValue)
            {
                exp.And(t => t.IsInitialized == search.IsInitialized.Value);
            }

            if (search.UseCustomServer.HasValue)
            {
                exp.And(t => t.UseCustomServer == search.UseCustomServer.Value);
            }

            return exp.ToExpression();
        }

        /// <summary>
        /// 新增账套前置校验：检查账套编码、名称、自定义服务器参数与同服数据库名唯一性（同时防范与静态配置及同服数据中心库名冲突）。
        /// </summary>
        protected override async Task ValidateCreateAsync(SysTenantSaveDto input)
        {
            var options = _sqlSugarOptions.CurrentValue;
            var tenantCode = TenantConnectionStringBuilder.ValidateAndNormalizeTenantCode(input.TenantCode);
            var tenantName = input.TenantName?.Trim();
            if (string.IsNullOrWhiteSpace(tenantName))
            {
                throw new ArgumentException("账套名称不能为空。", nameof(input.TenantName));
            }

            var (effectiveDbType, normalizedServer, targetEndpointKey, isSameAsDataCenter) =
                ValidateServerConfiguration(input, options, isPasswordRequired: true);

            var databaseName = TenantConnectionStringBuilder.ValidateAndNormalizeDatabaseName(
                input.DatabaseName,
                options,
                isSameServerAsDataCenter: isSameAsDataCenter);

            if (options.IsKnownTenant(tenantCode))
            {
                throw new InvalidOperationException($"账套编码 '{tenantCode}' 已在静态配置文件中存在。");
            }

            if (await _sysTenantRepository.ExistsTenantCodeAsync(tenantCode))
            {
                throw new InvalidOperationException($"账套编码 '{tenantCode}' 已存在。");
            }

            if (await ExistsSameServerDatabaseAsync(databaseName, targetEndpointKey, options, excludeId: null))
            {
                throw new InvalidOperationException($"目标服务器上数据库名 '{databaseName}' 已被其他账套使用。");
            }
        }

        /// <summary>
        /// 将新增入参映射为待持久化的 <see cref="SysTenant"/> 实体（自定义服务器密码自动 AES-256-GCM 加密）。
        /// </summary>
        protected override Task<SysTenant> MapToCreateEntityAsync(SysTenantSaveDto input)
        {
            var options = _sqlSugarOptions.CurrentValue;
            var entity = new SysTenant
            {
                TenantCode = input.TenantCode.Trim(),
                TenantName = input.TenantName.Trim(),
                DatabaseName = input.DatabaseName.Trim(),
                UseCustomServer = input.UseCustomServer,
                ContactName = NormalizeOptional(input.ContactName),
                ContactPhone = NormalizeOptional(input.ContactPhone),
                ExpireTime = input.ExpireTime,
                IsInitialized = false,
                InitializedTime = null,
                IsEnabled = input.IsEnabled,
                Descripts = NormalizeOptional(input.Descripts)
            };

            if (input.UseCustomServer)
            {
                var effectiveDbType = TenantConnectionStringBuilder.ParseEffectiveDbType(input.DbType, options);
                entity.DbType = effectiveDbType.ToString();
                entity.DbServer = input.DbServer!.Trim();
                entity.DbPort = input.DbPort;
                entity.DbUserName = NormalizeOptional(input.DbUserName);
                entity.DbPasswordEncrypted = TenantCredentialProtector.Protect(
                    input.DbPassword,
                    options.CredentialEncryptionKey);
            }

            return Task.FromResult(entity);
        }

        /// <summary>
        /// 修改账套前置校验：检查格式、服务器配置与唯一性，禁止修改已完成初始化账套的数据库名与目标服务器（允许轮换数据库账号密码）。
        /// </summary>
        protected override async Task ValidateUpdateAsync(
            long id,
            SysTenantSaveDto input,
            SysTenant existing)
        {
            var options = _sqlSugarOptions.CurrentValue;
            var tenantCode = TenantConnectionStringBuilder.ValidateAndNormalizeTenantCode(input.TenantCode);
            var tenantName = input.TenantName?.Trim();
            if (string.IsNullOrWhiteSpace(tenantName))
            {
                throw new ArgumentException("账套名称不能为空。", nameof(input.TenantName));
            }

            // 修改已有跨服账套时，若留空密码且原本已存有密文，则允许沿用原密码；若从默认同服切到自定义服务器，则必须提供密码
            var hasExistingPassword = existing.UseCustomServer && !string.IsNullOrWhiteSpace(existing.DbPasswordEncrypted);
            var isPasswordRequired = input.UseCustomServer && (!hasExistingPassword || !existing.UseCustomServer);

            var (targetEffectiveDbType, _, targetEndpointKey, isSameAsDataCenter) =
                ValidateServerConfiguration(input, options, isPasswordRequired: isPasswordRequired);

            var databaseName = TenantConnectionStringBuilder.ValidateAndNormalizeDatabaseName(
                input.DatabaseName,
                options,
                isSameServerAsDataCenter: isSameAsDataCenter);

            if (existing.IsInitialized)
            {
                if (!string.Equals(existing.DatabaseName, databaseName, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("已完成数据库初始化的账套不允许修改数据库名。");
                }

                var existingEffectiveDbType = existing.UseCustomServer
                    ? TenantConnectionStringBuilder.ParseEffectiveDbType(existing.DbType, options)
                    : options.DbType;
                var existingEndpointKey = TenantConnectionStringBuilder.BuildServerEndpointKey(
                    options,
                    existing.UseCustomServer,
                    existing.UseCustomServer ? existingEffectiveDbType : null,
                    existing.DbServer,
                    existing.DbPort);

                if (existing.UseCustomServer != input.UseCustomServer ||
                    existingEffectiveDbType != targetEffectiveDbType ||
                    !string.Equals(existingEndpointKey, targetEndpointKey, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("已完成数据库初始化的账套不允许切换或修改数据库服务器地址、端口及数据库类型。");
                }
            }

            if (options.IsKnownTenant(tenantCode))
            {
                throw new InvalidOperationException($"账套编码 '{tenantCode}' 已在静态配置文件中存在。");
            }

            if (await _sysTenantRepository.ExistsTenantCodeAsync(tenantCode, excludeId: id))
            {
                throw new InvalidOperationException($"账套编码 '{tenantCode}' 已被其他账套使用。");
            }

            if (await ExistsSameServerDatabaseAsync(databaseName, targetEndpointKey, options, excludeId: id))
            {
                throw new InvalidOperationException($"目标服务器上数据库名 '{databaseName}' 已被其他账套使用。");
            }
        }

        /// <summary>
        /// 将修改入参写入现有账套实体（保留初始化标记与初始化时间不被外部篡改；自定义密码留空时沿用原加密密文）。
        /// </summary>
        protected override Task ApplyUpdateAsync(SysTenantSaveDto input, SysTenant existing)
        {
            var options = _sqlSugarOptions.CurrentValue;

            existing.TenantCode = input.TenantCode.Trim();
            existing.TenantName = input.TenantName.Trim();
            existing.DatabaseName = input.DatabaseName.Trim();
            existing.ContactName = NormalizeOptional(input.ContactName);
            existing.ContactPhone = NormalizeOptional(input.ContactPhone);
            existing.ExpireTime = input.ExpireTime;
            existing.IsEnabled = input.IsEnabled;
            existing.Descripts = NormalizeOptional(input.Descripts);

            if (input.UseCustomServer)
            {
                var effectiveDbType = TenantConnectionStringBuilder.ParseEffectiveDbType(input.DbType, options);
                existing.UseCustomServer = true;
                existing.DbType = effectiveDbType.ToString();
                existing.DbServer = input.DbServer!.Trim();
                existing.DbPort = input.DbPort;
                existing.DbUserName = NormalizeOptional(input.DbUserName);

                // 仅在显式提供新密码时重新加密覆盖；留空时保持原已加密密码不变
                if (!string.IsNullOrEmpty(input.DbPassword))
                {
                    existing.DbPasswordEncrypted = TenantCredentialProtector.Protect(
                        input.DbPassword,
                        options.CredentialEncryptionKey);
                }
            }
            else
            {
                existing.UseCustomServer = false;
                existing.DbType = null;
                existing.DbServer = null;
                existing.DbPort = null;
                existing.DbUserName = null;
                existing.DbPasswordEncrypted = null;
            }

            return Task.CompletedTask;
        }

        /// <summary>
        /// 校验服务器与认证配置，返回生效数据库类型、规范化服务器地址、端点键及是否与数据中心同服。
        /// </summary>
        private static (DbType EffectiveDbType, string? NormalizedServer, string EndpointKey, bool IsSameAsDataCenter)
            ValidateServerConfiguration(
                SysTenantSaveDto input,
                SqlSugarOptions options,
                bool isPasswordRequired)
        {
            if (!input.UseCustomServer)
            {
                var dcEndpointKey = TenantConnectionStringBuilder.BuildDataCenterServerEndpointKey(options);
                return (options.DbType, null, dcEndpointKey, true);
            }

            var effectiveDbType = TenantConnectionStringBuilder.ParseEffectiveDbType(input.DbType, options);
            var normalizedServer = TenantConnectionStringBuilder.ValidateAndNormalizeCustomServer(
                input.DbServer,
                effectiveDbType);
            TenantConnectionStringBuilder.ValidateCustomPort(input.DbPort, effectiveDbType);
            TenantConnectionStringBuilder.ValidateAndNormalizeCustomUserName(input.DbUserName, effectiveDbType);
            TenantConnectionStringBuilder.ValidateCustomPassword(
                input.DbPassword,
                effectiveDbType,
                isRequired: isPasswordRequired);

            var endpointKey = TenantConnectionStringBuilder.BuildServerEndpointKey(
                options,
                useCustomServer: true,
                effectiveDbType,
                normalizedServer,
                input.DbPort);
            var isSameAsDataCenter = TenantConnectionStringBuilder.IsSameServerAsDataCenter(
                options,
                useCustomServer: true,
                effectiveDbType,
                normalizedServer,
                input.DbPort);

            return (effectiveDbType, normalizedServer, endpointKey, isSameAsDataCenter);
        }

        /// <summary>
        /// 检查同一目标数据库服务器上是否已存在同名账套数据库（允许不同服务器使用相同数据库名）。
        /// </summary>
        private async Task<bool> ExistsSameServerDatabaseAsync(
            string databaseName,
            string targetEndpointKey,
            SqlSugarOptions options,
            long? excludeId)
        {
            var sameNameTenants = await _sysTenantRepository.GetByDatabaseNameAsync(databaseName, excludeId);
            foreach (var tenant in sameNameTenants)
            {
                DbType? existingCustomDbType = null;
                if (tenant.UseCustomServer && !string.IsNullOrWhiteSpace(tenant.DbType))
                {
                    existingCustomDbType = TenantConnectionStringBuilder.ParseEffectiveDbType(tenant.DbType, options);
                }

                var existingEndpointKey = TenantConnectionStringBuilder.BuildServerEndpointKey(
                    options,
                    tenant.UseCustomServer,
                    existingCustomDbType,
                    tenant.DbServer,
                    tenant.DbPort);

                if (string.Equals(existingEndpointKey, targetEndpointKey, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 从账套实体构造目标连接参数（自动解密自定义服务器的 AES-256-GCM 数据库密码）。
        /// </summary>
        private static TenantDatabaseTarget BuildTargetFromEntity(SysTenant tenant, SqlSugarOptions options)
        {
            if (!tenant.UseCustomServer)
            {
                return new TenantDatabaseTarget
                {
                    DatabaseName = tenant.DatabaseName,
                    UseCustomServer = false
                };
            }

            return new TenantDatabaseTarget
            {
                DatabaseName = tenant.DatabaseName,
                UseCustomServer = true,
                DbType = TenantConnectionStringBuilder.ParseEffectiveDbType(tenant.DbType, options),
                DbServer = tenant.DbServer,
                DbPort = tenant.DbPort,
                DbUserName = tenant.DbUserName,
                DbPassword = TenantCredentialProtector.Unprotect(
                    tenant.DbPasswordEncrypted,
                    options.CredentialEncryptionKey)
            };
        }

        /// <summary>
        /// 为返回结果集合补全生效数据库类型并清理默认同服账套的自定义服务器展示字段。
        /// </summary>
        private void EnrichTenantMetadata(IEnumerable<SysTenantResultDto> items)
        {
            var defaultDbType = _sqlSugarOptions.CurrentValue.DbType.ToString();
            foreach (var item in items)
            {
                if (!item.UseCustomServer)
                {
                    item.DbType = defaultDbType;
                    item.DbServer = null;
                    item.DbPort = null;
                    item.DbUserName = null;
                    item.HasDbPassword = false;
                }
                else if (string.IsNullOrWhiteSpace(item.DbType))
                {
                    item.DbType = defaultDbType;
                }
            }
        }

        /// <summary>
        /// 规范化可选文本字段：去除首尾空白，若为空白则返回 <c>null</c>。
        /// </summary>
        private static string? NormalizeOptional(string? value)
        {
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }
    }
}
