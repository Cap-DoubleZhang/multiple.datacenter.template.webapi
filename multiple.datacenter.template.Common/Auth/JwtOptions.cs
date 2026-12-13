namespace multiple.datacenter.template.Common.Auth
{
    /// <summary>
    /// 对应 appsettings.json 中的 Jwt 配置节点。
    /// </summary>
    public sealed class JwtOptions
    {
        /// <summary>
        /// 配置节点名称。
        /// </summary>
        public const string SectionName = "Jwt";

        /// <summary>
        /// 对称加密签名密钥最小字节长度（HMAC-SHA256 至少需要 256 位 / 32 字节）。
        /// </summary>
        public const int MinSecretKeyBytes = 32;

        /// <summary>
        /// 令牌签发者（iss）。
        /// </summary>
        public string Issuer { get; set; } = string.Empty;

        /// <summary>
        /// 令牌接收方（aud）。
        /// </summary>
        public string Audience { get; set; } = string.Empty;

        /// <summary>
        /// 对称签名密钥（UTF-8 编码至少 32 字节，生产环境建议通过环境变量或密钥托管注入）。
        /// </summary>
        public string SecretKey { get; set; } = string.Empty;

        /// <summary>
        /// 访问令牌有效期（分钟），默认 120 分钟。
        /// </summary>
        public int AccessTokenExpireMinutes { get; set; } = 120;

        /// <summary>
        /// 刷新令牌有效期（天），默认 7 天。
        /// </summary>
        public int RefreshTokenExpireDays { get; set; } = 7;

        /// <summary>
        /// 令牌过期校验允许的时钟偏移（秒），默认 30 秒。
        /// </summary>
        public int ClockSkewSeconds { get; set; } = 30;
    }
}
