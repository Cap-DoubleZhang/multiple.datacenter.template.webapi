using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace multiple.datacenter.template.Dto
{
    /// <summary>
    /// 实体返回 DTO 公共基类，包含主键 ID、逻辑删除标记及创建/修改审计字段。
    /// </summary>
    public class EntityExtendDto
    {
        /// <summary>
        /// 主键 ID（雪花 ID，JSON 序列化时自动输出为字符串）
        /// </summary>
        public long Id { get; set; }

        /// <summary>
        /// 是否已逻辑删除（<c>false</c> 表示正常未删除，<c>true</c> 表示已删除）
        /// </summary>
        public bool IsDeleted { get; set; } = false;

        /// <summary>
        /// 创建人用户 ID
        /// </summary>
        public long? CreateBy { get; set; }

        /// <summary>
        /// 创建时间
        /// </summary>
        public DateTime CreateTime { get; set; }

        /// <summary>
        /// 最后修改人用户 ID
        /// </summary>
        public long? UpdateBy { get; set; }

        /// <summary>
        /// 最后修改时间
        /// </summary>
        public DateTime? UpdateTime { get; set; }
    }
}
