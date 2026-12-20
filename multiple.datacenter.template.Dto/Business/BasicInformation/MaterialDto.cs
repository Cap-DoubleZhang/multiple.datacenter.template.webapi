using System;
using System.Collections.Generic;
using System.Text;

namespace multiple.datacenter.template.Dto.Business.BasicInformation
{
    public class MaterialSearchDto : PageSearchDto
    {
        public string MaterialCode { get; set; } = string.Empty;
    }

    public class MaterialResultDto : EntityExtendDto
    {
        public string MaterialCode { get; set; } = string.Empty;
    }

    public class MaterialSaveDto
    {
        /// <summary>
        /// 主键 ID（新增时可不传，修改时以路由或此字段为准）
        /// </summary>
        public long? Id { get; set; }

        /// <summary>
        /// 物料编码
        /// </summary>
        public string MaterialCode { get; set; } = string.Empty;
    }
}
