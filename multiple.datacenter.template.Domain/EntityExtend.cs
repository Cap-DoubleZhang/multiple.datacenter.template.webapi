using SqlSugar;
using System.ComponentModel.DataAnnotations.Schema;

namespace multiple.datacenter.template.Domain
{
    /// <summary>
    /// 持久化实体公共基类。
    /// 统一提供雪花主键、逻辑删除标记及创建/修改审计字段，由 SqlSugar 全局过滤器与仓储层自动维护。
    /// </summary>
    public class EntityExtend
    {
        /// <summary>
        /// 主键 ID（采用雪花算法生成，非数据库自增）
        /// </summary>
        [SugarColumn(IsIdentity = false, IsPrimaryKey = true, ColumnDescription = "主键ID")]
        [DatabaseGenerated(DatabaseGeneratedOption.None)] // 不自动增长，由应用层统一生成雪花 ID
        public long Id { get; set; }

        /// <summary>
        /// 是否已逻辑删除（<c>false</c> 表示正常数据，<c>true</c> 表示已软删除）
        /// </summary>
        [SugarColumn(ColumnDescription = "是否删除")]
        public bool IsDeleted { get; set; } = false;

        /// <summary>
        /// 创建人用户 ID（仅在插入时写入，更新时自动忽略）
        /// </summary>
        [SugarColumn(ColumnDescription = "创建者", IsNullable = true, IsOnlyIgnoreUpdate = true)]
        public long? CreateBy { get; set; }

        /// <summary>
        /// 记录创建时间（仅在插入时写入，更新时自动忽略）
        /// </summary>
        [SugarColumn(ColumnDescription = "创建时间", IsOnlyIgnoreUpdate = true)]
        public DateTime CreateTime { get; set; }

        /// <summary>
        /// 最后修改人用户 ID（仅在更新时写入，插入时自动忽略）
        /// </summary>
        [SugarColumn(ColumnDescription = "上次修改者", IsNullable = true, IsOnlyIgnoreInsert = true)]
        public long? UpdateBy { get; set; }

        /// <summary>
        /// 最后修改时间（仅在更新时写入，插入时自动忽略）
        /// </summary>
        [SugarColumn(ColumnDescription = "上次修改时间", IsNullable = true, IsOnlyIgnoreInsert = true)]
        public DateTime? UpdateTime { get; set; }
    }
}
