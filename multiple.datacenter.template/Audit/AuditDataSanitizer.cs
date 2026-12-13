using Microsoft.AspNetCore.WebUtilities;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace multiple.datacenter.template.Audit
{
    /// <summary>
    /// 审计日志响应解析结果（包含脱敏后的响应文本及提取的业务状态信息）。
    /// </summary>
    public sealed class ParsedAuditResponse
    {
        /// <summary>
        /// 经过敏感字段脱敏与长度截断后的响应体文本；未记录响应或空响应时为 <c>null</c>。
        /// </summary>
        public string? SanitizedResponse { get; init; }

        /// <summary>
        /// 从统一 <c>ApiResponse</c> 中解析出的业务是否成功标志（<c>success</c> 字段）。
        /// </summary>
        public bool? ApiSuccess { get; init; }

        /// <summary>
        /// 从统一 <c>ApiResponse</c> 中解析出的业务状态码（<c>code</c> 字段）。
        /// </summary>
        public int? BusinessCode { get; init; }

        /// <summary>
        /// 当业务响应失败（<see cref="ApiSuccess"/> 为 <c>false</c>）时提取的错误提示信息（<c>message</c> 字段）。
        /// </summary>
        public string? ErrorMessage { get; init; }

        /// <summary>
        /// 当登录或刷新令牌接口成功返回 <c>data.user.id</c> 时提取的用户主键 ID。
        /// </summary>
        public long? LoginUserId { get; init; }

        /// <summary>
        /// 当登录或刷新令牌接口成功返回 <c>data.user.userLoginName</c> 时提取的用户登录名。
        /// </summary>
        public string? LoginUserName { get; init; }
    }

    /// <summary>
    /// 审计数据脱敏与截断工具类。
    /// 负责对请求参数（路由/查询/JSON/表单）与接口返回值执行敏感字段脱敏、可读 JSON 序列化及长度截断。
    /// </summary>
    public static class AuditDataSanitizer
    {
        /// <summary>
        /// 敏感字段脱敏后使用的统一掩码占位值。
        /// </summary>
        public const string MaskValue = "******";

        /// <summary>
        /// 文本超出最大长度上限并发生截断时附加的后缀标记。
        /// </summary>
        private const string TruncatedSuffix = "...[truncated]";

        /// <summary>
        /// 紧凑型 JSON 序列化配置：不缩进并放宽中文等非 ASCII 字符转义，兼顾可读性与存储空间。
        /// </summary>
        private static readonly JsonSerializerOptions CompactJsonOptions = new()
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            WriteIndented = false
        };

        /// <summary>
        /// 判断字段名是否命中敏感关键词（不区分大小写，按子串包含匹配）。
        /// </summary>
        /// <param name="fieldName">待检测的字段名称或参数键名。</param>
        /// <param name="sensitiveFields">敏感关键词列表。</param>
        /// <returns>若字段名包含任意非空敏感关键词则返回 <c>true</c>，否则返回 <c>false</c>。</returns>
        public static bool IsSensitiveField(string? fieldName, IReadOnlyList<string>? sensitiveFields)
        {
            // 空字段名或未配置敏感词列表时直接判定为非敏感字段。
            if (string.IsNullOrWhiteSpace(fieldName) || sensitiveFields is null || sensitiveFields.Count == 0)
            {
                return false;
            }

            // 逐个忽略大小写执行包含匹配，覆盖诸如 newPassword、refreshToken 等复合字段名。
            foreach (var keyword in sensitiveFields)
            {
                if (!string.IsNullOrWhiteSpace(keyword) &&
                    fieldName.Contains(keyword.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 对 HTTP 查询字符串执行敏感参数脱敏与最大长度截断。
        /// </summary>
        /// <param name="query">当前请求的查询参数集合。</param>
        /// <param name="sensitiveFields">需要脱敏的敏感字段关键词列表。</param>
        /// <param name="maxLength">输出结果允许的最大字符长度，默认 2000。</param>
        /// <returns>以 <c>?</c> 开头的脱敏后查询字符串；若无查询参数则返回 <c>null</c>。</returns>
        public static string? SanitizeQueryString(
            IQueryCollection query,
            IReadOnlyList<string>? sensitiveFields,
            int maxLength = 2000)
        {
            // 无任何查询参数时返回 null，避免落库无意义的空问号。
            if (query.Count == 0)
            {
                return null;
            }

            var sb = new StringBuilder("?");
            var first = true;

            // 遍历所有查询参数键，按参数名判断是否需要掩码替换。
            foreach (var kv in query)
            {
                var isSensitive = IsSensitiveField(kv.Key, sensitiveFields);

                // 边界情况：存在键但无值集合时（如 ?flag=），保留空赋值形式。
                if (kv.Value.Count == 0)
                {
                    if (!first) sb.Append('&');
                    first = false;
                    sb.Append(kv.Key).Append('=');
                    continue;
                }

                // 展开多值查询参数（如 ?id=1&id=2），敏感键的所有值统一替换为掩码。
                foreach (var item in kv.Value)
                {
                    if (!first) sb.Append('&');
                    first = false;
                    sb.Append(kv.Key)
                      .Append('=')
                      .Append(isSensitive ? MaskValue : item);
                }
            }

            return Truncate(sb.ToString(), maxLength);
        }

        /// <summary>
        /// 将路由参数、查询参数与请求体组装为统一的脱敏 JSON 字符串。
        /// </summary>
        /// <param name="routeValues">当前匹配的 MVC 路由参数字典。</param>
        /// <param name="query">HTTP 查询参数集合。</param>
        /// <param name="rawBody">已读取的原始请求体文本（可能因流上限被截断）。</param>
        /// <param name="isBodyTruncated">指示 <paramref name="rawBody"/> 在读取阶段是否已被截断。</param>
        /// <param name="contentType">请求的 <c>Content-Type</c> 头值。</param>
        /// <param name="contentLength">请求的 <c>Content-Length</c> 字节长度。</param>
        /// <param name="sensitiveFields">敏感字段关键词列表。</param>
        /// <param name="maxLength">组装后 JSON 字符串允许的最大落库字符长度。</param>
        /// <returns>聚合后的脱敏 JSON 字符串；若路由、查询与请求体均为空则返回 <c>null</c>。</returns>
        public static string? BuildRequestParamsJson(
            RouteValueDictionary routeValues,
            IQueryCollection query,
            string? rawBody,
            bool isBodyTruncated,
            string? contentType,
            long? contentLength,
            IReadOnlyList<string>? sensitiveFields,
            int maxLength)
        {
            var root = new JsonObject();

            // 1. 路由参数（排除 ASP.NET Core 框架自身注入的 controller/action 路由键，仅保留业务路径参数）。
            var routeObj = new JsonObject();
            foreach (var kv in routeValues)
            {
                if (string.Equals(kv.Key, "controller", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(kv.Key, "action", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var valueText = kv.Value?.ToString();
                routeObj[kv.Key] = IsSensitiveField(kv.Key, sensitiveFields) && valueText is not null
                    ? MaskValue
                    : valueText;
            }

            if (routeObj.Count > 0)
            {
                root["route"] = routeObj;
            }

            // 2. 查询参数（单值映射为 JSON 字符串，多值同名键映射为 JSON 数组，并对敏感键脱敏）。
            if (query.Count > 0)
            {
                var queryObj = new JsonObject();
                foreach (var kv in query)
                {
                    var isSensitive = IsSensitiveField(kv.Key, sensitiveFields);
                    if (kv.Value.Count <= 1)
                    {
                        var val = kv.Value.FirstOrDefault();
                        queryObj[kv.Key] = isSensitive && val is not null ? MaskValue : val;
                    }
                    else
                    {
                        var array = new JsonArray();
                        foreach (var item in kv.Value)
                        {
                            array.Add(isSensitive && item is not null ? MaskValue : item);
                        }

                        queryObj[kv.Key] = array;
                    }
                }

                root["query"] = queryObj;
            }

            // 3. 请求体（文件上传类 multipart 仅记录元信息避免二进制污染；文本类按格式解析并脱敏）。
            if (IsMultipartForm(contentType))
            {
                var multipartObj = new JsonObject
                {
                    ["contentType"] = contentType
                };
                if (contentLength.HasValue)
                {
                    multipartObj["contentLength"] = contentLength.Value;
                }

                root["body"] = multipartObj;
            }
            else if (!string.IsNullOrWhiteSpace(rawBody))
            {
                root["body"] = ParseAndSanitizeBodyNode(rawBody, isBodyTruncated, contentType, sensitiveFields);
            }

            // 若三类来源均无任何有效参数，则返回 null 避免落库空对象 "{}"。
            if (root.Count == 0)
            {
                return null;
            }

            // 序列化为紧凑 JSON 并按最大字符长度截断。
            var json = root.ToJsonString(CompactJsonOptions);
            return Truncate(json, maxLength);
        }

        /// <summary>
        /// 尝试从未脱敏的 JSON 请求体中提取登录名（用于登录失败时仍能记录尝试登录的账号）。
        /// </summary>
        /// <param name="rawBody">原始请求体文本。</param>
        /// <returns>成功匹配到非空登录名字段时返回去除首尾空白后的登录名，否则返回 <c>null</c>。</returns>
        public static string? TryExtractLoginNameFromBody(string? rawBody)
        {
            if (string.IsNullOrWhiteSpace(rawBody))
            {
                return null;
            }

            try
            {
                // 仅当请求体为合法 JSON 对象时扫描顶层属性，兼容常见登录名字段命名风格。
                var node = JsonNode.Parse(rawBody);
                if (node is not JsonObject obj)
                {
                    return null;
                }

                foreach (var kv in obj)
                {
                    if ((string.Equals(kv.Key, "userLoginName", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(kv.Key, "userName", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(kv.Key, "username", StringComparison.OrdinalIgnoreCase)) &&
                        kv.Value is JsonValue val &&
                        val.TryGetValue<string>(out var loginName) &&
                        !string.IsNullOrWhiteSpace(loginName))
                    {
                        return loginName.Trim();
                    }
                }
            }
            catch
            {
                // 非法 JSON 或截断 JSON 时静默忽略提取，不干扰主流程。
            }

            return null;
        }

        /// <summary>
        /// 解析、脱敏并截断接口返回值，同时提取统一 <c>ApiResponse</c> 中的业务状态与登录用户信息。
        /// </summary>
        /// <param name="capturedBytes">响应捕获流中缓存的响应体字节数组。</param>
        /// <param name="isStreamTruncated">指示响应体在捕获阶段是否因超过字节上限而被截断。</param>
        /// <param name="totalBytesWritten">底层响应流实际写出的总字节数。</param>
        /// <param name="contentType">响应的 <c>Content-Type</c> 头值。</param>
        /// <param name="sensitiveFields">需要脱敏的敏感字段关键词列表。</param>
        /// <param name="maxLength">脱敏响应文本允许的最大落库字符长度。</param>
        /// <param name="recordResponseResult">是否需要生成用于落库的响应体文本（为 <c>false</c> 时仍会提取业务状态元数据）。</param>
        /// <returns>包含脱敏响应文本及业务状态元数据的 <see cref="ParsedAuditResponse"/> 实例。</returns>
        public static ParsedAuditResponse ParseAndSanitizeResponse(
            byte[] capturedBytes,
            bool isStreamTruncated,
            long totalBytesWritten,
            string? contentType,
            IReadOnlyList<string>? sensitiveFields,
            int maxLength,
            bool recordResponseResult)
        {
            // 1. 空响应体（如 204 NoContent 或未写出任何内容）直接返回空解析结果。
            if (capturedBytes.Length == 0 && totalBytesWritten == 0)
            {
                return new ParsedAuditResponse();
            }

            // 2. 非文本二进制响应（如文件下载、图片、Excel 导出）不解码字节内容，仅生成类型与总大小的摘要占位符。
            if (!IsTextBasedContentType(contentType))
            {
                return new ParsedAuditResponse
                {
                    SanitizedResponse = recordResponseResult
                        ? Truncate($"[Binary Content: {contentType ?? "unknown"}, {totalBytesWritten} bytes]", maxLength)
                        : null
                };
            }

            // 3. 将已捕获字节按 UTF-8 解码为文本；空白文本直接返回空结果。
            var rawText = Encoding.UTF8.GetString(capturedBytes).Trim();
            if (string.IsNullOrEmpty(rawText))
            {
                return new ParsedAuditResponse();
            }

            bool? apiSuccess = null;
            int? businessCode = null;
            string? errorMessage = null;
            long? loginUserId = null;
            string? loginUserName = null;

            // 4. JSON 响应处理分支：优先完整解析 AST 以精准提取业务状态并递归脱敏。
            if (LooksLikeJson(rawText, contentType))
            {
                // 仅在响应未被流截断时尝试结构化 JSON 解析，避免对半截 JSON 做无意义的解析抛错。
                if (!isStreamTruncated)
                {
                    try
                    {
                        var root = JsonNode.Parse(rawText);
                        // 若根节点是 JSON 对象，提取统一 ApiResponse 的 success/code/message 及登录用户信息。
                        if (root is JsonObject obj)
                        {
                            ExtractApiResponseMetadata(
                                obj,
                                out apiSuccess,
                                out businessCode,
                                out errorMessage,
                                out loginUserId,
                                out loginUserName);
                        }

                        // 仅在启用响应落库时执行深层节点脱敏与重新序列化，节省大响应场景的 CPU 开销。
                        string? sanitizedJson = null;
                        if (recordResponseResult && root is not null)
                        {
                            SanitizeJsonNode(root, sensitiveFields);
                            sanitizedJson = Truncate(root.ToJsonString(CompactJsonOptions), maxLength);
                        }

                        return new ParsedAuditResponse
                        {
                            SanitizedResponse = sanitizedJson,
                            ApiSuccess = apiSuccess,
                            BusinessCode = businessCode,
                            ErrorMessage = errorMessage,
                            LoginUserId = loginUserId,
                            LoginUserName = loginUserName
                        };
                    }
                    catch
                    {
                        // JSON 语法异常时回退为文本级正则脱敏，避免泄露敏感字段。
                    }
                }

                // 流截断或非法 JSON 降级分支：使用正则表达式对文本中的敏感键值对执行掩码替换，并补齐截断后缀。
                var maskedFallback = MaskSensitiveJsonTextFallback(rawText, sensitiveFields);
                if (isStreamTruncated && !maskedFallback.EndsWith(TruncatedSuffix, StringComparison.Ordinal))
                {
                    maskedFallback += TruncatedSuffix;
                }

                return new ParsedAuditResponse
                {
                    SanitizedResponse = recordResponseResult ? Truncate(maskedFallback, maxLength) : null
                };
            }

            // 5. 普通纯文本 / HTML / XML 响应分支：根据流截断状态追加标记并按最大长度截断。
            var textOutput = isStreamTruncated ? rawText + TruncatedSuffix : rawText;
            return new ParsedAuditResponse
            {
                SanitizedResponse = recordResponseResult ? Truncate(textOutput, maxLength) : null
            };
        }

        /// <summary>
        /// 递归遍历并原地脱敏 <see cref="JsonNode"/> 中的所有敏感字段。
        /// </summary>
        /// <param name="node">待脱敏的 JSON 节点（支持对象与数组嵌套）。</param>
        /// <param name="sensitiveFields">敏感字段关键词列表。</param>
        public static void SanitizeJsonNode(JsonNode? node, IReadOnlyList<string>? sensitiveFields)
        {
            if (node is null || sensitiveFields is null || sensitiveFields.Count == 0)
            {
                return;
            }

            if (node is JsonObject obj)
            {
                // 先复制键集合快照再遍历修改，避免迭代 JsonObject 期间替换键值引发集合修改异常。
                var keys = obj.Select(kv => kv.Key).ToList();
                foreach (var key in keys)
                {
                    var child = obj[key];
                    if (child is null)
                    {
                        continue;
                    }

                    // 命中敏感关键词时直接将整个子节点（标量/对象/数组）整体替换为掩码；否则继续向下递归。
                    if (IsSensitiveField(key, sensitiveFields))
                    {
                        obj[key] = MaskValue;
                    }
                    else
                    {
                        SanitizeJsonNode(child, sensitiveFields);
                    }
                }
            }
            else if (node is JsonArray array)
            {
                // 对数组中的每个元素递归执行脱敏，确保对象数组内部的敏感属性同样被覆盖。
                foreach (var item in array)
                {
                    SanitizeJsonNode(item, sensitiveFields);
                }
            }
        }

        /// <summary>
        /// 按最大长度安全截断字符串并在发生截断时附加截断后缀标记。
        /// </summary>
        /// <param name="value">原始字符串。</param>
        /// <param name="maxLength">允许保留的最大字符长度（含截断后缀）。</param>
        /// <returns>截断后的字符串；当 <paramref name="value"/> 为空或未超限时原样返回。</returns>
        public static string? Truncate(string? value, int maxLength)
        {
            // 边界 1：null 或空串无需处理。
            if (string.IsNullOrEmpty(value))
            {
                return value;
            }

            // 边界 2：最大长度不大于 0 时直接返回空字符串。
            if (maxLength <= 0)
            {
                return string.Empty;
            }

            // 边界 3：未超出上限时原样返回。
            if (value.Length <= maxLength)
            {
                return value;
            }

            // 边界 4：上限本身不超过后缀长度时，无法容纳后缀，直接按上限硬截断。
            if (maxLength <= TruncatedSuffix.Length)
            {
                return value[..maxLength];
            }

            // 常规截断：预留后缀空间，确保最终字符串长度严格等于 maxLength。
            return value[..(maxLength - TruncatedSuffix.Length)] + TruncatedSuffix;
        }

        /// <summary>
        /// 判断请求的 <c>Content-Type</c> 是否为 <c>multipart/form-data</c> 文件上传表单类型。
        /// </summary>
        /// <param name="contentType">HTTP <c>Content-Type</c> 头值。</param>
        /// <returns>若包含 <c>multipart/form-data</c>（忽略大小写）则返回 <c>true</c>，否则返回 <c>false</c>。</returns>
        public static bool IsMultipartForm(string? contentType)
        {
            return !string.IsNullOrWhiteSpace(contentType) &&
                   contentType.Contains("multipart/form-data", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 按请求体媒体类型解析并脱敏原始请求体，转换为可嵌入外层参数对象的 <see cref="JsonNode"/>。
        /// </summary>
        /// <param name="rawBody">原始请求体字符串。</param>
        /// <param name="isBodyTruncated">指示请求体在读取阶段是否已被截断。</param>
        /// <param name="contentType">请求的 <c>Content-Type</c> 头值。</param>
        /// <param name="sensitiveFields">敏感字段关键词列表。</param>
        /// <returns>脱敏后的结构化 JSON 节点或 JSON 字符串值节点。</returns>
        private static JsonNode? ParseAndSanitizeBodyNode(
            string rawBody,
            bool isBodyTruncated,
            string? contentType,
            IReadOnlyList<string>? sensitiveFields)
        {
            var trimmed = rawBody.Trim();

            // 1. URL 编码表单（application/x-www-form-urlencoded）：解析为键值对对象并逐项脱敏。
            if (!string.IsNullOrWhiteSpace(contentType) &&
                contentType.Contains("application/x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase))
            {
                var parsedForm = QueryHelpers.ParseQuery(trimmed);
                var formObj = new JsonObject();
                foreach (var kv in parsedForm)
                {
                    var isSensitive = IsSensitiveField(kv.Key, sensitiveFields);
                    if (kv.Value.Count <= 1)
                    {
                        var val = kv.Value.FirstOrDefault();
                        formObj[kv.Key] = isSensitive && val is not null ? MaskValue : val;
                    }
                    else
                    {
                        var arr = new JsonArray();
                        foreach (var item in kv.Value)
                        {
                            arr.Add(isSensitive && item is not null ? MaskValue : item);
                        }

                        formObj[kv.Key] = arr;
                    }
                }

                return formObj;
            }

            // 2. JSON 请求体：未截断时优先解析为 JsonNode 并递归脱敏；若已截断或格式非法则降级为文本级正则脱敏。
            if (LooksLikeJson(trimmed, contentType))
            {
                if (!isBodyTruncated)
                {
                    try
                    {
                        var node = JsonNode.Parse(trimmed);
                        SanitizeJsonNode(node, sensitiveFields);
                        return node;
                    }
                    catch
                    {
                        // 非法 JSON 时按文本级脱敏保存，便于排查客户端入参格式错误。
                    }
                }

                var masked = MaskSensitiveJsonTextFallback(trimmed, sensitiveFields);
                return JsonValue.Create(isBodyTruncated ? masked + TruncatedSuffix : masked);
            }

            // 3. 其他非结构化文本请求体（如纯文本、XML）：直接包装为 JSON 字符串值并在截断时追加标记。
            return JsonValue.Create(isBodyTruncated ? trimmed + TruncatedSuffix : trimmed);
        }

        /// <summary>
        /// 从统一 <c>ApiResponse</c> JSON 对象中提取业务成功标识、业务状态码、错误消息以及登录成功时的用户信息。
        /// </summary>
        /// <param name="obj">已解析的响应体根 <see cref="JsonObject"/>。</param>
        /// <param name="apiSuccess">输出参数：提取到的 <c>success</c> 布尔值。</param>
        /// <param name="businessCode">输出参数：提取到的 <c>code</c> 整型业务码。</param>
        /// <param name="errorMessage">输出参数：当 <paramref name="apiSuccess"/> 为 <c>false</c> 时提取到的 <c>message</c> 文本。</param>
        /// <param name="loginUserId">输出参数：登录或刷新令牌成功响应中 <c>data.user.id</c> 对应的用户 ID。</param>
        /// <param name="loginUserName">输出参数：登录或刷新令牌成功响应中 <c>data.user.userLoginName</c> 对应的登录名。</param>
        private static void ExtractApiResponseMetadata(
            JsonObject obj,
            out bool? apiSuccess,
            out int? businessCode,
            out string? errorMessage,
            out long? loginUserId,
            out string? loginUserName)
        {
            apiSuccess = null;
            businessCode = null;
            errorMessage = null;
            loginUserId = null;
            loginUserName = null;

            // 提取顶层 success 字段（忽略属性名大小写以兼容不同命名风格）。
            if (TryGetPropertyCaseInsensitive(obj, "success", out var successNode) &&
                successNode is JsonValue successVal &&
                successVal.TryGetValue<bool>(out var successBool))
            {
                apiSuccess = successBool;
            }

            // 提取顶层业务状态码 code 字段。
            if (TryGetPropertyCaseInsensitive(obj, "code", out var codeNode) &&
                codeNode is JsonValue codeVal &&
                codeVal.TryGetValue<int>(out var codeInt))
            {
                businessCode = codeInt;
            }

            // 仅当接口业务明确返回失败时，将 message 提取为审计错误摘要。
            if (apiSuccess == false &&
                TryGetPropertyCaseInsensitive(obj, "message", out var msgNode) &&
                msgNode is JsonValue msgVal &&
                msgVal.TryGetValue<string>(out var msgText) &&
                !string.IsNullOrWhiteSpace(msgText))
            {
                errorMessage = msgText;
            }

            // 若为登录或刷新令牌成功响应（data.user），补充提取操作人 ID 与登录名以回填匿名登录请求的审计操作人。
            if (apiSuccess == true &&
                TryGetPropertyCaseInsensitive(obj, "data", out var dataNode) &&
                dataNode is JsonObject dataObj &&
                TryGetPropertyCaseInsensitive(dataObj, "user", out var userNode) &&
                userNode is JsonObject userObj)
            {
                // 由于全局启用了 LongToStringConverter，user.id 在响应 JSON 中可能为字符串也可能为数字，此处双格式兼容解析。
                if (TryGetPropertyCaseInsensitive(userObj, "id", out var idNode) && idNode is JsonValue idVal)
                {
                    if (idVal.TryGetValue<long>(out var longId) && longId > 0)
                    {
                        loginUserId = longId;
                    }
                    else if (idVal.TryGetValue<string>(out var strId) &&
                             long.TryParse(strId, out var parsedId) &&
                             parsedId > 0)
                    {
                        loginUserId = parsedId;
                    }
                }

                if (TryGetPropertyCaseInsensitive(userObj, "userLoginName", out var loginNode) &&
                    loginNode is JsonValue loginVal &&
                    loginVal.TryGetValue<string>(out var loginStr) &&
                    !string.IsNullOrWhiteSpace(loginStr))
                {
                    loginUserName = loginStr.Trim();
                }
            }
        }

        /// <summary>
        /// 忽略属性名大小写地从 <see cref="JsonObject"/> 中查找指定属性节点。
        /// </summary>
        /// <param name="obj">待查询的 JSON 对象。</param>
        /// <param name="propertyName">目标属性名称。</param>
        /// <param name="value">若找到则输出对应的子节点，否则输出 <c>null</c>。</param>
        /// <returns>若找到匹配属性则返回 <c>true</c>，否则返回 <c>false</c>。</returns>
        private static bool TryGetPropertyCaseInsensitive(JsonObject obj, string propertyName, out JsonNode? value)
        {
            foreach (var kv in obj)
            {
                if (string.Equals(kv.Key, propertyName, StringComparison.OrdinalIgnoreCase))
                {
                    value = kv.Value;
                    return true;
                }
            }

            value = null;
            return false;
        }

        /// <summary>
        /// 启发式判断一段文本及其媒体类型是否呈现 JSON 形态。
        /// </summary>
        /// <param name="text">已去除首尾空白的负载文本。</param>
        /// <param name="contentType">HTTP <c>Content-Type</c> 头值。</param>
        /// <returns>若媒体类型包含 <c>json</c> 或文本以 <c>{</c> / <c>[</c> 开头则返回 <c>true</c>，否则返回 <c>false</c>。</returns>
        private static bool LooksLikeJson(string text, string? contentType)
        {
            if (!string.IsNullOrWhiteSpace(contentType) &&
                contentType.Contains("json", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return text.StartsWith('{') || text.StartsWith('[');
        }

        /// <summary>
        /// 判断响应的 <c>Content-Type</c> 是否属于可安全按 UTF-8 文本解码的类型。
        /// </summary>
        /// <param name="contentType">HTTP <c>Content-Type</c> 头值。</param>
        /// <returns>若媒体类型缺失，或属于 JSON、纯文本、XML、表单编码类型之一，则返回 <c>true</c>；二进制类型返回 <c>false</c>。</returns>
        private static bool IsTextBasedContentType(string? contentType)
        {
            // 未声明 Content-Type 时保守视为文本类型以便兼容简单错误响应。
            if (string.IsNullOrWhiteSpace(contentType))
            {
                return true;
            }

            return contentType.Contains("json", StringComparison.OrdinalIgnoreCase) ||
                   contentType.StartsWith("text/", StringComparison.OrdinalIgnoreCase) ||
                   contentType.Contains("xml", StringComparison.OrdinalIgnoreCase) ||
                   contentType.Contains("x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 当 JSON 文本不完整（已被截断）或语法非法时，使用带超时保护的正则表达式对敏感字符串键值执行降级脱敏。
        /// </summary>
        /// <param name="text">待降级脱敏的原始类 JSON 文本。</param>
        /// <param name="sensitiveFields">敏感字段关键词列表。</param>
        /// <returns>敏感字符串值被替换为 <see cref="MaskValue"/> 后的文本。</returns>
        private static string MaskSensitiveJsonTextFallback(string text, IReadOnlyList<string>? sensitiveFields)
        {
            if (sensitiveFields is null || sensitiveFields.Count == 0)
            {
                return text;
            }

            // 对配置的关键词执行正则元字符转义，避免关键词包含特殊符号导致正则编译异常或误匹配。
            var escapedKeywords = sensitiveFields
                .Where(k => !string.IsNullOrWhiteSpace(k))
                .Select(k => Regex.Escape(k.Trim()))
                .ToArray();

            if (escapedKeywords.Length == 0)
            {
                return text;
            }

            // 匹配形如 "xxxKeywordxxx" : "value（支持内部转义引号）" 的 JSON 字符串字段，
            // 并设置 200ms 匹配超时以防范极端恶意输入引发的 ReDoS 回溯风险。
            var pattern = $"\"(?<key>[^\"]*(?:{string.Join("|", escapedKeywords)})[^\"]*)\"\\s*:\\s*\"(?:\\\\.|[^\"\\\\])*\"";
            return Regex.Replace(
                text,
                pattern,
                $"\"${{key}}\":\"{MaskValue}\"",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
                TimeSpan.FromMilliseconds(200));
        }
    }
}
