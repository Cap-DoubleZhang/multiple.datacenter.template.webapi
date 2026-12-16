using System.Security.Cryptography;
using System.Text;

namespace multiple.datacenter.template.Core
{
    /// <summary>
    /// 账套自定义数据库凭证加解密保护器（基于 AES-256-GCM 认证加密）。
    /// 用于将账套连接其他数据库服务器时的密码加密落库，并在运行时透明解密拼装连接串，避免明文密码存库。
    /// </summary>
    public static class TenantCredentialProtector
    {
        /// <summary>
        /// 密文格式版本前缀，便于未来平滑升级加密算法或密钥轮换。
        /// </summary>
        private const string VersionPrefix = "v1:";

        /// <summary>
        /// AES-GCM 标准 96 位随机 Nonce 长度（12 字节）。
        /// </summary>
        private const int NonceSizeBytes = 12;

        /// <summary>
        /// AES-GCM 128 位认证标签长度（16 字节）。
        /// </summary>
        private const int TagSizeBytes = 16;

        /// <summary>
        /// 开发环境回退加密口令（当配置文件未显式配置 <see cref="SqlSugarOptions.CredentialEncryptionKey"/> 时使用；
        /// 生产环境务必通过环境变量或密钥托管服务显式覆盖）。
        /// </summary>
        internal const string DefaultFallbackEncryptionKey =
            "multiple.datacenter.template-default-tenant-credential-key-please-override-in-production-2026!";

        /// <summary>
        /// 使用 AES-256-GCM 对数据库密码明文进行认证加密。
        /// </summary>
        /// <param name="plaintext">原始数据库密码明文；为 <c>null</c> 或空字符串时返回 <c>null</c>。</param>
        /// <param name="encryptionKey">配置的加密主密钥；为空时使用默认开发回退密钥。</param>
        /// <returns>带版本前缀的 Base64 密文字符串（格式：<c>v1:&lt;base64(nonce|tag|ciphertext)&gt;</c>）。</returns>
        public static string? Protect(string? plaintext, string? encryptionKey)
        {
            if (string.IsNullOrEmpty(plaintext))
            {
                return null;
            }

            var key = DeriveKey(encryptionKey);
            var plaintextBytes = Encoding.UTF8.GetBytes(plaintext);
            var nonce = new byte[NonceSizeBytes];
            var ciphertext = new byte[plaintextBytes.Length];
            var tag = new byte[TagSizeBytes];

            try
            {
                RandomNumberGenerator.Fill(nonce);

                using var aesGcm = new AesGcm(key, TagSizeBytes);
                aesGcm.Encrypt(nonce, plaintextBytes, ciphertext, tag);

                var payload = new byte[NonceSizeBytes + TagSizeBytes + ciphertext.Length];
                Buffer.BlockCopy(nonce, 0, payload, 0, NonceSizeBytes);
                Buffer.BlockCopy(tag, 0, payload, NonceSizeBytes, TagSizeBytes);
                Buffer.BlockCopy(ciphertext, 0, payload, NonceSizeBytes + TagSizeBytes, ciphertext.Length);

                return VersionPrefix + Convert.ToBase64String(payload);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(key);
                CryptographicOperations.ZeroMemory(plaintextBytes);
            }
        }

        /// <summary>
        /// 解密由 <see cref="Protect"/> 生成的 AES-256-GCM 数据库密码密文。
        /// </summary>
        /// <param name="protectedValue">数据库持久化存储的密文字符串；为 <c>null</c> 或空字符串时返回 <c>null</c>。</param>
        /// <param name="encryptionKey">配置的加密主密钥；为空时使用默认开发回退密钥。</param>
        /// <returns>解密后的原始密码明文。</returns>
        /// <exception cref="InvalidOperationException">密文格式损坏、被篡改或加密密钥不匹配时抛出。</exception>
        public static string? Unprotect(string? protectedValue, string? encryptionKey)
        {
            if (string.IsNullOrEmpty(protectedValue))
            {
                return null;
            }

            if (!protectedValue.StartsWith(VersionPrefix, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("账套数据库密码密文格式无效或不受支持。");
            }

            byte[] payload;
            try
            {
                payload = Convert.FromBase64String(protectedValue[VersionPrefix.Length..]);
            }
            catch (FormatException ex)
            {
                throw new InvalidOperationException("账套数据库密码密文编码无效。", ex);
            }

            if (payload.Length < NonceSizeBytes + TagSizeBytes)
            {
                throw new InvalidOperationException("账套数据库密码密文长度不合法。");
            }

            var key = DeriveKey(encryptionKey);
            var nonce = new byte[NonceSizeBytes];
            var tag = new byte[TagSizeBytes];
            var ciphertextLength = payload.Length - NonceSizeBytes - TagSizeBytes;
            var ciphertext = new byte[ciphertextLength];
            var plaintextBytes = new byte[ciphertextLength];

            try
            {
                Buffer.BlockCopy(payload, 0, nonce, 0, NonceSizeBytes);
                Buffer.BlockCopy(payload, NonceSizeBytes, tag, 0, TagSizeBytes);
                Buffer.BlockCopy(payload, NonceSizeBytes + TagSizeBytes, ciphertext, 0, ciphertextLength);

                using var aesGcm = new AesGcm(key, TagSizeBytes);
                aesGcm.Decrypt(nonce, ciphertext, tag, plaintextBytes);

                return Encoding.UTF8.GetString(plaintextBytes);
            }
            catch (CryptographicException ex)
            {
                throw new InvalidOperationException(
                    "无法解密账套数据库密码，请确认 SqlSugar:CredentialEncryptionKey 配置未变更且密文未被篡改。",
                    ex);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(key);
                CryptographicOperations.ZeroMemory(plaintextBytes);
            }
        }

        /// <summary>
        /// 通过 SHA-256 结合固定域分隔符派生 256 位（32 字节）AES 对称密钥。
        /// </summary>
        private static byte[] DeriveKey(string? encryptionKey)
        {
            var effectiveSecret = string.IsNullOrWhiteSpace(encryptionKey)
                ? DefaultFallbackEncryptionKey
                : encryptionKey.Trim();

            return SHA256.HashData(Encoding.UTF8.GetBytes($"tenant-db-credential-v1:{effectiveSecret}"));
        }
    }
}
