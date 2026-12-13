using Castle.DynamicProxy;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.Reflection;

namespace multiple.datacenter.template.ServiceExtensions
{
    /// <summary>
    /// 服务层 AOP 拦截器：统一记录方法执行耗时、慢调用告警及异常日志，且保证异步方法异常完整向上传播。
    /// </summary>
    /// <remarks>
    /// 基于 Castle DynamicProxy 的 <see cref="IInterceptor"/> 实现，通过 Autofac 接口代理挂载到应用服务层。
    /// 对返回 <see cref="Task"/> 与 <see cref="Task{TResult}"/> 的异步方法采用任务包装机制，确保耗时统计与异常捕获发生在异步操作真正结束之后。
    /// </remarks>
    public sealed class ServiceAOP : IInterceptor
    {
        /// <summary>
        /// 慢调用告警阈值（单位：毫秒）；方法耗时达到或超过该值时记录 Warning 日志。
        /// </summary>
        private const long SlowExecutionThresholdMs = 500;

        /// <summary>
        /// 日志记录器实例，用于输出服务调用调试、慢调用告警及异常错误日志。
        /// </summary>
        private readonly ILogger<ServiceAOP> _logger;

        /// <summary>
        /// 初始化服务层 AOP 拦截器。
        /// </summary>
        /// <param name="logger">日志记录器。</param>
        public ServiceAOP(ILogger<ServiceAOP> logger)
        {
            _logger = logger;
        }

        /// <summary>
        /// 拦截服务接口方法调用（兼容同步方法、<see cref="Task"/> 与 <see cref="Task{TResult}"/>）。
        /// </summary>
        /// <param name="invocation">Castle DynamicProxy 提供的当前方法调用上下文。</param>
        public void Intercept(IInvocation invocation)
        {
            // 启动计时器并拼接 "类型名.方法名" 作为结构化日志标识
            var stopwatch = Stopwatch.StartNew();
            var methodName = $"{invocation.TargetType?.Name ?? invocation.Method.DeclaringType?.Name}.{invocation.Method.Name}";

            try
            {
                // 执行被代理的目标服务方法
                invocation.Proceed();

                // 针对异步方法替换返回值为包装后的 Task，待真实异步任务完成后再停止计时并记录结果
                if (IsAsyncMethod(invocation.Method))
                {
                    if (invocation.Method.ReturnType == typeof(Task))
                    {
                        // 无返回值异步方法（Task）
                        if (invocation.ReturnValue is Task task)
                        {
                            invocation.ReturnValue = InternalAsyncHelper.AwaitTaskWithPostActionAndFinally(
                                task,
                                () => LogSuccess(methodName, stopwatch),
                                ex => LogFailure(methodName, stopwatch, ex));
                        }
                    }
                    else if (invocation.ReturnValue is not null)
                    {
                        // 带返回值异步方法（Task<T>）：通过反射动态构造泛型等待包装器
                        invocation.ReturnValue = InternalAsyncHelper.CallAwaitTaskWithPostActionAndFinallyAndGetResult(
                            invocation.Method.ReturnType.GenericTypeArguments[0],
                            invocation.ReturnValue,
                            () => LogSuccess(methodName, stopwatch),
                            ex => LogFailure(methodName, stopwatch, ex));
                    }
                }
                else
                {
                    // 同步方法在 Proceed 返回时即代表执行成功，直接记录耗时日志
                    LogSuccess(methodName, stopwatch);
                }
            }
            catch (Exception ex)
            {
                // 捕获同步执行阶段或异步方法启动前立即抛出的异常，记录错误日志后原样重抛
                LogFailure(methodName, stopwatch, ex);
                throw;
            }
        }

        /// <summary>
        /// 记录服务方法成功执行的耗时日志；超过慢调用阈值时升级为警告级别。
        /// </summary>
        /// <param name="methodName">被拦截方法的完整标识（类型名.方法名）。</param>
        /// <param name="stopwatch">本次调用的耗时计时器。</param>
        private void LogSuccess(string methodName, Stopwatch stopwatch)
        {
            stopwatch.Stop();
            var elapsedMs = stopwatch.ElapsedMilliseconds;

            // 区分慢调用告警与正常调用调试日志，便于线上排查性能瓶颈
            if (elapsedMs >= SlowExecutionThresholdMs)
            {
                _logger.LogWarning(
                    "Service method {MethodName} completed slowly in {ElapsedMs}ms.",
                    methodName,
                    elapsedMs);
            }
            else
            {
                _logger.LogDebug(
                    "Service method {MethodName} completed in {ElapsedMs}ms.",
                    methodName,
                    elapsedMs);
            }
        }

        /// <summary>
        /// 记录服务方法执行失败时的异常堆栈与耗时日志。
        /// </summary>
        /// <param name="methodName">被拦截方法的完整标识（类型名.方法名）。</param>
        /// <param name="stopwatch">本次调用的耗时计时器。</param>
        /// <param name="ex">执行过程中捕获到的异常对象；为 <see langword="null"/> 时忽略。</param>
        private void LogFailure(string methodName, Stopwatch stopwatch, Exception? ex)
        {
            // 仅在确实发生异常时记录错误日志（async finally 正常结束时 ex 为 null）
            if (ex is null)
            {
                return;
            }

            stopwatch.Stop();
            _logger.LogError(
                ex,
                "Service method {MethodName} failed after {ElapsedMs}ms.",
                methodName,
                stopwatch.ElapsedMilliseconds);
        }

        /// <summary>
        /// 判断目标方法是否为基于 <see cref="Task"/> 或 <see cref="Task{TResult}"/> 的异步方法。
        /// </summary>
        /// <param name="method">待检测的方法元数据。</param>
        /// <returns>若返回类型为 <see cref="Task"/> 或泛型 <see cref="Task{TResult}"/> 则返回 <see langword="true"/>，否则返回 <see langword="false"/>。</returns>
        public static bool IsAsyncMethod(MethodInfo method)
        {
            return method.ReturnType == typeof(Task) ||
                   (method.ReturnType.IsGenericType &&
                    method.ReturnType.GetGenericTypeDefinition() == typeof(Task<>));
        }
    }

    /// <summary>
    /// 异步拦截辅助类：用于包装 <see cref="Task"/> 与泛型 <see cref="Task{TResult}"/>，
    /// 在异步任务真正结束时触发成功回调或异常收尾回调，同时保留原始异常传播链。
    /// </summary>
    internal static class InternalAsyncHelper
    {
        /// <summary>
        /// 缓存 <see cref="AwaitTaskWithPostActionAndFinallyAndGetResult{T}"/> 的泛型方法定义，减少每次异步拦截的反射查找开销。
        /// </summary>
        private static readonly MethodInfo GenericAwaitMethod = typeof(InternalAsyncHelper)
            .GetMethod(
                nameof(AwaitTaskWithPostActionAndFinallyAndGetResult),
                BindingFlags.Public | BindingFlags.Static)
            ?? throw new MissingMethodException(
                nameof(InternalAsyncHelper),
                nameof(AwaitTaskWithPostActionAndFinallyAndGetResult));

        /// <summary>
        /// 包装无返回值的异步任务，在成功完成时执行 <paramref name="postAction"/>，在退出前始终执行 <paramref name="finalAction"/>。
        /// </summary>
        /// <param name="actualReturnValue">被代理方法返回的原始 <see cref="Task"/>。</param>
        /// <param name="postAction">异步任务成功完成后的回调。</param>
        /// <param name="finalAction">无论成功或失败均会执行的收尾回调（成功时入参为 <see langword="null"/>，失败时为捕获到的异常）。</param>
        /// <returns>附加了拦截回调的新异步任务。</returns>
        public static async Task AwaitTaskWithPostActionAndFinally(
            Task actualReturnValue,
            Action postAction,
            Action<Exception?> finalAction)
        {
            Exception? exception = null;

            try
            {
                // 等待原任务完成（无需捕获同步上下文）并执行成功日志回调
                await actualReturnValue.ConfigureAwait(false);
                postAction();
            }
            catch (Exception ex)
            {
                // 记录异常引用供 finally 回调使用，并原样重抛以保持原始调用栈
                exception = ex;
                throw;
            }
            finally
            {
                finalAction(exception);
            }
        }

        /// <summary>
        /// 包装带返回值的泛型异步任务，在成功完成时执行 <paramref name="postAction"/> 并返回结果，在退出前始终执行 <paramref name="finalAction"/>。
        /// </summary>
        /// <typeparam name="T">异步任务的返回值类型。</typeparam>
        /// <param name="actualReturnValue">被代理方法返回的原始 <see cref="Task{TResult}"/>。</param>
        /// <param name="postAction">异步任务成功完成后的回调。</param>
        /// <param name="finalAction">无论成功或失败均会执行的收尾回调（成功时入参为 <see langword="null"/>，失败时为捕获到的异常）。</param>
        /// <returns>附加了拦截回调的新泛型异步任务。</returns>
        public static async Task<T> AwaitTaskWithPostActionAndFinallyAndGetResult<T>(
            Task<T> actualReturnValue,
            Action postAction,
            Action<Exception?> finalAction)
        {
            Exception? exception = null;

            try
            {
                // 等待原泛型任务返回结果，成功后再执行耗时日志回调
                var result = await actualReturnValue.ConfigureAwait(false);
                postAction();
                return result;
            }
            catch (Exception ex)
            {
                // 暂存异常供 finally 记录日志，并保持异常继续向上层冒泡
                exception = ex;
                throw;
            }
            finally
            {
                finalAction(exception);
            }
        }

        /// <summary>
        /// 在运行时根据泛型参数类型动态调用 <see cref="AwaitTaskWithPostActionAndFinallyAndGetResult{T}"/> 包装 <see cref="Task{TResult}"/> 对象。
        /// </summary>
        /// <param name="taskReturnType"><see cref="Task{TResult}"/> 的泛型结果类型 <c>T</c>。</param>
        /// <param name="actualReturnValue">被代理方法返回的原始任务实例。</param>
        /// <param name="postAction">异步任务成功完成后的回调。</param>
        /// <param name="finalAction">无论成功或失败均会执行的收尾回调。</param>
        /// <returns>包装后的 <see cref="Task{TResult}"/> 实例。</returns>
        public static object CallAwaitTaskWithPostActionAndFinallyAndGetResult(
            Type taskReturnType,
            object actualReturnValue,
            Action postAction,
            Action<Exception?> finalAction)
        {
            // 闭合泛型定义并反射调用，返回与原方法签名完全一致的 Task<T> 实例
            var result = GenericAwaitMethod
                .MakeGenericMethod(taskReturnType)
                .Invoke(null, [actualReturnValue, postAction, finalAction]);

            return result ?? throw new InvalidOperationException("无法包装异步拦截任务。");
        }
    }
}
