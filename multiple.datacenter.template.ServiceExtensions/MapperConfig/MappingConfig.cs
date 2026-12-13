using Mapster;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using multiple.datacenter.template.Domain.SystemEntities;

namespace multiple.datacenter.template.ServiceExtensions
{
    /// <summary>
    /// Mapster 对象映射全局配置入口，统一管理实体（Domain）与数据传输对象（DTO）之间的映射规则。
    /// </summary>
    /// <remarks>
    /// 在应用启动阶段由 <c>Program.cs</c> 调用一次，完成默认命名匹配策略、循环引用保护及自定义类型映射初始化。
    /// </remarks>
    public static class MappingConfig
    {
        /// <summary>
        /// 初始化 Mapster 全局默认配置与自定义映射规则。
        /// </summary>
        public static void Configure()
        {
            // 启用宽松命名匹配策略（不区分大小写并兼容驼峰/下划线等常见命名风格）
            TypeAdapterConfig.GlobalSettings.Default.NameMatchingStrategy(NameMatchingStrategy.Flexible);

            // 启用对象引用追踪，防止存在循环引用或树形父子导航属性的对象在映射时发生栈溢出
            TypeAdapterConfig.GlobalSettings.Default.PreserveReference(true);

            // 扩展点：在此处按需注册特定实体与 DTO 之间的显式字段映射规则
            //TypeAdapterConfig<SysUser, SysUserDto>.NewConfig()
            //    .Map(dest => dest.DestinationProperty, src => src.SourceProperty)
            //    .Map(dest => dest.AnotherProperty, src => src.AnotherProperty);
        }
    }
}
