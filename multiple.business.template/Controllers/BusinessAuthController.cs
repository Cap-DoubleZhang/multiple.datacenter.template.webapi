using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using multiple.datacenter.template.Common.Audit;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Common.Http;
using multiple.datacenter.template.Common.Tenancy;
using multiple.datacenter.template.Core;
using multiple.datacenter.template.Dto.Business.System;
using multiple.datacenter.template.IService.Business.System;

namespace multiple.business.template.Controllers
{
    /// <summary>
    /// 业务用户认证与会话控制器：提供登录前可选账套查询、登录、切换账套、刷新令牌轮换、退出登录及当前用户菜单/权限查询接口。
    /// </summary>
    [ApiController]
    [Route("api/[controller]")]
    [AuditLog("业务认证")]
    public class BusinessAuthController : ControllerBase
    {
        private readonly IBusinessAuthService _businessAuthService;
        private readonly IBusinessPermissionService _businessPermissionService;
        private readonly ICurrentUser _currentUser;
        private readonly ITenantContext _tenantContext;
        private readonly IOptionsMonitor<SqlSugarOptions> _sqlSugarOptions;

        /// <summary>
        /// 初始化业务认证控制器。
        /// </summary>
        public BusinessAuthController(
            IBusinessAuthService businessAuthService,
            IBusinessPermissionService businessPermissionService,
            ICurrentUser currentUser,
            ITenantContext tenantContext,
            IOptionsMonitor<SqlSugarOptions> sqlSugarOptions)
        {
            _businessAuthService = businessAuthService;
            _businessPermissionService = businessPermissionService;
            _currentUser = currentUser;
            _tenantContext = tenantContext;
            _sqlSugarOptions = sqlSugarOptions;
        }

        /// <summary>
        /// 获取可供选择的有效业务账套列表（匿名可访问，用于登录页下拉选择账套以及登录后切换账套）。
        /// 仅返回已启用且未过期的账套编码与名称，不暴露数据库连接串等敏感配置。
        /// </summary>
        /// <param name="keyword">可选关键字（按账套编码或账套名称模糊筛选）</param>
        /// <returns>可选账套列表</returns>
        [AllowAnonymous]
        [AuditLog("业务认证", "查询可选账套")]
        [HttpGet("tenants")]
        [ProducesResponseType(typeof(List<BusinessTenantOptionDto>), StatusCodes.Status200OK)]
        public async Task<ActionResult<List<BusinessTenantOptionDto>>> GetTenants([FromQuery] string? keyword = null)
        {
            var tenants = await _businessAuthService.GetSelectableTenantsAsync(
                keyword,
                HttpContext.RequestAborted);
            return Ok(tenants);
        }

        /// <summary>
        /// 业务用户登录（按账套鉴权并签发绑定账套的 JWT AccessToken + RefreshToken，返回当前账套菜单树与权限码）。
        /// </summary>
        /// <param name="input">登录名、密码与目标账套编码（账套编码也可通过 X-Tenant-Id 请求头传递）</param>
        /// <returns>令牌、业务用户信息、角色编码、权限集合与菜单树</returns>
        [AllowAnonymous]
        [EnableRateLimiting("LoginPolicy")]
        [AuditLog("业务认证", "业务用户登录")]
        [HttpPost("login")]
        [ProducesResponseType(typeof(BusinessLoginResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
        public async Task<ActionResult<BusinessLoginResultDto>> Login([FromBody] BusinessLoginRequestDto input)
        {
            if (string.IsNullOrWhiteSpace(input.TenantId))
            {
                var headerName = _sqlSugarOptions.CurrentValue.TenantHeaderName;
                if (!string.IsNullOrWhiteSpace(headerName) &&
                    Request.Headers.TryGetValue(headerName, out var headerValues))
                {
                    input.TenantId = headerValues.FirstOrDefault()?.Trim();
                }
            }

            var result = await _businessAuthService.LoginAsync(
                input,
                HttpContext.ResolveClientIp(),
                HttpContext.RequestAborted);
            return Ok(result);
        }

        /// <summary>
        /// 已登录业务用户切换至指定有效账套（重新签发绑定目标账套的 JWT AccessToken 与 RefreshToken）。
        /// </summary>
        /// <param name="input">目标账套编码入参</param>
        /// <returns>切换账套后的新令牌、业务用户信息、角色编码、权限集合与菜单树</returns>
        [Authorize]
        [AuditLog("业务认证", "切换业务账套")]
        [HttpPost("switch-tenant")]
        [ProducesResponseType(typeof(BusinessLoginResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        public async Task<ActionResult<BusinessLoginResultDto>> SwitchTenant(
            [FromBody] BusinessSwitchTenantRequestDto input)
        {
            if (!_currentUser.UserId.HasValue)
            {
                return Unauthorized(new { message = "未识别当前登录用户信息。" });
            }

            var result = await _businessAuthService.SwitchTenantAsync(
                _currentUser.UserId.Value,
                input.TenantId,
                HttpContext.ResolveClientIp(),
                HttpContext.RequestAborted);
            return Ok(result);
        }

        /// <summary>
        /// 使用刷新令牌单次轮换新的访问令牌与刷新令牌。
        /// </summary>
        /// <param name="input">刷新令牌入参</param>
        /// <returns>轮换后的新令牌与最新账套权限/菜单</returns>
        [AllowAnonymous]
        [EnableRateLimiting("LoginPolicy")]
        [AuditLog("业务认证", "刷新业务令牌")]
        [HttpPost("refresh-token")]
        [ProducesResponseType(typeof(BusinessLoginResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
        public async Task<ActionResult<BusinessLoginResultDto>> RefreshToken(
            [FromBody] BusinessRefreshTokenRequestDto input)
        {
            var result = await _businessAuthService.RefreshTokenAsync(
                input.RefreshToken,
                HttpContext.ResolveClientIp(),
                HttpContext.RequestAborted);
            return Ok(result);
        }

        /// <summary>
        /// 退出登录（立即递增令牌版本号并吊销当前业务用户的全部刷新令牌）。
        /// </summary>
        [Authorize]
        [AuditLog("业务认证", "业务用户退出登录")]
        [HttpPost("logout")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        public async Task<IActionResult> Logout()
        {
            if (!_currentUser.UserId.HasValue)
            {
                return Unauthorized(new { message = "未识别当前登录用户信息。" });
            }

            await _businessAuthService.LogoutAsync(
                _currentUser.UserId.Value,
                HttpContext.ResolveClientIp(),
                HttpContext.RequestAborted);
            return Ok();
        }

        /// <summary>
        /// 获取当前登录业务用户基础信息与权限摘要。
        /// </summary>
        [Authorize]
        [AuditLog("业务认证", "查询当前业务用户")]
        [HttpGet("me")]
        [ProducesResponseType(typeof(BusinessCurrentUserDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        public async Task<ActionResult<BusinessCurrentUserDto>> GetMe()
        {
            if (!_currentUser.UserId.HasValue || string.IsNullOrWhiteSpace(_tenantContext.TenantId))
            {
                return Unauthorized(new { message = "未识别当前登录用户或账套上下文。" });
            }

            var result = await _businessAuthService.GetCurrentUserAsync(
                _currentUser.UserId.Value,
                _tenantContext.TenantId,
                HttpContext.RequestAborted);
            return Ok(result);
        }

        /// <summary>
        /// 获取当前登录业务用户在当前账套下的完整菜单树、角色列表、全部权限码与按钮级权限码。
        /// </summary>
        [Authorize]
        [AuditLog("业务认证", "查询当前业务用户菜单权限")]
        [HttpGet("me/menus")]
        [ProducesResponseType(typeof(BusinessUserPermissionResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        public async Task<ActionResult<BusinessUserPermissionResultDto>> GetMyMenus()
        {
            if (!_currentUser.UserId.HasValue)
            {
                return Unauthorized(new { message = "未识别当前登录用户信息。" });
            }

            var result = await _businessPermissionService.GetUserPermissionsAsync(
                _currentUser.UserId.Value,
                HttpContext.RequestAborted);
            return Ok(result);
        }
    }
}
