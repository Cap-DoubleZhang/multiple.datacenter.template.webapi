namespace multiple.datacenter.template.Dto.Business.BasicInformation
{
    /// <summary>
    /// 物料分页查询条件
    /// </summary>
    public class MaterialSearchDto : PageSearchDto
    {
        /// <summary>
        /// 物料编码
        /// </summary>
        public string MaterialCode { get; set; } = string.Empty;
    }

    /// <summary>
    /// 物料返回结果
    /// </summary>
    public class MaterialResultDto : EntityExtendDto
    {
        /// <summary>
        /// 物料编码
        /// </summary>
        public string MaterialCode { get; set; } = string.Empty;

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
        public string MaterialCode { get; set; } = string.Empty;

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
