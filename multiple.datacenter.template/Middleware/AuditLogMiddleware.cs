using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Options;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using multiple.datacenter.template.Audit;
using multiple.datacenter.template.Common.Audit;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Common.Http;
using multiple.datacenter.template.Common.Tenancy;
using multiple.datacenter.template.Core;
using multiple.datacenter.template.Domain.SystemEntities;
using multiple.datacenter.template.Options;

namespace multiple.datacenter.template.Middleware
{
    /// <summary>
    /// 全局接口审计日志中间件。
    /// 位于全局异常处理中间件之前，统一记录接口操作信息、脱敏后的请求参数（路由/查询/请求体）、
    /// 脱敏后的接口返回值、业务成败状态、异常堆栈、操作人、租户、客户端 IP 与执行耗时。
    /// </summary>
    public sealed class AuditLogMiddleware
    {
        /// <summary>
        /// 请求管道中的下一个中间件委托。
        /// </summary>
        private readonly RequestDelegate _next;

        /// <summary>
        /// 审计日志配置监控器，支持热更新开关、路径规则、长度上限及脱敏字段列表。
        /// </summary>
        private readonly IOptionsMonitor<AuditLogOptions> _auditOptions;

        /// <summary>
        /// SqlSugar 多租户配置监控器，用于读取租户 Claim 类型以回退解析操作所属账套。
        /// </summary>
        private readonly IOptionsMonitor<SqlSugarOptions> _sqlSugarOptions;

        /// <summary>
        /// 审计日志异步写入器，负责将采集完成的审计实体投入持久化通道。
        /// </summary>
        private readonly IAuditLogWriter _auditLogWriter;

        /// <summary>
        /// 初始化全局接口审计日志中间件。
        /// </summary>
        /// <param name="next">请求管道中的下一个中间件委托</param>
        /// <param name="auditOptions">审计日志配置监控器</param>
        /// <param name="sqlSugarOptions">SqlSugar 多租户配置监控器</param>
        /// <param name="auditLogWriter">审计日志异步写入器</param>
        public AuditLogMiddleware(
            RequestDelegate next,
            IOptionsMonitor<AuditLogOptions> auditOptions,
            IOptionsMonitor<SqlSugarOptions> sqlSugarOptions,
            IAuditLogWriter auditLogWriter)
        {
            _next = next;
            _auditOptions = auditOptions;
            _sqlSugarOptions = sqlSugarOptions;
            _auditLogWriter = auditLogWriter;
        }

        /// <summary>
        /// 拦截 HTTP 请求并按配置与端点特性决定是否采集请求参数、响应体及执行耗时，最终在请求结束时异步落库审计日志。
        /// </summary>
        /// <param name="context">当前 HTTP 请求上下文</param>
        /// <returns>表示异步中间件执行过程的任务</returns>
        public async Task InvokeAsync(HttpContext context)
        {
            // 0. 按全局开关、HTTP 方法、路径前缀与端点特性判定当前请求是否需要记录审计日志
            var options = _auditOptions.CurrentValue;
            if (!ShouldAudit(context, options, out var metadata))
            {
                await _next(context);
                return;
            }

            var stopwatch = Stopwatch.StartNew();
            // 结合全局配置与接口特性，确定本次请求是否采集请求体与响应体
            var recordRequestParams = options.RecordRequestParams && metadata.RecordRequestParams;
            var recordResponseResult = options.RecordResponseResult && metadata.RecordResponseResult;

            // 1. 在下游读取并消费 Request.Body 之前，按上限安全缓冲并读取原始请求体（跳过 multipart 文件上传流）
            string? rawRequestBody = null;
            var isRequestBodyTruncated = false;
            if (recordRequestParams && !AuditDataSanitizer.IsMultipartForm(context.Request.ContentType))
            {
                // 预留 4 倍 UTF-8 字节缓冲上限，避免多字节中文字符被过早截断
                (rawRequestBody, isRequestBodyTruncated) = await ReadRequestBodyAsync(
                    context.Request,
                    Math.Clamp(options.MaxRequestLength * 4, 8192, 1024 * 1024));
            }

            // 2. 使用透传捕获流包装 Response.Body，同步获取接口返回值而不阻塞流式输出
            var originalResponseBody = context.Response.Body;
            var maxResponseCaptureBytes = Math.Clamp(options.MaxResponseLength * 4, 16384, 1024 * 1024);
            using var responseCaptureStream = new AuditResponseBodyStream(originalResponseBody, maxResponseCaptureBytes);
            context.Response.Body = responseCaptureStream;

            Exception? unhandledException = null;

            try
            {
                // 3. 放行至下游管道（含全局异常处理、认证授权及控制器执行）
                await _next(context);
            }
            catch (Exception ex)
            {
                // 记录逃逸出下游管道的未捕获异常并继续上抛，确保不吞掉原始异常
                unhandledException = ex;
                throw;
            }
            finally
            {
                // 4. 无论成功还是异常，均停止计时并还原原始 Response.Body 流引用
                stopwatch.Stop();
                context.Response.Body = originalResponseBody;

                // 再次检查路由元信息（兼容极少数延迟路由解析场景下命中 IgnoreAuditLogAttribute 的接口）
                if (!HasIgnoreAttributeAfterExecution(context))
                {
                    var auditLog = BuildAuditLog(
                        context,
                        options,
                        metadata,
                        rawRequestBody,
                        isRequestBodyTruncated,
                        recordRequestParams,
                        recordResponseResult,
                        responseCaptureStream,
                        unhandledException,
                        stopwatch.ElapsedMilliseconds);

                    // 使用独立取消令牌，避免客户端提前断开导致审计记录被取消写入
                    await _auditLogWriter.WriteAsync(auditLog, CancellationToken.None);
                }
            }
        }

        /// <summary>
        /// 汇总当前请求的上下文、脱敏后的入参与返回值、异常详情、操作人及租户信息，构造待落库的 <see cref="SysAuditLog"/> 实体。
        /// </summary>
        /// <param name="context">当前 HTTP 请求上下文</param>
        /// <param name="options">本次生效的审计日志配置快照</param>
        /// <param name="metadata">从当前端点解析出的审计元信息</param>
        /// <param name="rawRequestBody">缓冲读取到的原始请求体文本</param>
        /// <param name="isRequestBodyTruncated">原始请求体读取时是否达到上限并发生截断</param>
        /// <param name="recordRequestParams">是否记录脱敏后的请求参数</param>
        /// <param name="recordResponseResult">是否记录脱敏后的响应结果</param>
        /// <param name="responseCaptureStream">响应体透传捕获流实例</param>
        /// <param name="unhandledException">下游直接抛出的未捕获异常（若有）</param>
        /// <param name="elapsedMs">接口执行总耗时（毫秒）</param>
        /// <returns>已完成字段脱敏与长度截断的系统审计日志实体</returns>
        private SysAuditLog BuildAuditLog(
            HttpContext context,
            AuditLogOptions options,
            AuditEndpointMetadata metadata,
            string? rawRequestBody,
            bool isRequestBodyTruncated,
            bool recordRequestParams,
            bool recordResponseResult,
            AuditResponseBodyStream responseCaptureStream,
            Exception? unhandledException,
            long elapsedMs)
        {
            var sensitiveFields = options.SensitiveFields;

            // 1. 解析并脱敏响应返回值及业务状态（同时尝试提取统一包装中的 success/code/message 及登录成功用户信息）
            var parsedResponse = AuditDataSanitizer.ParseAndSanitizeResponse(
                responseCaptureStream.GetCapturedBytes(),
                responseCaptureStream.IsTruncated,
                responseCaptureStream.TotalBytesWritten,
                context.Response.ContentType,
                sensitiveFields,
                options.MaxResponseLength,
                recordResponseResult);

            // 2. 合并路由、查询参数与请求体并执行敏感字段脱敏与长度裁剪
            string? sanitizedRequestParams = null;
            if (recordRequestParams)
            {
                sanitizedRequestParams = AuditDataSanitizer.BuildRequestParamsJson(
                    context.Request.RouteValues,
                    context.Request.Query,
                    rawRequestBody,
                    isRequestBodyTruncated,
                    context.Request.ContentType,
                    context.Request.ContentLength,
                    sensitiveFields,
                    options.MaxRequestLength);
            }

            var sanitizedQueryString = AuditDataSanitizer.SanitizeQueryString(
                context.Request.Query,
                sensitiveFields,
                maxLength: 2000);

            // 3. 获取异常详情（优先使用未捕获异常，其次读取 GlobalExceptionMiddleware 暂存到 HttpContext.Items 的异常）
            var exception = unhandledException
                ?? (context.Items.TryGetValue(AuditLogHttpContextKeys.Exception, out var itemEx)
                    ? itemEx as Exception
                    : null);

            // 综合异常、统一包装的 ApiSuccess 与 HTTP 状态码判定业务成败与业务码
            var httpStatusCode = context.Response.StatusCode;
            var isSuccess = exception is null &&
                (parsedResponse.ApiSuccess ?? (httpStatusCode is >= 200 and < 300));
            var businessCode = parsedResponse.BusinessCode ?? httpStatusCode;

            var errorMessage = parsedResponse.ErrorMessage;
            if (!isSuccess && string.IsNullOrWhiteSpace(errorMessage))
            {
                errorMessage = exception?.Message ?? ApiResponse.GetDefaultErrorMessage(businessCode);
            }

            // 4. 解析操作人（依次回退：已认证用户 -> 登录/刷新令牌成功返回的用户 -> 登录失败入参中的用户名）
            var userId = context.User.GetUserId() ?? parsedResponse.LoginUserId;
            var userLoginName = context.User.GetUserLoginName()
                ?? parsedResponse.LoginUserName
                ?? AuditDataSanitizer.TryExtractLoginNameFromBody(rawRequestBody);

            // 5. 解析租户（账套）ID：优先从 Scoped 租户上下文获取，缺失时回退读取 JWT Claim
            var tenantContext = context.RequestServices.GetService<ITenantContext>();
            var tenantId = !string.IsNullOrWhiteSpace(tenantContext?.TenantId)
                ? tenantContext.TenantId
                : context.User.GetTenantId(_sqlSugarOptions.CurrentValue.TenantClaimType);

            var userAgent = context.Request.Headers.UserAgent.FirstOrDefault();

            // 6. 组装审计日志实体，并对所有可变长字段执行数据库列宽安全截断
            return new SysAuditLog
            {
                TraceId = AuditDataSanitizer.Truncate(context.ResolveTraceId(), 64),
                TenantId = AuditDataSanitizer.Truncate(tenantId, 64),
                UserId = userId,
                UserLoginName = AuditDataSanitizer.Truncate(userLoginName, 64),
                Module = AuditDataSanitizer.Truncate(metadata.Module, 100),
                Operation = AuditDataSanitizer.Truncate(metadata.Operation, 200),
                ControllerName = AuditDataSanitizer.Truncate(metadata.ControllerName, 128),
                ActionName = AuditDataSanitizer.Truncate(metadata.ActionName, 128),
                HttpMethod = context.Request.Method.ToUpperInvariant(),
                RequestPath = AuditDataSanitizer.Truncate(context.Request.Path.Value ?? "/", 512) ?? "/",
                QueryString = sanitizedQueryString,
                RequestParams = sanitizedRequestParams,
                ResponseResult = parsedResponse.SanitizedResponse,
                HttpStatusCode = httpStatusCode,
                BusinessCode = businessCode,
                IsSuccess = isSuccess,
                ErrorMessage = isSuccess ? null : AuditDataSanitizer.Truncate(errorMessage, 2000),
                ExceptionDetail = exception is null
                    ? null
                    : AuditDataSanitizer.Truncate(exception.ToString(), options.MaxExceptionLength),
                ClientIp = AuditDataSanitizer.Truncate(context.ResolveClientIp(), 64),
                UserAgent = AuditDataSanitizer.Truncate(userAgent, 512),
                ExecutionDurationMs = elapsedMs,
                CreateBy = userId,
                CreateTime = DateTime.Now
            };
        }

        /// <summary>
        /// 判定当前 HTTP 请求是否应当被审计，并解析对应的模块名、操作名及参数采集开关等元信息。
        /// </summary>
        /// <param name="context">当前 HTTP 请求上下文</param>
        /// <param name="options">当前生效的审计日志配置</param>
        /// <param name="metadata">当返回 <see langword="true"/> 时输出解析后的端点审计元信息；否则输出默认值</param>
        /// <returns>需要记录审计日志时返回 <see langword="true"/>，否则返回 <see langword="false"/></returns>
        private static bool ShouldAudit(
            HttpContext context,
            AuditLogOptions options,
            out AuditEndpointMetadata metadata)
        {
            metadata = default;

            // 1. 全局总开关关闭时直接跳过
            if (!options.Enabled)
            {
                return false;
            }

            // 2. 跳过预检与探测类 HTTP 方法（OPTIONS/HEAD）
            var method = context.Request.Method;
            if (HttpMethods.IsOptions(method) || HttpMethods.IsHead(method))
            {
                return false;
            }

            var path = context.Request.Path;

            // 3. 命中排除路径前缀（黑名单优先）时跳过审计
            if (options.ExcludedPathPrefixes is { Length: > 0 })
            {
                foreach (var excluded in options.ExcludedPathPrefixes)
                {
                    if (!string.IsNullOrWhiteSpace(excluded) &&
                        path.StartsWithSegments(excluded.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }
                }
            }

            // 4. 若配置了包含路径前缀（白名单），则仅放行匹配前缀的请求
            if (options.IncludedPathPrefixes is { Length: > 0 })
            {
                var matched = false;
                foreach (var included in options.IncludedPathPrefixes)
                {
                    if (!string.IsNullOrWhiteSpace(included) &&
                        path.StartsWithSegments(included.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        matched = true;
                        break;
                    }
                }

                if (!matched)
                {
                    return false;
                }
            }

            // 5. 解析终结点与控制器/方法级别的 AuditLogAttribute、IgnoreAuditLogAttribute 特性
            var endpoint = context.GetEndpoint();
            var descriptor = endpoint?.Metadata.GetMetadata<ControllerActionDescriptor>();

            AuditLogAttribute? methodAuditAttr = null;
            AuditLogAttribute? controllerAuditAttr = null;

            if (descriptor is not null)
            {
                // 方法级 IgnoreAuditLogAttribute 拥有最高忽略优先级
                if (descriptor.MethodInfo.GetCustomAttribute<IgnoreAuditLogAttribute>(inherit: true) is not null)
                {
                    return false;
                }

                methodAuditAttr = descriptor.MethodInfo.GetCustomAttribute<AuditLogAttribute>(inherit: true);
                controllerAuditAttr = descriptor.ControllerTypeInfo.GetCustomAttribute<AuditLogAttribute>(inherit: true);

                // 控制器级忽略特性生效，但允许单个方法通过显式标注 AuditLogAttribute 进行覆盖开启
                var controllerIgnoreAttr = descriptor.ControllerTypeInfo.GetCustomAttribute<IgnoreAuditLogAttribute>(inherit: true);
                if (controllerIgnoreAttr is not null && methodAuditAttr is null)
                {
                    return false;
                }
            }
            else if (endpoint?.Metadata.GetMetadata<IgnoreAuditLogAttribute>() is not null)
            {
                // 兼容 Minimal API 等非 MVC 控制器终结点上的忽略特性
                return false;
            }

            // 6. 默认关闭 GET 审计时，仅放行方法上显式标注了 AuditLogAttribute 的查询接口
            if (HttpMethods.IsGet(method) && !options.RecordGetRequests && methodAuditAttr is null)
            {
                return false;
            }

            // 7. 归并模块名、操作名与请求/响应体采集开关（方法级优先于控制器级，缺失时回退至默认命名）
            var controllerName = descriptor?.ControllerName;
            var actionName = descriptor?.ActionName;

            var module = !string.IsNullOrWhiteSpace(methodAuditAttr?.Module)
                ? methodAuditAttr.Module.Trim()
                : !string.IsNullOrWhiteSpace(controllerAuditAttr?.Module)
                    ? controllerAuditAttr.Module.Trim()
                    : controllerName;

            var operation = !string.IsNullOrWhiteSpace(methodAuditAttr?.Operation)
                ? methodAuditAttr.Operation.Trim()
                : ResolveDefaultOperationName(actionName, method);

            var recordReq = (methodAuditAttr?.RecordRequestParams ?? true) &&
                            (controllerAuditAttr?.RecordRequestParams ?? true);
            var recordResp = (methodAuditAttr?.RecordResponseResult ?? true) &&
                             (controllerAuditAttr?.RecordResponseResult ?? true);

            metadata = new AuditEndpointMetadata(
                module,
                operation,
                controllerName,
                actionName,
                recordReq,
                recordResp);

            return true;
        }

        /// <summary>
        /// 在下游请求执行结束后二次检查当前终结点是否标注了 <see cref="IgnoreAuditLogAttribute"/>，用于兜底兼容延迟路由解析场景。
        /// </summary>
        /// <param name="context">当前 HTTP 请求上下文</param>
        /// <returns>应忽略审计日志时返回 <see langword="true"/>，否则返回 <see langword="false"/></returns>
        private static bool HasIgnoreAttributeAfterExecution(HttpContext context)
        {
            var descriptor = context.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>();
            if (descriptor is null)
            {
                return false;
            }

            // 方法显式声明忽略则直接跳过
            if (descriptor.MethodInfo.GetCustomAttribute<IgnoreAuditLogAttribute>(inherit: true) is not null)
            {
                return true;
            }

            // 控制器声明忽略且方法未显式开启 AuditLogAttribute 时跳过
            return descriptor.ControllerTypeInfo.GetCustomAttribute<IgnoreAuditLogAttribute>(inherit: true) is not null &&
                   descriptor.MethodInfo.GetCustomAttribute<AuditLogAttribute>(inherit: true) is null;
        }

        /// <summary>
        /// 当方法未显式指定 <c>AuditLogAttribute.Operation</c> 时，根据标准 CRUD Action 名称或 HTTP 方法推导默认中文操作名。
        /// </summary>
        /// <param name="actionName">MVC 控制器 Action 名称</param>
        /// <param name="httpMethod">当前请求的 HTTP 方法名称</param>
        /// <returns>推导得到的操作描述名称</returns>
        private static string? ResolveDefaultOperationName(string? actionName, string httpMethod)
        {
            if (string.IsNullOrWhiteSpace(actionName))
            {
                return httpMethod.ToUpperInvariant();
            }

            // 将 BaseCrudController 标准方法映射为友好的中文操作名称，其他方法保留原 Action 名
            return actionName switch
            {
                "QueryPage" => "分页查询",
                "QueryList" => "列表查询",
                "GetById" => "查询详情",
                "Create" => "新增",
                "Update" => "修改",
                "Delete" => "删除",
                "DeleteBatch" => "批量删除",
                _ => actionName
            };
        }

        /// <summary>
        /// 启用请求体缓冲并按字节上限安全读取原始请求体文本，读取完成后自动将流位置复位以便下游模型绑定正常消费。
        /// </summary>
        /// <param name="request">当前 HTTP 请求对象</param>
        /// <param name="maxReadBytes">允许读取的最大字节数上限</param>
        /// <returns>包含读取到的 UTF-8 原始文本（为空时返回 <see langword="null"/>）以及是否触发截断标志的元组</returns>
        private static async Task<(string? Body, bool IsTruncated)> ReadRequestBodyAsync(
            HttpRequest request,
            int maxReadBytes)
        {
            // 明确空体或请求流不可读时直接返回
            if (request.ContentLength == 0 || !request.Body.CanRead)
            {
                return (null, false);
            }

            // 启用可重复读取的缓冲流，避免提前消费后下游 MVC 模型绑定读到空流
            request.EnableBuffering();

            var buffer = new byte[Math.Min(maxReadBytes, 8192)];
            using var ms = new MemoryStream();
            var totalRead = 0;
            var truncated = false;

            try
            {
                // 分块循环读取请求体，严格控制内存占用不超过 maxReadBytes
                while (totalRead < maxReadBytes)
                {
                    var toRead = Math.Min(buffer.Length, maxReadBytes - totalRead);
                    var bytesRead = await request.Body.ReadAsync(buffer.AsMemory(0, toRead));
                    if (bytesRead <= 0)
                    {
                        break;
                    }

                    ms.Write(buffer, 0, bytesRead);
                    totalRead += bytesRead;
                }

                if (totalRead >= maxReadBytes)
                {
                    // 再探查 1 字节确认是否确实还有更多数据，避免恰好等于上限时误报截断
                    var probe = new byte[1];
                    if (await request.Body.ReadAsync(probe.AsMemory(0, 1)) > 0)
                    {
                        truncated = true;
                    }
                }
            }
            finally
            {
                // 无论读取是否完整或异常，都将请求流位置归零，确保下游完整读取原始请求体
                if (request.Body.CanSeek)
                {
                    request.Body.Position = 0;
                }
            }

            if (ms.Length == 0)
            {
                return (null, false);
            }

            return (Encoding.UTF8.GetString(ms.ToArray()), truncated);
        }

        /// <summary>
        /// 封装从当前请求终结点解析出的审计元信息。
        /// </summary>
        /// <param name="Module">业务模块名称</param>
        /// <param name="Operation">具体操作描述</param>
        /// <param name="ControllerName">MVC 控制器名称</param>
        /// <param name="ActionName">MVC 方法名称</param>
        /// <param name="RecordRequestParams">当前端点是否允许记录请求参数</param>
        /// <param name="RecordResponseResult">当前端点是否允许记录响应结果</param>
        private readonly record struct AuditEndpointMetadata(
            string? Module,
            string? Operation,
            string? ControllerName,
            string? ActionName,
            bool RecordRequestParams,
            bool RecordResponseResult);
    }
}
