namespace multiple.datacenter.template.Core.UnitOfWork
{
    /// <summary>
    /// 工作单元（事务管理）抽象，支持数据中心库与当前账套库的事务编排，并安全兼容嵌套事务调用。
    /// </summary>
    /// <remarks>
    /// 同一连接上的嵌套调用会复用最外层物理事务：仅最外层负责提交或回滚，
    /// 从而允许多个服务或仓储方法在各自声明事务边界的同时协同组成一个原子业务单元。
    /// </remarks>
    public interface IUnitOfWork
    {
        /// <summary>
        /// 在数据中心数据库事务中执行异步操作（无返回值）。
        /// </summary>
        /// <param name="action">需要在数据中心库事务内执行的异步委托。</param>
        /// <param name="cancellationToken">异步取消令牌（进入事务前校验取消状态）。</param>
        /// <returns>表示事务内异步操作完成的任务。</returns>
        Task ExecuteInDataCenterTransactionAsync(
            Func<Task> action,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 在数据中心数据库事务中执行异步操作（带返回值）。
        /// </summary>
        /// <typeparam name="TResult">异步委托执行结果的类型。</typeparam>
        /// <param name="action">需要在数据中心库事务内执行的带返回值异步委托。</param>
        /// <param name="cancellationToken">异步取消令牌（进入事务前校验取消状态）。</param>
        /// <returns>事务成功提交后返回异步委托的计算结果。</returns>
        Task<TResult> ExecuteInDataCenterTransactionAsync<TResult>(
            Func<Task<TResult>> action,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 在当前默认数据库（当前账套库或未指定账套时的数据中心库）事务中执行异步操作（无返回值）。
        /// </summary>
        /// <param name="action">需要在当前默认库事务内执行的异步委托。</param>
        /// <param name="cancellationToken">异步取消令牌（进入事务前校验取消状态）。</param>
        /// <returns>表示事务内异步操作完成的任务。</returns>
        Task ExecuteInTransactionAsync(
            Func<Task> action,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 在当前默认数据库事务中执行异步操作（带返回值）。
        /// </summary>
        /// <typeparam name="TResult">异步委托执行结果的类型。</typeparam>
        /// <param name="action">需要在当前默认库事务内执行的带返回值异步委托。</param>
        /// <param name="cancellationToken">异步取消令牌（进入事务前校验取消状态）。</param>
        /// <returns>事务成功提交后返回异步委托的计算结果。</returns>
        Task<TResult> ExecuteInTransactionAsync<TResult>(
            Func<Task<TResult>> action,
            CancellationToken cancellationToken = default);
    }
}
