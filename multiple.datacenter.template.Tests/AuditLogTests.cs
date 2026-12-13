using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Primitives;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using multiple.datacenter.template.Audit;
using multiple.datacenter.template.Options;
using Xunit;

namespace multiple.datacenter.template.Tests
{
    public sealed class AuditLogTests
    {
        [Fact]
        public void AuditDataSanitizer_MasksSensitiveFields_And_PreservesChineseAndRouteParams()
        {
            var sensitiveFields = new AuditLogOptions().SensitiveFields;

            var routeValues = new RouteValueDictionary
            {
                ["controller"] = "SysUser",
                ["action"] = "Update",
                ["id"] = "123456789"
            };
            var query = new QueryCollection(new Dictionary<string, StringValues>
            {
                ["keyword"] = "测试",
                ["accessToken"] = "secret-query-token"
            });
            var rawBody = """{"userLoginName":"alice","userPassword":"PlainPassword!","userShowName":"测试用户","nested":{"refreshToken":"rt-999"}}""";

            var requestParams = AuditDataSanitizer.BuildRequestParamsJson(
                routeValues,
                query,
                rawBody,
                isBodyTruncated: false,
                contentType: "application/json",
                contentLength: rawBody.Length,
                sensitiveFields,
                maxLength: 4096);

            Assert.NotNull(requestParams);
            Assert.Contains("\"id\":\"123456789\"", requestParams);
            Assert.Contains("\"keyword\":\"测试\"", requestParams);
            Assert.Contains("\"userShowName\":\"测试用户\"", requestParams);
            Assert.Contains("\"accessToken\":\"******\"", requestParams);
            Assert.Contains("\"userPassword\":\"******\"", requestParams);
            Assert.Contains("\"refreshToken\":\"******\"", requestParams);
            Assert.DoesNotContain("PlainPassword!", requestParams);
            Assert.DoesNotContain("secret-query-token", requestParams);
            Assert.DoesNotContain("rt-999", requestParams);
        }

        [Fact]
        public void AuditDataSanitizer_ParsesApiResponse_ExtractsLoginUser_And_MasksTokens()
        {
            var sensitiveFields = new AuditLogOptions().SensitiveFields;
            var responseJson = """
            {
              "success": true,
              "code": 200,
              "message": "操作成功",
              "data": {
                "accessToken": "jwt-access-secret",
                "refreshToken": "jwt-refresh-secret",
                "user": {
                  "id": "10086",
                  "userLoginName": "admin",
                  "userShowName": "系统管理员"
                }
              },
              "traceId": "trace-001"
            }
            """;

            var parsed = AuditDataSanitizer.ParseAndSanitizeResponse(
                Encoding.UTF8.GetBytes(responseJson),
                isStreamTruncated: false,
                totalBytesWritten: Encoding.UTF8.GetByteCount(responseJson),
                contentType: "application/json; charset=utf-8",
                sensitiveFields,
                maxLength: 4096,
                recordResponseResult: true);

            Assert.True(parsed.ApiSuccess);
            Assert.Equal(200, parsed.BusinessCode);
            Assert.Null(parsed.ErrorMessage);
            Assert.Equal(10086L, parsed.LoginUserId);
            Assert.Equal("admin", parsed.LoginUserName);
            Assert.NotNull(parsed.SanitizedResponse);
            Assert.Contains("系统管理员", parsed.SanitizedResponse);
            Assert.Contains("\"accessToken\":\"******\"", parsed.SanitizedResponse);
            Assert.Contains("\"refreshToken\":\"******\"", parsed.SanitizedResponse);
            Assert.DoesNotContain("jwt-access-secret", parsed.SanitizedResponse);
            Assert.DoesNotContain("jwt-refresh-secret", parsed.SanitizedResponse);
        }

        [Fact]
        public void AuditDataSanitizer_TruncatesLongText_Cleanly()
        {
            var longText = new string('A', 200);
            var truncated = AuditDataSanitizer.Truncate(longText, 50);

            Assert.NotNull(truncated);
            Assert.Equal(50, truncated.Length);
            Assert.EndsWith("...[truncated]", truncated);
        }

        [Fact]
        public async Task AuditLog_RecordsOperation_RequestParams_ResponseResult_Exceptions_And_EnforcesRbac()
        {
            using var factory = new TemplateApiFactory();
            using var client = factory.CreateClient();

            // 1. 初始化数据中心，确认 Sys_Audit_Log 已自动建表
            var initEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/DataCenter/init", new { }));
            Assert.True(initEnv.GetProperty("success").GetBoolean());
            var initializedTables = initEnv.GetProperty("data")
                .GetProperty("initializedTables")
                .EnumerateArray()
                .Select(x => x.GetString())
                .ToList();
            Assert.Contains("Sys_Audit_Log", initializedTables);

            // 2. 触发一次失败登录（密码错误），随后正常登录
            var failedLoginEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/SysUser/login", new
            {
                userLoginName = "admin",
                userPassword = "WrongPassword@999"
            }));
            Assert.False(failedLoginEnv.GetProperty("success").GetBoolean());

            var loginResp = await client.PostAsJsonAsync("/api/SysUser/login", new
            {
                userLoginName = "admin",
                userPassword = "Admin@123"
            });
            var loginEnv = await ReadEnvelopeAsync(loginResp);
            Assert.True(loginEnv.GetProperty("success").GetBoolean());
            var adminToken = loginEnv.GetProperty("data").GetProperty("accessToken").GetString()!;
            var adminRefreshToken = loginEnv.GetProperty("data").GetProperty("refreshToken").GetString()!;
            var adminUserId = loginEnv.GetProperty("data").GetProperty("user").GetProperty("id").GetString()!;

            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

            // 3. 新增用户并更新该用户（同时覆盖请求体、路由参数与返回值记录）
            var createResp = await client.PostAsJsonAsync("/api/SysUser", new
            {
                userLoginName = "audit_bob",
                userPassword = "BobPassword@123",
                userShowName = "审计测试用户",
                isEnabled = true
            });
            var createEnv = await ReadEnvelopeAsync(createResp);
            Assert.True(createEnv.GetProperty("success").GetBoolean());
            var bobId = createEnv.GetProperty("data").GetProperty("id").GetString()!;
            var createTraceId = createEnv.GetProperty("traceId").GetString()!;

            var updateResp = await client.PostAsJsonAsync($"/api/SysUser/update/{bobId}", new
            {
                userLoginName = "audit_bob",
                userShowName = "审计测试用户已修改",
                isEnabled = true
            });
            var updateEnv = await ReadEnvelopeAsync(updateResp);
            Assert.True(updateEnv.GetProperty("success").GetBoolean());

            // 4. 重复新增同名用户，触发服务层 InvalidOperationException（409），验证异常堆栈与失败状态记录
            var duplicateEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/SysUser", new
            {
                userLoginName = "audit_bob",
                userPassword = "BobPassword@456",
                isEnabled = true
            }));
            Assert.False(duplicateEnv.GetProperty("success").GetBoolean());
            Assert.Equal(409, duplicateEnv.GetProperty("code").GetInt32());
            var duplicateTraceId = duplicateEnv.GetProperty("traceId").GetString()!;

            // 5. 查询审计日志列表，并校验：
            //    - 审计日志查询接口本身不会产生新的审计日志（[IgnoreAuditLog]）
            //    - 各接口操作记录、请求参数、接口返回值、敏感信息脱敏、异常详情均正确
            var auditPageEnv1 = await ReadEnvelopeAsync(await client.GetAsync("/api/SysAuditLog?pageIndex=1&pageSize=50"));
            Assert.True(auditPageEnv1.GetProperty("success").GetBoolean());
            var totalCount1 = auditPageEnv1.GetProperty("data").GetProperty("totalCount").GetInt32();
            var items = auditPageEnv1.GetProperty("data").GetProperty("items").EnumerateArray().ToList();
            Assert.True(totalCount1 >= 5);

            // 再次查询审计日志列表，总数不应增长
            var auditPageEnv2 = await ReadEnvelopeAsync(await client.GetAsync("/api/SysAuditLog?pageIndex=1&pageSize=50"));
            Assert.Equal(totalCount1, auditPageEnv2.GetProperty("data").GetProperty("totalCount").GetInt32());

            // 5.1 校验失败登录日志：已记录尝试账号且密码已脱敏
            var failedLoginLog = items.First(i =>
                i.GetProperty("requestPath").GetString() == "/api/SysUser/login" &&
                !i.GetProperty("isSuccess").GetBoolean());
            Assert.Equal("用户管理", failedLoginLog.GetProperty("module").GetString());
            Assert.Equal("用户登录", failedLoginLog.GetProperty("operation").GetString());
            Assert.Equal("admin", failedLoginLog.GetProperty("userLoginName").GetString());
            Assert.Equal(400, failedLoginLog.GetProperty("businessCode").GetInt32());
            Assert.DoesNotContain("WrongPassword@999", failedLoginLog.GetProperty("requestParams").GetString());
            Assert.Contains("******", failedLoginLog.GetProperty("requestParams").GetString());

            // 5.2 校验成功登录日志：补充记录了 UserId/UserLoginName，密码与 Token 均脱敏
            var successLoginLog = items.First(i =>
                i.GetProperty("requestPath").GetString() == "/api/SysUser/login" &&
                i.GetProperty("isSuccess").GetBoolean());
            Assert.Equal(adminUserId, successLoginLog.GetProperty("userId").GetString());
            Assert.Equal("admin", successLoginLog.GetProperty("userLoginName").GetString());
            var loginReqParams = successLoginLog.GetProperty("requestParams").GetString()!;
            var loginRespResult = successLoginLog.GetProperty("responseResult").GetString()!;
            Assert.DoesNotContain("Admin@123", loginReqParams);
            Assert.DoesNotContain(adminToken, loginRespResult);
            Assert.DoesNotContain(adminRefreshToken, loginRespResult);
            Assert.Contains("\"accessToken\":\"******\"", loginRespResult);
            Assert.Contains("\"refreshToken\":\"******\"", loginRespResult);

            // 5.3 校验新增用户日志（按 traceId 精确检索）
            var createLog = items.First(i => i.GetProperty("traceId").GetString() == createTraceId);
            Assert.Equal("用户管理", createLog.GetProperty("module").GetString());
            Assert.Equal("新增", createLog.GetProperty("operation").GetString());
            Assert.Equal("POST", createLog.GetProperty("httpMethod").GetString());
            Assert.True(createLog.GetProperty("isSuccess").GetBoolean());
            Assert.Equal(200, createLog.GetProperty("businessCode").GetInt32());
            Assert.Equal(adminUserId, createLog.GetProperty("userId").GetString());
            Assert.Contains("audit_bob", createLog.GetProperty("requestParams").GetString());
            Assert.DoesNotContain("BobPassword@123", createLog.GetProperty("requestParams").GetString());
            Assert.Contains("审计测试用户", createLog.GetProperty("responseResult").GetString());
            Assert.Contains(bobId, createLog.GetProperty("responseResult").GetString());

            // 5.4 校验修改用户日志同时记录了路由参数 id 与请求体
            var updateLog = items.First(i => i.GetProperty("requestPath").GetString() == $"/api/SysUser/update/{bobId}");
            Assert.Equal("修改", updateLog.GetProperty("operation").GetString());
            var updateReqParams = updateLog.GetProperty("requestParams").GetString()!;
            Assert.Contains($"\"id\":\"{bobId}\"", updateReqParams);
            Assert.Contains("审计测试用户已修改", updateReqParams);
            Assert.Contains("审计测试用户已修改", updateLog.GetProperty("responseResult").GetString());

            // 5.5 校验异常日志包含失败码、错误消息与异常堆栈详情
            var exceptionLog = items.First(i => i.GetProperty("traceId").GetString() == duplicateTraceId);
            Assert.False(exceptionLog.GetProperty("isSuccess").GetBoolean());
            Assert.Equal(409, exceptionLog.GetProperty("businessCode").GetInt32());
            Assert.False(string.IsNullOrWhiteSpace(exceptionLog.GetProperty("errorMessage").GetString()));
            Assert.Contains("InvalidOperationException", exceptionLog.GetProperty("exceptionDetail").GetString());

            // 5.6 校验单条详情查询接口（不产生新日志）
            var detailId = createLog.GetProperty("id").GetString()!;
            var detailEnv = await ReadEnvelopeAsync(await client.GetAsync($"/api/SysAuditLog/{detailId}"));
            Assert.True(detailEnv.GetProperty("success").GetBoolean());
            Assert.Equal(createTraceId, detailEnv.GetProperty("data").GetProperty("traceId").GetString());

            // 6. 校验无权限普通用户无法查询或清理审计日志（403）
            client.DefaultRequestHeaders.Authorization = null;
            var bobLoginEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/SysUser/login", new
            {
                userLoginName = "audit_bob",
                userPassword = "BobPassword@123"
            }));
            var bobToken = bobLoginEnv.GetProperty("data").GetProperty("accessToken").GetString()!;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bobToken);

            var bobQueryDenied = await ReadEnvelopeAsync(await client.GetAsync("/api/SysAuditLog"));
            Assert.False(bobQueryDenied.GetProperty("success").GetBoolean());
            Assert.Equal(403, bobQueryDenied.GetProperty("code").GetInt32());

            var bobCleanupDenied = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/SysAuditLog/cleanup", new { retainDays = 0 }));
            Assert.False(bobCleanupDenied.GetProperty("success").GetBoolean());
            Assert.Equal(403, bobCleanupDenied.GetProperty("code").GetInt32());

            // 7. 管理员清理全部历史审计日志（retainDays = 0），清理动作本身会被记录为最新一条审计日志
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
            var cleanupEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/SysAuditLog/cleanup", new { retainDays = 0 }));
            Assert.True(cleanupEnv.GetProperty("success").GetBoolean());
            Assert.True(cleanupEnv.GetProperty("data").GetProperty("deletedCount").GetInt32() >= totalCount1);

            var afterCleanupEnv = await ReadEnvelopeAsync(await client.GetAsync("/api/SysAuditLog?pageIndex=1&pageSize=20"));
            var remainingItems = afterCleanupEnv.GetProperty("data").GetProperty("items").EnumerateArray().ToList();
            Assert.Single(remainingItems);
            Assert.Equal("清理历史审计日志", remainingItems[0].GetProperty("operation").GetString());
        }

        [Fact]
        public async Task AuditLog_RecordsTenantId_And_RespectsRecordGetRequestsFalse()
        {
            using var factory = new TemplateApiFactory(
                extraConfig: new Dictionary<string, string?>
                {
                    ["AuditLog:RecordGetRequests"] = "false"
                });
            using var client = factory.CreateClient();

            await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/DataCenter/init", new { }));

            // 登录并绑定 tenant-a
            var loginEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/SysUser/login", new
            {
                userLoginName = "admin",
                userPassword = "Admin@123",
                tenantId = "tenant-a"
            }));
            Assert.True(loginEnv.GetProperty("success").GetBoolean());
            var token = loginEnv.GetProperty("data").GetProperty("accessToken").GetString()!;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            // 调用无方法级 [AuditLog] 的 GET 接口（BaseCrudController.QueryList），RecordGetRequests=false 时不应记录
            var listEnv = await ReadEnvelopeAsync(await client.GetAsync("/api/SysUser/list"));
            Assert.True(listEnv.GetProperty("success").GetBoolean());

            // 调用写接口，应记录且包含 TenantId = tenant-a
            var createRoleEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/SysRole", new
            {
                roleCode = "auditor",
                roleName = "审计员",
                isEnabled = true
            }));
            Assert.True(createRoleEnv.GetProperty("success").GetBoolean());

            var auditPageEnv = await ReadEnvelopeAsync(await client.GetAsync("/api/SysAuditLog?pageIndex=1&pageSize=50"));
            var items = auditPageEnv.GetProperty("data").GetProperty("items").EnumerateArray().ToList();

            Assert.DoesNotContain(items, i => i.GetProperty("requestPath").GetString() == "/api/SysUser/list");

            var createRoleLog = items.First(i => i.GetProperty("requestPath").GetString() == "/api/SysRole");
            Assert.Equal("tenant-a", createRoleLog.GetProperty("tenantId").GetString());
            Assert.Equal("角色管理", createRoleLog.GetProperty("module").GetString());
            Assert.Equal("新增", createRoleLog.GetProperty("operation").GetString());
        }

        private static async Task<JsonElement> ReadEnvelopeAsync(HttpResponseMessage response)
        {
            var json = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.Clone();
        }
    }
}
