using SqlSugar;
using multiple.datacenter.template.Common.Tenancy;

namespace multiple.datacenter.template.Domain.SystemEntities
{
    /// <summary>
    /// 系统账套（租户）信息表（数据中心表，用于管理独立账套元数据与独立库连接配置）。
    /// 默认沿用数据中心服务器配置并结合 <see cref="DatabaseName"/> 自动拼装连接串；
    /// 当 <see cref="UseCustomServer"/> 为 <c>true</c> 时，支持指向其他独立数据库服务器并以 AES-256-GCM 密文存储数据库密码。
    /// </summary>
    [Tenant(TenancyConstants.DataCenterConfigId)]
    [SugarTable("Sys_Tenant", "系统账套表")]
    [SugarIndex("IX_Sys_Tenant_TenantCode", nameof(TenantCode), OrderByType.Asc)]
    [SugarIndex("IX_Sys_Tenant_DatabaseName", nameof(DatabaseName), OrderByType.Asc)]
    public class SysTenant : EntityExtend
    {
        /// <summary>
        /// 账套编码（全局唯一，忽略大小写；对应请求头 <c>X-Tenant-Id</c> 与 JWT <c>tenant_id</c> Claim）
        /// </summary>
        [SugarColumn(ColumnDescription = "账套编码", Length = 64, IsNullable = false)]
        public string TenantCode { get; set; } = string.Empty;

        /// <summary>
        /// 账套名称
        /// </summary>
        [SugarColumn(ColumnDescription = "账套名称", Length = 128, IsNullable = false)]
        public string TenantName { get; set; } = string.Empty;

        /// <summary>
        /// 账套独立数据库名称（同一目标服务器下唯一，忽略大小写）
        /// </summary>
        [SugarColumn(ColumnDescription = "独立数据库名", Length = 64, IsNullable = false)]
        public string DatabaseName { get; set; } = string.Empty;

        /// <summary>
        /// 是否使用其他自定义数据库服务器（<c>false</c>-沿用数据中心服务器，<c>true</c>-使用自定义服务器与独立账号密码）
        /// </summary>
        [SugarColumn(ColumnDescription = "是否使用自定义数据库服务器", DefaultValue = "0")]
        public bool UseCustomServer { get; set; }

        /// <summary>
        /// 自定义服务器数据库类型（如 SqlServer / MySql / PostgreSQL / Sqlite；为空时继承数据中心数据库类型）
        /// </summary>
        [SugarColumn(ColumnDescription = "自定义数据库类型", Length = 32, IsNullable = true)]
        public string? DbType { get; set; }

        /// <summary>
        /// 自定义数据库服务器地址（IP、主机名、SQL Server 实例名或 SQLite 目录路径）
        /// </summary>
        [SugarColumn(ColumnDescription = "自定义数据库服务器地址", Length = 256, IsNullable = true)]
        public string? DbServer { get; set; }

        /// <summary>
        /// 自定义数据库服务器端口（为空时使用对应数据库引擎默认端口）
        /// </summary>
        [SugarColumn(ColumnDescription = "自定义数据库服务器端口", IsNullable = true)]
        public int? DbPort { get; set; }

        /// <summary>
        /// 自定义数据库登录账号
        /// </summary>
        [SugarColumn(ColumnDescription = "自定义数据库登录账号", Length = 128, IsNullable = true)]
        public string? DbUserName { get; set; }

        /// <summary>
        /// 自定义数据库登录密码密文（AES-256-GCM 认证加密存储，运行时自动解密建连，禁止对外返回）
        /// </summary>
        [SugarColumn(ColumnDescription = "自定义数据库登录密码密文", Length = 512, IsNullable = true)]
        public string? DbPasswordEncrypted { get; set; }

        /// <summary>
        /// 账套联系人姓名
        /// </summary>
        [SugarColumn(ColumnDescription = "联系人", Length = 64, IsNullable = true)]
        public string? ContactName { get; set; }

        /// <summary>
        /// 账套联系电话
        /// </summary>
        [SugarColumn(ColumnDescription = "联系电话", Length = 32, IsNullable = true)]
        public string? ContactPhone { get; set; }

        /// <summary>
        /// 账套到期时间（为空表示永不过期；超过该时间后将拒绝该账套的登录与业务路由）
        /// </summary>
        [SugarColumn(ColumnDescription = "到期时间", IsNullable = true)]
        public DateTime? ExpireTime { get; set; }

        /// <summary>
        /// 是否已完成物理建库与业务表初始化
        /// </summary>
        [SugarColumn(ColumnDescription = "是否已初始化库表", DefaultValue = "0")]
        public bool IsInitialized { get; set; }

        /// <summary>
        /// 最近一次数据库建库/业务表同步完成时间
        /// </summary>
        [SugarColumn(ColumnDescription = "最近初始化时间", IsNullable = true)]
        public DateTime? InitializedTime { get; set; }

        /// <summary>
        /// 是否启用（<c>true</c>-启用，<c>false</c>-禁用；禁用后拒绝该账套的登录与业务路由）
        /// </summary>
        [SugarColumn(ColumnDescription = "是否启用", DefaultValue = "1")]
        public bool IsEnabled { get; set; } = true;

        /// <summary>
        /// 账套描述/备注
        /// </summary>
        [SugarColumn(ColumnDescription = "账套描述/备注", Length = 500, IsNullable = true)]
        public string? Descripts { get; set; }
    }
}
