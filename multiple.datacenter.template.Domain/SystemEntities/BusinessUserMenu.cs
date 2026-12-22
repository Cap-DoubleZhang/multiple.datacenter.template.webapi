using SqlSugar;
using multiple.datacenter.template.Common.Tenancy;

namespace multiple.datacenter.template.Domain.SystemEntities
{
    /// <summary>
    /// 业务用户与业务菜单直接关联表（数据中心表）。
    /// 支持在业务角色权限之外，为指定业务用户单独关联或补充指定业务菜单/按钮权限。
    /// </summary>
    [Tenant(TenancyConstants.DataCenterConfigId)]
    [SugarTable("Business_User_Menu", "业务用户菜单关联表")]
    [SugarIndex("IX_Business_User_Menu_UserId_MenuId", nameof(UserId), OrderByType.Asc, nameof(MenuId), OrderByType.Asc)]
    [SugarIndex("IX_Business_User_Menu_MenuId", nameof(MenuId), OrderByType.Asc)]
    public class BusinessUserMenu : EntityExtend
    {
        /// <summary>
        /// 业务用户主键 ID（关联 Business_User.Id）
        /// </summary>
        [SugarColumn(ColumnDescription = "业务用户ID", IsNullable = false)]
        public long UserId { get; set; }

        /// <summary>
        /// 业务菜单主键 ID（关联 Business_Menu.Id）
        /// </summary>
        [SugarColumn(ColumnDescription = "业务菜单ID", IsNullable = false)]
        public long MenuId { get; set; }
    }
}
