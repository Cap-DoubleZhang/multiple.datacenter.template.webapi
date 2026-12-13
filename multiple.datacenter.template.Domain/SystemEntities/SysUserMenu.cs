using SqlSugar;
using multiple.datacenter.template.Common.Tenancy;

namespace multiple.datacenter.template.Domain.SystemEntities
{
    /// <summary>
    /// 用户菜单直接关联表（数据中心表）
    /// 支持在角色权限之外，为用户单独关联或补充指定菜单权限。
    /// </summary>
    [Tenant(TenancyConstants.DataCenterConfigId)]
    [SugarTable("Sys_User_Menu", "用户菜单关联表")]
    [SugarIndex("IX_Sys_User_Menu_UserId_MenuId", nameof(UserId), OrderByType.Asc, nameof(MenuId), OrderByType.Asc)]
    [SugarIndex("IX_Sys_User_Menu_MenuId", nameof(MenuId), OrderByType.Asc)]
    public class SysUserMenu : EntityExtend
    {
        /// <summary>
        /// 系统用户主键 ID（关联 Sys_User.Id）
        /// </summary>
        [SugarColumn(ColumnDescription = "用户ID", IsNullable = false)]
        public long UserId { get; set; }

        /// <summary>
        /// 系统菜单主键 ID（关联 Sys_Menu.Id）
        /// </summary>
        [SugarColumn(ColumnDescription = "菜单ID", IsNullable = false)]
        public long MenuId { get; set; }
    }
}
