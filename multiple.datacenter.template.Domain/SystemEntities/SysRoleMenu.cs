using SqlSugar;
using multiple.datacenter.template.Common.Tenancy;

namespace multiple.datacenter.template.Domain.SystemEntities
{
    /// <summary>
    /// 角色菜单关联表（数据中心表）
    /// </summary>
    [Tenant(TenancyConstants.DataCenterConfigId)]
    [SugarTable("Sys_Role_Menu", "角色菜单关联表")]
    [SugarIndex("IX_Sys_Role_Menu_RoleId_MenuId", nameof(RoleId), OrderByType.Asc, nameof(MenuId), OrderByType.Asc)]
    [SugarIndex("IX_Sys_Role_Menu_MenuId", nameof(MenuId), OrderByType.Asc)]
    public class SysRoleMenu : EntityExtend
    {
        /// <summary>
        /// 系统角色主键 ID（关联 Sys_Role.Id）
        /// </summary>
        [SugarColumn(ColumnDescription = "角色ID", IsNullable = false)]
        public long RoleId { get; set; }

        /// <summary>
        /// 系统菜单主键 ID（关联 Sys_Menu.Id）
        /// </summary>
        [SugarColumn(ColumnDescription = "菜单ID", IsNullable = false)]
        public long MenuId { get; set; }
    }
}
