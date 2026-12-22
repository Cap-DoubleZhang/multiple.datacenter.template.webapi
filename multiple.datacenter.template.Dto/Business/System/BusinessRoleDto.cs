using System.ComponentModel.DataAnnotations;

namespace multiple.datacenter.template.Dto.Business.System
{
    /// <summary>
    /// 业务角色查询条件
    /// </summary>
    public class BusinessRoleSearchDto : PageSearchDto
    {
        /// <summary>
        /// 关键字（模糊匹配角色编码或角色名称）
        /// </summary>
        public string? Keyword { get; set; }

        /// <summary>
        /// 角色编码（模糊匹配）
        /// </summary>
        public string? RoleCode { get; set; }

        /// <summary>
        /// 角色名称（模糊匹配）
        /// </summary>
        public string? RoleName { get; set; }

        /// <summary>
        /// 是否启用筛选
        /// </summary>
        public bool? IsEnabled { get; set; }
    }

    /// <summary>
    /// 业务角色返回结果
    /// </summary>
    public class BusinessRoleResultDto : EntityExtendDto
    {
        /// <summary>
        /// 角色编码
        /// </summary>
        public string RoleCode { get; set; } = string.Empty;

        /// <summary>
        /// 角色名称
        /// </summary>
        public string RoleName { get; set; } = string.Empty;

        /// <summary>
        /// 数据权限范围（1-全部数据，2-本部门数据，3-仅本人数据）
        /// </summary>
        public int DataScope { get; set; } = 1;

        /// <summary>
        /// 排序号
        /// </summary>
        public int SortOrder { get; set; }

        /// <summary>
        /// 是否启用
        /// </summary>
        public bool IsEnabled { get; set; } = true;

        /// <summary>
        /// 角色描述/备注
        /// </summary>
        public string? Descripts { get; set; }

        /// <summary>
        /// 角色已绑定的业务菜单 ID 列表
        /// </summary>
        public List<long> MenuIds { get; set; } = [];
    }

    /// <summary>
    /// 业务角色新增/修改入参
    /// </summary>
    public class BusinessRoleSaveDto
    {
        /// <summary>
        /// 主键 ID（新增时可不传，修改时以路由或此字段为准）
        /// </summary>
        public long? Id { get; set; }

        /// <summary>
        /// 角色编码
        /// </summary>
        [Required(ErrorMessage = "角色编码不能为空")]
        [StringLength(64, ErrorMessage = "角色编码长度不能超过64")]
        public string RoleCode { get; set; } = string.Empty;

        /// <summary>
        /// 角色名称
        /// </summary>
        [Required(ErrorMessage = "角色名称不能为空")]
        [StringLength(64, ErrorMessage = "角色名称长度不能超过64")]
        public string RoleName { get; set; } = string.Empty;

        /// <summary>
        /// 数据权限范围（1-全部数据，2-本部门数据，3-仅本人数据）
        /// </summary>
        [Range(1, 10, ErrorMessage = "数据权限范围取值无效")]
        public int DataScope { get; set; } = 1;

        /// <summary>
        /// 排序号
        /// </summary>
        public int SortOrder { get; set; }

        /// <summary>
        /// 是否启用
        /// </summary>
        public bool IsEnabled { get; set; } = true;

        /// <summary>
        /// 角色描述/备注
        /// </summary>
        [StringLength(500, ErrorMessage = "角色描述长度不能超过500")]
        public string? Descripts { get; set; }

        /// <summary>
        /// 可选：同步绑定的业务菜单 ID 列表（修改时不传/为 null 表示保持原绑定不变；传空数组表示清空绑定）
        /// </summary>
        public List<long>? MenuIds { get; set; }
    }

    /// <summary>
    /// 业务角色关联菜单结果
    /// </summary>
    public class BusinessRoleMenuResultDto
    {
        /// <summary>
        /// 业务角色主键 ID
        /// </summary>
        public long RoleId { get; set; }

        /// <summary>
        /// 已绑定的业务菜单 ID 列表
        /// </summary>
        public List<long> MenuIds { get; set; } = [];

        /// <summary>
        /// 已绑定的业务菜单平铺列表
        /// </summary>
        public List<BusinessMenuResultDto> Menus { get; set; } = [];

        /// <summary>
        /// 已绑定的业务菜单树
        /// </summary>
        public List<BusinessMenuTreeDto> MenuTree { get; set; } = [];
    }
}
