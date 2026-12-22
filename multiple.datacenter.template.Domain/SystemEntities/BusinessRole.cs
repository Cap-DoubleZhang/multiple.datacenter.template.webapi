using SqlSugar;
using multiple.datacenter.template.Common.Tenancy;

namespace multiple.datacenter.template.Domain.SystemEntities
{
    /// <summary>
    /// 业务角色表（数据中心表）
    /// </summary>
    [Tenant(TenancyConstants.DataCenterConfigId)]
    [SugarTable("Business_Role", "业务角色表")]
    [SugarIndex("IX_Business_Role_RoleCode", nameof(RoleCode), OrderByType.Asc)]
    public class BusinessRole : EntityExtend
    {
        /// <summary>
        /// 角色编码（全局唯一，例如 business_admin、warehouse_operator）
        /// </summary>
        [SugarColumn(ColumnDescription = "角色编码", Length = 64, IsNullable = false)]
        public string RoleCode { get; set; } = string.Empty;

        /// <summary>
        /// 角色名称
        /// </summary>
        [SugarColumn(ColumnDescription = "角色名称", Length = 64, IsNullable = false)]
        public string RoleName { get; set; } = string.Empty;

        /// <summary>
        /// 数据权限范围（1-全部数据，2-本部门数据，3-仅本人数据）
        /// </summary>
        [SugarColumn(ColumnDescription = "数据权限范围（1-全部，2-本部门，3-仅本人）")]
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
