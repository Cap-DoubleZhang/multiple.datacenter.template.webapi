namespace multiple.datacenter.template.Dto
{
    /// <summary>
    /// 通用分页返回结果
    /// </summary>
    /// <typeparam name="T">列表项类型</typeparam>
    public class PagedResultDto<T>
    {
        /// <summary>
        /// 当前页数据集合
        /// </summary>
        public List<T> Items { get; set; } = [];

        /// <summary>
        /// 符合条件的总记录数
        /// </summary>
        public int TotalCount { get; set; }

        /// <summary>
        /// 当前页码（从 1 开始）
        /// </summary>
        public int PageIndex { get; set; }

        /// <summary>
        /// 每页条数
        /// </summary>
        public int PageSize { get; set; }
    }
}
