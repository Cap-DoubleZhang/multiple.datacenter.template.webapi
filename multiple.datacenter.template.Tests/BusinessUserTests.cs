using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace multiple.datacenter.template.Tests
{
    public sealed class BusinessUserTests
    {
        [Fact]
        public async Task BusinessUser_Crud_DisableEnable_And_Validation_WorkEndToEnd()
        {
            using var factory = new TemplateApiFactory();
            using var client = factory.CreateClient();

            // 1. 初始化数据中心，确认 Business_User 自动建表并在状态接口中可见
            var initEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/DataCenter/init", new { }));
            Assert.True(initEnv.GetProperty("success").GetBoolean());
            var initializedTables = initEnv.GetProperty("data")
                .GetProperty("initializedTables")
                .EnumerateArray()
                .Select(x => x.GetString())
                .ToList();
            Assert.Contains("Business_User", initializedTables);

            var statusEnv = await ReadEnvelopeAsync(await client.GetAsync("/api/DataCenter/status"));
            Assert.True(statusEnv.GetProperty("success").GetBoolean());
            var bizUserTableStatus = statusEnv.GetProperty("data")
                .GetProperty("tables")
                .EnumerateArray()
                .First(t => t.GetProperty("tableName").GetString() == "Business_User");
            Assert.True(bizUserTableStatus.GetProperty("exists").GetBoolean());

            // 2. 使用绑定 tenant-a 的管理员登录，验证 BusinessUser 始终路由到数据中心库（不受账套切换影响）
            var adminLogin = await LoginAsync(client, "admin", "Admin@123", tenantId: "tenant-a");
            var adminToken = adminLogin.GetProperty("accessToken").GetString()!;
            var adminUserId = adminLogin.GetProperty("user").GetProperty("id").GetString()!;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

            // 3. 新增业务用户（校验返回结构不含密码、长整型 ID 为字符串、CreateBy 自动填充）
            var createAliceEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/BusinessUser", new
            {
                userLoginName = "biz_alice",
                userPassword = "AlicePassword@123",
                userShowName = "业务用户Alice",
                phone = "13800138001",
                email = "alice@business.local",
                isEnabled = true,
                descripts = "初始备注"
            }));
            Assert.True(createAliceEnv.GetProperty("success").GetBoolean(), createAliceEnv.ToString());
            var aliceData = createAliceEnv.GetProperty("data");
            var aliceId = aliceData.GetProperty("id").GetString()!;
            var createTraceId = createAliceEnv.GetProperty("traceId").GetString()!;
            Assert.Equal(JsonValueKind.String, aliceData.GetProperty("id").ValueKind);
            Assert.Equal("biz_alice", aliceData.GetProperty("userLoginName").GetString());
            Assert.Equal("业务用户Alice", aliceData.GetProperty("userShowName").GetString());
            Assert.Equal("13800138001", aliceData.GetProperty("phone").GetString());
            Assert.Equal("alice@business.local", aliceData.GetProperty("email").GetString());
            Assert.True(aliceData.GetProperty("isEnabled").GetBoolean());
            Assert.Equal(adminUserId, aliceData.GetProperty("createBy").GetString());
            Assert.False(aliceData.TryGetProperty("userPassword", out _));

            // 3.1 重复登录名返回 409，密码过短返回 400
            var duplicateEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/BusinessUser", new
            {
                userLoginName = "biz_alice",
                userPassword = "AnotherPassword@123",
                isEnabled = true
            }));
            Assert.False(duplicateEnv.GetProperty("success").GetBoolean());
            Assert.Equal(409, duplicateEnv.GetProperty("code").GetInt32());

            var shortPwdEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/BusinessUser", new
            {
                userLoginName = "biz_shortpwd",
                userPassword = "123",
                isEnabled = true
            }));
            Assert.False(shortPwdEnv.GetProperty("success").GetBoolean());
            Assert.Equal(400, shortPwdEnv.GetProperty("code").GetInt32());

            // 3.2 新增第二个业务用户
            var createBobEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/BusinessUser", new
            {
                userLoginName = "biz_bob",
                userPassword = "BobPassword@123",
                userShowName = "业务用户Bob",
                phone = "13900139002",
                email = "bob@business.local",
                isEnabled = true
            }));
            Assert.True(createBobEnv.GetProperty("success").GetBoolean(), createBobEnv.ToString());
            var bobId = createBobEnv.GetProperty("data").GetProperty("id").GetString()!;

            // 4. 分页条件查询、全量列表与主键详情查询
            var pageByKeywordEnv = await ReadEnvelopeAsync(await client.GetAsync("/api/BusinessUser?keyword=13800138001&pageIndex=1&pageSize=10"));
            Assert.True(pageByKeywordEnv.GetProperty("success").GetBoolean());
            Assert.Equal(1, pageByKeywordEnv.GetProperty("data").GetProperty("totalCount").GetInt32());
            Assert.Equal(aliceId, pageByKeywordEnv.GetProperty("data").GetProperty("items")[0].GetProperty("id").GetString());

            var listEnv = await ReadEnvelopeAsync(await client.GetAsync("/api/BusinessUser/list"));
            Assert.True(listEnv.GetProperty("success").GetBoolean());
            Assert.Equal(2, listEnv.GetProperty("data").GetArrayLength());

            var detailEnv = await ReadEnvelopeAsync(await client.GetAsync($"/api/BusinessUser/{aliceId}"));
            Assert.True(detailEnv.GetProperty("success").GetBoolean());
            Assert.Equal("biz_alice", detailEnv.GetProperty("data").GetProperty("userLoginName").GetString());

            // 5. 修改业务用户（不传密码保留原密码，校验 UpdateBy 填充及重名拦截）
            var updateAliceEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync($"/api/BusinessUser/update/{aliceId}", new
            {
                userLoginName = "biz_alice",
                userShowName = "Alice已更新",
                phone = "13800138999",
                email = "alice.updated@business.local",
                isEnabled = true,
                descripts = "更新后的备注"
            }));
            Assert.True(updateAliceEnv.GetProperty("success").GetBoolean(), updateAliceEnv.ToString());
            Assert.Equal("Alice已更新", updateAliceEnv.GetProperty("data").GetProperty("userShowName").GetString());
            Assert.Equal("13800138999", updateAliceEnv.GetProperty("data").GetProperty("phone").GetString());
            Assert.Equal("alice.updated@business.local", updateAliceEnv.GetProperty("data").GetProperty("email").GetString());
            Assert.Equal("更新后的备注", updateAliceEnv.GetProperty("data").GetProperty("descripts").GetString());
            Assert.Equal(adminUserId, updateAliceEnv.GetProperty("data").GetProperty("updateBy").GetString());

            var updateConflictEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync($"/api/BusinessUser/update/{aliceId}", new
            {
                userLoginName = "biz_bob",
                isEnabled = true
            }));
            Assert.False(updateConflictEnv.GetProperty("success").GetBoolean());
            Assert.Equal(409, updateConflictEnv.GetProperty("code").GetInt32());

            // 6. 禁用、启用、状态变更与批量启停
            var disableEnv = await ReadEnvelopeAsync(await client.PostAsync($"/api/BusinessUser/{aliceId}/disable", null));
            Assert.True(disableEnv.GetProperty("success").GetBoolean());
            Assert.False(disableEnv.GetProperty("data").GetProperty("isEnabled").GetBoolean());

            var disabledPageEnv = await ReadEnvelopeAsync(await client.GetAsync("/api/BusinessUser?isEnabled=false"));
            Assert.True(disabledPageEnv.GetProperty("success").GetBoolean());
            Assert.Equal(1, disabledPageEnv.GetProperty("data").GetProperty("totalCount").GetInt32());
            Assert.Equal(aliceId, disabledPageEnv.GetProperty("data").GetProperty("items")[0].GetProperty("id").GetString());

            var enableEnv = await ReadEnvelopeAsync(await client.PostAsync($"/api/BusinessUser/{aliceId}/enable", null));
            Assert.True(enableEnv.GetProperty("success").GetBoolean());
            Assert.True(enableEnv.GetProperty("data").GetProperty("isEnabled").GetBoolean());

            var statusOffEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync($"/api/BusinessUser/{aliceId}/status", new
            {
                isEnabled = false
            }));
            Assert.True(statusOffEnv.GetProperty("success").GetBoolean());
            Assert.False(statusOffEnv.GetProperty("data").GetProperty("isEnabled").GetBoolean());

            var batchDisableEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/BusinessUser/disable/batch", new[]
            {
                aliceId,
                bobId
            }));
            Assert.True(batchDisableEnv.GetProperty("success").GetBoolean());
            Assert.Equal(2, batchDisableEnv.GetProperty("data").GetProperty("affectedCount").GetInt32());

            var allDisabledPageEnv = await ReadEnvelopeAsync(await client.GetAsync("/api/BusinessUser?isEnabled=false"));
            Assert.Equal(2, allDisabledPageEnv.GetProperty("data").GetProperty("totalCount").GetInt32());

            var batchEnableEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/BusinessUser/enable/batch", new[]
            {
                aliceId,
                bobId
            }));
            Assert.True(batchEnableEnv.GetProperty("success").GetBoolean());
            Assert.Equal(2, batchEnableEnv.GetProperty("data").GetProperty("affectedCount").GetInt32());

            var emptyBatchDisableEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/BusinessUser/disable/batch", Array.Empty<long>()));
            Assert.False(emptyBatchDisableEnv.GetProperty("success").GetBoolean());
            Assert.Equal(400, emptyBatchDisableEnv.GetProperty("code").GetInt32());

            var notFoundDisableEnv = await ReadEnvelopeAsync(await client.PostAsync("/api/BusinessUser/999999999/disable", null));
            Assert.False(notFoundDisableEnv.GetProperty("success").GetBoolean());
            Assert.Equal(404, notFoundDisableEnv.GetProperty("code").GetInt32());

            // 7. 单条软删除与批量软删除
            var deleteAliceEnv = await ReadEnvelopeAsync(await client.PostAsync($"/api/BusinessUser/delete/{aliceId}", null));
            Assert.True(deleteAliceEnv.GetProperty("success").GetBoolean());

            var deletedDetailEnv = await ReadEnvelopeAsync(await client.GetAsync($"/api/BusinessUser/{aliceId}"));
            Assert.False(deletedDetailEnv.GetProperty("success").GetBoolean());
            Assert.Equal(404, deletedDetailEnv.GetProperty("code").GetInt32());

            var disableDeletedEnv = await ReadEnvelopeAsync(await client.PostAsync($"/api/BusinessUser/{aliceId}/disable", null));
            Assert.False(disableDeletedEnv.GetProperty("success").GetBoolean());
            Assert.Equal(404, disableDeletedEnv.GetProperty("code").GetInt32());

            var deleteBatchEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/BusinessUser/delete/batch", new[]
            {
                bobId
            }));
            Assert.True(deleteBatchEnv.GetProperty("success").GetBoolean());
            Assert.Equal(1, deleteBatchEnv.GetProperty("data").GetProperty("deletedCount").GetInt32());

            // 8. 校验审计日志已记录新增操作且密码已脱敏
            var auditPageEnv = await ReadEnvelopeAsync(await client.GetAsync("/api/SysAuditLog?pageIndex=1&pageSize=50"));
            Assert.True(auditPageEnv.GetProperty("success").GetBoolean());
            var createAuditLog = auditPageEnv.GetProperty("data")
                .GetProperty("items")
                .EnumerateArray()
                .First(i => i.GetProperty("traceId").GetString() == createTraceId);
            Assert.Equal("业务用户管理", createAuditLog.GetProperty("module").GetString());
            Assert.DoesNotContain("AlicePassword@123", createAuditLog.GetProperty("requestParams").GetString());
            Assert.Contains("\"userPassword\":\"******\"", createAuditLog.GetProperty("requestParams").GetString());
        }

        [Fact]
        public async Task BusinessUser_RbacPermissions_EnforcedCorrectly()
        {
            using var factory = new TemplateApiFactory();
            using var client = factory.CreateClient();

            var initEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/DataCenter/init", new { }));
            Assert.True(initEnv.GetProperty("success").GetBoolean());

            // 1. 未认证访问返回 401
            var unauthEnv = await ReadEnvelopeAsync(await client.GetAsync("/api/BusinessUser"));
            Assert.False(unauthEnv.GetProperty("success").GetBoolean());
            Assert.Equal(401, unauthEnv.GetProperty("code").GetInt32());

            // 2. 管理员创建一个无权限普通系统用户，以及一条业务用户记录
            var adminLogin = await LoginAsync(client, "admin", "Admin@123");
            var adminToken = adminLogin.GetProperty("accessToken").GetString()!;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

            var createSysUserEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/SysUser", new
            {
                userLoginName = "biz_operator",
                userPassword = "Operator@123",
                userShowName = "业务用户操作员",
                isEnabled = true
            }));
            Assert.True(createSysUserEnv.GetProperty("success").GetBoolean());
            var operatorId = createSysUserEnv.GetProperty("data").GetProperty("id").GetString()!;

            var createBizUserEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/BusinessUser", new
            {
                userLoginName = "biz_target",
                userPassword = "Target@123",
                userShowName = "目标用户",
                isEnabled = true
            }));
            Assert.True(createBizUserEnv.GetProperty("success").GetBoolean());
            var targetId = createBizUserEnv.GetProperty("data").GetProperty("id").GetString()!;

            // 3. 普通系统用户未获授权时，对查询/新增/修改/禁用/删除均返回 403
            client.DefaultRequestHeaders.Authorization = null;
            var operatorLogin = await LoginAsync(client, "biz_operator", "Operator@123");
            var operatorToken = operatorLogin.GetProperty("accessToken").GetString()!;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", operatorToken);

            Assert.Equal(403, (await ReadEnvelopeAsync(await client.GetAsync("/api/BusinessUser/list"))).GetProperty("code").GetInt32());
            Assert.Equal(403, (await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/BusinessUser", new
            {
                userLoginName = "biz_denied",
                userPassword = "Denied@123",
                isEnabled = true
            }))).GetProperty("code").GetInt32());
            Assert.Equal(403, (await ReadEnvelopeAsync(await client.PostAsync($"/api/BusinessUser/{targetId}/disable", null))).GetProperty("code").GetInt32());
            Assert.Equal(403, (await ReadEnvelopeAsync(await client.PostAsync($"/api/BusinessUser/delete/{targetId}", null))).GetProperty("code").GetInt32());

            // 4. 管理员仅授予 sys:business-user:list 与 sys:business-user:disable 权限
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
            var menusEnv = await ReadEnvelopeAsync(await client.GetAsync("/api/SysMenu/list"));
            var allMenus = menusEnv.GetProperty("data").EnumerateArray().ToList();
            var listMenuId = allMenus.First(m => m.GetProperty("permCode").GetString() == "sys:business-user:list").GetProperty("id").GetString()!;
            var disableMenuId = allMenus.First(m => m.GetProperty("permCode").GetString() == "sys:business-user:disable").GetProperty("id").GetString()!;

            var assignResp = await ReadEnvelopeAsync(await client.PostAsJsonAsync($"/api/SysUser/{operatorId}/menus", new
            {
                menuIds = new[] { listMenuId, disableMenuId }
            }));
            Assert.True(assignResp.GetProperty("success").GetBoolean());

            // 5. 授权实时生效：可查询与禁用，但新增与删除仍为 403
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", operatorToken);
            var allowedListEnv = await ReadEnvelopeAsync(await client.GetAsync("/api/BusinessUser/list"));
            Assert.True(allowedListEnv.GetProperty("success").GetBoolean());

            var allowedDisableEnv = await ReadEnvelopeAsync(await client.PostAsync($"/api/BusinessUser/{targetId}/disable", null));
            Assert.True(allowedDisableEnv.GetProperty("success").GetBoolean());
            Assert.False(allowedDisableEnv.GetProperty("data").GetProperty("isEnabled").GetBoolean());

            var deniedDeleteEnv = await ReadEnvelopeAsync(await client.PostAsync($"/api/BusinessUser/delete/{targetId}", null));
            Assert.False(deniedDeleteEnv.GetProperty("success").GetBoolean());
            Assert.Equal(403, deniedDeleteEnv.GetProperty("code").GetInt32());
        }

        private static async Task<JsonElement> LoginAsync(
            HttpClient client,
            string userName,
            string password,
            string? tenantId = null)
        {
            var resp = await client.PostAsJsonAsync("/api/SysUser/login", new
            {
                userLoginName = userName,
                userPassword = password,
                tenantId
            });
            var env = await ReadEnvelopeAsync(resp);
            Assert.True(env.GetProperty("success").GetBoolean(), env.ToString());
            return env.GetProperty("data");
        }

        private static async Task<JsonElement> ReadEnvelopeAsync(HttpResponseMessage response)
        {
            var json = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.Clone();
        }
    }
}
