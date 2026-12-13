using multiple.datacenter.template.Domain;
using multiple.datacenter.template.Dto;

namespace multiple.datacenter.template.IService
{
    /// <summary>
    /// 通用增删改查（CRUD）服务基类接口。
    /// 子服务继承本接口后，即可直接获得标准的列表、分页、详情、新增、修改与软删除能力。
    /// </summary>
    /// <remarks>
    /// 约定所有查询接口默认过滤已软删除数据；新增与修改接口自动完成 DTO 与实体之间的对象映射，
    /// 并在持久化阶段由 ORM 审计拦截器统一维护创建人、创建时间、更新人与更新时间等公共字段。
    /// </remarks>
    /// <typeparam name="TEntity">领域实体类型（继承自 <see cref="EntityExtend"/>）</typeparam>
    /// <typeparam name="SearchTEntityDto">分页查询条件 DTO（继承自 <see cref="PageSearchDto"/>）</typeparam>
    /// <typeparam name="ResultTEntityDto">对外返回结果 DTO（继承自 <see cref="EntityExtendDto"/>）</typeparam>
    /// <typeparam name="SaveTEntityDto">新增/修改入参 DTO</typeparam>
    public interface IBaseService<TEntity, SearchTEntityDto, ResultTEntityDto, SaveTEntityDto>
        where TEntity : EntityExtend, new()
        where SearchTEntityDto : PageSearchDto
        where ResultTEntityDto : EntityExtendDto, new()
    {
        /// <summary>
        /// 同步获取全部未删除数据（不分页）
        /// </summary>
        /// <returns>结果 DTO 集合</returns>
        IEnumerable<ResultTEntityDto> QueryList();

        /// <summary>
        /// 异步获取全部未删除数据（不分页）
        /// </summary>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>结果 DTO 列表</returns>
        Task<List<ResultTEntityDto>> QueryListAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// 分页条件查询未删除数据
        /// </summary>
        /// <param name="search">分页与筛选条件</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>分页结果（包含当前页数据与总条数）</returns>
        Task<PagedResultDto<ResultTEntityDto>> QueryPageAsync(
            SearchTEntityDto search,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 根据主键查询单条未删除记录
        /// </summary>
        /// <param name="id">主键 ID</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>找到时返回结果 DTO，否则返回 null</returns>
        Task<ResultTEntityDto?> GetByIdAsync(long id, CancellationToken cancellationToken = default);

        /// <summary>
        /// 新增一条记录
        /// </summary>
        /// <param name="input">新增入参 DTO</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>创建成功后的结果 DTO</returns>
        Task<ResultTEntityDto> CreateAsync(SaveTEntityDto input, CancellationToken cancellationToken = default);

        /// <summary>
        /// 根据主键修改记录
        /// </summary>
        /// <param name="id">待修改记录的主键 ID</param>
        /// <param name="input">修改入参 DTO</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>更新成功时返回最新结果 DTO；记录不存在时返回 null</returns>
        Task<ResultTEntityDto?> UpdateAsync(
            long id,
            SaveTEntityDto input,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 根据主键软删除单条记录
        /// </summary>
        /// <param name="id">主键 ID</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>是否删除成功（记录不存在或已删除时返回 false）</returns>
        Task<bool> DeleteAsync(long id, CancellationToken cancellationToken = default);

        /// <summary>
        /// 根据主键集合批量软删除记录
        /// </summary>
        /// <param name="ids">主键 ID 集合</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>实际软删除的记录数</returns>
        Task<int> DeleteBatchAsync(IEnumerable<long> ids, CancellationToken cancellationToken = default);
    }
}
