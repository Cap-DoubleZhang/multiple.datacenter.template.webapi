namespace multiple.datacenter.template.Dto.Business.BasicInformation
{
    /// <summary>
    /// 物料分页查询条件
    /// </summary>
    public class MaterialSearchDto : PageSearchDto
    {

        public string Code { get; set; } = string.Empty;
        

        public bool IsEnabled { get; set; }
    }

    /// <summary>
    /// 物料返回结果
    /// </summary>
    public class MaterialResultDto : EntityExtendDto
    {
        /// <summary>
        /// 物料编码
        /// </summary>
        public string Code { get; set; } = string.Empty;

        /// <summary>
        /// 物料描述
        /// </summary>
        public string Name { get; set; } = string.Empty;
        /// <summary>
        /// 外部编码
        /// </summary>
        public string ExtCode { get; set; } = string.Empty;
        /// <summary>
        /// 型号
        /// </summary>
        public string Model { get; set; } = string.Empty;
        /// <summary>
        /// 单位
        /// </summary>
        public string Unit { get; set; } = string.Empty;
        /// <summary>
        /// 品牌
        /// </summary>
        public string Brand { get; set; } = string.Empty;
        /// <summary>
        /// 包装方式
        /// </summary>
        public string Packing { get; set; } = string.Empty;

        /// <summary>
        /// 封装形式
        /// </summary>
        public string PackageForm { set; get; } = string.Empty;

        /// <summary>
        /// 物料组编码
        /// </summary>
        public string GroupCode { get; set; } = string.Empty;

        /// <summary>
        /// 产品种类编码
        /// </summary>
        public string CategoryCode { get; set; } = string.Empty;

        /// <summary>
        /// 是否启用Lot批次管理
        /// </summary>
        public int IsLotBatch { get; set; }
        /// <summary>
        /// 是否启用 批次+片号（序列号管理）
        /// </summary>
        public int IsSerialNumber { get; set; }

        //是否启用产品批号
        public int IsBatchNum { get; set; }


        /// <summary>
        /// 是否是采购物料
        /// </summary>
        public int IsPurchase { get; set; }
        /// <summary>
        /// 是否是销售物料
        /// </summary>
        public int IsSale { get; set; }
        /// <summary>
        /// 是否是生产物料
        /// </summary>
        public int IsDepot { get; set; }
        /// <summary>
        /// 最小库存数
        /// </summary>
        public int MinInventory { get; set; }
        /// <summary>
        /// 最大库存数
        /// </summary>
        public int MaxInventory { get; set; }
        /// <summary>
        /// 是否启用
        /// </summary>
        public int IsSecondUnit { get; set; }
        /// <summary>
        /// 第二单位
        /// </summary>
        public string SecondUnit { get; set; } = string.Empty;
        /// <summary>
        /// 换算系数
        /// </summary>
        public int ConversionNum { get; set; }
        /// <summary>
        /// 设计颗数
        /// </summary>
        public int GrossDie { get; set; }
        /// <summary>
        /// 封装颗数
        /// </summary>
        public int PackageGrossDie { get; set; }
        /// <summary>
        /// 备注
        /// </summary>
        public string Remark { get; set; } = string.Empty;
        /// <summary>
        /// 成本参考报价
        /// </summary>
        public decimal CostReferencePrice { get; set; }
        /// <summary>
        /// 销售参考报价
        /// </summary>
        public decimal SalesReferencePrice { get; set; }


        public string Vds { get; set; } = string.Empty;
        public string Ron { get; set; } = string.Empty;
        public string Vth { get; set; } = string.Empty;
        public string Ida { get; set; } = string.Empty;

        public int IsVirtual { get; set; }

        //是否是BOM物料
        public int IsBOM { get; set; }
        /// <summary>
        /// 经销商价格
        /// </summary>
        public decimal AgentPirceLevel1 { get; set; }
        public decimal AgentPirceLevel2 { get; set; }
        public decimal AgentPirceLevel3 { get; set; }

        /// <summary>
        /// 压焊图编号
        /// </summary>
        public string PressWeldingDiagramCode { get; set; } = string.Empty;
        /// <summary>
        /// 印章图号
        /// </summary>
        public string StampNumber { get; set; } = string.Empty;
        /// <summary>
        /// 测试程序
        /// </summary>
        public string TestProcedure { get; set; } = string.Empty;
        /// <summary>
        /// 测试流程
        /// </summary>
        public string TestProcess { get; set; } = string.Empty;
        #region 保质期
        public int IsShelfLife { get; set; }
        public int ShelfLifeDays { get; set; }
        #endregion
        /// <summary>
        /// 晶圆尺寸
        /// </summary>
        public int WaferSize { get; set; }
        /// <summary>
        /// 晶圆厚度
        /// </summary>
        public int WaferThickness { get; set; }
        /// <summary>
        /// 存货科目编码
        /// </summary>
        public string AccountNum { get; set; } = string.Empty;
        /// <summary>
        /// 存货科目名称
        /// </summary>
        public string AccountName { get; set; } = string.Empty;
        /// <summary>
        /// 外部系统编码
        /// </summary>
        public string ExtSysCode { get; set; } = string.Empty;
        /// <summary>
        /// 外部系统名称
        /// </summary>
        public string ExtSysName { get; set; } = string.Empty;
        /// <summary>
        /// 安全库存数 by Gary
        /// </summary>
        public int SafetyInventory { get; set; }
        /// <summary>
        /// 创建者职员编码
        /// </summary>
        public string CreateByStaffCode { get; set; } = string.Empty;
        /// <summary>
        /// 创建者职员名称
        /// </summary>
        public string CreateByStaffName { get; set; } = string.Empty;

        /// <summary>
        /// 是否审核（0:未审核；1:已审核）
        /// </summary>
        public int IsCheck { get; set; }
        /// <summary>
        /// 审核人
        /// </summary>
        public string CheckStaffName { get; set; } = string.Empty;
        /// <summary>
        /// 版本
        /// </summary>
        public string Version { get; set; } = string.Empty;
        /// <summary>
        /// 上级编码
        /// </summary>
        public string ParentCode { get; set; } = string.Empty;

        /// <summary>
        /// 压焊图编号 文件ID
        /// </summary>
        public string PressWeldingDiagramCodeFileId { get; set; } = string.Empty;

        /// <summary>
        /// 测试流程 文件ID
        /// </summary>
        public string TestProcedureFileId { get; set; } = string.Empty;

        /// <summary>
        /// 是否启用序列号管理
        /// 0：不启用；1：启用
        /// </summary>
        public int IsEnableSn { get; set; }

        /// <summary>
        /// 最小包装数量
        /// </summary>
        public int MinPackageNumber { get; set; }

        /// <summary>
        /// 最小起订数量
        /// </summary>
        public int MinOrderNumber { get; set; }

        /// <summary>
        /// 主单位与辅助单位的换算系数
        /// </summary>
        public int ConversionRatio { get; set; }

        /// <summary>
        /// 固定交期天数
        /// </summary>
        public int FixedDeliveryDays { get; set; }

        /// <summary>
        /// 是否启用
        /// </summary>
        public bool IsEnabled { get; set; }
    }

    /// <summary>
    /// 物料新增/修改入参
    /// </summary>
    public class MaterialSaveDto
    {
        /// <summary>
        /// 主键 ID（新增时可不传，修改时以路由或此字段为准）
        /// </summary>
        public long? Id { get; set; }

        /// <summary>
        /// 物料编码
        /// </summary>
        public string Code { get; set; } = string.Empty;

        /// <summary>
        /// 物料描述
        /// </summary>
        public string Name { get; set; } = string.Empty;
        /// <summary>
        /// 外部编码
        /// </summary>
        public string ExtCode { get; set; } = string.Empty;
        /// <summary>
        /// 型号
        /// </summary>
        public string Model { get; set; } = string.Empty;
        /// <summary>
        /// 单位
        /// </summary>
        public string Unit { get; set; } = string.Empty;
        /// <summary>
        /// 品牌
        /// </summary>
        public string Brand { get; set; } = string.Empty;
        /// <summary>
        /// 包装方式
        /// </summary>
        public string Packing { get; set; } = string.Empty;

        /// <summary>
        /// 封装形式
        /// </summary>
        public string PackageForm { set; get; } = string.Empty;

        /// <summary>
        /// 物料组编码
        /// </summary>
        public string GroupCode { get; set; } = string.Empty;

        /// <summary>
        /// 产品种类编码
        /// </summary>
        public string CategoryCode { get; set; } = string.Empty;

        /// <summary>
        /// 是否启用Lot批次管理
        /// </summary>
        public int IsLotBatch { get; set; }
        /// <summary>
        /// 是否启用 批次+片号（序列号管理）
        /// </summary>
        public int IsSerialNumber { get; set; }

        //是否启用产品批号
        public int IsBatchNum { get; set; }


        /// <summary>
        /// 是否是采购物料
        /// </summary>
        public int IsPurchase { get; set; }
        /// <summary>
        /// 是否是销售物料
        /// </summary>
        public int IsSale { get; set; }
        /// <summary>
        /// 是否是生产物料
        /// </summary>
        public int IsDepot { get; set; }
        /// <summary>
        /// 最小库存数
        /// </summary>
        public int MinInventory { get; set; }
        /// <summary>
        /// 最大库存数
        /// </summary>
        public int MaxInventory { get; set; }
        /// <summary>
        /// 是否启用
        /// </summary>
        public int IsSecondUnit { get; set; }
        /// <summary>
        /// 第二单位
        /// </summary>
        public string SecondUnit { get; set; } = string.Empty;
        /// <summary>
        /// 换算系数
        /// </summary>
        public int ConversionNum { get; set; }
        /// <summary>
        /// 设计颗数
        /// </summary>
        public int GrossDie { get; set; }
        /// <summary>
        /// 封装颗数
        /// </summary>
        public int PackageGrossDie { get; set; }
        /// <summary>
        /// 备注
        /// </summary>
        public string Remark { get; set; } = string.Empty;
        /// <summary>
        /// 成本参考报价
        /// </summary>
        public decimal CostReferencePrice { get; set; }
        /// <summary>
        /// 销售参考报价
        /// </summary>
        public decimal SalesReferencePrice { get; set; }


        public string Vds { get; set; } = string.Empty;
        public string Ron { get; set; } = string.Empty;
        public string Vth { get; set; } = string.Empty;
        public string Ida { get; set; } = string.Empty;

        public int IsVirtual { get; set; }

        //是否是BOM物料
        public int IsBOM { get; set; }
        /// <summary>
        /// 经销商价格
        /// </summary>
        public decimal AgentPirceLevel1 { get; set; }
        public decimal AgentPirceLevel2 { get; set; }
        public decimal AgentPirceLevel3 { get; set; }

        /// <summary>
        /// 压焊图编号
        /// </summary>
        public string PressWeldingDiagramCode { get; set; } = string.Empty;
        /// <summary>
        /// 印章图号
        /// </summary>
        public string StampNumber { get; set; } = string.Empty;
        /// <summary>
        /// 测试程序
        /// </summary>
        public string TestProcedure { get; set; } = string.Empty;
        /// <summary>
        /// 测试流程
        /// </summary>
        public string TestProcess { get; set; } = string.Empty;
        #region 保质期
        public int IsShelfLife { get; set; }
        public int ShelfLifeDays { get; set; }
        #endregion
        /// <summary>
        /// 晶圆尺寸
        /// </summary>
        public int WaferSize { get; set; }
        /// <summary>
        /// 晶圆厚度
        /// </summary>
        public int WaferThickness { get; set; }
        /// <summary>
        /// 存货科目编码
        /// </summary>
        public string AccountNum { get; set; } = string.Empty;
        /// <summary>
        /// 存货科目名称
        /// </summary>
        public string AccountName { get; set; } = string.Empty;
        /// <summary>
        /// 外部系统编码
        /// </summary>
        public string ExtSysCode { get; set; } = string.Empty;
        /// <summary>
        /// 外部系统名称
        /// </summary>
        public string ExtSysName { get; set; } = string.Empty;
        /// <summary>
        /// 安全库存数 by Gary
        /// </summary>
        public int SafetyInventory { get; set; }
        /// <summary>
        /// 创建者职员编码
        /// </summary>
        public string CreateByStaffCode { get; set; } = string.Empty;
        /// <summary>
        /// 创建者职员名称
        /// </summary>
        public string CreateByStaffName { get; set; } = string.Empty;

        /// <summary>
        /// 是否审核（0:未审核；1:已审核）
        /// </summary>
        public int IsCheck { get; set; }
        /// <summary>
        /// 审核人
        /// </summary>
        public string CheckStaffName { get; set; } = string.Empty;
        /// <summary>
        /// 版本
        /// </summary>
        public string Version { get; set; } = string.Empty;
        /// <summary>
        /// 上级编码
        /// </summary>
        public string ParentCode { get; set; } = string.Empty;

        /// <summary>
        /// 压焊图编号 文件ID
        /// </summary>
        public string PressWeldingDiagramCodeFileId { get; set; } = string.Empty;

        /// <summary>
        /// 测试流程 文件ID
        /// </summary>
        public string TestProcedureFileId { get; set; } = string.Empty;

        /// <summary>
        /// 是否启用序列号管理
        /// 0：不启用；1：启用
        /// </summary>
        public int IsEnableSn { get; set; }

        /// <summary>
        /// 最小包装数量
        /// </summary>
        public int MinPackageNumber { get; set; }

        /// <summary>
        /// 最小起订数量
        /// </summary>
        public int MinOrderNumber { get; set; }

        /// <summary>
        /// 主单位与辅助单位的换算系数
        /// </summary>
        public int ConversionRatio { get; set; }

        /// <summary>
        /// 固定交期天数
        /// </summary>
        public int FixedDeliveryDays { get; set; }

        /// <summary>
        /// 是否启用
        /// </summary>
        public bool IsEnabled { get; set; } = true;
    }

    /// <summary>
    /// 物料启停状态变更入参
    /// </summary>
    public class MaterialStatusDto
    {
        /// <summary>
        /// 是否启用（true-启用，false-禁用）
        /// </summary>
        public bool IsEnabled { get; set; }
    }
}
