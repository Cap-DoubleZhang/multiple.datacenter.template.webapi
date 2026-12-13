namespace multiple.datacenter.template.Common.Auth
{
    /// <summary>
    /// JWT 访问令牌签发服务接口。
    /// </summary>
    public interface IJwtTokenService
    {
        /// <summary>
        /// 为已通过身份校验的用户生成 JWT 访问令牌。
        /// </summary>
        /// <param name="request">令牌签发请求（用户信息与可选账套上下文）</param>
        /// <returns>包含 AccessToken、过期时间等信息的令牌结果</returns>
        JwtTokenResult GenerateAccessToken(JwtTokenIssueRequest request);

        /// <summary>
        /// 生成高熵随机刷新令牌及其哈希与过期时间。
        /// </summary>
        /// <returns>包含原始刷新令牌、SHA-256 哈希值与过期时间的刷新令牌结果</returns>
        RefreshTokenResult GenerateRefreshToken();

        /// <summary>
        /// 计算刷新令牌的 SHA-256 十六进制哈希值（用于安全存储与校验）。
        /// </summary>
        /// <param name="token">原始刷新令牌明文字符串</param>
        /// <returns>大写的 SHA-256 十六进制哈希字符串</returns>
        string ComputeTokenHash(string token);
    }
}
