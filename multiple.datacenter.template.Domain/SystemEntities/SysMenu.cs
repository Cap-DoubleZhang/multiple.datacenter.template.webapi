using SqlSugar;
using multiple.datacenter.template.Common.Tenancy;

namespace multiple.datacenter.template.Domain.SystemEntities
{
    /// <summary>
    /// 系统菜单表（数据中心表）
    /// </summary>
    [Tenant(TenancyConstants.DataCenterConfigId)]
    [SugarTable("Sys_Menu", "系统菜单表")]
    [SugarIndex("IX_Sys_Menu_MenuCode", nameof(MenuCode), OrderByType.Asc)]
    [SugarIndex("IX_Sys_Menu_ParentId", nameof(ParentId), OrderByType.Asc)]
    public class SysMenu : EntityExtend
    {
        /// <summary>
        /// 父级菜单 ID（0 表示顶级菜单）
        /// </summary>
        [SugarColumn(ColumnDescription = "父级菜单ID（0表示顶级）")]
        public long ParentId { get; set; }

        /// <summary>
        /// 菜单/按钮名称
        /// </summary>
        [SugarColumn(ColumnDescription = "菜单/按钮名称", Length = 64, IsNullable = false)]
        public string MenuName { get; set; } = string.Empty;

        /// <summary>
        /// 菜单唯一编码（例如 system、system:user）
        /// </summary>
        [SugarColumn(ColumnDescription = "菜单编码", Length = 64, IsNullable = false)]
        public string MenuCode { get; set; } = string.Empty;

        /// <summary>
        /// 菜单类型（1-目录，2-菜单，3-按钮）
        /// </summary>
        [SugarColumn(ColumnDescription = "菜单类型（1-目录，2-菜单，3-按钮）")]
        public int MenuType { get; set; } = 2;

        /// <summary>
        /// 前端路由路径
        /// </summary>
        [SugarColumn(ColumnDescription = "前端路由路径", Length = 256, IsNullable = true)]
        public string? RoutePath { get; set; }

        /// <summary>
        /// 前端组件路径
        /// </summary>
        [SugarColumn(ColumnDescription = "前端组件路径", Length = 256, IsNullable = true)]
        public string? Component { get; set; }

        /// <summary>
        /// 权限标识（例如 sys:user:list）
        /// </summary>
        [SugarColumn(ColumnDescription = "权限标识", Length = 128, IsNullable = true)]
        public string? PermCode { get; set; }

        /// <summary>
        /// 菜单图标
        /// </summary>
        [SugarColumn(ColumnDescription = "菜单图标", Length = 64, IsNullable = true)]
        public string? Icon { get; set; }

        /// <summary>
        /// 显示排序号（升序）
        /// </summary>
        [SugarColumn(ColumnDescription = "排序号")]
        public int SortOrder { get; set; }

        /// <summary>
        /// 是否在菜单栏显示
        /// </summary>
        [SugarColumn(ColumnDescription = "是否显示")]
        public bool IsVisible { get; set; } = true;

        /// <summary>
        /// 是否启用
        /// </summary>
        [SugarColumn(ColumnDescription = "是否启用")]
        public bool IsEnabled { get; set; } = true;

        /// <summary>
        /// 菜单描述/备注
        /// </summary>
        [SugarColumn(ColumnDescription = "菜单描述/备注", Length = 500, IsNullable = true)]
        public string? Descripts { get; set; }
    }
}
