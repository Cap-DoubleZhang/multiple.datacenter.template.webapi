using Microsoft.AspNetCore.Http;

namespace multiple.datacenter.template.Common.Http
{
    /// <summary>
    /// 统一接口响应标记接口，用于在结果过滤器中识别已包装响应，避免重复包装。
    /// </summary>
    public interface IApiResponse
    {
        /// <summary>
        /// 请求是否成功（成功为 true，失败为 false）
        /// </summary>
        bool Success { get; }

        /// <summary>
        /// 状态码（默认与 HTTP 状态码一致）
        /// </summary>
        int Code { get; }

        /// <summary>
        /// 响应消息（失败时包含具体失败原因）
        /// </summary>
        string? Message { get; }

        /// <summary>
        /// 链路追踪标识，用于前后端联调与服务端日志定位。
        /// </summary>
        string? TraceId { get; set; }
    }

    /// <summary>
    /// 统一 API 响应包装模型。
    /// </summary>
    /// <typeparam name="T">响应业务数据载荷类型</typeparam>
    public class ApiResponse<T> : IApiResponse
    {
        /// <summary>
        /// 请求是否成功（成功为 true，失败为 false）
        /// </summary>
        public bool Success { get; set; }

        /// <summary>
        /// 状态码（默认与 HTTP 状态码一致）
        /// </summary>
        public int Code { get; set; }

        /// <summary>
        /// 响应消息（成功默认“操作成功”，失败时返回错误消息）
        /// </summary>
        public string? Message { get; set; }

        /// <summary>
        /// 业务数据载荷
        /// </summary>
        public T? Data { get; set; }

        /// <summary>
        /// 链路追踪标识，用于前后端联调与服务端日志定位。
        /// </summary>
        public string? TraceId { get; set; }

        /// <summary>
        /// 构造成功响应。
        /// </summary>
        /// <param name="data">响应业务数据载荷</param>
        /// <param name="message">成功提示消息（默认“操作成功”）</param>
        /// <param name="code">响应状态码（默认 200）</param>
        /// <param name="traceId">链路追踪标识（可由结果过滤器或异常处理中间件统一补全）</param>
        /// <returns>标记为成功的 <see cref="ApiResponse{T}"/> 实例</returns>
        public static ApiResponse<T> Ok(
            T? data = default,
            string? message = "操作成功",
            int code = StatusCodes.Status200OK,
            string? traceId = null)
        {
            return new ApiResponse<T>
            {
                Success = true,
                Code = code,
                Message = message,
                Data = data,
                TraceId = traceId
            };
        }

        /// <summary>
        /// 构造失败响应。
        /// </summary>
        /// <param name="message">失败原因提示；为空白时将根据 <paramref name="code"/> 自动回退为默认错误文案</param>
        /// <param name="code">错误状态码（默认 400）</param>
        /// <param name="data">可选的附加错误详情载荷</param>
        /// <param name="traceId">链路追踪标识</param>
        /// <returns>标记为失败的 <see cref="ApiResponse{T}"/> 实例</returns>
        public static ApiResponse<T> Fail(
            string message,
            int code = StatusCodes.Status400BadRequest,
            T? data = default,
            string? traceId = null)
        {
            return new ApiResponse<T>
            {
                Success = false,
                Code = code,
                // 调用方未提供有效错误文案时，按状态码填充兜底提示，避免前端展示空弹窗
                Message = string.IsNullOrWhiteSpace(message)
                    ? ApiResponse.GetDefaultErrorMessage(code)
                    : message,
                Data = data,
                TraceId = traceId
            };
        }
    }

    /// <summary>
    /// 无特定泛型载荷的统一 API 响应模型。
    /// </summary>
    public class ApiResponse : ApiResponse<object?>
    {
        /// <summary>
        /// 构造成功响应。
        /// </summary>
        /// <param name="data">响应业务数据载荷（可为任意对象或 <c>null</c>）</param>
        /// <param name="message">成功提示消息（默认“操作成功”）</param>
        /// <param name="code">响应状态码（默认 200）</param>
        /// <param name="traceId">链路追踪标识</param>
        /// <returns>标记为成功的 <see cref="ApiResponse"/> 实例</returns>
        public static new ApiResponse Ok(
            object? data = null,
            string? message = "操作成功",
            int code = StatusCodes.Status200OK,
            string? traceId = null)
        {
            return new ApiResponse
            {
                Success = true,
                Code = code,
                Message = message,
                Data = data,
                TraceId = traceId
            };
        }

        /// <summary>
        /// 构造失败响应。
        /// </summary>
        /// <param name="message">失败原因提示；为空白时将根据 <paramref name="code"/> 自动回退为默认错误文案</param>
        /// <param name="code">错误状态码（默认 400）</param>
        /// <param name="data">可选的附加错误详情载荷</param>
        /// <param name="traceId">链路追踪标识</param>
        /// <returns>标记为失败的 <see cref="ApiResponse"/> 实例</returns>
        public static new ApiResponse Fail(
            string message,
            int code = StatusCodes.Status400BadRequest,
            object? data = null,
            string? traceId = null)
        {
            return new ApiResponse
            {
                Success = false,
                Code = code,
                // 未传入明确错误消息时，根据 HTTP 状态码映射统一的默认中文提示
                Message = string.IsNullOrWhiteSpace(message)
                    ? GetDefaultErrorMessage(code)
                    : message,
                Data = data,
                TraceId = traceId
            };
        }

        /// <summary>
        /// 根据 HTTP 状态码返回对应的默认中文失败提示消息。
        /// </summary>
        /// <param name="statusCode">HTTP 状态码</param>
        /// <returns>面向前端展示的默认中文错误提示</returns>
        public static string GetDefaultErrorMessage(int statusCode)
        {
            // 为常见客户端与服务端错误状态码提供可读的统一中文文案，其余状态码返回通用兜底提示
            return statusCode switch
            {
                StatusCodes.Status400BadRequest => "请求参数无效。",
                StatusCodes.Status401Unauthorized => "未提供有效令牌或身份校验失败，请先登录。",
                StatusCodes.Status403Forbidden => "当前账号无权访问该资源。",
                StatusCodes.Status404NotFound => "请求的资源不存在。",
                StatusCodes.Status405MethodNotAllowed => "不支持当前 HTTP 请求方法。",
                StatusCodes.Status409Conflict => "请求存在数据冲突。",
                StatusCodes.Status422UnprocessableEntity => "请求参数校验未通过。",
                StatusCodes.Status429TooManyRequests => "请求过于频繁，请稍后再试。",
                StatusCodes.Status500InternalServerError => "服务器内部错误，请稍后重试。",
                _ => "请求失败。"
            };
        }
    }
}
