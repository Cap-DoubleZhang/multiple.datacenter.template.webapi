using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Options;
using SqlSugar;
using System.Security.Cryptography;
using System.Text;
using multiple.datacenter.template.Common.Audit;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Core;
using multiple.datacenter.template.Domain;
using multiple.datacenter.template.Dto.Business.System;
using multiple.datacenter.template.Dto.System;
using multiple.datacenter.template.IService.Business.System;
using multiple.datacenter.template.IService.System;
using multiple.datacenter.template.Options;
using multiple.datacenter.template.Repository.Business.System;
using multiple.datacenter.template.Repository.System;

namespace multiple.datacenter.template.Controllers
{
    /// <summary>
    /// 数据中心初始化与状态管理控制器。
    /// 用于在数据中心数据库中创建/同步 Domain/SystemEntities 下的全部系统表及初始种子数据。
    /// 生产环境必须通过超级管理员/对应权限码或合法的 X-Init-Key 请求头访问。
    /// </summary>
    [ApiController]
    [Route("api/[controller]")]
    [AuditLog("数据中心")]
    public class DataCenterController : ControllerBase
    {
        /// <summary>
        /// 数据中心初始化专用密钥的 HTTP 请求头名称。
        /// </summary>
        private const string InitKeyHeaderName = "X-Init-Key";

        /// <summary>
        /// 依赖注入服务提供程序，用于触发数据中心 CodeFirst 建库建表扩展方法。
        /// </summary>
        private readonly IServiceProvider _serviceProvider;

        /// <summary>
        /// SqlSugar 多库客户端，用于访问数据中心库并检测表结构状态。
        /// </summary>
        private readonly ISqlSugarClient _sqlSugarClient;

        /// <summary>
        /// SqlSugar 配置监控器，用于读取数据库类型与已配置账套数量。
        /// </summary>
        private readonly IOptionsMonitor<SqlSugarOptions> _options;

        /// <summary>
        /// 数据中心安全配置监控器，用于读取初始化密钥及开发环境匿名放行开关。
        /// </summary>
        private readonly IOptionsMonitor<DataCenterOptions> _dataCenterOptions;

        /// <summary>
        /// 当前宿主运行环境信息，用于判断是否为开发环境。
        /// </summary>
        private readonly IHostEnvironment _environment;

        /// <summary>
        /// ASP.NET Core 授权服务，用于校验当前用户是否具备指定权限码策略。
        /// </summary>
        private readonly IAuthorizationService _authorizationService;

        /// <summary>
        /// 系统用户仓储，用于按登录名检查默认管理员是否已存在。
        /// </summary>
        private readonly ISysUserRepository _sysUserRepository;

        /// <summary>
        /// 系统角色仓储，用于按角色编码检查默认超级管理员角色是否已存在。
        /// </summary>
        private readonly ISysRoleRepository _sysRoleRepository;

        /// <summary>
        /// 系统菜单仓储，用于按菜单编码检查默认菜单与按钮权限是否已存在。
        /// </summary>
        private readonly ISysMenuRepository _sysMenuRepository;

        /// <summary>
        /// 用户-角色关联仓储，用于在幂等初始化时补全默认管理员的角色绑定。
        /// </summary>
        private readonly ISysUserRoleRepository _sysUserRoleRepository;

        /// <summary>
        /// 角色-菜单关联仓储，用于在幂等初始化时合并补齐超级管理员的默认菜单权限。
        /// </summary>
        private readonly ISysRoleMenuRepository _sysRoleMenuRepository;

        /// <summary>
        /// 系统用户业务服务，用于创建默认管理员账号（含密码哈希与角色绑定）。
        /// </summary>
        private readonly ISysUserService _sysUserService;

        /// <summary>
        /// 系统角色业务服务，用于创建默认超级管理员角色。
        /// </summary>
        private readonly ISysRoleService _sysRoleService;

        /// <summary>
        /// 系统菜单业务服务，用于创建系统默认目录、页面菜单与按钮权限项。
        /// </summary>
        private readonly ISysMenuService _sysMenuService;

        /// <summary>
        /// 业务菜单仓储，用于按编码幂等检查默认业务菜单是否存在。
        /// </summary>
        private readonly IBusinessMenuRepository _businessMenuRepository;

        /// <summary>
        /// 业务角色仓储，用于按编码幂等检查默认业务管理员角色是否存在。
        /// </summary>
        private readonly IBusinessRoleRepository _businessRoleRepository;

        /// <summary>
        /// 业务角色-菜单关联仓储，用于在幂等初始化时合并补齐默认业务管理员菜单权限。
        /// </summary>
        private readonly IBusinessRoleMenuRepository _businessRoleMenuRepository;

        /// <summary>
        /// 业务菜单服务，用于创建默认业务目录、页面菜单与按钮权限项。
        /// </summary>
        private readonly IBusinessMenuService _businessMenuService;

        /// <summary>
        /// 业务角色服务，用于创建默认业务管理员角色。
        /// </summary>
        private readonly IBusinessRoleService _businessRoleService;

        /// <summary>
        /// 运行时账套连接提供器，用于在建表完成后刷新动态账套缓存并统计当前生效账套数。
        /// </summary>
        private readonly ITenantConnectionProvider _tenantConnectionProvider;

        /// <summary>
        /// 初始化数据中心管理控制器。
        /// </summary>
        /// <param name="serviceProvider">依赖注入服务提供程序</param>
        /// <param name="sqlSugarClient">SqlSugar 多库客户端</param>
        /// <param name="options">SqlSugar 配置监控器</param>
        /// <param name="dataCenterOptions">数据中心安全配置监控器</param>
        /// <param name="environment">当前宿主运行环境</param>
        /// <param name="authorizationService">ASP.NET Core 授权服务</param>
        /// <param name="sysUserRepository">系统用户仓储</param>
        /// <param name="sysRoleRepository">系统角色仓储</param>
        /// <param name="sysMenuRepository">系统菜单仓储</param>
        /// <param name="sysUserRoleRepository">用户-角色关联仓储</param>
        /// <param name="sysRoleMenuRepository">角色-菜单关联仓储</param>
        /// <param name="sysUserService">系统用户业务服务</param>
        /// <param name="sysRoleService">系统角色业务服务</param>
        /// <param name="sysMenuService">系统菜单业务服务</param>
        /// <param name="businessMenuRepository">业务菜单仓储</param>
        /// <param name="businessRoleRepository">业务角色仓储</param>
        /// <param name="businessRoleMenuRepository">业务角色-菜单关联仓储</param>
        /// <param name="businessMenuService">业务菜单服务</param>
        /// <param name="businessRoleService">业务角色服务</param>
        /// <param name="tenantConnectionProvider">运行时账套连接提供器</param>
        public DataCenterController(
            IServiceProvider serviceProvider,
            ISqlSugarClient sqlSugarClient,
            IOptionsMonitor<SqlSugarOptions> options,
            IOptionsMonitor<DataCenterOptions> dataCenterOptions,
            IHostEnvironment environment,
            IAuthorizationService authorizationService,
            ISysUserRepository sysUserRepository,
            ISysRoleRepository sysRoleRepository,
            ISysMenuRepository sysMenuRepository,
            ISysUserRoleRepository sysUserRoleRepository,
            ISysRoleMenuRepository sysRoleMenuRepository,
            ISysUserService sysUserService,
            ISysRoleService sysRoleService,
            ISysMenuService sysMenuService,
            IBusinessMenuRepository businessMenuRepository,
            IBusinessRoleRepository businessRoleRepository,
            IBusinessRoleMenuRepository businessRoleMenuRepository,
            IBusinessMenuService businessMenuService,
            IBusinessRoleService businessRoleService,
            ITenantConnectionProvider tenantConnectionProvider)
        {
            _serviceProvider = serviceProvider;
            _sqlSugarClient = sqlSugarClient;
            _options = options;
            _dataCenterOptions = dataCenterOptions;
            _environment = environment;
            _authorizationService = authorizationService;
            _sysUserRepository = sysUserRepository;
            _sysRoleRepository = sysRoleRepository;
            _sysMenuRepository = sysMenuRepository;
            _sysUserRoleRepository = sysUserRoleRepository;
            _sysRoleMenuRepository = sysRoleMenuRepository;
            _sysUserService = sysUserService;
            _sysRoleService = sysRoleService;
            _sysMenuService = sysMenuService;
            _businessMenuRepository = businessMenuRepository;
            _businessRoleRepository = businessRoleRepository;
            _businessRoleMenuRepository = businessRoleMenuRepository;
            _businessMenuService = businessMenuService;
            _businessRoleService = businessRoleService;
            _tenantConnectionProvider = tenantConnectionProvider;
        }

        /// <summary>
        /// 初始化数据中心数据库：自动建库、同步 SystemEntities 下的所有表结构，并可选初始化默认管理员、默认角色及系统基础菜单与按钮权限。
        /// 该操作幂等，可重复执行而不会清空已有数据。
        /// </summary>
        /// <param name="request">初始化选项（可不传，默认自动建表并创建 admin 管理员、超级管理员角色与基础菜单）</param>
        /// <returns>已初始化的表清单与种子数据初始化结果</returns>
        [HttpPost("init")]
        [AuditLog("数据中心", "初始化数据中心")]
        [ProducesResponseType(typeof(DataCenterInitResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        public async Task<ActionResult<DataCenterInitResultDto>> Initialize(
            [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] DataCenterInitRequestDto? request = null)
        {
            // 0. 校验调用方访问权限（支持开发环境匿名放行、X-Init-Key 或 RBAC 权限码）
            var accessFailure = await CheckAccessAsync(PermissionCodes.SysDataCenterInit);
            if (accessFailure is not null)
            {
                return accessFailure;
            }

            // 未传请求体时使用默认初始化配置
            var input = request ?? new DataCenterInitRequestDto();

            // 1. 扫描 Domain/SystemEntities 下的所有实体并在数据中心库中执行 CodeFirst 建库建表
            var entityTypes = SqlSugarSetup.GetDataCenterEntityTypes(
                typeof(EntityExtend).Assembly,
                typeof(EntityExtend));
            _serviceProvider.InitializeDataCenterTables(entityTypes);
            _tenantConnectionProvider.InvalidateCache();

            var initializedTables = entityTypes
                .Select(SqlSugarSetup.GetTableName)
                .ToList();

            // 2. 按需初始化默认菜单、默认超级管理员角色与默认管理员账号（全程幂等执行）
            var adminCreated = false;
            string? adminLoginName = null;
            var defaultRoleCreated = false;
            string? defaultRoleCode = null;
            var defaultMenusCreatedCount = 0;
            var defaultBusinessMenusCreatedCount = 0;
            var defaultBusinessRoleCreated = false;
            string? defaultBusinessRoleCode = null;

            if (input.SeedDefaultAdmin)
            {
                // 2.1 幂等初始化基础系统菜单与按钮权限（系统管理 -> 用户管理 / 角色管理 / 菜单管理 / 审计日志；数据中心 -> 业务用户 / 账套管理）
                var (defaultMenuIds, createdMenuCount) = await EnsureDefaultMenusAsync();
                defaultMenusCreatedCount = createdMenuCount;

                // 2.1.1 幂等初始化业务侧默认菜单（系统管理 -> 菜单/角色/权限管理；基础信息 -> 物料管理）与 business_admin 角色
                var businessSeed = await EnsureDefaultBusinessRbacAsync();
                defaultBusinessMenusCreatedCount = businessSeed.CreatedMenuCount;
                defaultBusinessRoleCreated = businessSeed.DefaultRoleCreated;
                defaultBusinessRoleCode = businessSeed.DefaultRoleCode;

                // 2.2 幂等初始化默认超级管理员角色并确保其绑定全部基础菜单
                defaultRoleCode = PermissionCodes.SuperAdminRoleCode;
                var superAdminRole = await _sysRoleRepository.GetByRoleCodeAsync(defaultRoleCode);
                long superAdminRoleId;
                if (superAdminRole is null)
                {
                    var createdRole = await _sysRoleService.CreateAsync(new SysRoleSaveDto
                    {
                        RoleCode = defaultRoleCode,
                        RoleName = "超级管理员",
                        DataScope = 1,
                        SortOrder = 1,
                        IsEnabled = true,
                        Descripts = "数据中心初始化自动创建的默认超级管理员角色",
                        MenuIds = defaultMenuIds
                    }, HttpContext.RequestAborted);
                    superAdminRoleId = createdRole.Id;
                    defaultRoleCreated = true;
                }
                else
                {
                    // 角色已存在时，仅以并集方式补齐缺失的默认菜单权限，避免覆盖管理员自定义授权
                    superAdminRoleId = superAdminRole.Id;
                    var existingRoleMenuIds = await _sysRoleMenuRepository.GetMenuIdsByRoleIdAsync(superAdminRoleId);
                    var mergedMenuIds = existingRoleMenuIds.Union(defaultMenuIds).ToList();
                    if (mergedMenuIds.Count != existingRoleMenuIds.Count)
                    {
                        await _sysRoleMenuRepository.ReplaceRoleMenusAsync(superAdminRoleId, mergedMenuIds);
                    }
                }

                // 2.3 幂等初始化默认管理员账号并确保其关联超级管理员角色
                adminLoginName = string.IsNullOrWhiteSpace(input.AdminLoginName)
                    ? "admin"
                    : input.AdminLoginName.Trim();

                var existingAdmin = await _sysUserRepository.GetByLoginNameAsync(adminLoginName);
                if (existingAdmin is null)
                {
                    var password = string.IsNullOrWhiteSpace(input.AdminPassword)
                        ? "Admin@123"
                        : input.AdminPassword;

                    await _sysUserService.CreateAsync(new SysUserSaveDto
                    {
                        UserLoginName = adminLoginName,
                        UserPassword = password,
                        UserShowName = string.IsNullOrWhiteSpace(input.AdminShowName)
                            ? "系统管理员"
                            : input.AdminShowName.Trim(),
                        IsEnabled = true,
                        Descripts = "数据中心初始化自动创建的默认管理员",
                        RoleIds = [superAdminRoleId]
                    }, HttpContext.RequestAborted);
                    adminCreated = true;
                }
                else
                {
                    // 若既有默认管理员当前尚未绑定任何角色，则自动补挂超级管理员角色，防止出现无权限锁死状态
                    var existingAdminRoleIds = await _sysUserRoleRepository.GetRoleIdsByUserIdAsync(existingAdmin.Id);
                    if (existingAdminRoleIds.Count == 0)
                    {
                        await _sysUserRoleRepository.ReplaceUserRolesAsync(existingAdmin.Id, [superAdminRoleId]);
                    }
                }
            }

            // 3. 汇总表同步结果与种子数据创建统计并返回
            return Ok(new DataCenterInitResultDto
            {
                InitializedTables = initializedTables,
                AdminCreated = adminCreated,
                AdminLoginName = adminLoginName,
                DefaultRoleCreated = defaultRoleCreated,
                DefaultRoleCode = defaultRoleCode,
                DefaultMenusCreatedCount = defaultMenusCreatedCount,
                DefaultBusinessMenusCreatedCount = defaultBusinessMenusCreatedCount,
                DefaultBusinessRoleCreated = defaultBusinessRoleCreated,
                DefaultBusinessRoleCode = defaultBusinessRoleCode,
                InitializedAt = DateTime.Now
            });
        }

        /// <summary>
        /// 查询数据中心配置及 SystemEntities 下各系统表的建表状态。
        /// </summary>
        /// <returns>包含数据中心库标识、数据库类型、已配置账套数以及各系统表存在状态的诊断信息</returns>
        [HttpGet("status")]
        [AuditLog("数据中心", "查询数据中心状态")]
        [ProducesResponseType(typeof(DataCenterStatusDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        public async Task<ActionResult<DataCenterStatusDto>> GetStatus()
        {
            // 1. 校验调用方是否具备查看数据中心状态的权限
            var accessFailure = await CheckAccessAsync(PermissionCodes.SysDataCenterStatus);
            if (accessFailure is not null)
            {
                return accessFailure;
            }

            // 2. 获取数据中心库实例以及全部待检查的系统实体类型
            var options = _options.CurrentValue;
            var dataCenterDb = _sqlSugarClient.GetDataCenterDb();
            var entityTypes = SqlSugarSetup.GetDataCenterEntityTypes(
                typeof(EntityExtend).Assembly,
                typeof(EntityExtend));

            // 3. 逐表绕过缓存实时探测数据库物理表是否存在
            var tables = entityTypes.Select(entityType =>
            {
                var tableName = SqlSugarSetup.GetTableName(entityType);
                return new DataCenterTableStatusDto
                {
                    EntityName = entityType.Name,
                    TableName = tableName,
                    Exists = dataCenterDb.DbMaintenance.IsAnyTable(tableName, isCache: false)
                };
            }).ToList();

            // 4. 组装诊断状态响应
            return Ok(new DataCenterStatusDto
            {
                ConfigId = SqlSugarSetup.DataCenterConfigId,
                DbType = options.DbType.ToString(),
                ConfiguredTenantCount = _tenantConnectionProvider.GetConfiguredTenantCount(),
                Tables = tables
            });
        }

        /// <summary>
        /// 校验当前请求是否有权访问数据中心管理接口。
        /// 按“开发环境匿名放行 → <c>X-Init-Key</c> 请求头校验 → 已登录用户权限策略校验”顺序逐级验证。
        /// </summary>
        /// <param name="requiredPermission">需要校验的权限码（例如 <see cref="PermissionCodes.SysDataCenterInit"/>）</param>
        /// <returns>鉴权通过时返回 <see langword="null"/>；否则返回对应的 401 或 403 响应结果</returns>
        private async Task<ActionResult?> CheckAccessAsync(string requiredPermission)
        {
            var dcOptions = _dataCenterOptions.CurrentValue;

            // 1. 开发环境按配置放行（方便本地首次建表调试，无需先持有管理员令牌）
            if (_environment.IsDevelopment() && dcOptions.AllowAnonymousInitInDevelopment)
            {
                return null;
            }

            // 2. 携带合法 X-Init-Key 放行（方便生产环境首次建库/CI 自动化初始化）
            if (!string.IsNullOrWhiteSpace(dcOptions.InitKey) &&
                Request.Headers.TryGetValue(InitKeyHeaderName, out var headerValues))
            {
                var providedKey = headerValues.FirstOrDefault()?.Trim();
                // 使用常量时间比较，防止针对初始化密钥的时序侧信道攻击
                if (!string.IsNullOrEmpty(providedKey) && FixedTimeEquals(providedKey, dcOptions.InitKey.Trim()))
                {
                    return null;
                }
            }

            // 3. 否则要求已通过 JWT 身份认证并具备对应权限码（或 super_admin 角色）
            if (User.Identity?.IsAuthenticated != true)
            {
                return Unauthorized(new { message = "请使用管理员令牌或提供有效的 X-Init-Key 请求头访问数据中心管理接口。" });
            }

            var policyName = PermissionCodes.PolicyPrefix + requiredPermission;
            var authResult = await _authorizationService.AuthorizeAsync(User, policyName);
            if (!authResult.Succeeded)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { message = "当前账号无权访问数据中心管理接口。" });
            }

            return null;
        }

        /// <summary>
        /// 以常量时间算法比较两个 UTF-8 字符串是否完全相等，防止密钥比对泄露时序信息。
        /// </summary>
        /// <param name="left">待比较的左侧字符串（调用方提供的密钥）</param>
        /// <param name="right">待比较的右侧字符串（服务端配置的密钥）</param>
        /// <returns>长度一致且逐字节完全相等时返回 <see langword="true"/>，否则返回 <see langword="false"/></returns>
        private static bool FixedTimeEquals(string left, string right)
        {
            var leftBytes = Encoding.UTF8.GetBytes(left);
            var rightBytes = Encoding.UTF8.GetBytes(right);
            // FixedTimeEquals 要求两段字节长度一致，因此先比对长度再进行常量时间逐字节校验
            return leftBytes.Length == rightBytes.Length &&
                   CryptographicOperations.FixedTimeEquals(leftBytes, rightBytes);
        }

        /// <summary>
        /// 幂等确保系统内置的基础目录、页面菜单以及细粒度按钮权限全部存在。
        /// </summary>
        /// <returns>包含全部默认菜单主键 ID 集合与本次新创建菜单数量的元组</returns>
        private async Task<(List<long> MenuIds, int CreatedCount)> EnsureDefaultMenusAsync()
        {
            var menuIds = new List<long>();
            var createdCount = 0;

            // 1. 确保一级目录：系统管理
            var systemMenu = await EnsureMenuAsync(new SysMenuSaveDto
            {
                ParentId = 0,
                MenuCode = "system",
                MenuName = "系统管理",
                MenuType = 1,
                RoutePath = "/system",
                Icon = "Setting",
                SortOrder = 1,
                IsVisible = true,
                IsEnabled = true,
                Descripts = "系统权限与基础管理目录"
            });
            menuIds.Add(systemMenu.Id);
            if (systemMenu.Created) createdCount++;

            // 2. 确保二级页面菜单：用户管理、角色管理、菜单管理、审计日志
            var userMenu = await EnsureMenuAsync(new SysMenuSaveDto
            {
                ParentId = systemMenu.Id,
                MenuCode = "system:user",
                MenuName = "用户管理",
                MenuType = 2,
                RoutePath = "/system/user",
                Component = "system/user/index",
                PermCode = PermissionCodes.SysUserList,
                Icon = "User",
                SortOrder = 1,
                IsVisible = true,
                IsEnabled = true,
                Descripts = "系统用户管理"
            });
            menuIds.Add(userMenu.Id);
            if (userMenu.Created) createdCount++;

            var roleMenu = await EnsureMenuAsync(new SysMenuSaveDto
            {
                ParentId = systemMenu.Id,
                MenuCode = "system:role",
                MenuName = "角色管理",
                MenuType = 2,
                RoutePath = "/system/role",
                Component = "system/role/index",
                PermCode = PermissionCodes.SysRoleList,
                Icon = "UserFilled",
                SortOrder = 2,
                IsVisible = true,
                IsEnabled = true,
                Descripts = "系统角色管理"
            });
            menuIds.Add(roleMenu.Id);
            if (roleMenu.Created) createdCount++;

            var menuMgmt = await EnsureMenuAsync(new SysMenuSaveDto
            {
                ParentId = systemMenu.Id,
                MenuCode = "system:menu",
                MenuName = "菜单管理",
                MenuType = 2,
                RoutePath = "/system/menu",
                Component = "system/menu/index",
                PermCode = PermissionCodes.SysMenuList,
                Icon = "Menu",
                SortOrder = 3,
                IsVisible = true,
                IsEnabled = true,
                Descripts = "系统菜单管理"
            });
            menuIds.Add(menuMgmt.Id);
            if (menuMgmt.Created) createdCount++;

            var auditLogMenu = await EnsureMenuAsync(new SysMenuSaveDto
            {
                ParentId = systemMenu.Id,
                MenuCode = "system:audit-log",
                MenuName = "审计日志",
                MenuType = 2,
                RoutePath = "/system/audit-log",
                Component = "system/audit-log/index",
                PermCode = PermissionCodes.SysAuditLogList,
                Icon = "Document",
                SortOrder = 4,
                IsVisible = true,
                IsEnabled = true,
                Descripts = "系统操作审计日志查询"
            });
            menuIds.Add(auditLogMenu.Id);
            if (auditLogMenu.Created) createdCount++;

            // 2.1 确保一级目录：数据中心
            var dataCenterMenu = await EnsureMenuAsync(new SysMenuSaveDto
            {
                ParentId = 0,
                MenuCode = "datacenter",
                MenuName = "数据中心",
                MenuType = 1,
                RoutePath = "/datacenter",
                Icon = "DataBoard",
                SortOrder = 2,
                IsVisible = true,
                IsEnabled = true,
                Descripts = "数据中心与多账套业务管理目录"
            });
            menuIds.Add(dataCenterMenu.Id);
            if (dataCenterMenu.Created) createdCount++;

            var businessUserMenu = await EnsureMenuAsync(new SysMenuSaveDto
            {
                ParentId = dataCenterMenu.Id,
                MenuCode = "system:business-user",
                MenuName = "业务用户",
                MenuType = 2,
                RoutePath = "/datacenter/business-user",
                Component = "datacenter/user/index",
                PermCode = PermissionCodes.SysBusinessUserList,
                Icon = "Avatar",
                SortOrder = 1,
                IsVisible = true,
                IsEnabled = true,
                Descripts = "业务用户信息管理"
            });
            menuIds.Add(businessUserMenu.Id);
            if (businessUserMenu.Created) createdCount++;

            var tenantMenu = await EnsureMenuAsync(new SysMenuSaveDto
            {
                ParentId = dataCenterMenu.Id,
                MenuCode = "system:tenant",
                MenuName = "账套管理",
                MenuType = 2,
                RoutePath = "/datacenter/tenant",
                Component = "datacenter/tenant/index",
                PermCode = PermissionCodes.SysTenantList,
                Icon = "OfficeBuilding",
                SortOrder = 2,
                IsVisible = true,
                IsEnabled = true,
                Descripts = "多账套管理与初始化"
            });
            menuIds.Add(tenantMenu.Id);
            if (tenantMenu.Created) createdCount++;

            // 3. 确保各业务模块下的三级按钮权限与数据中心运维权限
            var buttons = new[]
            {
                // 用户管理按钮权限
                BuildButton(userMenu.Id, "system:user:create", "新增用户", PermissionCodes.SysUserCreate, 1),
                BuildButton(userMenu.Id, "system:user:update", "编辑用户", PermissionCodes.SysUserUpdate, 2),
                BuildButton(userMenu.Id, "system:user:delete", "删除用户", PermissionCodes.SysUserDelete, 3),
                BuildButton(userMenu.Id, "system:user:assign-role", "分配角色", PermissionCodes.SysUserAssignRole, 4),
                BuildButton(userMenu.Id, "system:user:assign-menu", "分配菜单", PermissionCodes.SysUserAssignMenu, 5),
                BuildButton(userMenu.Id, "system:user:reset-password", "重置密码", PermissionCodes.SysUserResetPassword, 6),

                // 角色管理按钮权限
                BuildButton(roleMenu.Id, "system:role:create", "新增角色", PermissionCodes.SysRoleCreate, 1),
                BuildButton(roleMenu.Id, "system:role:update", "编辑角色", PermissionCodes.SysRoleUpdate, 2),
                BuildButton(roleMenu.Id, "system:role:delete", "删除角色", PermissionCodes.SysRoleDelete, 3),
                BuildButton(roleMenu.Id, "system:role:assign-menu", "分配菜单", PermissionCodes.SysRoleAssignMenu, 4),

                // 菜单管理按钮权限
                BuildButton(menuMgmt.Id, "system:menu:create", "新增菜单", PermissionCodes.SysMenuCreate, 1),
                BuildButton(menuMgmt.Id, "system:menu:update", "编辑菜单", PermissionCodes.SysMenuUpdate, 2),
                BuildButton(menuMgmt.Id, "system:menu:delete", "删除菜单", PermissionCodes.SysMenuDelete, 3),

                // 审计日志按钮权限
                BuildButton(auditLogMenu.Id, "system:audit-log:delete", "清理审计日志", PermissionCodes.SysAuditLogDelete, 1),

                // 业务用户按钮权限
                BuildButton(businessUserMenu.Id, "system:business-user:create", "新增业务用户", PermissionCodes.SysBusinessUserCreate, 1),
                BuildButton(businessUserMenu.Id, "system:business-user:update", "编辑业务用户", PermissionCodes.SysBusinessUserUpdate, 2),
                BuildButton(businessUserMenu.Id, "system:business-user:delete", "删除业务用户", PermissionCodes.SysBusinessUserDelete, 3),
                BuildButton(businessUserMenu.Id, "system:business-user:disable", "启停业务用户", PermissionCodes.SysBusinessUserDisable, 4),

                // 账套管理按钮权限
                BuildButton(tenantMenu.Id, "system:tenant:create", "新建账套", PermissionCodes.SysTenantCreate, 1),
                BuildButton(tenantMenu.Id, "system:tenant:update", "编辑账套", PermissionCodes.SysTenantUpdate, 2),
                BuildButton(tenantMenu.Id, "system:tenant:delete", "删除账套", PermissionCodes.SysTenantDelete, 3),
                BuildButton(tenantMenu.Id, "system:tenant:disable", "启停账套", PermissionCodes.SysTenantDisable, 4),
                BuildButton(tenantMenu.Id, "system:tenant:init", "初始化账套库", PermissionCodes.SysTenantInit, 5),

                // 数据中心管理权限
                BuildButton(systemMenu.Id, "system:datacenter:status", "数据中心状态", PermissionCodes.SysDataCenterStatus, 10),
                BuildButton(systemMenu.Id, "system:datacenter:init", "数据中心初始化", PermissionCodes.SysDataCenterInit, 11)
            };

            // 逐项幂等写入按钮权限，并累计实际新增数量
            foreach (var button in buttons)
            {
                var result = await EnsureMenuAsync(button);
                menuIds.Add(result.Id);
                if (result.Created) createdCount++;
            }

            return (menuIds, createdCount);
        }

        /// <summary>
        /// 构造类型为按钮（<c>MenuType = 3</c>、前端侧边栏不可见）的菜单保存 DTO。
        /// </summary>
        /// <param name="parentId">所属父级菜单主键 ID</param>
        /// <param name="menuCode">按钮唯一菜单编码</param>
        /// <param name="menuName">按钮显示名称</param>
        /// <param name="permCode">对应的接口权限标识码</param>
        /// <param name="sortOrder">同级排序号</param>
        /// <returns>配置好的按钮权限保存入参 DTO</returns>
        private static SysMenuSaveDto BuildButton(
            long parentId,
            string menuCode,
            string menuName,
            string permCode,
            int sortOrder)
        {
            return new SysMenuSaveDto
            {
                ParentId = parentId,
                MenuCode = menuCode,
                MenuName = menuName,
                MenuType = 3,
                PermCode = permCode,
                SortOrder = sortOrder,
                IsVisible = false,
                IsEnabled = true
            };
        }

        /// <summary>
        /// 按菜单编码幂等确保单条菜单记录存在：若已存在则直接复用其主键，否则新增记录。
        /// </summary>
        /// <param name="dto">待确保存在的菜单保存入参</param>
        /// <returns>包含菜单主键 ID 及本次是否新创建的元组</returns>
        private async Task<(long Id, bool Created)> EnsureMenuAsync(SysMenuSaveDto dto)
        {
            // 按唯一 MenuCode 查重，存在则直接返回既有主键以保证初始化可重复执行
            var existing = await _sysMenuRepository.GetByMenuCodeAsync(dto.MenuCode);
            if (existing is not null)
            {
                return (existing.Id, false);
            }

            var created = await _sysMenuService.CreateAsync(dto, HttpContext.RequestAborted);
            return (created.Id, true);
        }

        /// <summary>
        /// 幂等初始化数据中心库中的默认业务菜单（<c>Business_Menu</c>）与默认业务管理员角色（<c>Business_Role</c>：<c>business_admin</c>），
        /// 并以并集方式确保默认业务管理员绑定全部内置业务菜单。
        /// </summary>
        private async Task<(int CreatedMenuCount, bool DefaultRoleCreated, string DefaultRoleCode)> EnsureDefaultBusinessRbacAsync()
        {
            var menuIds = new List<long>();
            var createdCount = 0;

            // 1. 一级目录：系统管理
            var systemMenu = await EnsureBusinessMenuAsync(new BusinessMenuSaveDto
            {
                ParentId = 0,
                MenuCode = "business:system",
                MenuName = "系统管理",
                MenuType = 1,
                RoutePath = "/system",
                Icon = "Setting",
                SortOrder = 1,
                IsVisible = true,
                IsEnabled = true,
                Descripts = "业务系统权限与菜单管理目录"
            });
            menuIds.Add(systemMenu.Id);
            if (systemMenu.Created) createdCount++;

            // 1.1 菜单管理
            var menuMgmt = await EnsureBusinessMenuAsync(new BusinessMenuSaveDto
            {
                ParentId = systemMenu.Id,
                MenuCode = "business:system:menu",
                MenuName = "菜单管理",
                MenuType = 2,
                RoutePath = "/system/menu",
                Component = "system/menu/index",
                PermCode = PermissionCodes.BusinessMenuList,
                Icon = "Menu",
                SortOrder = 1,
                IsVisible = true,
                IsEnabled = true,
                Descripts = "业务菜单配置管理"
            });
            menuIds.Add(menuMgmt.Id);
            if (menuMgmt.Created) createdCount++;

            // 1.2 角色管理
            var roleMgmt = await EnsureBusinessMenuAsync(new BusinessMenuSaveDto
            {
                ParentId = systemMenu.Id,
                MenuCode = "business:system:role",
                MenuName = "角色管理",
                MenuType = 2,
                RoutePath = "/system/role",
                Component = "system/role/index",
                PermCode = PermissionCodes.BusinessRoleList,
                Icon = "UserFilled",
                SortOrder = 2,
                IsVisible = true,
                IsEnabled = true,
                Descripts = "业务角色与菜单授权管理"
            });
            menuIds.Add(roleMgmt.Id);
            if (roleMgmt.Created) createdCount++;

            // 1.3 权限管理
            var permissionMgmt = await EnsureBusinessMenuAsync(new BusinessMenuSaveDto
            {
                ParentId = systemMenu.Id,
                MenuCode = "business:system:permission",
                MenuName = "权限管理",
                MenuType = 2,
                RoutePath = "/system/permission",
                Component = "system/permission/index",
                PermCode = PermissionCodes.BusinessPermissionList,
                Icon = "Key",
                SortOrder = 3,
                IsVisible = true,
                IsEnabled = true,
                Descripts = "业务用户角色与菜单权限绑定管理"
            });
            menuIds.Add(permissionMgmt.Id);
            if (permissionMgmt.Created) createdCount++;

            // 2. 一级目录：基础信息
            var basicInfoMenu = await EnsureBusinessMenuAsync(new BusinessMenuSaveDto
            {
                ParentId = 0,
                MenuCode = "business:basic-info",
                MenuName = "基础信息",
                MenuType = 1,
                RoutePath = "/basic-info",
                Icon = "Folder",
                SortOrder = 2,
                IsVisible = true,
                IsEnabled = true,
                Descripts = "业务基础信息目录"
            });
            menuIds.Add(basicInfoMenu.Id);
            if (basicInfoMenu.Created) createdCount++;

            // 2.1 物料管理
            var materialMenu = await EnsureBusinessMenuAsync(new BusinessMenuSaveDto
            {
                ParentId = basicInfoMenu.Id,
                MenuCode = "business:basic-info:material",
                MenuName = "物料管理",
                MenuType = 2,
                RoutePath = "/basic-info/material",
                Component = "basic-info/material/index",
                PermCode = PermissionCodes.BusinessMaterialList,
                Icon = "Box",
                SortOrder = 1,
                IsVisible = true,
                IsEnabled = true,
                Descripts = "物料基础信息管理"
            });
            menuIds.Add(materialMenu.Id);
            if (materialMenu.Created) createdCount++;

            // 2.1.1 物料详情（隐藏子页面）
            var materialDetailMenu = await EnsureBusinessMenuAsync(new BusinessMenuSaveDto
            {
                ParentId = materialMenu.Id,
                MenuCode = "business:basic-info:material:detail",
                MenuName = "物料详情",
                MenuType = 2,
                RoutePath = "/basic-info/material/detail/:id",
                Component = "basic-info/material/detail",
                PermCode = PermissionCodes.BusinessMaterialDetail,
                Icon = "Document",
                SortOrder = 5,
                IsVisible = false,
                IsEnabled = true,
                Descripts = "物料详情页"
            });
            menuIds.Add(materialDetailMenu.Id);
            if (materialDetailMenu.Created) createdCount++;

            // 3. 三级按钮权限
            var buttons = new[]
            {
                BuildBusinessButton(menuMgmt.Id, "business:system:menu:create", "新增菜单", PermissionCodes.BusinessMenuCreate, 1),
                BuildBusinessButton(menuMgmt.Id, "business:system:menu:update", "编辑菜单", PermissionCodes.BusinessMenuUpdate, 2),
                BuildBusinessButton(menuMgmt.Id, "business:system:menu:delete", "删除菜单", PermissionCodes.BusinessMenuDelete, 3),

                BuildBusinessButton(roleMgmt.Id, "business:system:role:create", "新增角色", PermissionCodes.BusinessRoleCreate, 1),
                BuildBusinessButton(roleMgmt.Id, "business:system:role:update", "编辑角色", PermissionCodes.BusinessRoleUpdate, 2),
                BuildBusinessButton(roleMgmt.Id, "business:system:role:delete", "删除角色", PermissionCodes.BusinessRoleDelete, 3),
                BuildBusinessButton(roleMgmt.Id, "business:system:role:assign-menu", "分配菜单", PermissionCodes.BusinessRoleAssignMenu, 4),

                BuildBusinessButton(permissionMgmt.Id, "business:system:permission:assign-role", "分配用户角色", PermissionCodes.BusinessPermissionAssignRole, 1),
                BuildBusinessButton(permissionMgmt.Id, "business:system:permission:assign-menu", "分配用户菜单", PermissionCodes.BusinessPermissionAssignMenu, 2),

                BuildBusinessButton(materialMenu.Id, "business:basic-info:material:create", "新增物料", PermissionCodes.BusinessMaterialCreate, 1),
                BuildBusinessButton(materialMenu.Id, "business:basic-info:material:update", "编辑物料", PermissionCodes.BusinessMaterialUpdate, 2),
                BuildBusinessButton(materialMenu.Id, "business:basic-info:material:delete", "删除物料", PermissionCodes.BusinessMaterialDelete, 3),
                BuildBusinessButton(materialMenu.Id, "business:basic-info:material:disable", "启停物料", PermissionCodes.BusinessMaterialDisable, 4)
            };

            foreach (var button in buttons)
            {
                var result = await EnsureBusinessMenuAsync(button);
                menuIds.Add(result.Id);
                if (result.Created) createdCount++;
            }

            // 4. 幂等初始化默认业务管理员角色（business_admin）并合并绑定全部默认业务菜单
            var defaultRoleCode = PermissionCodes.BusinessAdminRoleCode;
            var defaultRoleCreated = false;
            var existingRole = await _businessRoleRepository.GetByRoleCodeAsync(defaultRoleCode);
            if (existingRole is null)
            {
                await _businessRoleService.CreateAsync(new BusinessRoleSaveDto
                {
                    RoleCode = defaultRoleCode,
                    RoleName = "业务管理员",
                    DataScope = 1,
                    SortOrder = 1,
                    IsEnabled = true,
                    Descripts = "数据中心初始化自动创建的默认业务管理员角色",
                    MenuIds = menuIds
                }, HttpContext.RequestAborted);
                defaultRoleCreated = true;
            }
            else
            {
                var existingMenuIds = await _businessRoleMenuRepository.GetMenuIdsByRoleIdAsync(existingRole.Id);
                var mergedMenuIds = existingMenuIds.Union(menuIds).ToList();
                if (mergedMenuIds.Count != existingMenuIds.Count)
                {
                    await _businessRoleMenuRepository.ReplaceRoleMenusAsync(existingRole.Id, mergedMenuIds);
                }
            }

            return (createdCount, defaultRoleCreated, defaultRoleCode);
        }

        private static BusinessMenuSaveDto BuildBusinessButton(
            long parentId,
            string menuCode,
            string menuName,
            string permCode,
            int sortOrder)
        {
            return new BusinessMenuSaveDto
            {
                ParentId = parentId,
                MenuCode = menuCode,
                MenuName = menuName,
                MenuType = 3,
                PermCode = permCode,
                SortOrder = sortOrder,
                IsVisible = false,
                IsEnabled = true
            };
        }

        private async Task<(long Id, bool Created)> EnsureBusinessMenuAsync(BusinessMenuSaveDto dto)
        {
            var existing = await _businessMenuRepository.GetByMenuCodeAsync(dto.MenuCode);
            if (existing is not null)
            {
                return (existing.Id, false);
            }

            var created = await _businessMenuService.CreateAsync(dto, HttpContext.RequestAborted);
            return (created.Id, true);
        }
    }
}
