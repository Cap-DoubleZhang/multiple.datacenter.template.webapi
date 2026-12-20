using System.ComponentModel.DataAnnotations;

namespace multiple.datacenter.template.Dto.System
{
    /// <summary>
    /// 系统账套分页查询条件
    /// </summary>
    public class SysTenantSearchDto : PageSearchDto
    {
        /// <summary>
        /// 关键字（模糊匹配账套编码、账套名称、数据库名、服务器地址、联系人或联系电话）
        /// </summary>
        public string? Keyword { get; set; }

        /// <summary>
        /// 账套编码（模糊匹配）
        /// </summary>
        public string? TenantCode { get; set; }

        /// <summary>
        /// 账套名称（模糊匹配）
        /// </summary>
        public string? TenantName { get; set; }

        /// <summary>
        /// 数据库名（模糊匹配）
        /// </summary>
        public string? DatabaseName { get; set; }

        /// <summary>
        /// 是否启用筛选
        /// </summary>
        public bool? IsEnabled { get; set; }

        /// <summary>
        /// 是否已初始化数据库筛选
        /// </summary>
        public bool? IsInitialized { get; set; }

        /// <summary>
        /// 是否使用其他自定义数据库服务器筛选
        /// </summary>
        public bool? UseCustomServer { get; set; }
    }

    /// <summary>
    /// 系统账套返回结果（不暴露任何数据库连接字符串或密码明文/密文）
    /// </summary>
    public class SysTenantResultDto : EntityExtendDto
    {
        /// <summary>
        /// 账套编码
        /// </summary>
        public string TenantCode { get; set; } = string.Empty;

        /// <summary>
        /// 账套名称
        /// </summary>
        public string TenantName { get; set; } = string.Empty;

        /// <summary>
        /// 账套独立数据库名
        /// </summary>
        public string DatabaseName { get; set; } = string.Empty;

        /// <summary>
        /// 是否使用其他自定义数据库服务器（<c>false</c>-沿用数据中心服务器，<c>true</c>-自定义服务器）
        /// </summary>
        public bool UseCustomServer { get; set; }

        /// <summary>
        /// 当前生效的数据库类型名称（如 SqlServer / Sqlite / MySql / PostgreSQL；未单独指定时继承数据中心类型）
        /// </summary>
        public string DbType { get; set; } = string.Empty;

        /// <summary>
        /// 自定义数据库服务器地址（沿用数据中心服务器时为空）
        /// </summary>
        public string? DbServer { get; set; }

        /// <summary>
        /// 自定义数据库服务器端口（为空表示使用默认端口或沿用数据中心服务器）
        /// </summary>
        public int? DbPort { get; set; }

        /// <summary>
        /// 自定义数据库登录账号（沿用数据中心服务器时为空）
        /// </summary>
        public string? DbUserName { get; set; }

        /// <summary>
        /// 是否已配置自定义数据库密码（接口永不回传密码明文或密文）
        /// </summary>
        public bool HasDbPassword { get; set; }

        /// <summary>
        /// 联系人姓名
        /// </summary>
        public string? ContactName { get; set; }

        /// <summary>
        /// 联系电话
        /// </summary>
        public string? ContactPhone { get; set; }

        /// <summary>
        /// 账套到期时间（为空表示永不过期）
        /// </summary>
        public DateTime? ExpireTime { get; set; }

        /// <summary>
        /// 是否已完成数据库与业务表初始化
        /// </summary>
        public bool IsInitialized { get; set; }

        /// <summary>
        /// 最近一次初始化/同步表时间
        /// </summary>
        public DateTime? InitializedTime { get; set; }

        /// <summary>
        /// 是否启用
        /// </summary>
        public bool IsEnabled { get; set; } = true;

        /// <summary>
        /// 账套描述/备注
        /// </summary>
        public string? Descripts { get; set; }
    }

    /// <summary>
    /// 系统账套新增/修改入参
    /// </summary>
    public class SysTenantSaveDto
    {
        /// <summary>
        /// 主键 ID（新增时可不传，修改时以路由为准）
        /// </summary>
        public long? Id { get; set; }

        /// <summary>
        /// 账套编码（全局唯一，仅允许字母/数字/下划线/连字符，以字母或数字开头）
        /// </summary>
        [Required(ErrorMessage = "账套编码不能为空")]
        [StringLength(64, ErrorMessage = "账套编码长度不能超过64")]
        public string TenantCode { get; set; } = string.Empty;

        /// <summary>
        /// 账套名称
        /// </summary>
        [Required(ErrorMessage = "账套名称不能为空")]
        [StringLength(128, ErrorMessage = "账套名称长度不能超过128")]
        public string TenantName { get; set; } = string.Empty;

        /// <summary>
        /// 独立数据库名称（同一目标服务器下唯一；已初始化的账套不允许修改）
        /// </summary>
        [Required(ErrorMessage = "账套数据库名不能为空")]
        [StringLength(64, ErrorMessage = "账套数据库名长度不能超过64")]
        public string DatabaseName { get; set; } = string.Empty;

        /// <summary>
        /// 是否选择其他自定义数据库服务器（默认 <c>false</c>，沿用数据中心服务器；已初始化账套不允许切换服务器）
        /// </summary>
        public bool UseCustomServer { get; set; }

        /// <summary>
        /// 自定义数据库类型（可选，如 SqlServer / MySql / PostgreSQL / Sqlite；留空时继承数据中心数据库类型）
        /// </summary>
        [StringLength(32, ErrorMessage = "数据库类型长度不能超过32")]
        public string? DbType { get; set; }

        /// <summary>
        /// 自定义数据库服务器地址（当 <see cref="UseCustomServer"/> 为 <c>true</c> 时必填，如 IP、主机名、实例名或 SQLite 目录路径）
        /// </summary>
        [StringLength(256, ErrorMessage = "数据库服务器地址长度不能超过256")]
        public string? DbServer { get; set; }

        /// <summary>
        /// 自定义数据库服务器端口（可选，1~65535；留空使用对应数据库引擎默认端口）
        /// </summary>
        [Range(1, 65535, ErrorMessage = "数据库端口号必须在1到65535之间")]
        public int? DbPort { get; set; }

        /// <summary>
        /// 自定义数据库登录账号（当 <see cref="UseCustomServer"/> 为 <c>true</c> 且非 SQLite 时必填）
        /// </summary>
        [StringLength(128, ErrorMessage = "数据库账号长度不能超过128")]
        public string? DbUserName { get; set; }

        /// <summary>
        /// 自定义数据库登录密码（新增跨服账套时必填；修改账套时留空表示保持原有已加密密码不变）
        /// </summary>
        [StringLength(256, ErrorMessage = "数据库密码长度不能超过256")]
        public string? DbPassword { get; set; }

        /// <summary>
        /// 联系人姓名
        /// </summary>
        [StringLength(64, ErrorMessage = "联系人姓名长度不能超过64")]
        public string? ContactName { get; set; }

        /// <summary>
        /// 联系电话
        /// </summary>
        [StringLength(32, ErrorMessage = "联系电话长度不能超过32")]
        public string? ContactPhone { get; set; }

        /// <summary>
        /// 账套到期时间（为空表示永不过期）
        /// </summary>
        public DateTime? ExpireTime { get; set; }

        /// <summary>
        /// 是否启用（默认 true）
        /// </summary>
        public bool IsEnabled { get; set; } = true;

        /// <summary>
        /// 账套描述/备注
        /// </summary>
        [StringLength(500, ErrorMessage = "账套描述长度不能超过500")]
        public string? Descripts { get; set; }

        /// <summary>
        /// 新建账套时是否自动创建独立数据库并同步全部业务实体表（仅新增时生效，默认 true）
        /// </summary>
        public bool AutoInitializeDatabase { get; set; } = true;
    }

    /// <summary>
    /// 系统账套启用/禁用状态变更入参
    /// </summary>
    public class SysTenantStatusDto
    {
        /// <summary>
        /// 是否启用（<c>true</c>-启用，<c>false</c>-禁用）
        /// </summary>
        public bool IsEnabled { get; set; }
    }

    /// <summary>
    /// 账套数据库初始化入参（仅同步 BusinessEntities 下的业务表结构，不包含种子数据）
    /// </summary>
    public class SysTenantInitRequestDto
    {
        /// <summary>
        /// 目标账套编码（可选；未传时自动取当前请求上下文中的账套标识，即 JWT <c>tenant_id</c> Claim 或 <c>X-Tenant-Id</c> 请求头）
        /// </summary>
        [StringLength(64, ErrorMessage = "账套编码长度不能超过64")]
        public string? TenantCode { get; set; }
    }

    /// <summary>
    /// 账套数据库初始化/业务表同步结果
    /// </summary>
    public class SysTenantInitResultDto
    {
        /// <summary>
        /// 账套主键 ID
        /// </summary>
        public long TenantId { get; set; }

        /// <summary>
        /// 账套编码
        /// </summary>
        public string TenantCode { get; set; } = string.Empty;

        /// <summary>
        /// 账套独立数据库名
        /// </summary>
        public string DatabaseName { get; set; } = string.Empty;

        /// <summary>
        /// 是否使用其他自定义数据库服务器
        /// </summary>
        public bool UseCustomServer { get; set; }

        /// <summary>
        /// 数据库类型名称
        /// </summary>
        public string DbType { get; set; } = string.Empty;

        /// <summary>
        /// 自定义数据库服务器地址（默认同服时为空）
        /// </summary>
        public string? DbServer { get; set; }

        /// <summary>
        /// 自定义数据库服务器端口
        /// </summary>
        public int? DbPort { get; set; }

        /// <summary>
        /// 本次已初始化/同步的业务实体表名列表
        /// </summary>
        public List<string> InitializedTables { get; set; } = [];

        /// <summary>
        /// 初始化完成时间
        /// </summary>
        public DateTime InitializedAt { get; set; }
    }

    /// <summary>
    /// 账套数据库连接保存前探测入参（用于在新建或编辑账套前验证目标服务器地址与数据库账号密码是否连通）
    /// </summary>
    public class SysTenantConnectionTestRequestDto
    {
        /// <summary>
        /// 已存在账套的主键 ID（可选；编辑已有跨服账套且未重新输入密码时，可复用该账套已保存的加密密码进行测试）
        /// </summary>
        public long? TenantId { get; set; }

        /// <summary>
        /// 目标数据库名称（可选，用于校验命名规范或在 SQLite 场景下检查对应库文件状态）
        /// </summary>
        [StringLength(64, ErrorMessage = "账套数据库名长度不能超过64")]
        public string? DatabaseName { get; set; }

        /// <summary>
        /// 是否连接其他自定义数据库服务器（<c>false</c>-测试数据中心默认服务器，<c>true</c>-测试自定义服务器）
        /// </summary>
        public bool UseCustomServer { get; set; }

        /// <summary>
        /// 自定义数据库类型（可选，为空时继承数据中心数据库类型）
        /// </summary>
        [StringLength(32, ErrorMessage = "数据库类型长度不能超过32")]
        public string? DbType { get; set; }

        /// <summary>
        /// 自定义数据库服务器地址
        /// </summary>
        [StringLength(256, ErrorMessage = "数据库服务器地址长度不能超过256")]
        public string? DbServer { get; set; }

        /// <summary>
        /// 自定义数据库服务器端口（可选，1~65535）
        /// </summary>
        [Range(1, 65535, ErrorMessage = "数据库端口号必须在1到65535之间")]
        public int? DbPort { get; set; }

        /// <summary>
        /// 自定义数据库登录账号
        /// </summary>
        [StringLength(128, ErrorMessage = "数据库账号长度不能超过128")]
        public string? DbUserName { get; set; }

        /// <summary>
        /// 自定义数据库登录密码
        /// </summary>
        [StringLength(256, ErrorMessage = "数据库密码长度不能超过256")]
        public string? DbPassword { get; set; }
    }

    /// <summary>
    /// 账套数据库连接连通性测试结果
    /// </summary>
    public class SysTenantConnectionTestResultDto
    {
        /// <summary>
        /// 账套主键 ID（保存前探测时为 0）
        /// </summary>
        public long TenantId { get; set; }

        /// <summary>
        /// 账套编码（保存前探测时为空字符串）
        /// </summary>
        public string TenantCode { get; set; } = string.Empty;

        /// <summary>
        /// 账套独立数据库名
        /// </summary>
        public string DatabaseName { get; set; } = string.Empty;

        /// <summary>
        /// 是否使用其他自定义数据库服务器
        /// </summary>
        public bool UseCustomServer { get; set; }

        /// <summary>
        /// 数据库类型名称
        /// </summary>
        public string DbType { get; set; } = string.Empty;

        /// <summary>
        /// 自定义数据库服务器地址（默认同服时为空）
        /// </summary>
        public string? DbServer { get; set; }

        /// <summary>
        /// 自定义数据库服务器端口
        /// </summary>
        public int? DbPort { get; set; }

        /// <summary>
        /// 数据库连接是否连通
        /// </summary>
        public bool Connected { get; set; }

        /// <summary>
        /// 连通性检测结果说明
        /// </summary>
        public string Message { get; set; } = string.Empty;

        /// <summary>
        /// 本次检测耗时（毫秒）
        /// </summary>
        public long ElapsedMs { get; set; }
    }
}
