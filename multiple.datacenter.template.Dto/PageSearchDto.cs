namespace multiple.datacenter.template.Dto
{
    /// <summary>
    /// 通用分页查询入参基类
    /// </summary>
    public class PageSearchDto
    {
        /// <summary>
        /// 页码（从 1 开始，默认 1）
        /// </summary>
        public int PageIndex { get; set; } = 1;

        /// <summary>
        /// 每页条数（默认 20，最大 200）
        /// </summary>
        public int PageSize { get; set; } = 20;
    }
}
