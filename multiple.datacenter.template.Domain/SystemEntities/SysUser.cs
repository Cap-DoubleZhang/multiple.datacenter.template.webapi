using SqlSugar;
using multiple.datacenter.template.Common.Tenancy;

namespace multiple.datacenter.template.Domain.SystemEntities
{
    /// <summary>
    /// 用户登录信息表（数据中心表）
    /// </summary>
    [Tenant(TenancyConstants.DataCenterConfigId)]
    [SugarTable("Sys_User", "系统用户表")]
    public class SysUser : EntityExtend
    {
        /// <summary>
        /// 用户登录名（全局唯一）
        /// </summary>
        [SugarColumn(ColumnDescription = "用户登录名", Length = 64, IsNullable = false)]
        public string UserLoginName { get; set; } = string.Empty;

        /// <summary>
        /// 用户密码哈希值（采用加盐哈希安全存储，不保存明文）
        /// </summary>
        [SugarColumn(ColumnDescription = "用户密码", Length = 256, IsNullable = false)]
        public string UserPassword { get; set; } = string.Empty;

        /// <summary>
        /// 用户显示昵称
        /// </summary>
        [SugarColumn(ColumnDescription = "昵称", Length = 64, IsNullable = true)]
        public string? UserShowName { get; set; }

        /// <summary>
        /// 是否启用（禁用后禁止登录并拒绝已有令牌访问）
        /// </summary>
        [SugarColumn(ColumnDescription = "是否启用", DefaultValue = "1")]
        public bool IsEnabled { get; set; } = true;

        /// <summary>
        /// 用户描述/备注
        /// </summary>
        [SugarColumn(ColumnDescription = "用户描述/备注", Length = 500, IsNullable = true)]
        public string? Descripts { get; set; }

        /// <summary>
        /// 累计登录成功次数
        /// </summary>
        [SugarColumn(ColumnDescription = "登录次数")]
        public int LoginTimes { get; set; }

        /// <summary>
        /// 最近一次登录时间
        /// </summary>
        [SugarColumn(ColumnDescription = "最近登录时间", IsNullable = true)]
        public DateTime? LastLoginTime { get; set; }

        /// <summary>
        /// 最近一次登录客户端 IP 地址
        /// </summary>
        [SugarColumn(ColumnDescription = "最近登录IP", Length = 64, IsNullable = true)]
        public string? LastLoginIP { get; set; }

        /// <summary>
        /// 令牌版本号（退出登录、修改/重置密码或禁用用户时自增，使旧访问令牌立即失效）
        /// </summary>
        [SugarColumn(ColumnDescription = "令牌版本号", DefaultValue = "1")]
        public int TokenVersion { get; set; } = 1;
    }
}
