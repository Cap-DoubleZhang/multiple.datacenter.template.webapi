namespace multiple.business.template.Options
{
    /// <summary>
    /// 账套初始化管理接口访问控制配置（对应 appsettings.json 中的 DataCenter 节点）。
    /// </summary>
    public sealed class DataCenterOptions
    {
        /// <summary>
        /// 配置文件中访问控制配置节的名称。
        /// </summary>
        public const string SectionName = "DataCenter";

        /// <summary>
        /// 非开发环境首次初始化或自动化部署调用 /api/DataCenter/init 时可使用的初始化密钥（通过请求头 X-Init-Key 传递）。
        /// 留空时仅允许已认证且具备相应权限（或 super_admin 角色）的用户访问。
        /// </summary>
        public string? InitKey { get; set; }

        /// <summary>
        /// 是否允许在 Development 环境下匿名调用初始化接口（默认 true，便于本地开发调试）。
        /// 生产环境始终强制鉴权或校验 X-Init-Key。
        /// </summary>
        public bool AllowAnonymousInitInDevelopment { get; set; } = true;
    }
}
