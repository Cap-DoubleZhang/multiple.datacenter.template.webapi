using SqlSugar;
using multiple.datacenter.template.Common.Tenancy;

namespace multiple.datacenter.template.Domain.SystemEntities
{
    /// <summary>
    /// 业务用户与业务角色关联表（数据中心表）
    /// </summary>
    [Tenant(TenancyConstants.DataCenterConfigId)]
    [SugarTable("Business_User_Role", "业务用户角色关联表")]
    [SugarIndex("IX_Business_User_Role_UserId_RoleId", nameof(UserId), OrderByType.Asc, nameof(RoleId), OrderByType.Asc)]
    [SugarIndex("IX_Business_User_Role_RoleId", nameof(RoleId), OrderByType.Asc)]
    public class BusinessUserRole : EntityExtend
    {
        /// <summary>
        /// 业务用户主键 ID（关联 Business_User.Id）
        /// </summary>
        [SugarColumn(ColumnDescription = "业务用户ID", IsNullable = false)]
        public long UserId { get; set; }

        /// <summary>
        /// 业务角色主键 ID（关联 Business_Role.Id）
        /// </summary>
        [SugarColumn(ColumnDescription = "业务角色ID", IsNullable = false)]
        public long RoleId { get; set; }
    }
}
