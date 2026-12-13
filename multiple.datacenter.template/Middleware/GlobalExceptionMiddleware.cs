using multiple.datacenter.template.Common.Audit;
using multiple.datacenter.template.Common.Http;

namespace multiple.datacenter.template.Middleware
{
    /// <summary>
    /// 全局异常处理中间件。
    /// 捕获请求管道中未处理的异常，统一返回包含 success=false 与失败 message 的 JSON 响应。
    /// </summary>
    public sealed class GlobalExceptionMiddleware
    {
        /// <summary>
        /// 请求管道中的下一个中间件委托。
        /// </summary>
        private readonly RequestDelegate _next;

        /// <summary>
        /// 日志记录器，用于输出未处理异常的详细错误日志。
        /// </summary>
        private readonly ILogger<GlobalExceptionMiddleware> _logger;

        /// <summary>
        /// 当前宿主运行环境信息，用于控制非开发环境下屏蔽内部异常细节。
        /// </summary>
        private readonly IHostEnvironment _environment;

        /// <summary>
        /// 初始化全局异常处理中间件。
        /// </summary>
        /// <param name="next">请求管道中的下一个中间件委托</param>
        /// <param name="logger">日志记录器</param>
        /// <param name="environment">当前宿主运行环境信息</param>
        public GlobalExceptionMiddleware(
            RequestDelegate next,
            ILogger<GlobalExceptionMiddleware> logger,
            IHostEnvironment environment)
        {
            _next = next;
            _logger = logger;
            _environment = environment;
        }

        /// <summary>
        /// 执行下游请求管道并兜底捕获所有未处理异常，统一输出标准 <see cref="ApiResponse"/> 失败响应。
        /// </summary>
        /// <param name="context">当前 HTTP 请求上下文</param>
        /// <returns>表示异步中间件执行过程的任务</returns>
        public async Task InvokeAsync(HttpContext context)
        {
            try
            {
                await _next(context);
            }
            catch (Exception ex)
            {
                // 1. 将异常暂存到 HttpContext.Items，供外层的 AuditLogMiddleware 记录完整异常堆栈
                context.Items[AuditLogHttpContextKeys.Exception] = ex;

                // 2. 记录结构化错误日志，便于问题排查与告警追踪
                _logger.LogError(ex, "Unhandled exception while processing {Method} {Path}",
                    context.Request.Method,
                    context.Request.Path);

                // 3. 若响应头已发送至客户端，则无法重写状态码与响应体，直接重新抛出交由服务器处理
                if (context.Response.HasStarted)
                {
                    throw;
                }

                // 4. 映射异常对应的业务状态码与友好提示，并清空既有 ContentLength 避免长度冲突
                var (businessCode, message) = MapException(ex);
                context.Response.ContentLength = null;
                context.Response.StatusCode = StatusCodes.Status200OK;
                context.Response.ContentType = "application/json; charset=utf-8";

                // 5. 写入统一失败信封响应并附带链路追踪 ID
                await context.Response.WriteAsJsonAsync(
                    ApiResponse.Fail(message, businessCode, traceId: context.ResolveTraceId()));
            }
        }

        /// <summary>
        /// 将常见 .NET 异常类型映射为对应的 HTTP 语义业务状态码与前端展示文案。
        /// 非开发环境下对未知 500 异常屏蔽原始错误消息，避免泄露内部实现细节。
        /// </summary>
        /// <param name="ex">捕获到的异常实例</param>
        /// <returns>包含业务状态码与错误提示消息的元组</returns>
        private (int StatusCode, string Message) MapException(Exception ex)
        {
            // 按约定异常类型映射为对应业务码；未识别异常统一归类为 500 内部错误
            return ex switch
            {
                ArgumentException argEx => (StatusCodes.Status400BadRequest, argEx.Message),
                UnauthorizedAccessException unauthEx => (StatusCodes.Status401Unauthorized, unauthEx.Message),
                KeyNotFoundException notFoundEx => (StatusCodes.Status404NotFound, notFoundEx.Message),
                InvalidOperationException invalidOpEx => (StatusCodes.Status409Conflict, invalidOpEx.Message),
                _ => (
                    StatusCodes.Status500InternalServerError,
                    _environment.IsDevelopment() && !string.IsNullOrWhiteSpace(ex.Message)
                        ? ex.Message
                        : ApiResponse.GetDefaultErrorMessage(StatusCodes.Status500InternalServerError))
            };
        }
    }
}
