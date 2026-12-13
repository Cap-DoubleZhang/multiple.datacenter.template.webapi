using SqlSugar;
using multiple.datacenter.template.Common.Tenancy;

namespace multiple.datacenter.template.Domain.SystemEntities
{
    /// <summary>
    /// 系统角色表（数据中心表）
    /// </summary>
    [Tenant(TenancyConstants.DataCenterConfigId)]
    [SugarTable("Sys_Role", "系统角色表")]
    [SugarIndex("IX_Sys_Role_RoleCode", nameof(RoleCode), OrderByType.Asc)]
    public class SysRole : EntityExtend
    {
        /// <summary>
        /// 角色编码（唯一，例如 super_admin、operator）
        /// </summary>
        [SugarColumn(ColumnDescription = "角色编码", Length = 64, IsNullable = false)]
        public string RoleCode { get; set; } = string.Empty;

        /// <summary>
        /// 角色名称
        /// </summary>
        [SugarColumn(ColumnDescription = "角色名称", Length = 64, IsNullable = false)]
        public string RoleName { get; set; } = string.Empty;

        /// <summary>
        /// 数据权限范围（1-全部数据，2-自定义租户）
        /// </summary>
        [SugarColumn(ColumnDescription = "数据权限范围（1-全部，2-自定义租户）")]
        public int DataScope { get; set; } = 1;

        /// <summary>
        /// 显示排序号（升序）
        /// </summary>
        [SugarColumn(ColumnDescription = "排序号")]
        public int SortOrder { get; set; }

        /// <summary>
        /// 是否启用
        /// </summary>
        [SugarColumn(ColumnDescription = "是否启用")]
        public bool IsEnabled { get; set; } = true;

        /// <summary>
        /// 角色描述/备注
        /// </summary>
        [SugarColumn(ColumnDescription = "角色描述/备注", Length = 500, IsNullable = true)]
        public string? Descripts { get; set; }
    }
}
