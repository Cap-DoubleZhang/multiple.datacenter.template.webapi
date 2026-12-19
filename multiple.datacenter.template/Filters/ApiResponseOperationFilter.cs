using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace multiple.datacenter.template.Filters
{
    /// <summary>
    /// Swagger 响应结构过滤器。
    /// 使 Swagger 文档展示的响应结构与全局 <see cref="ApiResponseResultFilter"/> 包装后的统一格式保持一致。
    /// </summary>
    public sealed class ApiResponseOperationFilter : IOperationFilter
    {
        /// <summary>
        /// 重写单个 OpenAPI 接口操作下所有 HTTP 状态码的响应 Schema，使其与统一响应包装结构保持一致。
        /// </summary>
        /// <param name="operation">当前正在生成的 OpenAPI 操作描述对象</param>
        /// <param name="context">操作过滤器上下文（包含控制器方法与 Schema 生成器等信息）</param>
        public void Apply(OpenApiOperation operation, OperationFilterContext context)
        {
            if (operation.Responses is null)
            {
                return;
            }

            foreach (var (statusCode, response) in operation.Responses)
            {
                if (response is not OpenApiResponse openApiResponse)
                {
                    continue;
                }

                // 仅 2xx 状态码视为业务成功响应，保留原有返回类型作为 data 字段的 Schema
                var isSuccess = statusCode.StartsWith('2');

                openApiResponse.Content ??= new Dictionary<string, OpenApiMediaType>();

                // 对于无响应体声明的状态码（如 204/401/403/404），补充默认的 application/json 统一包装结构
                if (openApiResponse.Content.Count == 0)
                {
                    openApiResponse.Content["application/json"] = new OpenApiMediaType
                    {
                        Schema = BuildEnvelopeSchema(dataSchema: null, isSuccess)
                    };
                    continue;
                }

                // 遍历已声明的媒体类型，仅对 JSON 响应进行统一外层包装
                foreach (var (mediaTypeKey, mediaType) in openApiResponse.Content)
                {
                    if (!mediaTypeKey.Contains("json", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    // 若目标 Schema 已包含 success 属性（说明接口显式返回了 ApiResponse），避免重复套壳
                    if (IsAlreadyWrapped(mediaType.Schema, context))
                    {
                        continue;
                    }

                    // 成功响应将原 Schema 放入 data 字段；失败响应的 data 统一置为可空泛化对象
                    mediaType.Schema = BuildEnvelopeSchema(isSuccess ? mediaType.Schema : null, isSuccess);
                }
            }
        }

        private static bool IsAlreadyWrapped(IOpenApiSchema? schema, OperationFilterContext context)
        {
            if (schema is null)
            {
                return false;
            }

            if (schema.Properties?.ContainsKey("success") == true)
            {
                return true;
            }

            if (schema is OpenApiSchemaReference schemaRef
                && schemaRef.Reference.Id is { Length: > 0 } refId
                && context.SchemaRepository.Schemas.TryGetValue(refId, out var referencedSchema)
                && referencedSchema.Properties?.ContainsKey("success") == true)
            {
                return true;
            }

            return false;
        }

        /// <summary>
        /// 构造与运行时 <c>ApiResponse</c> 结构一致的 OpenAPI 统一响应外层 Schema。
        /// </summary>
        /// <param name="dataSchema">业务数据（<c>data</c> 字段）对应的原始 Schema；无业务载荷时为 <see langword="null"/></param>
        /// <param name="isSuccess">当前响应是否属于 2xx 成功响应，用于区分 <c>message</c> 字段说明文案</param>
        /// <returns>包含 <c>success</c>、<c>code</c>、<c>message</c>、<c>data</c>、<c>traceId</c> 属性的 OpenAPI Schema</returns>
        private static OpenApiSchema BuildEnvelopeSchema(IOpenApiSchema? dataSchema, bool isSuccess)
        {
            // OpenAPI 3.1 / Microsoft.OpenApi v2 中通过 oneOf 结合 null 类型表达可空数据载荷
            IOpenApiSchema resolvedDataSchema = dataSchema is null
                ? new OpenApiSchema { Type = JsonSchemaType.Object | JsonSchemaType.Null }
                : new OpenApiSchema
                {
                    OneOf = new List<IOpenApiSchema>
                    {
                        dataSchema,
                        new OpenApiSchema { Type = JsonSchemaType.Null }
                    }
                };

            // 组装与 ApiResponse 对齐的五个标准顶层属性
            return new OpenApiSchema
            {
                Type = JsonSchemaType.Object,
                Properties = new Dictionary<string, IOpenApiSchema>
                {
                    ["success"] = new OpenApiSchema
                    {
                        Type = JsonSchemaType.Boolean,
                        Description = "请求是否成功（成功为 true，失败为 false）"
                    },
                    ["code"] = new OpenApiSchema
                    {
                        Type = JsonSchemaType.Integer,
                        Format = "int32",
                        Description = "状态码"
                    },
                    ["message"] = new OpenApiSchema
                    {
                        Type = JsonSchemaType.String | JsonSchemaType.Null,
                        Description = isSuccess ? "响应消息" : "失败原因说明"
                    },
                    ["data"] = resolvedDataSchema,
                    ["traceId"] = new OpenApiSchema
                    {
                        Type = JsonSchemaType.String | JsonSchemaType.Null,
                        Description = "链路追踪标识"
                    }
                }
            };
        }
    }
}
