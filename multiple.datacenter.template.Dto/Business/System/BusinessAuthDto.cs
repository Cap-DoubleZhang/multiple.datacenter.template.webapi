using System.ComponentModel.DataAnnotations;
using multiple.datacenter.template.Dto.System;

namespace multiple.datacenter.template.Dto.Business.System
{
    /// <summary>
    /// 业务端可选账套项（用于登录页下拉选择账套及登录后账套切换，仅暴露非敏感展示字段）
    /// </summary>
    public class BusinessTenantOptionDto
    {
        /// <summary>
        /// 账套编码（登录或切换账套时作为 TenantId 或 X-Tenant-Id 请求头传递）
        /// </summary>
        public string TenantCode { get; set; } = string.Empty;

        /// <summary>
        /// 账套名称（下拉框展示名称）
        /// </summary>
        public string TenantName { get; set; } = string.Empty;

        /// <summary>
        /// 账套独立业务数据库是否已完成初始化
        /// </summary>
        public bool IsInitialized { get; set; }
    }

    /// <summary>
    /// 业务用户登录入参
    /// </summary>
    public class BusinessLoginRequestDto
    {
        /// <summary>
        /// 业务用户登录名
        /// </summary>
        [Required(ErrorMessage = "登录名不能为空")]
        [StringLength(64, ErrorMessage = "登录名长度不能超过64")]
        public string UserLoginName { get; set; } = string.Empty;

        /// <summary>
        /// 业务用户密码
        /// </summary>
        [Required(ErrorMessage = "密码不能为空")]
        [StringLength(128, ErrorMessage = "密码长度不能超过128")]
        public string UserPassword { get; set; } = string.Empty;

        /// <summary>
        /// 目标账套（租户）编码（未在请求体传入时可由 X-Tenant-Id 请求头补齐）
        /// </summary>
        [StringLength(64, ErrorMessage = "账套编码长度不能超过64")]
        public string? TenantId { get; set; }
    }

    /// <summary>
    /// 业务用户切换账套入参
    /// </summary>
    public class BusinessSwitchTenantRequestDto
    {
        /// <summary>
        /// 目标账套（租户）编码
        /// </summary>
        [Required(ErrorMessage = "目标账套编码不能为空")]
        [StringLength(64, ErrorMessage = "账套编码长度不能超过64")]
        public string TenantId { get; set; } = string.Empty;
    }

    /// <summary>
    /// 业务用户刷新令牌入参
    /// </summary>
    public class BusinessRefreshTokenRequestDto
    {
        /// <summary>
        /// 刷新令牌原文
        /// </summary>
        [Required(ErrorMessage = "刷新令牌不能为空")]
        public string RefreshToken { get; set; } = string.Empty;
    }

    /// <summary>
    /// 业务用户登录成功响应结果
    /// </summary>
    public class BusinessLoginResultDto
    {
        /// <summary>
        /// JWT 访问令牌
        /// </summary>
        public string AccessToken { get; set; } = string.Empty;

        /// <summary>
        /// 令牌类型（Bearer）
        /// </summary>
        public string TokenType { get; set; } = "Bearer";

        /// <summary>
        /// 访问令牌有效期（秒）
        /// </summary>
        public int ExpiresIn { get; set; }

        /// <summary>
        /// 访问令牌过期时间（本地时间）
        /// </summary>
        public DateTime ExpiresAt { get; set; }

        /// <summary>
        /// 刷新令牌（用于无感换取新访问令牌，单次有效）
        /// </summary>
        public string RefreshToken { get; set; } = string.Empty;

        /// <summary>
        /// 刷新令牌过期时间（本地时间）
        /// </summary>
        public DateTime RefreshTokenExpiresAt { get; set; }

        /// <summary>
        /// 登录绑定的账套编码
        /// </summary>
        public string TenantId { get; set; } = string.Empty;

        /// <summary>
        /// 登录绑定的账套名称
        /// </summary>
        public string TenantName { get; set; } = string.Empty;

        /// <summary>
        /// 业务用户基础信息
        /// </summary>
        public BusinessUserResultDto User { get; set; } = new();

        /// <summary>
        /// 当前账套下已启用的业务角色编码列表
        /// </summary>
        public List<string> RoleCodes { get; set; } = [];

        /// <summary>
        /// 当前账套下全部有效权限标识列表
        /// </summary>
        public List<string> Permissions { get; set; } = [];

        /// <summary>
        /// 当前账套下按钮级权限标识列表（仅 MenuType = 3）
        /// </summary>
        public List<string> ButtonPermissions { get; set; } = [];

        /// <summary>
        /// 当前账套下有效业务菜单平铺列表
        /// </summary>
        public List<BusinessMenuResultDto> Menus { get; set; } = [];

        /// <summary>
        /// 当前账套下有效业务菜单树
        /// </summary>
        public List<BusinessMenuTreeDto> MenuTree { get; set; } = [];
    }

    /// <summary>
    /// 当前已登录业务用户信息响应结果
    /// </summary>
    public class BusinessCurrentUserDto
    {
        /// <summary>
        /// 当前绑定的账套编码
        /// </summary>
        public string TenantId { get; set; } = string.Empty;

        /// <summary>
        /// 当前绑定的账套名称
        /// </summary>
        public string TenantName { get; set; } = string.Empty;

        /// <summary>
        /// 业务用户基础信息
        /// </summary>
        public BusinessUserResultDto User { get; set; } = new();

        /// <summary>
        /// 当前账套下已启用的业务角色编码列表
        /// </summary>
        public List<string> RoleCodes { get; set; } = [];

        /// <summary>
        /// 当前账套下全部有效权限标识列表
        /// </summary>
        public List<string> Permissions { get; set; } = [];

        /// <summary>
        /// 当前账套下按钮级权限标识列表（仅 MenuType = 3）
        /// </summary>
        public List<string> ButtonPermissions { get; set; } = [];
    }
}
