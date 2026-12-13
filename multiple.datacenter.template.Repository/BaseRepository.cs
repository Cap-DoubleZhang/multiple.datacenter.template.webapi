using SqlSugar;
using System.Linq.Expressions;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Core;
using multiple.datacenter.template.Domain;

namespace multiple.datacenter.template.Repository
{
    /// <summary>
    /// 泛型仓储基类。
    /// 自动根据实体类型路由数据库：
    /// - <c>Domain/SystemEntities</c> 下的系统实体固定访问数据中心数据库；
    /// - 其他业务实体访问当前请求对应的账套（租户）数据库。
    /// 同时自动填充当前操作人（<c>CreateBy</c> / <c>UpdateBy</c>）及时间审计字段。
    /// </summary>
    /// <typeparam name="TEntity">继承自 <see cref="EntityExtend"/> 且具备无参构造函数的领域实体类型。</typeparam>
    public class BaseRepository<TEntity> : IBaseRepository<TEntity> where TEntity : EntityExtend, new()
    {
        /// <summary>
        /// 当前实体对应的数据库连接（数据中心库或当前账套库）。
        /// </summary>
        protected ISqlSugarClient Db { get; }

        /// <summary>
        /// 数据中心数据库连接，供业务仓储在需要跨库读取系统数据时使用。
        /// </summary>
        protected ISqlSugarClient DataCenterDb { get; }

        /// <summary>
        /// 当前请求操作人上下文（可选注入，用于自动回填审计字段）。
        /// </summary>
        protected ICurrentUser? CurrentUser { get; }

        /// <summary>
        /// 初始化 <see cref="BaseRepository{TEntity}"/> 实例，并根据实体所属数据库完成连接路由。
        /// </summary>
        /// <param name="db">当前请求作用域内的 SqlSugar 客户端实例（默认指向当前账套/租户库）。</param>
        /// <param name="currentUser">当前请求的操作人上下文，可选；在后台任务或匿名上下文中可为 <c>null</c>。</param>
        public BaseRepository(ISqlSugarClient db, ICurrentUser? currentUser = null)
        {
            CurrentUser = currentUser;
            // 始终解析并保留数据中心库连接，方便系统实体路由及业务仓储跨库查询
            DataCenterDb = db.GetDataCenterDb();
            // 根据实体类型判定归属：系统实体固定路由至数据中心库，业务实体沿用当前租户连接
            Db = SqlSugarSetup.IsDataCenterEntity(typeof(TEntity))
                ? DataCenterDb
                : db;
        }

        /// <summary>
        /// 同步获取全部未软删除的数据列表（不分页）。
        /// </summary>
        /// <returns>未软删除的实体序列。</returns>
        public IEnumerable<TEntity> QueryList()
        {
            return Db.Queryable<TEntity>()
                .Where(entity => !entity.IsDeleted)
                .ToList();
        }

        /// <summary>
        /// 异步获取未软删除的数据列表（不分页，按创建时间倒序排列）。
        /// </summary>
        /// <param name="predicate">可选的附加过滤条件表达式；为 <c>null</c> 时查询全部未删除记录。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>符合条件的实体列表。</returns>
        public Task<List<TEntity>> QueryListAsync(
            Expression<Func<TEntity, bool>>? predicate = null,
            CancellationToken cancellationToken = default)
        {
            // 基础查询始终过滤已软删除的记录
            var query = Db.Queryable<TEntity>()
                .Where(entity => !entity.IsDeleted);

            // 若调用方传入业务筛选条件，则追加至查询树
            if (predicate is not null)
            {
                query = query.Where(predicate);
            }

            // 默认按创建时间倒序返回最新数据
            return query.OrderByDescending(entity => entity.CreateTime).ToListAsync(cancellationToken);
        }

        /// <summary>
        /// 根据主键异步查询单条未软删除的记录。
        /// </summary>
        /// <param name="id">实体主键 ID。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>匹配的实体对象；若不存在或已软删除则返回 <c>null</c>。</returns>
        public Task<TEntity?> GetByIdAsync(long id, CancellationToken cancellationToken = default)
        {
            return Db.Queryable<TEntity>()
                .Where(entity => !entity.IsDeleted && entity.Id == id)
                .FirstAsync(cancellationToken)!;
        }

        /// <summary>
        /// 根据指定条件异步查询第一条未软删除的记录。
        /// </summary>
        /// <param name="predicate">查询过滤条件表达式。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>满足条件的首条实体记录；若无匹配记录则返回 <c>null</c>。</returns>
        public Task<TEntity?> GetFirstAsync(
            Expression<Func<TEntity, bool>> predicate,
            CancellationToken cancellationToken = default)
        {
            return Db.Queryable<TEntity>()
                .Where(entity => !entity.IsDeleted)
                .Where(predicate)
                .FirstAsync(cancellationToken)!;
        }

        /// <summary>
        /// 异步执行分页查询（默认过滤软删除记录，并对页码与页大小做安全边界裁剪）。
        /// </summary>
        /// <param name="pageIndex">页码（从 1 开始，小于 1 时自动修正为 1）。</param>
        /// <param name="pageSize">每页条数（小于 1 时默认 20，最大上限为 200）。</param>
        /// <param name="predicate">可选的附加过滤条件表达式。</param>
        /// <param name="orderBy">可选的排序字段表达式；为空时默认按创建时间倒序。</param>
        /// <param name="isAsc">是否升序排列；<c>true</c> 为升序，<c>false</c> 为降序。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>包含当前页记录集合（<c>Items</c>）及总记录数（<c>TotalCount</c>）的元组。</returns>
        public async Task<(List<TEntity> Items, int TotalCount)> QueryPageAsync(
            int pageIndex,
            int pageSize,
            Expression<Func<TEntity, bool>>? predicate = null,
            Expression<Func<TEntity, object>>? orderBy = null,
            bool isAsc = false,
            CancellationToken cancellationToken = default)
        {
            // 进入分页查询前优先响应取消请求，避免无谓的数据库开销
            cancellationToken.ThrowIfCancellationRequested();

            // 规范化分页参数，防止非法页码或超大页容量拖垮数据库
            pageIndex = pageIndex < 1 ? 1 : pageIndex;
            pageSize = pageSize < 1 ? 20 : Math.Min(pageSize, 200);

            // 构造基础未删除查询并按需附加筛选条件
            var query = Db.Queryable<TEntity>()
                .Where(entity => !entity.IsDeleted);

            if (predicate is not null)
            {
                query = query.Where(predicate);
            }

            // 应用自定义排序规则；未指定排序字段时默认按创建时间倒序
            if (orderBy is not null)
            {
                query = isAsc ? query.OrderBy(orderBy) : query.OrderByDescending(orderBy);
            }
            else
            {
                query = query.OrderByDescending(entity => entity.CreateTime);
            }

            // 执行分页查询并同时获取满足条件的总记录数
            RefAsync<int> totalCount = 0;
            var items = await query.ToPageListAsync(pageIndex, pageSize, totalCount, cancellationToken);
            return (items, totalCount.Value);
        }

        /// <summary>
        /// 异步判断满足指定条件的未软删除记录是否存在。
        /// </summary>
        /// <param name="predicate">判断条件表达式。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>存在至少一条匹配记录返回 <c>true</c>，否则返回 <c>false</c>。</returns>
        public Task<bool> AnyAsync(
            Expression<Func<TEntity, bool>> predicate,
            CancellationToken cancellationToken = default)
        {
            return Db.Queryable<TEntity>()
                .Where(entity => !entity.IsDeleted)
                .Where(predicate)
                .AnyAsync(cancellationToken);
        }

        /// <summary>
        /// 异步新增实体记录（自动补齐雪花主键、未删除标记、创建人与创建时间）。
        /// </summary>
        /// <param name="entity">待新增的实体对象。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>持久化后的实体主键 ID。</returns>
        public async Task<long> InsertAsync(TEntity entity, CancellationToken cancellationToken = default)
        {
            // 未显式指定有效主键时自动生成分布式雪花 ID
            if (entity.Id <= 0)
            {
                entity.Id = SnowFlakeSingle.Instance.NextId();
            }

            // 统一初始化软删除状态与创建审计字段（保留调用方显式指定值）
            entity.IsDeleted = false;
            entity.CreateBy ??= CurrentUser?.UserId;
            if (entity.CreateTime == default)
            {
                entity.CreateTime = DateTime.Now;
            }

            await Db.Insertable(entity).ExecuteCommandAsync(cancellationToken);
            return entity.Id;
        }

        /// <summary>
        /// 异步更新实体记录（自动回填修改审计字段，忽略创建字段与软删除标记，且仅更新未删除记录）。
        /// </summary>
        /// <param name="entity">包含待更新内容的实体对象。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>受影响行数大于 0 返回 <c>true</c>，否则返回 <c>false</c>。</returns>
        public async Task<bool> UpdateAsync(TEntity entity, CancellationToken cancellationToken = default)
        {
            // 填充修改人与修改时间审计字段
            entity.UpdateBy ??= CurrentUser?.UserId;
            entity.UpdateTime = DateTime.Now;

            // 忽略创建审计字段和软删除标记，防止常规更新误覆盖历史审计数据或软删除状态
            var rows = await Db.Updateable(entity)
                .IgnoreColumns(e => new { e.CreateBy, e.CreateTime, e.IsDeleted })
                .Where(e => e.Id == entity.Id && !e.IsDeleted)
                .ExecuteCommandAsync(cancellationToken);
            return rows > 0;
        }

        /// <summary>
        /// 异步软删除指定主键的单条记录。
        /// </summary>
        /// <param name="id">待软删除的实体主键 ID。</param>
        /// <param name="updateBy">操作人 ID；为 <c>null</c> 时自动取当前登录用户 ID。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>成功标记为软删除返回 <c>true</c>；记录不存在或已删除返回 <c>false</c>。</returns>
        public async Task<bool> SoftDeleteAsync(
            long id,
            long? updateBy = null,
            CancellationToken cancellationToken = default)
        {
            // 优先使用显式传入的操作人 ID，否则回退至当前请求登录用户
            var operatorId = updateBy ?? CurrentUser?.UserId;
            var rows = await Db.Updateable<TEntity>()
                .SetColumns(e => new TEntity
                {
                    IsDeleted = true,
                    UpdateBy = operatorId,
                    UpdateTime = DateTime.Now
                })
                .Where(e => e.Id == id && !e.IsDeleted)
                .ExecuteCommandAsync(cancellationToken);
            return rows > 0;
        }

        /// <summary>
        /// 异步批量软删除指定主键集合对应的未删除记录。
        /// </summary>
        /// <param name="ids">待软删除的主键 ID 集合。</param>
        /// <param name="updateBy">操作人 ID；为 <c>null</c> 时自动取当前登录用户 ID。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>实际受影响的记录条数；若主键集合为空则直接返回 0。</returns>
        public async Task<int> SoftDeleteRangeAsync(
            IEnumerable<long> ids,
            long? updateBy = null,
            CancellationToken cancellationToken = default)
        {
            // 去重并短路空集合，避免生成无效的 IN () SQL 语句
            var idList = ids.Distinct().ToList();
            if (idList.Count == 0)
            {
                return 0;
            }

            // 批量标记软删除并记录统一的修改人与修改时间
            var operatorId = updateBy ?? CurrentUser?.UserId;
            return await Db.Updateable<TEntity>()
                .SetColumns(e => new TEntity
                {
                    IsDeleted = true,
                    UpdateBy = operatorId,
                    UpdateTime = DateTime.Now
                })
                .Where(e => idList.Contains(e.Id) && !e.IsDeleted)
                .ExecuteCommandAsync(cancellationToken);
        }
    }
}
