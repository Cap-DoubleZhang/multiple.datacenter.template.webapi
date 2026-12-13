using System.ComponentModel.DataAnnotations;

namespace multiple.datacenter.template.Dto.System
{
    /// <summary>
    /// 系统用户查询条件
    /// </summary>
    public class SysUserSearchDto : PageSearchDto
    {
        /// <summary>
        /// 关键字（模糊匹配登录名或昵称）
        /// </summary>
        public string? Keyword { get; set; }

        /// <summary>
        /// 用户登录名（模糊匹配）
        /// </summary>
        public string? UserLoginName { get; set; }

        /// <summary>
        /// 昵称（模糊匹配）
        /// </summary>
        public string? UserShowName { get; set; }

        /// <summary>
        /// 是否启用筛选
        /// </summary>
        public bool? IsEnabled { get; set; }
    }

    /// <summary>
    /// 系统用户返回结果（不包含密码字段）
    /// </summary>
    public class SysUserResultDto : EntityExtendDto
    {
        /// <summary>
        /// 用户登录名
        /// </summary>
        public string UserLoginName { get; set; } = string.Empty;

        /// <summary>
        /// 昵称
        /// </summary>
        public string? UserShowName { get; set; }

        /// <summary>
        /// 是否启用
        /// </summary>
        public bool IsEnabled { get; set; } = true;

        /// <summary>
        /// 用户描述/备注
        /// </summary>
        public string? Descripts { get; set; }

        /// <summary>
        /// 登录次数
        /// </summary>
        public int LoginTimes { get; set; }

        /// <summary>
        /// 最近登录时间
        /// </summary>
        public DateTime? LastLoginTime { get; set; }

        /// <summary>
        /// 最近登录IP
        /// </summary>
        public string? LastLoginIP { get; set; }

        /// <summary>
        /// 已关联的角色 ID 列表
        /// </summary>
        public List<long> RoleIds { get; set; } = [];

        /// <summary>
        /// 已关联的角色列表
        /// </summary>
        public List<SysRoleResultDto> Roles { get; set; } = [];

        /// <summary>
        /// 直接关联到用户的菜单 ID 列表（Sys_User_Menu）
        /// </summary>
        public List<long> DirectMenuIds { get; set; } = [];
    }

    /// <summary>
    /// 系统用户新增/修改入参
    /// </summary>
    public class SysUserSaveDto
    {
        /// <summary>
        /// 主键ID（新增时可不传，修改时以路由或此字段为准）
        /// </summary>
        public long? Id { get; set; }

        /// <summary>
        /// 用户登录名
        /// </summary>
        [Required(ErrorMessage = "用户登录名不能为空")]
        [StringLength(64, ErrorMessage = "用户登录名长度不能超过64")]
        public string UserLoginName { get; set; } = string.Empty;

        /// <summary>
        /// 用户密码（新增时必填；修改时为空表示保持原密码不变）
        /// </summary>
        [StringLength(128, ErrorMessage = "用户密码长度不能超过128")]
        public string? UserPassword { get; set; }

        /// <summary>
        /// 昵称
        /// </summary>
        [StringLength(64, ErrorMessage = "昵称长度不能超过64")]
        public string? UserShowName { get; set; }

        /// <summary>
        /// 是否启用
        /// </summary>
        public bool IsEnabled { get; set; } = true;

        /// <summary>
        /// 用户描述/备注
        /// </summary>
        [StringLength(500, ErrorMessage = "用户描述长度不能超过500")]
        public string? Descripts { get; set; }

        /// <summary>
        /// 可选：同步关联的角色 ID 列表（修改时不传/为 null 表示保持原角色不变；传空数组表示清空）
        /// </summary>
        public List<long>? RoleIds { get; set; }

        /// <summary>
        /// 可选：同步直接关联的菜单 ID 列表（修改时不传/为 null 表示保持原直连菜单不变；传空数组表示清空）
        /// </summary>
        public List<long>? MenuIds { get; set; }
    }

    /// <summary>
    /// 系统用户登录入参
    /// </summary>
    public class SysUserLoginDto
    {
        /// <summary>
        /// 用户登录名
        /// </summary>
        [Required(ErrorMessage = "用户登录名不能为空")]
        [StringLength(64, ErrorMessage = "用户登录名长度不能超过64")]
        public string UserLoginName { get; set; } = string.Empty;

        /// <summary>
        /// 用户密码（明文）
        /// </summary>
        [Required(ErrorMessage = "用户密码不能为空")]
        [StringLength(128, ErrorMessage = "用户密码长度不能超过128")]
        public string UserPassword { get; set; } = string.Empty;

        /// <summary>
        /// 可选账套（租户）ID。传入后会校验租户存在性并写入 JWT 的 tenant_id Claim，后续请求可自动路由至该账套库。
        /// </summary>
        [StringLength(64, ErrorMessage = "账套ID长度不能超过64")]
        public string? TenantId { get; set; }
    }

    /// <summary>
    /// 系统用户登录返回结果
    /// </summary>
    public class SysUserLoginResultDto
    {
        /// <summary>
        /// 访问令牌（JWT）
        /// </summary>
        public string AccessToken { get; set; } = string.Empty;

        /// <summary>
        /// 令牌类型（固定为 Bearer）
        /// </summary>
        public string TokenType { get; set; } = "Bearer";

        /// <summary>
        /// 令牌有效期（单位：秒）
        /// </summary>
        public int ExpiresIn { get; set; }

        /// <summary>
        /// 令牌过期时间
        /// </summary>
        public DateTime ExpiresAt { get; set; }

        /// <summary>
        /// 刷新令牌（用于在访问令牌过期前换取新令牌）
        /// </summary>
        public string RefreshToken { get; set; } = string.Empty;

        /// <summary>
        /// 刷新令牌过期时间
        /// </summary>
        public DateTime RefreshTokenExpiresAt { get; set; }

        /// <summary>
        /// 当前令牌绑定的账套（租户）ID（未绑定账套时为 null）
        /// </summary>
        public string? TenantId { get; set; }

        /// <summary>
        /// 登录成功的用户基本信息（不含密码，包含已更新的登录次数与最近登录时间/IP）
        /// </summary>
        public SysUserResultDto User { get; set; } = new();

        /// <summary>
        /// 用户已启用的角色列表
        /// </summary>
        public List<SysRoleResultDto> Roles { get; set; } = [];

        /// <summary>
        /// 用户合并后的有效菜单树（角色继承菜单 + 用户直接关联菜单）
        /// </summary>
        public List<SysMenuTreeDto> Menus { get; set; } = [];

        /// <summary>
        /// 用户合并去重后的权限标识列表
        /// </summary>
        public List<string> Permissions { get; set; } = [];

        /// <summary>
        /// 本次登录时间
        /// </summary>
        public DateTime LoginTime { get; set; }
    }

    /// <summary>
    /// 系统用户角色与菜单权限汇总结果
    /// </summary>
    public class SysUserPermissionResultDto
    {
        /// <summary>
        /// 用户主键 ID
        /// </summary>
        public long UserId { get; set; }

        /// <summary>
        /// 用户关联的角色列表
        /// </summary>
        public List<SysRoleResultDto> Roles { get; set; } = [];

        /// <summary>
        /// 通过角色关联得到的菜单 ID 列表
        /// </summary>
        public List<long> RoleMenuIds { get; set; } = [];

        /// <summary>
        /// 用户直接关联的菜单 ID 列表（Sys_User_Menu）
        /// </summary>
        public List<long> DirectMenuIds { get; set; } = [];

        /// <summary>
        /// 合并去重后的全部有效菜单平铺列表
        /// </summary>
        public List<SysMenuResultDto> Menus { get; set; } = [];

        /// <summary>
        /// 合并去重后的全部有效菜单树
        /// </summary>
        public List<SysMenuTreeDto> MenuTree { get; set; } = [];

        /// <summary>
        /// 合并去重后的有效权限标识（PermCode）列表
        /// </summary>
        public List<string> Permissions { get; set; } = [];

        /// <summary>
        /// 合并去重后的按钮权限标识（MenuType = 3 的有效 PermCode）列表
        /// </summary>
        public List<string> ButtonPermissions { get; set; } = [];
    }

    /// <summary>
    /// 使用刷新令牌换取新访问令牌的入参
    /// </summary>
    public class RefreshTokenRequestDto
    {
        /// <summary>
        /// 登录或上次刷新时下发的刷新令牌
        /// </summary>
        [Required(ErrorMessage = "刷新令牌不能为空")]
        [StringLength(256, ErrorMessage = "刷新令牌长度不能超过256")]
        public string RefreshToken { get; set; } = string.Empty;
    }

    /// <summary>
    /// 当前登录用户修改密码入参
    /// </summary>
    public class ChangePasswordDto
    {
        /// <summary>
        /// 原密码
        /// </summary>
        [Required(ErrorMessage = "原密码不能为空")]
        [StringLength(128, ErrorMessage = "原密码长度不能超过128")]
        public string OldPassword { get; set; } = string.Empty;

        /// <summary>
        /// 新密码（至少 6 位）
        /// </summary>
        [Required(ErrorMessage = "新密码不能为空")]
        [StringLength(128, MinimumLength = 6, ErrorMessage = "新密码长度需在 6~128 位之间")]
        public string NewPassword { get; set; } = string.Empty;
    }

    /// <summary>
    /// 管理员重置用户密码入参
    /// </summary>
    public class ResetPasswordDto
    {
        /// <summary>
        /// 重置后的新密码（至少 6 位）
        /// </summary>
        [Required(ErrorMessage = "新密码不能为空")]
        [StringLength(128, MinimumLength = 6, ErrorMessage = "新密码长度需在 6~128 位之间")]
        public string NewPassword { get; set; } = string.Empty;
    }
}
