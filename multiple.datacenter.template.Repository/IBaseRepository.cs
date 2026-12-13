using System.Linq.Expressions;
using multiple.datacenter.template.Domain;

namespace multiple.datacenter.template.Repository
{
    /// <summary>
    /// 泛型仓储基类接口，定义实体的通用查询、分页、新增、更新及软删除契约。
    /// </summary>
    /// <typeparam name="TEntity">继承自 <see cref="EntityExtend"/> 的领域实体类型。</typeparam>
    public interface IBaseRepository<TEntity> where TEntity : EntityExtend
    {
        /// <summary>
        /// 同步获取全部未软删除的数据列表（不分页）。
        /// </summary>
        /// <returns>未软删除的实体序列。</returns>
        IEnumerable<TEntity> QueryList();

        /// <summary>
        /// 异步获取未软删除的数据列表（不分页，按创建时间倒序排列）。
        /// </summary>
        /// <param name="predicate">可选的附加过滤条件表达式；为 <c>null</c> 时查询全部未删除记录。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>符合条件的实体列表。</returns>
        Task<List<TEntity>> QueryListAsync(
            Expression<Func<TEntity, bool>>? predicate = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 根据主键异步查询单条未软删除的记录。
        /// </summary>
        /// <param name="id">实体主键 ID。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>匹配的实体对象；若不存在或已软删除则返回 <c>null</c>。</returns>
        Task<TEntity?> GetByIdAsync(long id, CancellationToken cancellationToken = default);

        /// <summary>
        /// 根据指定条件异步查询第一条未软删除的记录。
        /// </summary>
        /// <param name="predicate">查询过滤条件表达式。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>满足条件的首条实体记录；若无匹配记录则返回 <c>null</c>。</returns>
        Task<TEntity?> GetFirstAsync(
            Expression<Func<TEntity, bool>> predicate,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 异步执行分页查询（默认过滤软删除记录）。
        /// </summary>
        /// <param name="pageIndex">页码（从 1 开始，小于 1 时按 1 处理）。</param>
        /// <param name="pageSize">每页条数（小于 1 时默认 20，最大限制为 200）。</param>
        /// <param name="predicate">可选的附加过滤条件表达式。</param>
        /// <param name="orderBy">可选的排序字段表达式；为 <c>null</c> 时默认按创建时间倒序排列。</param>
        /// <param name="isAsc">是否升序排列；<c>true</c> 表示升序，<c>false</c> 表示降序。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>包含当前页数据集合（<c>Items</c>）及总记录数（<c>TotalCount</c>）的元组。</returns>
        Task<(List<TEntity> Items, int TotalCount)> QueryPageAsync(
            int pageIndex,
            int pageSize,
            Expression<Func<TEntity, bool>>? predicate = null,
            Expression<Func<TEntity, object>>? orderBy = null,
            bool isAsc = false,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 异步判断满足指定条件的未软删除记录是否存在。
        /// </summary>
        /// <param name="predicate">判断条件表达式。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>存在至少一条匹配记录返回 <c>true</c>，否则返回 <c>false</c>。</returns>
        Task<bool> AnyAsync(
            Expression<Func<TEntity, bool>> predicate,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 异步新增实体记录（自动生成雪花 ID 并填充创建人、创建时间与未删除标记）。
        /// </summary>
        /// <param name="entity">待新增的实体对象。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>新增实体的主键 ID。</returns>
        Task<long> InsertAsync(TEntity entity, CancellationToken cancellationToken = default);

        /// <summary>
        /// 异步更新实体记录（自动写入修改人与修改时间，并忽略创建审计字段与软删除标记）。
        /// </summary>
        /// <param name="entity">包含最新字段值的实体对象。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>更新成功（受影响行数大于 0）返回 <c>true</c>，否则返回 <c>false</c>。</returns>
        Task<bool> UpdateAsync(TEntity entity, CancellationToken cancellationToken = default);

        /// <summary>
        /// 异步软删除指定主键的单条记录。
        /// </summary>
        /// <param name="id">待软删除的主键 ID。</param>
        /// <param name="updateBy">操作人 ID；为空时自动回退为当前登录用户 ID。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>删除成功（受影响行数大于 0）返回 <c>true</c>，否则返回 <c>false</c>。</returns>
        Task<bool> SoftDeleteAsync(
            long id,
            long? updateBy = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 异步批量软删除指定主键集合对应的记录。
        /// </summary>
        /// <param name="ids">待软删除的主键 ID 集合。</param>
        /// <param name="updateBy">操作人 ID；为空时自动回退为当前登录用户 ID。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>实际被软删除的记录行数。</returns>
        Task<int> SoftDeleteRangeAsync(
            IEnumerable<long> ids,
            long? updateBy = null,
            CancellationToken cancellationToken = default);
    }
}
