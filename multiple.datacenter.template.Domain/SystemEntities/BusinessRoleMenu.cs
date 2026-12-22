using SqlSugar;
using multiple.datacenter.template.Common.Tenancy;

namespace multiple.datacenter.template.Domain.SystemEntities
{
    /// <summary>
    /// 业务角色与业务菜单关联表（数据中心表）
    /// </summary>
    [Tenant(TenancyConstants.DataCenterConfigId)]
    [SugarTable("Business_Role_Menu", "业务角色菜单关联表")]
    [SugarIndex("IX_Business_Role_Menu_RoleId_MenuId", nameof(RoleId), OrderByType.Asc, nameof(MenuId), OrderByType.Asc)]
    [SugarIndex("IX_Business_Role_Menu_MenuId", nameof(MenuId), OrderByType.Asc)]
    public class BusinessRoleMenu : EntityExtend
    {
        /// <summary>
        /// 业务角色主键 ID（关联 Business_Role.Id）
        /// </summary>
        [SugarColumn(ColumnDescription = "业务角色ID", IsNullable = false)]
        public long RoleId { get; set; }

        /// <summary>
        /// 业务菜单主键 ID（关联 Business_Menu.Id）
        /// </summary>
        [SugarColumn(ColumnDescription = "业务菜单ID", IsNullable = false)]
        public long MenuId { get; set; }
    }
}
