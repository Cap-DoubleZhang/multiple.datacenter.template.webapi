using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using System.Reflection;
using multiple.datacenter.template.Common.Http;

namespace multiple.datacenter.template.Filters
{
    /// <summary>
    /// 全局接口响应结果包装过滤器。
    /// 将控制器返回的成功/失败结果统一包装为 <see cref="ApiResponse"/>，确保所有接口包含 success、code、message、data 字段。
    /// </summary>
    public sealed class ApiResponseResultFilter : IAsyncResultFilter
    {
        /// <summary>
        /// 在 MVC Action 结果执行前拦截并按结果类型统一包装为 <see cref="ApiResponse"/>。
        /// </summary>
        /// <param name="context">结果执行上下文，包含控制器返回的原始 <see cref="IActionResult"/> 及当前 HTTP 上下文</param>
        /// <param name="next">用于继续执行后续结果过滤器与结果写入的委托</param>
        /// <returns>表示异步结果执行过程的任务</returns>
        public Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
        {
            var traceId = context.HttpContext.ResolveTraceId();

            switch (context.Result)
            {
                // 文件流、重定向、身份质询/登出及自定义纯文本内容保持原样透传，不做 JSON 包装
                case FileResult:
                case RedirectResult:
                case RedirectToActionResult:
                case RedirectToRouteResult:
                case LocalRedirectResult:
                case ChallengeResult:
                case ForbidResult:
                case SignInResult:
                case SignOutResult:
                case ContentResult:
                    return next();

                // 带返回载荷的对象结果（如 Ok/CreatedAtAction/BadRequest/NotFound/ObjectResult）
                case ObjectResult objectResult:
                    WrapObjectResult(objectResult, traceId);
                    break;

                // 无内容结果（204 NoContent 或空结果）统一转为带标准字段的成功 JSON 响应
                case NoContentResult:
                case EmptyResult:
                    context.Result = new OkObjectResult(ApiResponse.Ok(null, "操作成功", StatusCodes.Status200OK, traceId));
                    break;

                // 仅带 HTTP 状态码而无响应体的结果（如 OkResult/NotFoundResult/StatusCodeResult）
                case StatusCodeResult statusCodeResult:
                    WrapStatusCodeResult(context, statusCodeResult, traceId);
                    break;
            }

            return next();
        }

        /// <summary>
        /// 包装 <see cref="ObjectResult"/>：根据原始状态码区分成功/失败载荷，并统一以 HTTP 200 输出标准信封结构。
        /// </summary>
        /// <param name="objectResult">控制器返回的对象结果实例</param>
        /// <param name="traceId">当前请求的链路追踪标识</param>
        private static void WrapObjectResult(ObjectResult objectResult, string traceId)
        {
            // 若控制器已经显式返回 IApiResponse，仅补全缺失的 TraceId 并规范 HTTP 状态码，防止二次包装
            if (objectResult.Value is IApiResponse apiResponse)
            {
                apiResponse.TraceId ??= traceId;
                objectResult.StatusCode = StatusCodes.Status200OK;
                return;
            }

            var statusCode = objectResult.StatusCode ?? StatusCodes.Status200OK;

            // 2xx 业务成功结果：将原返回值封装进 ApiResponse.Data
            if (statusCode is >= 200 and < 300)
            {
                objectResult.Value = ApiResponse.Ok(objectResult.Value, "操作成功", StatusCodes.Status200OK, traceId);
                objectResult.StatusCode = StatusCodes.Status200OK;
                objectResult.DeclaredType = typeof(ApiResponse);
                return;
            }

            // 非 2xx 失败结果：提取可读错误消息与附加详情，业务状态码写入 code 字段，HTTP 状态统一输出 200
            var (message, data) = ExtractErrorInfo(objectResult.Value, statusCode);
            objectResult.Value = ApiResponse.Fail(message, statusCode, data, traceId);
            objectResult.StatusCode = StatusCodes.Status200OK;
            objectResult.DeclaredType = typeof(ApiResponse);
        }

        /// <summary>
        /// 包装仅包含状态码的 <see cref="StatusCodeResult"/>，将其替换为标准 <see cref="ApiResponse"/> 的 <see cref="OkObjectResult"/>。
        /// </summary>
        /// <param name="context">结果执行上下文</param>
        /// <param name="statusCodeResult">原始状态码结果</param>
        /// <param name="traceId">当前请求的链路追踪标识</param>
        private static void WrapStatusCodeResult(
            ResultExecutingContext context,
            StatusCodeResult statusCodeResult,
            string traceId)
        {
            var statusCode = statusCodeResult.StatusCode;

            // 2xx 视为无数据成功响应
            if (statusCode is >= 200 and < 300)
            {
                context.Result = new OkObjectResult(ApiResponse.Ok(null, "操作成功", StatusCodes.Status200OK, traceId));
                return;
            }

            // 非 2xx 使用状态码对应的默认错误文案构造失败响应
            context.Result = new OkObjectResult(
                ApiResponse.Fail(ApiResponse.GetDefaultErrorMessage(statusCode), statusCode, traceId: traceId));
        }

        /// <summary>
        /// 从失败的 <see cref="ObjectResult"/> 原始值中智能提取错误提示文案与可选附加错误数据。
        /// 依次兼容空值、纯文本、<see cref="ValidationProblemDetails"/>、<see cref="ProblemDetails"/> 以及含 <c>message</c>/<c>detail</c>/<c>error</c> 属性的匿名或自定义对象。
        /// </summary>
        /// <param name="value">失败响应的原始载荷对象</param>
        /// <param name="statusCode">原始 HTTP 状态码，用于获取兜底默认错误文案</param>
        /// <returns>包含规范化错误消息与可选附加数据（放入 <c>ApiResponse.Data</c>）的元组</returns>
        private static (string Message, object? Data) ExtractErrorInfo(object? value, int statusCode)
        {
            // 1. 载荷为空时回退至状态码对应的默认提示
            if (value is null)
            {
                return (ApiResponse.GetDefaultErrorMessage(statusCode), null);
            }

            // 2. 纯字符串载荷直接作为错误消息，不再重复填充 data
            if (value is string text)
            {
                return (
                    string.IsNullOrWhiteSpace(text) ? ApiResponse.GetDefaultErrorMessage(statusCode) : text,
                    null);
            }

            // 3. 模型校验失败（ASP.NET Core 自动返回的 ValidationProblemDetails）：汇总全部字段错误信息，并保留字段级错误字典到 data
            if (value is ValidationProblemDetails validationProblem)
            {
                var errors = validationProblem.Errors
                    .SelectMany(kv => kv.Value)
                    .Where(msg => !string.IsNullOrWhiteSpace(msg))
                    .Distinct()
                    .ToArray();

                var message = errors.Length > 0
                    ? string.Join("；", errors)
                    : validationProblem.Detail ?? validationProblem.Title ?? ApiResponse.GetDefaultErrorMessage(statusCode);

                return (message, validationProblem.Errors);
            }

            // 4. 标准 RFC 7807 ProblemDetails：优先提取 Detail，其次 Title
            if (value is ProblemDetails problemDetails)
            {
                var message = !string.IsNullOrWhiteSpace(problemDetails.Detail)
                    ? problemDetails.Detail
                    : !string.IsNullOrWhiteSpace(problemDetails.Title)
                        ? problemDetails.Title
                        : ApiResponse.GetDefaultErrorMessage(statusCode);
                return (message, null);
            }

            // 5. 自定义或匿名对象（如 new { message = "..." }）：反射查找 message/detail/error 字符串属性
            var type = value.GetType();
            var properties = type.GetProperties(BindingFlags.Public | BindingFlags.Instance);
            var messageProperty = properties.FirstOrDefault(p =>
                p.PropertyType == typeof(string) &&
                (string.Equals(p.Name, "message", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(p.Name, "detail", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(p.Name, "error", StringComparison.OrdinalIgnoreCase)));

            if (messageProperty?.GetValue(value) is string extracted && !string.IsNullOrWhiteSpace(extracted))
            {
                // 如果原失败载荷仅包含 message 字段，则不再冗余放入 data。
                var extraData = properties.Length == 1 ? null : value;
                return (extracted, extraData);
            }

            // 6. 无法识别的自定义失败载荷：使用默认状态文案并将原对象保留到 data 中
            return (ApiResponse.GetDefaultErrorMessage(statusCode), value);
        }
    }
}
