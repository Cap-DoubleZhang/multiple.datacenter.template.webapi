using Autofac;
using Autofac.Extras.DynamicProxy;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Core;
using multiple.datacenter.template.IService;
using multiple.datacenter.template.Repository;
using multiple.datacenter.template.Service;
using multiple.datacenter.template.Service.Business.System;
using multiple.datacenter.template.Service.System;

namespace multiple.datacenter.template.ServiceExtensions
{
    /// <summary>
    /// Autofac 容器模块注册：通过强类型程序集扫描批量注册仓储、应用服务与 AOP 拦截器，
    /// 避免硬编码 DLL 路径在重命名项目、单元测试或单文件发布时失效。
    /// </summary>
    /// <remarks>
    /// 本模块在 <c>Program.cs</c> 中随 Autofac 服务提供工厂加载，统一接管服务层与仓储层的依赖注入生命周期及动态代理配置。
    /// </remarks>
    public class AutofacModuleRegister : Module
    {
        /// <summary>
        /// 向 Autofac 容器构建器注册拦截器、开放泛型基础组件以及服务层与仓储层的程序集类型。
        /// </summary>
        /// <param name="builder">Autofac 容器构建器。</param>
        protected override void Load(ContainerBuilder builder)
        {
            // 1. 注册服务层 AOP 拦截器，供后续业务服务通过接口动态代理挂载
            var aopTypes = new[] { typeof(ServiceAOP) };
            builder.RegisterType<ServiceAOP>();

            // 2. 注册开放泛型基础仓储与基础服务（每次解析创建新实例，其中基础服务启用接口级 AOP 拦截）
            builder.RegisterGeneric(typeof(BaseRepository<>))
                .As(typeof(IBaseRepository<>))
                .InstancePerDependency();

            builder.RegisterGeneric(typeof(BaseService<,,,>))
                .As(typeof(IBaseService<,,,>))
                .EnableInterfaceInterceptors()
                .InterceptedBy(aopTypes)
                .InstancePerDependency();

            // 3. 用户安全与权限缓存服务、动态账套连接提供器以单例注册，保证缓存失效信号跨请求全局生效，且避免被批量扫描覆盖生命周期
            builder.RegisterType<UserSecurityService>()
                .As<IUserSecurityService>()
                .SingleInstance();

            builder.RegisterType<TenantConnectionProvider>()
                .As<ITenantConnectionProvider>()
                .SingleInstance();

            // 4. 通过锚点类型获取 Service 程序集并批量注册业务服务（排除已单独注册的单例基础设施服务），启用属性注入与 AOP 拦截
            var servicesAssembly = typeof(SysUserService).Assembly;
            builder.RegisterAssemblyTypes(servicesAssembly)
                .Where(t =>
                    t != typeof(UserSecurityService) &&
                    t != typeof(BusinessUserSecurityService) &&
                    t != typeof(TenantConnectionProvider))
                .AsImplementedInterfaces()
                .InstancePerDependency()
                .PropertiesAutowired()
                .EnableInterfaceInterceptors()
                .InterceptedBy(aopTypes);

            // 5. 通过锚点类型获取 Repository 程序集并批量注册业务仓储（启用属性注入，不叠加 ServiceAOP 避免重复记日志）
            var repositoryAssembly = typeof(BaseRepository<>).Assembly;
            builder.RegisterAssemblyTypes(repositoryAssembly)
                .AsImplementedInterfaces()
                .PropertiesAutowired()
                .InstancePerDependency();
        }
    }
}
