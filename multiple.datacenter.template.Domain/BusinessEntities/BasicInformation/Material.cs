using System;
using System.Collections.Generic;
using System.Text;

namespace multiple.datacenter.template.Domain.BusinessEntities.BasicInformation
{
    public class Material : EntityExtend
    {
        public string MaterialCode { get; set; } = string.Empty;

        public bool IsEnabled { get; set; }
    }
}
