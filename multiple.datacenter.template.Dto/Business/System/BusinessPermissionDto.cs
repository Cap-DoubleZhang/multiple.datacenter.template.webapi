namespace multiple.datacenter.template.Dto.Business.System
{
    /// <summary>
    /// 分配业务角色入参
    /// </summary>
    public class AssignBusinessRolesDto
    {
        /// <summary>
        /// 目标业务角色 ID 列表（全量覆盖，传空数组表示清空）
        /// </summary>
        public List<long> RoleIds { get; set; } = [];
    }

    /// <summary>
    /// 分配业务菜单入参
    /// </summary>
    public class AssignBusinessMenusDto
    {
        /// <summary>
        /// 目标业务菜单 ID 列表（全量覆盖，传空数组表示清空）
        /// </summary>
        public List<long> MenuIds { get; set; } = [];
    }

    /// <summary>
    /// 业务用户在当前账套下的综合权限与菜单绑定结果
    /// </summary>
    public class BusinessUserPermissionResultDto
    {
        /// <summary>
        /// 业务用户主键 ID（对应数据中心库 Business_User.Id）
        /// </summary>
        public long UserId { get; set; }

        /// <summary>
        /// 业务用户已绑定的业务角色 ID 列表
        /// </summary>
        public List<long> RoleIds { get; set; } = [];

        /// <summary>
        /// 业务用户已绑定的启用角色编码列表
        /// </summary>
        public List<string> RoleCodes { get; set; } = [];

        /// <summary>
        /// 业务用户已绑定的角色详情列表
        /// </summary>
        public List<BusinessRoleResultDto> Roles { get; set; } = [];

        /// <summary>
        /// 业务用户直接授权的菜单 ID 列表（不含角色继承部分）
        /// </summary>
        public List<long> DirectMenuIds { get; set; } = [];

        /// <summary>
        /// 合并启用角色菜单与直授菜单后最终生效的菜单 ID 列表
        /// </summary>
        public List<long> MenuIds { get; set; } = [];

        /// <summary>
        /// 最终生效的业务菜单平铺列表（仅启用菜单）
        /// </summary>
        public List<BusinessMenuResultDto> Menus { get; set; } = [];

        /// <summary>
        /// 最终生效的业务菜单树（仅启用菜单）
        /// </summary>
        public List<BusinessMenuTreeDto> MenuTree { get; set; } = [];

        /// <summary>
        /// 最终生效的全部权限标识列表（包含页面菜单与按钮权限）
        /// </summary>
        public List<string> Permissions { get; set; } = [];

        /// <summary>
        /// 最终生效的按钮级权限标识列表（仅包含 MenuType = 3 的按钮权限）
        /// </summary>
        public List<string> ButtonPermissions { get; set; } = [];
    }
}
