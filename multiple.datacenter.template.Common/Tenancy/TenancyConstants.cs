namespace multiple.datacenter.template.Common.Tenancy
{
    /// <summary>
    /// 多租户与数据中心路由共享常量。
    /// 定义在 Common 层，避免 Domain 实体层反向依赖 Core 基础设施层。
    /// </summary>
    public static class TenancyConstants
    {
        /// <summary>
        /// 数据中心数据库在 SqlSugar 多库配置中的固定标识。
        /// SystemEntities 下的实体始终路由到此连接，不受当前请求账套影响。
        /// </summary>
        public const string DataCenterConfigId = "__datacenter__";

        /// <summary>
        /// 数据中心实体所在的命名空间前缀（对应 Domain/SystemEntities 文件夹）。
        /// </summary>
        public const string SystemEntitiesNamespace = "multiple.datacenter.template.Domain.SystemEntities";

        /// <summary>
        /// 业务账套实体所在的命名空间前缀（对应 Domain/BusinessEntities 文件夹）。
        /// </summary>
        public const string BusinessEntitiesNamespace = "multiple.datacenter.template.Domain.BusinessEntities";
    }
}
