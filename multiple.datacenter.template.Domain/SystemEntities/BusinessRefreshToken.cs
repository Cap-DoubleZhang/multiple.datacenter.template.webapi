using SqlSugar;
using multiple.datacenter.template.Common.Tenancy;

namespace multiple.datacenter.template.Domain.SystemEntities
{
    /// <summary>
    /// 业务用户刷新令牌表（数据中心表）。
    /// 仅存储刷新令牌的 SHA-256 哈希，支持令牌轮换、复用检测、账套绑定与按用户批量吊销。
    /// </summary>
    [Tenant(TenancyConstants.DataCenterConfigId)]
    [SugarTable("Business_Refresh_Token", "业务用户刷新令牌表")]
    [SugarIndex("IX_Business_Refresh_Token_TokenHash", nameof(TokenHash), OrderByType.Asc)]
    [SugarIndex("IX_Business_Refresh_Token_UserId", nameof(UserId), OrderByType.Asc)]
    public class BusinessRefreshToken : EntityExtend
    {
        /// <summary>
        /// 关联的业务用户主键 ID（对应 Business_User.Id）
        /// </summary>
        [SugarColumn(ColumnDescription = "业务用户ID", IsNullable = false)]
        public long UserId { get; set; }

        /// <summary>
        /// 刷新令牌的 SHA-256 哈希值
        /// </summary>
        [SugarColumn(ColumnDescription = "刷新令牌哈希", Length = 128, IsNullable = false)]
        public string TokenHash { get; set; } = string.Empty;

        /// <summary>
        /// 绑定的账套（租户）编码
        /// </summary>
        [SugarColumn(ColumnDescription = "绑定的账套ID", Length = 64, IsNullable = false)]
        public string TenantId { get; set; } = string.Empty;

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
