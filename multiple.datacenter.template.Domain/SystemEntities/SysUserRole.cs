using SqlSugar;
using multiple.datacenter.template.Common.Tenancy;

namespace multiple.datacenter.template.Domain.SystemEntities
{
    /// <summary>
    /// 用户角色关联表（数据中心表）
    /// </summary>
    [Tenant(TenancyConstants.DataCenterConfigId)]
    [SugarTable("Sys_User_Role", "用户角色关联表")]
    [SugarIndex("IX_Sys_User_Role_UserId_RoleId", nameof(UserId), OrderByType.Asc, nameof(RoleId), OrderByType.Asc)]
    [SugarIndex("IX_Sys_User_Role_RoleId", nameof(RoleId), OrderByType.Asc)]
    public class SysUserRole : EntityExtend
    {
        /// <summary>
        /// 系统用户主键 ID（关联 Sys_User.Id）
        /// </summary>
        [SugarColumn(ColumnDescription = "用户ID", IsNullable = false)]
        public long UserId { get; set; }

        /// <summary>
        /// 系统角色主键 ID（关联 Sys_Role.Id）
        /// </summary>
        [SugarColumn(ColumnDescription = "角色ID", IsNullable = false)]
        public long RoleId { get; set; }
    }
}
