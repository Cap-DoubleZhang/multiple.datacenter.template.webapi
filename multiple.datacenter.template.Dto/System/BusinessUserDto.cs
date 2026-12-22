using System.ComponentModel.DataAnnotations;

namespace multiple.datacenter.template.Dto.System
{
    /// <summary>
    /// 业务用户分页查询条件
    /// </summary>
    public class BusinessUserSearchDto : PageSearchDto
    {
        /// <summary>
        /// 关键字（模糊匹配登录名、姓名、手机号或邮箱）
        /// </summary>
        public string? Keyword { get; set; }

        /// <summary>
        /// 用户登录名（模糊匹配）
        /// </summary>
        public string? UserLoginName { get; set; }

        /// <summary>
        /// 显示名/姓名（模糊匹配）
        /// </summary>
        public string? UserShowName { get; set; }

        /// <summary>
        /// 手机号（模糊匹配）
        /// </summary>
        public string? Phone { get; set; }

        /// <summary>
        /// 邮箱（模糊匹配）
        /// </summary>
        public string? Email { get; set; }

        /// <summary>
        /// 是否启用筛选
        /// </summary>
        public bool? IsEnabled { get; set; }
    }

    /// <summary>
    /// 业务用户返回结果（不包含密码字段）
    /// </summary>
    public class BusinessUserResultDto : EntityExtendDto
    {
        /// <summary>
        /// 用户登录名
        /// </summary>
        public string UserLoginName { get; set; } = string.Empty;

        /// <summary>
        /// 显示名/姓名
        /// </summary>
        public string? UserShowName { get; set; }

        /// <summary>
        /// 手机号
        /// </summary>
        public string? Phone { get; set; }

        /// <summary>
        /// 邮箱
        /// </summary>
        public string? Email { get; set; }

        /// <summary>
        /// 是否启用
        /// </summary>
        public bool IsEnabled { get; set; } = true;

        /// <summary>
        /// 用户描述/备注
        /// </summary>
        public string? Descripts { get; set; }

        /// <summary>
        /// 累计登录次数
        /// </summary>
        public int LoginTimes { get; set; }

        /// <summary>
        /// 最近一次登录时间
        /// </summary>
        public DateTime? LastLoginTime { get; set; }

        /// <summary>
        /// 最近一次登录客户端 IP
        /// </summary>
        public string? LastLoginIP { get; set; }
    }

    /// <summary>
    /// 业务用户新增/修改入参
    /// </summary>
    public class BusinessUserSaveDto
    {
        /// <summary>
        /// 主键 ID（新增时可不传，修改时以路由或此字段为准）
        /// </summary>
        public long? Id { get; set; }

        /// <summary>
        /// 用户登录名（全局唯一）
        /// </summary>
        [Required(ErrorMessage = "用户登录名不能为空")]
        [StringLength(64, ErrorMessage = "用户登录名长度不能超过64")]
        public string UserLoginName { get; set; } = string.Empty;

        /// <summary>
        /// 用户密码（新增时必填且至少 6 位；修改时为空表示保持原密码不变）
        /// </summary>
        [StringLength(128, ErrorMessage = "用户密码长度不能超过128")]
        public string? UserPassword { get; set; }

        /// <summary>
        /// 显示名/姓名
        /// </summary>
        [StringLength(64, ErrorMessage = "显示名长度不能超过64")]
        public string? UserShowName { get; set; }

        /// <summary>
        /// 手机号
        /// </summary>
        [StringLength(32, ErrorMessage = "手机号长度不能超过32")]
        public string? Phone { get; set; }

        /// <summary>
        /// 邮箱
        /// </summary>
        [StringLength(128, ErrorMessage = "邮箱长度不能超过128")]
        [EmailAddress(ErrorMessage = "邮箱格式不正确")]
        public string? Email { get; set; }

        /// <summary>
        /// 是否启用（默认 true）
        /// </summary>
        public bool IsEnabled { get; set; } = true;

        /// <summary>
        /// 用户描述/备注
        /// </summary>
        [StringLength(500, ErrorMessage = "用户描述长度不能超过500")]
        public string? Descripts { get; set; }
    }

    /// <summary>
    /// 业务用户启用/禁用状态变更入参
    /// </summary>
    public class BusinessUserStatusDto
    {
        /// <summary>
        /// 是否启用（<c>true</c>-启用，<c>false</c>-禁用）
        /// </summary>
        public bool IsEnabled { get; set; }
    }
}
