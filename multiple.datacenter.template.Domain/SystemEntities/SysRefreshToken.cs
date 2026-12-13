using SqlSugar;
using multiple.datacenter.template.Common.Tenancy;

namespace multiple.datacenter.template.Domain.SystemEntities
{
    /// <summary>
    /// 系统用户刷新令牌表（数据中心表）。
    /// 仅存储刷新令牌的 SHA-256 哈希，支持令牌轮换、单次消费与按用户批量吊销。
    /// </summary>
    [Tenant(TenancyConstants.DataCenterConfigId)]
    [SugarTable("Sys_Refresh_Token", "系统刷新令牌表")]
    [SugarIndex("IX_Sys_Refresh_Token_TokenHash", nameof(TokenHash), OrderByType.Asc)]
    [SugarIndex("IX_Sys_Refresh_Token_UserId", nameof(UserId), OrderByType.Asc)]
    public class SysRefreshToken : EntityExtend
    {
        /// <summary>
        /// 关联的系统用户主键 ID
        /// </summary>
        [SugarColumn(ColumnDescription = "用户ID", IsNullable = false)]
        public long UserId { get; set; }

        /// <summary>
        /// 刷新令牌的 SHA-256 哈希值
        /// </summary>
        [SugarColumn(ColumnDescription = "刷新令牌哈希", Length = 128, IsNullable = false)]
        public string TokenHash { get; set; } = string.Empty;

        /// <summary>
        /// 绑定的账套（租户）ID（可选）
        /// </summary>
        [SugarColumn(ColumnDescription = "绑定的账套ID", Length = 64, IsNullable = true)]
        public string? TenantId { get; set; }

        /// <summary>
        /// 过期时间
        /// </summary>
        [SugarColumn(ColumnDescription = "过期时间", IsNullable = false)]
        public DateTime ExpiresAt { get; set; }

        /// <summary>
        /// 是否已吊销
        /// </summary>
        [SugarColumn(ColumnDescription = "是否已吊销")]
        public bool IsRevoked { get; set; }

        /// <summary>
        /// 吊销时间
        /// </summary>
        [SugarColumn(ColumnDescription = "吊销时间", IsNullable = true)]
        public DateTime? RevokedAt { get; set; }

        /// <summary>
        /// 轮换后替代本令牌的新令牌哈希
        /// </summary>
        [SugarColumn(ColumnDescription = "替代令牌哈希", Length = 128, IsNullable = true)]
        public string? ReplacedByTokenHash { get; set; }

        /// <summary>
        /// 签发时的客户端 IP
        /// </summary>
        [SugarColumn(ColumnDescription = "签发IP", Length = 64, IsNullable = true)]
        public string? CreatedByIp { get; set; }

        /// <summary>
        /// 吊销时的客户端 IP
        /// </summary>
        [SugarColumn(ColumnDescription = "吊销IP", Length = 64, IsNullable = true)]
        public string? RevokedByIp { get; set; }
    }
}
