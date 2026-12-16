using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using multiple.datacenter.template.Common.Audit;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Common.Http;
using multiple.datacenter.template.Common.Tenancy;
using multiple.datacenter.template.Core;
using multiple.datacenter.template.Domain.SystemEntities;
using multiple.datacenter.template.Dto.System;
using multiple.datacenter.template.IService.System;

namespace multiple.datacenter.template.Controllers
{
    /// <summary>
    /// 系统用户管理控制器（数据中心表 Sys_User，不受账套切换影响）。
    /// 标准增删改查接口继承自 <see cref="BaseCrudController{TEntity, TSearchDto, TResultDto, TSaveDto}"/> 并受 <c>sys:user:*</c> 权限码保护，
    /// 同时提供登录、刷新令牌、退出登录、修改/重置密码与角色/菜单授权接口。
    /// </summary>
    [AuditLog("用户管理")]
    [CrudPermissionPrefix(PermissionCodes.SysUserPrefix)]
    public class SysUserController
        : BaseCrudController<SysUser, SysUserSearchDto, SysUserResultDto, SysUserSaveDto>
    {
        /// <summary>
        /// 系统用户业务服务。
        /// </summary>
        private readonly ISysUserService _sysUserService;

        /// <summary>
        /// 当前请求的租户（账套）上下文。
        /// </summary>
        private readonly ITenantContext _tenantContext;

        /// <summary>
        /// SqlSugar 多租户配置监控器，用于读取租户 Claim 类型。
        /// </summary>
        private readonly IOptionsMonitor<SqlSugarOptions> _sqlSugarOptions;

        /// <summary>
        /// 运行时账套连接提供器，用于统一校验静态与动态账套的存在性、启用状态及有效期。
        /// </summary>
        private readonly ITenantConnectionProvider _tenantConnectionProvider;

        /// <summary>
        /// 初始化系统用户管理控制器。
        /// </summary>
        /// <param name="sysUserService">系统用户业务服务</param>
        /// <param name="tenantContext">当前请求的租户上下文</param>
        /// <param name="sqlSugarOptions">SqlSugar 多租户配置监控器</param>
        /// <param name="tenantConnectionProvider">运行时账套连接提供器</param>
        public SysUserController(
            ISysUserService sysUserService,
            ITenantContext tenantContext,
            IOptionsMonitor<SqlSugarOptions> sqlSugarOptions,
            ITenantConnectionProvider tenantConnectionProvider)
            : base(sysUserService)
        {
            _sysUserService = sysUserService;
            _tenantContext = tenantContext;
            _sqlSugarOptions = sqlSugarOptions;
            _tenantConnectionProvider = tenantConnectionProvider;
        }

        /// <summary>
        /// 系统用户登录接口。
        /// 校验数据中心库中的用户名与密码，登录成功后更新登录统计信息并签发 JWT 访问令牌与刷新令牌。
        /// </summary>
        /// <param name="input">登录入参（用户名、密码及可选账套 ID）</param>
        /// <returns>包含 JWT Token、RefreshToken、过期时间与用户信息的登录结果</returns>
        [AllowAnonymous]
        [EnableRateLimiting("LoginPolicy")]
        [AuditLog("用户管理", "用户登录")]
        [HttpPost("login")]
        [ProducesResponseType(typeof(SysUserLoginResultDto), StatusCodes.Status200OK)]
        public async Task<ActionResult<SysUserLoginResultDto>> Login([FromBody] SysUserLoginDto input)
        {
            try
            {
                var sqlSugarOptions = _sqlSugarOptions.CurrentValue;
                string? tenantId = null;

                // 优先采用登录请求体显式指定的账套，并校验其已注册、启用且未过期
                if (!string.IsNullOrWhiteSpace(input.TenantId))
                {
                    var requestedTenantId = input.TenantId.Trim();
                    var resolution = _tenantConnectionProvider.Resolve(requestedTenantId);
                    if (!resolution.IsFound)
                    {
                        return BadRequest(new { message = $"未知账套 '{requestedTenantId}'。" });
                    }

                    if (resolution.IsExpired)
                    {
                        return BadRequest(new { message = $"账套 '{resolution.TenantId}' 已过期。" });
                    }

                    if (!resolution.IsEnabled)
                    {
                        return BadRequest(new { message = $"账套 '{resolution.TenantId}' 已被禁用。" });
                    }

                    tenantId = resolution.TenantId;
                }
                else if (!string.IsNullOrWhiteSpace(_tenantContext.TenantId))
                {
                    // 请求体未指定时回退使用当前请求上下文解析出的账套
                    tenantId = _tenantContext.TenantId;
                }

                // 解析客户端真实 IP 并执行身份验证与双令牌签发
                var clientIp = HttpContext.ResolveClientIp();
                var result = await _sysUserService.LoginAsync(
                    input,
                    clientIp,
                    tenantId,
                    sqlSugarOptions.TenantClaimType,
                    HttpContext.RequestAborted);
                return Ok(result);
            }
            catch (Exception ex)
            {
                // 登录校验失败（如账号/密码错误或账号禁用）统一返回 400 及失败说明
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>
        /// 使用刷新令牌轮换签发新的访问令牌与刷新令牌。
        /// </summary>
        /// <param name="input">刷新令牌入参</param>
        /// <returns>包含新访问令牌、新刷新令牌与用户信息的登录结果</returns>
        [AllowAnonymous]
        [EnableRateLimiting("LoginPolicy")]
        [AuditLog("用户管理", "刷新令牌")]
        [HttpPost("refresh-token")]
        [ProducesResponseType(typeof(SysUserLoginResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        public async Task<ActionResult<SysUserLoginResultDto>> RefreshToken([FromBody] RefreshTokenRequestDto input)
        {
            var sqlSugarOptions = _sqlSugarOptions.CurrentValue;
            var clientIp = HttpContext.ResolveClientIp();
            var result = await _sysUserService.RefreshTokenAsync(
                input.RefreshToken,
                clientIp,
                sqlSugarOptions.TenantClaimType,
                HttpContext.RequestAborted);
            return Ok(result);
        }

        /// <summary>
        /// 退出登录：递增令牌版本号并吊销当前用户的全部刷新令牌，使既有访问令牌立即失效。
        /// </summary>
        /// <returns>操作成功返回 200 状态；令牌缺少用户标识时返回 401 状态</returns>
        [AuditLog("用户管理", "退出登录")]
        [HttpPost("logout")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        public async Task<IActionResult> Logout()
        {
            // 从当前认证主体中提取用户主键，缺失则拒绝执行
            var userId = User.GetUserId();
            if (!userId.HasValue)
            {
                return Unauthorized(new { message = "令牌中缺少有效的用户标识。" });
            }

            await _sysUserService.LogoutAsync(
                userId.Value,
                HttpContext.ResolveClientIp(),
                HttpContext.RequestAborted);
            return Ok();
        }

        /// <summary>
        /// 当前登录用户修改自己的密码（修改成功后旧令牌自动失效，需重新登录）。
        /// </summary>
        /// <param name="input">原密码与新密码</param>
        /// <returns>修改成功返回 200 状态；令牌无效时返回 401 状态</returns>
        [AuditLog("用户管理", "修改密码")]
        [HttpPost("change-password")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordDto input)
        {
            // 仅允许修改当前认证用户自身的密码
            var userId = User.GetUserId();
            if (!userId.HasValue)
            {
                return Unauthorized(new { message = "令牌中缺少有效的用户标识。" });
            }

            await _sysUserService.ChangePasswordAsync(
                userId.Value,
                input,
                HttpContext.ResolveClientIp(),
                HttpContext.RequestAborted);
            return Ok();
        }

        /// <summary>
        /// 管理员重置指定用户密码（重置后该用户所有旧令牌立即失效）。
        /// </summary>
        /// <param name="id">用户主键 ID</param>
        /// <param name="input">新密码入参</param>
        /// <returns>重置成功返回 200 状态</returns>
        [RequirePermission(PermissionCodes.SysUserResetPassword)]
        [AuditLog("用户管理", "重置密码")]
        [HttpPost("{id:long}/reset-password")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> ResetPassword(long id, [FromBody] ResetPasswordDto input)
        {
            await _sysUserService.ResetPasswordAsync(
                id,
                input,
                HttpContext.ResolveClientIp(),
                HttpContext.RequestAborted);
            return Ok();
        }

        /// <summary>
        /// 获取当前 JWT 令牌对应的登录用户信息。
        /// </summary>
        /// <returns>当前登录用户详情；令牌无效、用户不存在或已被禁用时返回 401 状态</returns>
        [AuditLog("用户管理", "获取当前用户信息")]
        [HttpGet("me")]
        [ProducesResponseType(typeof(SysUserResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        public async Task<ActionResult<SysUserResultDto>> GetCurrentUser()
        {
            // 1. 提取当前令牌中的用户主键 ID
            var userId = User.GetUserId();
            if (!userId.HasValue)
            {
                return Unauthorized(new { message = "令牌中缺少有效的用户标识。" });
            }

            // 2. 回查数据库确认用户仍然存在且未被禁用
            var user = await _sysUserService.GetByIdAsync(userId.Value, HttpContext.RequestAborted);
            if (user is null)
            {
                return Unauthorized(new { message = "当前登录用户不存在或已被删除。" });
            }

            if (!user.IsEnabled)
            {
                return Unauthorized(new { message = "当前登录用户已被禁用。" });
            }

            return Ok(user);
        }

        /// <summary>
        /// 获取当前登录用户的有效角色、菜单树、全部权限标识与按钮权限标识集合（合并角色继承菜单与用户直接关联菜单）。
        /// </summary>
        /// <returns>当前用户的角色、菜单树、权限码及按钮权限码汇总；令牌无效或用户已删除时返回 401 状态</returns>
        [AuditLog("用户管理", "获取当前用户菜单权限")]
        [HttpGet("me/menus")]
        [ProducesResponseType(typeof(SysUserPermissionResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        public async Task<ActionResult<SysUserPermissionResultDto>> GetCurrentUserMenus()
        {
            var userId = User.GetUserId();
            if (!userId.HasValue)
            {
                return Unauthorized(new { message = "令牌中缺少有效的用户标识。" });
            }

            try
            {
                var permissions = await _sysUserService.GetUserPermissionsAsync(userId.Value, HttpContext.RequestAborted);
                return Ok(permissions);
            }
            catch (KeyNotFoundException)
            {
                // 当前令牌对应的用户已被删除时，转为 401 引导客户端重新登录
                return Unauthorized(new { message = "当前登录用户不存在或已被删除。" });
            }
        }

        /// <summary>
        /// 获取指定用户已关联的角色列表。
        /// </summary>
        /// <param name="id">用户主键 ID</param>
        /// <returns>该用户已绑定的角色列表</returns>
        [RequirePermission(PermissionCodes.SysUserList)]
        [AuditLog("用户管理", "查询用户角色")]
        [HttpGet("{id:long}/roles")]
        [ProducesResponseType(typeof(List<SysRoleResultDto>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<List<SysRoleResultDto>>> GetUserRoles(long id)
        {
            var roles = await _sysUserService.GetUserRolesAsync(id, HttpContext.RequestAborted);
            return Ok(roles);
        }

        /// <summary>
        /// 为指定用户分配角色（全量覆盖 Sys_User_Role 关联）。
        /// </summary>
        /// <param name="id">用户主键 ID</param>
        /// <param name="input">角色 ID 列表入参</param>
        /// <returns>更新后的用户角色列表</returns>
        [RequirePermission(PermissionCodes.SysUserAssignRole)]
        [AuditLog("用户管理", "分配角色")]
        [HttpPost("{id:long}/roles")]
        [ProducesResponseType(typeof(List<SysRoleResultDto>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<List<SysRoleResultDto>>> AssignRoles(long id, [FromBody] AssignRolesDto input)
        {
            var roles = await _sysUserService.AssignRolesAsync(id, input.RoleIds, HttpContext.RequestAborted);
            return Ok(roles);
        }

        /// <summary>
        /// 获取指定用户的角色与菜单权限汇总（含角色继承菜单、用户直连菜单、合并去重后的菜单树、全部权限码与按钮权限码）。
        /// </summary>
        /// <param name="id">用户主键 ID</param>
        /// <returns>指定用户的角色与菜单权限汇总结果</returns>
        [RequirePermission(PermissionCodes.SysUserList)]
        [AuditLog("用户管理", "查询用户菜单权限")]
        [HttpGet("{id:long}/menus")]
        [ProducesResponseType(typeof(SysUserPermissionResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<SysUserPermissionResultDto>> GetUserMenus(long id)
        {
            var permissions = await _sysUserService.GetUserPermissionsAsync(id, HttpContext.RequestAborted);
            return Ok(permissions);
        }

        /// <summary>
        /// 为指定用户直接分配菜单（全量覆盖 Sys_User_Menu 关联）。
        /// </summary>
        /// <param name="id">用户主键 ID</param>
        /// <param name="input">菜单 ID 列表入参</param>
        /// <returns>更新后的用户权限汇总结果</returns>
        [RequirePermission(PermissionCodes.SysUserAssignMenu)]
        [AuditLog("用户管理", "分配菜单")]
        [HttpPost("{id:long}/menus")]
        [ProducesResponseType(typeof(SysUserPermissionResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<SysUserPermissionResultDto>> AssignMenus(long id, [FromBody] AssignMenusDto input)
        {
            var permissions = await _sysUserService.AssignMenusAsync(id, input.MenuIds, HttpContext.RequestAborted);
            return Ok(permissions);
        }
    }
}
