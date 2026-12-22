namespace multiple.datacenter.template.Dto.System
{
    /// <summary>
    /// 数据中心初始化入参
    /// </summary>
    public class DataCenterInitRequestDto
    {
        /// <summary>
        /// 是否在初始化表结构后同步创建默认管理员账号（默认 true，若已存在则跳过）
        /// </summary>
        public bool SeedDefaultAdmin { get; set; } = true;

        /// <summary>
        /// 默认管理员登录名（默认 admin）
        /// </summary>
        public string AdminLoginName { get; set; } = "admin";

        /// <summary>
        /// 默认管理员初始密码（默认 Admin@123）
        /// </summary>
        public string AdminPassword { get; set; } = "Admin@123";

        /// <summary>
        /// 默认管理员昵称（默认 系统管理员）
        /// </summary>
        public string AdminShowName { get; set; } = "系统管理员";
    }

    /// <summary>
    /// 数据中心初始化结果
    /// </summary>
    public class DataCenterInitResultDto
    {
        /// <summary>
        /// 本次已初始化/同步的数据中心表名列表
        /// </summary>
        public List<string> InitializedTables { get; set; } = [];

        /// <summary>
        /// 是否新创建了默认管理员账号（已存在或未开启初始化时为 false）
        /// </summary>
        public bool AdminCreated { get; set; }

        /// <summary>
        /// 默认管理员登录名
        /// </summary>
        public string? AdminLoginName { get; set; }

        /// <summary>
        /// 是否新创建了默认超级管理员角色（super_admin）
        /// </summary>
        public bool DefaultRoleCreated { get; set; }

        /// <summary>
        /// 默认超级管理员角色编码
        /// </summary>
        public string? DefaultRoleCode { get; set; }

        /// <summary>
        /// 本次新创建的默认系统菜单数量
        /// </summary>
        public int DefaultMenusCreatedCount { get; set; }

        /// <summary>
        /// 本次新创建的默认业务菜单数量
        /// </summary>
        public int DefaultBusinessMenusCreatedCount { get; set; }

        /// <summary>
        /// 是否新创建了默认业务管理员角色（business_admin）
        /// </summary>
        public bool DefaultBusinessRoleCreated { get; set; }

        /// <summary>
        /// 默认业务管理员角色编码
        /// </summary>
        public string? DefaultBusinessRoleCode { get; set; }

        /// <summary>
        /// 初始化完成时间
        /// </summary>
        public DateTime InitializedAt { get; set; }
    }

    /// <summary>
    /// 数据中心单张表的初始化状态
    /// </summary>
    public class DataCenterTableStatusDto
    {
        /// <summary>
        /// 实体类名
        /// </summary>
        public string EntityName { get; set; } = string.Empty;

        /// <summary>
        /// 数据库表名
        /// </summary>
        public string TableName { get; set; } = string.Empty;

        /// <summary>
        /// 数据中心库中是否已存在该表
        /// </summary>
        public bool Exists { get; set; }
    }

    /// <summary>
    /// 数据中心状态查询结果
    /// </summary>
    public class DataCenterStatusDto
    {
        /// <summary>
        /// 数据中心连接标识
        /// </summary>
        public string ConfigId { get; set; } = string.Empty;

        /// <summary>
        /// 数据中心数据库类型
        /// </summary>
        public string DbType { get; set; } = string.Empty;

        /// <summary>
        /// 已配置账套数量
        /// </summary>
        public int ConfiguredTenantCount { get; set; }

        /// <summary>
        /// SystemEntities 下各数据中心表的建表状态
        /// </summary>
        public List<DataCenterTableStatusDto> Tables { get; set; } = [];
    }
}
