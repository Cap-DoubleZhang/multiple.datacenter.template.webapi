using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

namespace multiple.datacenter.template.Common.Auth
{
    /// <summary>
    /// 基于 HMAC-SHA256 的 JWT 访问令牌签发服务实现。
    /// </summary>
    public sealed class JwtTokenService : IJwtTokenService
    {
        /// <summary>
        /// JWT 配置项热更新监听器，用于实时读取最新的密钥、签发者与过期时长配置。
        /// </summary>
        private readonly IOptionsMonitor<JwtOptions> _optionsMonitor;

        /// <summary>
        /// 初始化 <see cref="JwtTokenService"/> 实例。
        /// </summary>
        /// <param name="optionsMonitor">JWT 配置选项监视器</param>
        public JwtTokenService(IOptionsMonitor<JwtOptions> optionsMonitor)
        {
            _optionsMonitor = optionsMonitor;
        }

        /// <inheritdoc />
        public JwtTokenResult GenerateAccessToken(JwtTokenIssueRequest request)
        {
            // 校验签发请求参数完整性，防止生成缺少核心身份标识的无效令牌
            ArgumentNullException.ThrowIfNull(request);

            if (request.UserId <= 0)
            {
                throw new ArgumentException("签发令牌时用户 ID 必须大于 0。", nameof(request));
            }

            if (string.IsNullOrWhiteSpace(request.UserLoginName))
            {
                throw new ArgumentException("签发令牌时用户登录名不能为空。", nameof(request));
            }

            // 校验对称签名密钥字节长度：HMAC-SHA256 要求至少 256 位（32 字节）以保证抗暴力破解强度
            var options = _optionsMonitor.CurrentValue;
            var secretBytes = Encoding.UTF8.GetBytes(options.SecretKey ?? string.Empty);
            if (secretBytes.Length < JwtOptions.MinSecretKeyBytes)
            {
                throw new InvalidOperationException(
                    $"Jwt:SecretKey 长度不足，UTF-8 编码至少需要 {JwtOptions.MinSecretKeyBytes} 字节。");
            }

            // 计算令牌生效/过期时间（统一使用 UTC 签发，未配置有效分钟数时回退默认 120 分钟）
            var nowUtc = DateTime.UtcNow;
            var expireMinutes = options.AccessTokenExpireMinutes > 0 ? options.AccessTokenExpireMinutes : 120;
            var expiresUtc = nowUtc.AddMinutes(expireMinutes);
            var tokenId = Guid.NewGuid().ToString("N");
            var userIdText = request.UserId.ToString();
            var loginName = request.UserLoginName.Trim();

            // 组装标准 JWT 声明与系统自定义声明（含令牌版本号，用于服务端主动吊销校验）
            var claims = new List<Claim>
            {
                new(JwtRegisteredClaimNames.Sub, userIdText),
                new(JwtRegisteredClaimNames.UniqueName, loginName),
                new(JwtRegisteredClaimNames.Jti, tokenId),
                new(JwtRegisteredClaimNames.Iat, EpochTime.GetIntDate(nowUtc).ToString(), ClaimValueTypes.Integer64),
                new(JwtClaimTypes.UserId, userIdText),
                new(JwtClaimTypes.UserLoginName, loginName),
                new(JwtClaimTypes.TokenVersion, request.TokenVersion.ToString()),
                new(ClaimTypes.Name, loginName)
            };

            // 写入可选的用户显示昵称声明
            if (!string.IsNullOrWhiteSpace(request.UserShowName))
            {
                claims.Add(new Claim(JwtClaimTypes.UserShowName, request.UserShowName.Trim()));
            }

            // 写入可选的多租户账套绑定声明，供多租户路由中间件自动识别当前请求账套
            if (!string.IsNullOrWhiteSpace(request.TenantId))
            {
                var tenantClaimType = string.IsNullOrWhiteSpace(request.TenantClaimType)
                    ? JwtClaimTypes.DefaultTenantId
                    : request.TenantClaimType.Trim();
                claims.Add(new Claim(tenantClaimType, request.TenantId.Trim()));
            }

            // 追加调用方透传的扩展声明（如角色编码集合等）
            if (request.AdditionalClaims is not null)
            {
                claims.AddRange(request.AdditionalClaims);
            }

            // 使用 HMAC-SHA256 对称算法构造签名凭据并序列化为紧凑 JWT 字符串
            var signingKey = new SymmetricSecurityKey(secretBytes);
            var credentials = new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256);

            var token = new JwtSecurityToken(
                issuer: options.Issuer.Trim(),
                audience: options.Audience.Trim(),
                claims: claims,
                notBefore: nowUtc,
                expires: expiresUtc,
                signingCredentials: credentials);

            var accessToken = new JwtSecurityTokenHandler().WriteToken(token);

            // 返回给前端时将过期时间转换为本地时间，与系统其他业务时间字段口径保持一致
            return new JwtTokenResult
            {
                AccessToken = accessToken,
                TokenType = "Bearer",
                ExpiresIn = (int)TimeSpan.FromMinutes(expireMinutes).TotalSeconds,
                ExpiresAt = expiresUtc.ToLocalTime(),
                TokenId = tokenId
            };
        }

        /// <inheritdoc />
        public RefreshTokenResult GenerateRefreshToken()
        {
            // 读取刷新令牌有效期配置（非法值回退为默认 7 天）
            var options = _optionsMonitor.CurrentValue;
            var expireDays = options.RefreshTokenExpireDays > 0 ? options.RefreshTokenExpireDays : 7;

            // 使用加密级安全随机数生成 48 字节（384 位）高熵令牌，并以 Base64Url 编码避免 URL/Header 特殊字符问题
            var tokenBytes = RandomNumberGenerator.GetBytes(48);
            var rawToken = Base64UrlEncoder.Encode(tokenBytes);

            // 原始明文仅返回给客户端保存，服务端入库时使用 TokenHash 避免数据库泄露导致令牌被复用
            return new RefreshTokenResult
            {
                Token = rawToken,
                TokenHash = ComputeTokenHash(rawToken),
                ExpiresAt = DateTime.Now.AddDays(expireDays)
            };
        }

        /// <inheritdoc />
        public string ComputeTokenHash(string token)
        {
            if (string.IsNullOrWhiteSpace(token))
            {
                throw new ArgumentException("令牌不能为空。", nameof(token));
            }

            // 去除首尾空白后以 UTF-8 编码计算 SHA-256 摘要，并转换为大写十六进制字符串便于数据库精确索引查询
            var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(token.Trim()));
            return Convert.ToHexString(hashBytes);
        }
    }
}
