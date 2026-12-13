using SqlSugar;

namespace multiple.datacenter.template.Core.UnitOfWork
{
    /// <summary>
    /// 基于 Scoped <see cref="ISqlSugarClient"/> 的工作单元实现。
    /// 通过按连接维度维护事务深度计数器，支持 Service 与 Repository 之间的安全嵌套调用，
    /// 仅由最外层事务执行提交或回滚，避免内层提前提交或重复开启事务报错。
    /// </summary>
    public sealed class SqlSugarUnitOfWork : IUnitOfWork
    {
        /// <summary>
        /// 当前请求作用域内的 SqlSugar 多库客户端。
        /// </summary>
        private readonly ISqlSugarClient _sqlSugarClient;

        /// <summary>
        /// 按数据库连接标识（ConfigId，忽略大小写）记录当前活跃事务的嵌套深度。
        /// 同一请求内不同连接（如账套库与数据中心库）的事务深度彼此独立互不干扰。
        /// </summary>
        private readonly Dictionary<string, int> _transactionDepths = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// 初始化基于 SqlSugar 的工作单元实例。
        /// </summary>
        /// <param name="sqlSugarClient">当前请求作用域内的 <see cref="ISqlSugarClient"/>。</param>
        public SqlSugarUnitOfWork(ISqlSugarClient sqlSugarClient)
        {
            _sqlSugarClient = sqlSugarClient;
        }

        /// <inheritdoc />
        public Task ExecuteInDataCenterTransactionAsync(
            Func<Task> action,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(action);

            // 将无返回值委托包装为固定返回 true 的泛型委托，复用核心事务调度逻辑
            return ExecuteCoreAsync(
                SqlSugarSetup.DataCenterConfigId,
                _sqlSugarClient.GetDataCenterDb(),
                async () =>
                {
                    await action();
                    return true;
                },
                cancellationToken);
        }

        /// <inheritdoc />
        public Task<TResult> ExecuteInDataCenterTransactionAsync<TResult>(
            Func<Task<TResult>> action,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(action);

            // 显式切换到数据中心数据库连接，并以固定 DataCenterConfigId 作为深度计数键
            return ExecuteCoreAsync(
                SqlSugarSetup.DataCenterConfigId,
                _sqlSugarClient.GetDataCenterDb(),
                action,
                cancellationToken);
        }

        /// <inheritdoc />
        public Task ExecuteInTransactionAsync(
            Func<Task> action,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(action);

            // 以当前默认连接的 ConfigId 作为事务深度键，与数据中心事务隔离（若未指定账套则同为 DataCenterConfigId，自动共享深度）
            var key = _sqlSugarClient.CurrentConnectionConfig?.ConfigId?.ToString() ?? "__default__";
            return ExecuteCoreAsync(
                key,
                _sqlSugarClient,
                async () =>
                {
                    await action();
                    return true;
                },
                cancellationToken);
        }

        /// <inheritdoc />
        public Task<TResult> ExecuteInTransactionAsync<TResult>(
            Func<Task<TResult>> action,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(action);

            // 以当前默认连接的 ConfigId 作为事务深度键，在当前默认库（账套库或回退的数据中心库）上执行事务
            var key = _sqlSugarClient.CurrentConnectionConfig?.ConfigId?.ToString() ?? "__default__";
            return ExecuteCoreAsync(key, _sqlSugarClient, action, cancellationToken);
        }

        /// <summary>
        /// 工作单元核心事务执行引擎：按连接键维护嵌套深度，并在最外层统一控制事务开启、提交与回滚。
        /// </summary>
        /// <typeparam name="TResult">业务委托返回的结果类型。</typeparam>
        /// <param name="connectionKey">目标数据库连接唯一键（用于区分多库并发或嵌套调用时的事务深度）。</param>
        /// <param name="db">实际承载事务的目标 <see cref="ISqlSugarClient"/> 连接。</param>
        /// <param name="action">需要在事务保护下执行的异步业务逻辑委托。</param>
        /// <param name="cancellationToken">异步取消令牌。</param>
        /// <returns>业务委托成功完成后的返回值。</returns>
        private async Task<TResult> ExecuteCoreAsync<TResult>(
            string connectionKey,
            ISqlSugarClient db,
            Func<Task<TResult>> action,
            CancellationToken cancellationToken)
        {
            // 进入事务前先响应取消信号，避免对已取消的请求开启无意义的数据库事务
            cancellationToken.ThrowIfCancellationRequested();

            // 递增当前连接的事务嵌套深度：深度由 0 -> 1 表示最外层事务，负责物理 Begin/Commit/Rollback
            _transactionDepths.TryGetValue(connectionKey, out var currentDepth);
            var isOuterTransaction = currentDepth == 0;
            _transactionDepths[connectionKey] = currentDepth + 1;

            if (isOuterTransaction)
            {
                await db.Ado.BeginTranAsync();
            }

            try
            {
                // 执行业务操作；内层嵌套调用不提前提交，等待所有外层逻辑均无异常后再统一提交
                var result = await action();

                if (isOuterTransaction)
                {
                    await db.Ado.CommitTranAsync();
                }

                return result;
            }
            catch
            {
                // 仅在最外层捕获异常时回滚物理事务；内层异常直接向上冒泡触发外层回滚
                if (isOuterTransaction)
                {
                    try
                    {
                        await db.Ado.RollbackTranAsync();
                    }
                    catch
                    {
                        // 保留原始业务异常，避免被回滚次生异常覆盖
                    }
                }

                throw;
            }
            finally
            {
                // 无论提交或回滚均严格递减深度计数，归零时移除字典键以保持连接状态清洁
                var remaining = _transactionDepths[connectionKey] - 1;
                if (remaining <= 0)
                {
                    _transactionDepths.Remove(connectionKey);
                }
                else
                {
                    _transactionDepths[connectionKey] = remaining;
                }
            }
        }
    }
}
