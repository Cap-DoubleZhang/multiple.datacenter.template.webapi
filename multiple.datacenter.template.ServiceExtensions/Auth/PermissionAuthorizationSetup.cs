using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using System.Reflection;
using multiple.datacenter.template.Common.Auth;

namespace multiple.datacenter.template.ServiceExtensions.Auth
{
    /// <summary>
    /// 基于权限标识（PermCode）的授权需求。
    /// </summary>
    public sealed class PermissionRequirement : IAuthorizationRequirement
    {
        /// <summary>
        /// 初始化基于指定权限码的授权需求实例。
        /// </summary>
        /// <param name="permissionCode">目标接口要求具备的细粒度权限标识（例如 <c>system:user:list</c>）。</param>
        public PermissionRequirement(string permissionCode)
        {
            PermissionCode = permissionCode;
        }

        /// <summary>
        /// 获取当前授权需求所要求的目标权限标识。
        /// </summary>
        public string PermissionCode { get; }
    }

    /// <summary>
    /// 动态权限策略提供器：自动识别以 <see cref="PermissionCodes.PolicyPrefix"/> 开头的策略名称并生成对应的 <see cref="PermissionRequirement"/>。
    /// </summary>
    /// <remarks>
    /// 通过动态解析策略名避免在启动时手动枚举全部权限码，非自定义前缀的策略会自动回退到 ASP.NET Core 默认策略提供器处理。
    /// </remarks>
    public sealed class PermissionPolicyProvider : IAuthorizationPolicyProvider
    {
        /// <summary>
        /// 默认授权策略提供器，用于处理非权限前缀的常规授权策略及默认/回退策略。
        /// </summary>
        private readonly DefaultAuthorizationPolicyProvider _fallbackPolicyProvider;

        /// <summary>
        /// 初始化动态权限策略提供器。
        /// </summary>
        /// <param name="options">ASP.NET Core 授权配置选项。</param>
        public PermissionPolicyProvider(IOptions<AuthorizationOptions> options)
        {
            _fallbackPolicyProvider = new DefaultAuthorizationPolicyProvider(options);
        }

        /// <summary>
        /// 获取系统默认授权策略（委托给默认策略提供器）。
        /// </summary>
        /// <returns>默认授权策略。</returns>
        public Task<AuthorizationPolicy> GetDefaultPolicyAsync() =>
            _fallbackPolicyProvider.GetDefaultPolicyAsync();

        /// <summary>
        /// 获取未显式声明授权属性时的回退策略（委托给默认策略提供器）。
        /// </summary>
        /// <returns>回退授权策略；未配置时返回 <see langword="null"/>。</returns>
        public Task<AuthorizationPolicy?> GetFallbackPolicyAsync() =>
            _fallbackPolicyProvider.GetFallbackPolicyAsync();

        /// <summary>
        /// 根据策略名称动态构造权限授权策略或回退查询静态策略。
        /// </summary>
        /// <param name="policyName">目标授权策略名称。</param>
        /// <returns>匹配到的授权策略；若不存在则返回 <see langword="null"/>。</returns>
        public Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
        {
            // 仅拦截符合权限策略前缀约定（如 "Permission:"）的动态策略名
            if (policyName.StartsWith(PermissionCodes.PolicyPrefix, StringComparison.OrdinalIgnoreCase))
            {
                var permissionCode = policyName[PermissionCodes.PolicyPrefix.Length..].Trim();
                if (!string.IsNullOrWhiteSpace(permissionCode))
                {
                    // 动态组装授权策略：先要求已登录，再附加具体权限码校验需求
                    var policy = new AuthorizationPolicyBuilder()
                        .RequireAuthenticatedUser()
                        .AddRequirements(new PermissionRequirement(permissionCode))
                        .Build();
                    return Task.FromResult<AuthorizationPolicy?>(policy);
                }
            }

            // 非权限前缀策略回退给框架默认策略提供器处理
            return _fallbackPolicyProvider.GetPolicyAsync(policyName);
        }
    }

    /// <summary>
    /// 基于 <see cref="IUserSecurityService"/> 实时权限缓存的 RBAC 授权处理器。
    /// 超级管理员（super_admin）自动放行；普通用户需拥有目标权限标识（PermCode）。
    /// </summary>
    public sealed class PermissionAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
    {
        /// <summary>
        /// 用户实时安全与权限快照服务。
        /// </summary>
        private readonly IUserSecurityService _userSecurityService;

        /// <summary>
        /// 初始化 RBAC 权限授权处理器。
        /// </summary>
        /// <param name="userSecurityService">用户实时安全与权限缓存服务。</param>
        public PermissionAuthorizationHandler(IUserSecurityService userSecurityService)
        {
            _userSecurityService = userSecurityService;
        }

        /// <summary>
        /// 执行单条权限需求的判定逻辑。
        /// </summary>
        /// <param name="context">当前授权上下文，包含用户主体与待验证需求。</param>
        /// <param name="requirement">待校验的权限码需求。</param>
        /// <returns>表示异步授权判定完成的任务。</returns>
        protected override async Task HandleRequirementAsync(
            AuthorizationHandlerContext context,
            PermissionRequirement requirement)
        {
            // 1. 从认证主体 Claims 中提取用户 ID，缺失则无法满足授权要求
            var userId = context.User.GetUserId();
            if (!userId.HasValue)
            {
                return;
            }

            // 2. 获取实时用户安全快照，确保账号仍存在且处于启用状态
            var snapshot = await _userSecurityService.GetSecuritySnapshotAsync(userId.Value);
            if (!snapshot.Exists || !snapshot.IsEnabled)
            {
                return;
            }

            // 3. 超级管理员直接放行；普通用户校验权限集合中是否包含目标权限标识
            if (snapshot.IsSuperAdmin || snapshot.Permissions.Contains(requirement.PermissionCode))
            {
                context.Succeed(requirement);
            }
        }
    }

    /// <summary>
    /// 通用 CRUD 控制器权限自动校验过滤器。
    /// 结合控制器上的 <see cref="CrudPermissionPrefixAttribute"/> 与基类方法上的 <see cref="CrudPermissionActionAttribute"/>，
    /// 自动拼装并校验 <c>{prefix}:{action}</c> 权限码，避免业务控制器为了加权限而重复重写全部 CRUD 方法。
    /// </summary>
    public sealed class CrudPermissionAuthorizationFilter : IAsyncAuthorizationFilter
    {
        /// <summary>
        /// ASP.NET Core 授权服务，用于触发动态策略提供器与权限授权处理器。
        /// </summary>
        private readonly IAuthorizationService _authorizationService;

        /// <summary>
        /// 初始化通用 CRUD 控制器权限自动校验过滤器。
        /// </summary>
        /// <param name="authorizationService">ASP.NET Core 授权服务。</param>
        public CrudPermissionAuthorizationFilter(IAuthorizationService authorizationService)
        {
            _authorizationService = authorizationService;
        }

        /// <summary>
        /// 在控制器 Action 执行前自动拼接并校验 CRUD 约定权限码。
        /// </summary>
        /// <param name="context">MVC 授权过滤器上下文。</param>
        /// <returns>表示异步权限校验完成的任务。</returns>
        public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
        {
            // 仅处理标准 MVC 控制器 Action，忽略非控制器端点
            if (context.ActionDescriptor is not ControllerActionDescriptor descriptor)
            {
                return;
            }

            // 显式允许匿名或已声明独立 [RequirePermission] 的接口跳过 CRUD 默认映射，避免重复校验或覆盖自定义权限
            if (descriptor.EndpointMetadata.OfType<IAllowAnonymous>().Any() ||
                descriptor.MethodInfo.GetCustomAttributes<RequirePermissionAttribute>(inherit: true).Any())
            {
                return;
            }

            // 读取方法上标注的 CRUD 动作名（支持从 BaseController 继承特性）
            var actionAttr = descriptor.MethodInfo.GetCustomAttribute<CrudPermissionActionAttribute>(inherit: true);
            if (actionAttr is null)
            {
                return;
            }

            // 读取控制器类上标注的模块权限前缀；未标注则说明该控制器未启用约定式 CRUD 鉴权
            var prefixAttr = descriptor.ControllerTypeInfo.GetCustomAttribute<CrudPermissionPrefixAttribute>(inherit: true);
            if (prefixAttr is null)
            {
                return;
            }

            // 未通过身份认证的请求返回 ChallengeResult（由 JWT OnChallenge 转换为统一 401 响应）
            if (context.HttpContext.User.Identity?.IsAuthenticated != true)
            {
                context.Result = new ChallengeResult();
                return;
            }

            // 拼装 "{prefix}:{action}" 权限策略名并委托给统一授权管线校验，不通过时返回 ForbidResult（403）
            var permissionCode = $"{prefixAttr.Prefix}:{actionAttr.Action}";
            var policyName = PermissionCodes.PolicyPrefix + permissionCode;
            var authResult = await _authorizationService.AuthorizeAsync(context.HttpContext.User, policyName);
            if (!authResult.Succeeded)
            {
                context.Result = new ForbidResult();
            }
        }
    }

    /// <summary>
    /// 注册当前用户上下文、内存缓存以及 RBAC 细粒度权限授权体系。
    /// </summary>
    public static class PermissionAuthorizationSetup
    {
        /// <summary>
        /// 向依赖注入容器注册当前用户上下文访问器、内存缓存、动态权限策略提供器、RBAC 授权处理器及 CRUD 权限过滤器。
        /// </summary>
        /// <param name="services">ASP.NET Core 依赖注入服务集合。</param>
        /// <returns>配置完成后的服务集合，支持链式调用。</returns>
        public static IServiceCollection AddRbacAuthorization(this IServiceCollection services)
        {
            // 1. 注册 HttpContext 访问器、内存缓存（供用户安全快照使用）及当前登录用户抽象
            services.AddHttpContextAccessor();
            services.AddMemoryCache();
            services.TryAddScoped<ICurrentUser, CurrentUser>();

            // 2. 注册 ASP.NET Core 授权核心服务及自定义的动态策略提供器、RBAC 处理器和 CRUD 过滤器
            services.AddAuthorization();
            services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
            services.AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>();
            services.AddScoped<CrudPermissionAuthorizationFilter>();

            return services;
        }
    }
}
