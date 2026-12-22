using System.ComponentModel.DataAnnotations;

namespace multiple.datacenter.template.Dto.Business.System
{
    /// <summary>
    /// 业务菜单查询条件
    /// </summary>
    public class BusinessMenuSearchDto : PageSearchDto
    {
        /// <summary>
        /// 关键字（模糊匹配菜单名称、菜单编码或权限标识）
        /// </summary>
        public string? Keyword { get; set; }

        /// <summary>
        /// 菜单名称（模糊匹配）
        /// </summary>
        public string? MenuName { get; set; }

        /// <summary>
        /// 菜单编码（模糊匹配）
        /// </summary>
        public string? MenuCode { get; set; }

        /// <summary>
        /// 父级菜单 ID
        /// </summary>
        public long? ParentId { get; set; }

        /// <summary>
        /// 菜单类型（1-目录，2-菜单，3-按钮）
        /// </summary>
        public int? MenuType { get; set; }

        /// <summary>
        /// 是否显示筛选
        /// </summary>
        public bool? IsVisible { get; set; }

        /// <summary>
        /// 是否启用筛选
        /// </summary>
        public bool? IsEnabled { get; set; }
    }

    /// <summary>
    /// 业务菜单返回结果
    /// </summary>
    public class BusinessMenuResultDto : EntityExtendDto
    {
        /// <summary>
        /// 父级菜单 ID（0 表示顶级菜单）
        /// </summary>
        public long ParentId { get; set; }

        /// <summary>
        /// 菜单/按钮名称
        /// </summary>
        public string MenuName { get; set; } = string.Empty;

        /// <summary>
        /// 菜单编码
        /// </summary>
        public string MenuCode { get; set; } = string.Empty;

        /// <summary>
        /// 菜单类型（1-目录，2-菜单，3-按钮）
        /// </summary>
        public int MenuType { get; set; } = 2;

        /// <summary>
        /// 前端路由路径
        /// </summary>
        public string? RoutePath { get; set; }

        /// <summary>
        /// 前端组件路径
        /// </summary>
        public string? Component { get; set; }

        /// <summary>
        /// 权限标识
        /// </summary>
        public string? PermCode { get; set; }

        /// <summary>
        /// 菜单图标
        /// </summary>
        public string? Icon { get; set; }

        /// <summary>
        /// 排序号
        /// </summary>
        public int SortOrder { get; set; }

        /// <summary>
        /// 是否显示
        /// </summary>
        public bool IsVisible { get; set; } = true;

        /// <summary>
        /// 是否启用
        /// </summary>
        public bool IsEnabled { get; set; } = true;

        /// <summary>
        /// 菜单描述/备注
        /// </summary>
        public string? Descripts { get; set; }
    }

    /// <summary>
    /// 业务菜单树节点返回结果
    /// </summary>
    public class BusinessMenuTreeDto : BusinessMenuResultDto
    {
        /// <summary>
        /// 子菜单集合
        /// </summary>
        public List<BusinessMenuTreeDto> Children { get; set; } = [];
    }

    /// <summary>
    /// 业务菜单新增/修改入参
    /// </summary>
    public class BusinessMenuSaveDto
    {
        /// <summary>
        /// 主键ID（新增时可不传，修改时以路由或此字段为准）
        /// </summary>
        public long? Id { get; set; }

        /// <summary>
        /// 父级菜单 ID（0 表示顶级菜单）
        /// </summary>
        [Range(0, long.MaxValue, ErrorMessage = "父级菜单ID不能小于0")]
        public long ParentId { get; set; }

        /// <summary>
        /// 菜单/按钮名称
        /// </summary>
        [Required(ErrorMessage = "菜单名称不能为空")]
        [StringLength(64, ErrorMessage = "菜单名称长度不能超过64")]
        public string MenuName { get; set; } = string.Empty;

        /// <summary>
        /// 菜单唯一编码
        /// </summary>
        [Required(ErrorMessage = "菜单编码不能为空")]
        [StringLength(64, ErrorMessage = "菜单编码长度不能超过64")]
        public string MenuCode { get; set; } = string.Empty;

        /// <summary>
        /// 菜单类型（1-目录，2-菜单，3-按钮）
        /// </summary>
        [Range(1, 3, ErrorMessage = "菜单类型必须为 1（目录）、2（菜单）或 3（按钮）")]
        public int MenuType { get; set; } = 2;

        /// <summary>
        /// 前端路由路径
        /// </summary>
        [StringLength(256, ErrorMessage = "前端路由路径长度不能超过256")]
        public string? RoutePath { get; set; }

        /// <summary>
        /// 前端组件路径
        /// </summary>
        [StringLength(256, ErrorMessage = "前端组件路径长度不能超过256")]
        public string? Component { get; set; }

        /// <summary>
        /// 权限标识
        /// </summary>
        [StringLength(128, ErrorMessage = "权限标识长度不能超过128")]
        public string? PermCode { get; set; }

        /// <summary>
        /// 菜单图标
        /// </summary>
        [StringLength(64, ErrorMessage = "菜单图标长度不能超过64")]
        public string? Icon { get; set; }

        /// <summary>
        /// 排序号
        /// </summary>
        public int SortOrder { get; set; }

        /// <summary>
        /// 是否显示
        /// </summary>
        public bool IsVisible { get; set; } = true;

        /// <summary>
        /// 是否启用
        /// </summary>
        public bool IsEnabled { get; set; } = true;

        /// <summary>
        /// 菜单描述/备注
        /// </summary>
        [StringLength(500, ErrorMessage = "菜单描述长度不能超过500")]
        public string? Descripts { get; set; }
    }
}
