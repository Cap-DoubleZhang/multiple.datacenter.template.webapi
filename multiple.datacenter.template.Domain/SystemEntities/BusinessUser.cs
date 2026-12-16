using SqlSugar;
using multiple.datacenter.template.Common.Tenancy;

namespace multiple.datacenter.template.Domain.SystemEntities
{
    /// <summary>
    /// 业务用户信息表（数据中心表，全局独立管理，不绑定具体账套）
    /// </summary>
    [Tenant(TenancyConstants.DataCenterConfigId)]
    [SugarTable("Business_User", "业务用户表")]
    [SugarIndex("IX_Business_User_UserLoginName", nameof(UserLoginName), OrderByType.Asc)]
    public class BusinessUser : EntityExtend
    {
        /// <summary>
        /// 用户登录名（全局唯一）
        /// </summary>
        [SugarColumn(ColumnDescription = "用户登录名", Length = 64, IsNullable = false)]
        public string UserLoginName { get; set; } = string.Empty;

        /// <summary>
        /// 用户密码哈希值（采用 PBKDF2 加盐哈希安全存储，不保存明文）
        /// </summary>
        [SugarColumn(ColumnDescription = "用户密码哈希", Length = 256, IsNullable = false)]
        public string UserPassword { get; set; } = string.Empty;

        /// <summary>
        /// 用户显示名/姓名
        /// </summary>
        [SugarColumn(ColumnDescription = "显示名/姓名", Length = 64, IsNullable = true)]
        public string? UserShowName { get; set; }

        /// <summary>
        /// 手机号码
        /// </summary>
        [SugarColumn(ColumnDescription = "手机号", Length = 32, IsNullable = true)]
        public string? Phone { get; set; }

        /// <summary>
        /// 电子邮箱
        /// </summary>
        [SugarColumn(ColumnDescription = "邮箱", Length = 128, IsNullable = true)]
        public string? Email { get; set; }

        /// <summary>
        /// 是否启用（<c>true</c>-启用，<c>false</c>-禁用）
        /// </summary>
        [SugarColumn(ColumnDescription = "是否启用", DefaultValue = "1")]
        public bool IsEnabled { get; set; } = true;

        /// <summary>
        /// 用户描述/备注
        /// </summary>
        [SugarColumn(ColumnDescription = "用户描述/备注", Length = 500, IsNullable = true)]
        public string? Descripts { get; set; }
    }
}
