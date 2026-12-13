using Mapster;
using System.Linq.Expressions;
using multiple.datacenter.template.Domain;
using multiple.datacenter.template.Dto;
using multiple.datacenter.template.IService;
using multiple.datacenter.template.Repository;

namespace multiple.datacenter.template.Service
{
    /// <summary>
    /// 通用增删改查（CRUD）服务基类实现。
    /// 封装了标准的查询、分页、新增、修改与软删除流程，
    /// 子类可通过重写受保护的虚方法（钩子）扩展各自的查询条件、业务校验与字段赋值逻辑。
    /// </summary>
    /// <typeparam name="TEntity">领域实体类型</typeparam>
    /// <typeparam name="SearchTEntityDto">分页查询条件 DTO</typeparam>
    /// <typeparam name="ResultTEntityDto">对外返回结果 DTO</typeparam>
    /// <typeparam name="SaveTEntityDto">新增/修改入参 DTO</typeparam>
    public class BaseService<TEntity, SearchTEntityDto, ResultTEntityDto, SaveTEntityDto>
        : IBaseService<TEntity, SearchTEntityDto, ResultTEntityDto, SaveTEntityDto>
        where TEntity : EntityExtend, new()
        where SearchTEntityDto : PageSearchDto
        where ResultTEntityDto : EntityExtendDto, new()
    {
        /// <summary>
        /// 当前实体对应的泛型仓储（由子类或容器通过构造函数注入）
        /// </summary>
        protected readonly IBaseRepository<TEntity> _baseRepository;

        /// <summary>
        /// 初始化通用 CRUD 服务基类实例。
        /// </summary>
        /// <param name="baseRepository">当前实体对应的泛型仓储实例</param>
        public BaseService(IBaseRepository<TEntity> baseRepository)
        {
            _baseRepository = baseRepository;
        }

        /// <summary>
        /// 同步查询当前实体的全部未软删除记录，并映射为返回 DTO 集合。
        /// </summary>
        /// <returns>映射后的结果 DTO 集合</returns>
        public virtual IEnumerable<ResultTEntityDto> QueryList()
        {
            return _baseRepository.QueryList().Adapt<List<ResultTEntityDto>>();
        }

        /// <summary>
        /// 异步查询当前实体的全部未软删除记录，并映射为返回 DTO 列表。
        /// </summary>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>映射后的结果 DTO 列表</returns>
        public virtual async Task<List<ResultTEntityDto>> QueryListAsync(CancellationToken cancellationToken = default)
        {
            var list = await _baseRepository.QueryListAsync(cancellationToken: cancellationToken);
            return list.Adapt<List<ResultTEntityDto>>();
        }

        /// <summary>
        /// 异步分页查询实体列表，自动规范化分页参数并应用子类扩展的筛选与排序表达式。
        /// </summary>
        /// <param name="search">分页与筛选查询条件 DTO</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>包含分页数据与总记录数的分页结果 DTO</returns>
        public virtual async Task<PagedResultDto<ResultTEntityDto>> QueryPageAsync(
            SearchTEntityDto search,
            CancellationToken cancellationToken = default)
        {
            // 1. 分页参数边界兜底：页码最小为 1，单页条数默认 20 且上限限制为 200，防止全表拉取拖垮数据库
            var pageIndex = search.PageIndex < 1 ? 1 : search.PageIndex;
            var pageSize = search.PageSize < 1 ? 20 : Math.Min(search.PageSize, 200);

            // 2. 通过子类钩子构造动态筛选条件与排序字段表达式
            var predicate = BuildQueryExpression(search);
            var orderBy = BuildOrderByExpression();

            // 3. 调用泛型仓储执行数据库分页查询
            var (items, totalCount) = await _baseRepository.QueryPageAsync(
                pageIndex,
                pageSize,
                predicate,
                orderBy,
                IsOrderByAsc,
                cancellationToken);

            // 4. 将实体列表映射为对外返回 DTO 并封装分页元信息
            return new PagedResultDto<ResultTEntityDto>
            {
                Items = items.Adapt<List<ResultTEntityDto>>(),
                TotalCount = totalCount,
                PageIndex = pageIndex,
                PageSize = pageSize
            };
        }

        /// <summary>
        /// 根据主键 ID 异步查询单条未软删除记录。
        /// </summary>
        /// <param name="id">实体主键 ID</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>存在时返回结果 DTO，不存在时返回 <c>null</c></returns>
        public virtual async Task<ResultTEntityDto?> GetByIdAsync(
            long id,
            CancellationToken cancellationToken = default)
        {
            var entity = await _baseRepository.GetByIdAsync(id, cancellationToken);
            return entity is null ? null : entity.Adapt<ResultTEntityDto>();
        }

        /// <summary>
        /// 异步创建新记录：依次执行前置校验钩子、DTO 转实体映射钩子与仓储持久化。
        /// </summary>
        /// <param name="input">新增入参 DTO</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>创建成功后的结果 DTO</returns>
        public virtual async Task<ResultTEntityDto> CreateAsync(
            SaveTEntityDto input,
            CancellationToken cancellationToken = default)
        {
            // 1. 执行新增前置业务校验（如必填字段检查、唯一性防重）
            await ValidateCreateAsync(input);

            // 2. 将保存入参映射为待持久化的领域实体
            var entity = await MapToCreateEntityAsync(input);

            // 3. 持久化入库并返回映射后的结果 DTO
            await _baseRepository.InsertAsync(entity, cancellationToken);
            return entity.Adapt<ResultTEntityDto>();
        }

        /// <summary>
        /// 异步更新指定主键的记录：校验存在性后依次执行修改前校验、字段覆盖与仓储更新。
        /// </summary>
        /// <param name="id">待更新记录的主键 ID</param>
        /// <param name="input">修改入参 DTO</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>更新成功返回最新结果 DTO；目标记录不存在或未受影响时返回 <c>null</c></returns>
        public virtual async Task<ResultTEntityDto?> UpdateAsync(
            long id,
            SaveTEntityDto input,
            CancellationToken cancellationToken = default)
        {
            // 1. 查询现有记录，不存在则直接返回 null
            var existing = await _baseRepository.GetByIdAsync(id, cancellationToken);
            if (existing is null)
            {
                return null;
            }

            // 2. 执行修改前置业务校验，并将允许修改的字段应用到现有实体
            await ValidateUpdateAsync(id, input, existing);
            await ApplyUpdateAsync(input, existing);

            // 3. 提交更新到数据库并返回更新后的结果 DTO
            var updated = await _baseRepository.UpdateAsync(existing, cancellationToken);
            return updated ? existing.Adapt<ResultTEntityDto>() : null;
        }

        /// <summary>
        /// 根据主键 ID 异步软删除单条记录。
        /// </summary>
        /// <param name="id">待删除记录的主键 ID</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>软删除成功返回 <c>true</c>，否则返回 <c>false</c></returns>
        public virtual Task<bool> DeleteAsync(long id, CancellationToken cancellationToken = default)
        {
            return _baseRepository.SoftDeleteAsync(id, cancellationToken: cancellationToken);
        }

        /// <summary>
        /// 根据主键 ID 集合异步批量软删除记录。
        /// </summary>
        /// <param name="ids">待删除记录的主键 ID 集合</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>实际软删除的记录数</returns>
        public virtual Task<int> DeleteBatchAsync(
            IEnumerable<long> ids,
            CancellationToken cancellationToken = default)
        {
            return _baseRepository.SoftDeleteRangeAsync(ids, cancellationToken: cancellationToken);
        }

        #region 子类可扩展的钩子方法

        /// <summary>
        /// 分页查询是否按升序排序（默认 false，即按排序字段降序）
        /// </summary>
        protected virtual bool IsOrderByAsc => false;

        /// <summary>
        /// 构造分页查询的筛选条件表达式；返回 <c>null</c> 表示不附加额外筛选条件。
        /// </summary>
        /// <param name="search">查询条件 DTO</param>
        /// <returns>实体筛选条件表达式，无需筛选时返回 <c>null</c></returns>
        protected virtual Expression<Func<TEntity, bool>>? BuildQueryExpression(SearchTEntityDto search)
        {
            return null;
        }

        /// <summary>
        /// 构造分页查询的排序字段表达式（默认按创建时间 <see cref="EntityExtend.CreateTime"/> 排序）。
        /// </summary>
        /// <returns>排序字段选择器表达式</returns>
        protected virtual Expression<Func<TEntity, object>>? BuildOrderByExpression()
        {
            return entity => entity.CreateTime;
        }

        /// <summary>
        /// 新增前的业务校验钩子（例如必填校验、唯一性校验）；校验不通过时抛出异常。
        /// </summary>
        /// <param name="input">新增入参 DTO</param>
        /// <returns>表示异步校验完成的任务</returns>
        protected virtual Task ValidateCreateAsync(SaveTEntityDto input)
        {
            return Task.CompletedTask;
        }

        /// <summary>
        /// 将新增入参 DTO 映射为待入库的实体对象（默认使用 Mapster 自动映射）。
        /// </summary>
        /// <param name="input">新增入参 DTO</param>
        /// <returns>映射生成的领域实体对象</returns>
        protected virtual Task<TEntity> MapToCreateEntityAsync(SaveTEntityDto input)
        {
            return Task.FromResult(input.Adapt<TEntity>());
        }

        /// <summary>
        /// 修改前的业务校验钩子（例如唯一性防重、状态检查）；校验不通过时抛出异常。
        /// </summary>
        /// <param name="id">主键 ID</param>
        /// <param name="input">修改入参 DTO</param>
        /// <param name="existing">数据库中现有的实体</param>
        /// <returns>表示异步校验完成的任务</returns>
        protected virtual Task ValidateUpdateAsync(long id, SaveTEntityDto input, TEntity existing)
        {
            return Task.CompletedTask;
        }

        /// <summary>
        /// 将修改入参 DTO 的字段应用到现有实体上（默认使用 Mapster 覆盖非主审计字段）。
        /// </summary>
        /// <param name="input">修改入参 DTO</param>
        /// <param name="existing">数据库中现有的实体</param>
        /// <returns>表示异步赋值完成的任务</returns>
        protected virtual Task ApplyUpdateAsync(SaveTEntityDto input, TEntity existing)
        {
            // 先暂存不可被入参 DTO 篡改的主键、创建审计与软删除状态字段
            var id = existing.Id;
            var createBy = existing.CreateBy;
            var createTime = existing.CreateTime;
            var isDeleted = existing.IsDeleted;

            // 使用 Mapster 将入参属性批量覆盖到现有实体
            input.Adapt(existing);

            // 恢复被保护的核心元数据字段，防止越权覆盖或意外清空
            existing.Id = id;
            existing.CreateBy = createBy;
            existing.CreateTime = createTime;
            existing.IsDeleted = isDeleted;

            return Task.CompletedTask;
        }

        #endregion
    }
}
