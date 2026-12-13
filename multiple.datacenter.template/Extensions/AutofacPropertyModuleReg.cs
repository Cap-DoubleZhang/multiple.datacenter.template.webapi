using Autofac;
using Microsoft.AspNetCore.Mvc;

namespace multiple.datacenter.template.Extensions
{
    /// <summary>
    /// 为所有 MVC 控制器启用 Autofac 属性注入注册。
    /// </summary>
    public class AutofacPropertyModuleReg : Module
    {
        /// <summary>
        /// 向 Autofac 容器注册当前入口程序集中的所有 MVC 控制器，并开启属性自动注入。
        /// </summary>
        /// <param name="builder">用于向容器添加服务注册的 Autofac 容器构建器。</param>
        protected override void Load(ContainerBuilder builder)
        {
            // 扫描主 Web 程序集中所有继承自 ControllerBase 的具体控制器类型（排除基类自身），
            // 结合 ServiceBasedControllerActivator 使控制器同时支持构造函数注入与属性注入。
            var controllerBaseType = typeof(ControllerBase);
            builder.RegisterAssemblyTypes(typeof(Program).Assembly)
                .Where(t => controllerBaseType.IsAssignableFrom(t) && t != controllerBaseType)
                .PropertiesAutowired();
        }
    }
}
