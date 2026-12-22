using Microsoft.Extensions.DependencyInjection;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using multiple.datacenter.template.IService.Business.System;
using Xunit;

namespace multiple.datacenter.template.Tests
{
    public sealed class BusinessTenantSelectionTests
    {
        [Fact]
        public async Task BusinessAuth_GetTenants_AnonymousSelection_Login_And_SwitchTenant_WorkEndToEnd()
        {
            using var dcFactory = new TemplateApiFactory();
            using var dcClient = dcFactory.CreateClient();
            using var bizFactory = new BusinessApiFactory(dcFactory.TempDir);
            using var bizClient = bizFactory.CreateClient();

            // 1. 初始化数据中心
            var dcInitEnv = await ReadEnvelopeAsync(await dcClient.PostAsJsonAsync("/api/DataCenter/init", new { }));
            Assert.True(dcInitEnv.GetProperty("success").GetBoolean(), dcInitEnv.ToString());

            // 2. 在动态账套创建前先匿名访问业务端可选账套接口（预热 bizFactory 缓存，验证后续跨进程新增可实时刷新）
            var initialTenantsEnv = await ReadEnvelopeAsync(await bizClient.GetAsync("/api/BusinessAuth/tenants"));
            Assert.True(initialTenantsEnv.GetProperty("success").GetBoolean(), initialTenantsEnv.ToString());
            var initialCodes = initialTenantsEnv.GetProperty("data")
                .EnumerateArray()
                .Select(x => x.GetProperty("tenantCode").GetString()!)
                .ToList();
            Assert.Contains("tenant-a", initialCodes);
            Assert.Contains("tenant-b", initialCodes);

            // 3. 管理员登录数据中心，创建多种状态的动态账套与业务用户
            var sysAdminLogin = await LoginSysAdminAsync(dcClient);
            dcClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", sysAdminLogin.GetProperty("accessToken").GetString()!);

            var acct1CreateEnv = await ReadEnvelopeAsync(await dcClient.PostAsJsonAsync("/api/SysTenant", new
            {
                tenantCode = "acct-select-01",
                tenantName = "华东一号账套",
                databaseName = "tenant_select_01",
                autoInitializeDatabase = true,
                isEnabled = true
            }));
            Assert.True(acct1CreateEnv.GetProperty("success").GetBoolean(), acct1CreateEnv.ToString());
            var acct1Id = acct1CreateEnv.GetProperty("data").GetProperty("id").GetString()!;

            var acct2CreateEnv = await ReadEnvelopeAsync(await dcClient.PostAsJsonAsync("/api/SysTenant", new
            {
                tenantCode = "acct-select-02",
                tenantName = "华南二号账套",
                databaseName = "tenant_select_02",
                expireTime = DateTime.Now.AddDays(30),
                autoInitializeDatabase = true,
                isEnabled = true
            }));
            Assert.True(acct2CreateEnv.GetProperty("success").GetBoolean(), acct2CreateEnv.ToString());

            var disabledCreateEnv = await ReadEnvelopeAsync(await dcClient.PostAsJsonAsync("/api/SysTenant", new
            {
                tenantCode = "acct-disabled",
                tenantName = "停用账套",
                databaseName = "tenant_select_disabled",
                autoInitializeDatabase = false,
                isEnabled = false
            }));
            Assert.True(disabledCreateEnv.GetProperty("success").GetBoolean(), disabledCreateEnv.ToString());

            var expiredCreateEnv = await ReadEnvelopeAsync(await dcClient.PostAsJsonAsync("/api/SysTenant", new
            {
                tenantCode = "acct-expired",
                tenantName = "过期账套",
                databaseName = "tenant_select_expired",
                expireTime = DateTime.Now.AddMinutes(-10),
                autoInitializeDatabase = false,
                isEnabled = true
            }));
            Assert.True(expiredCreateEnv.GetProperty("success").GetBoolean(), expiredCreateEnv.ToString());

            // 4. 匿名查询可选账套列表：仅返回启用且未过期的账套，不泄露任何数据库连接/凭证字段
            var tenantsEnv = await ReadEnvelopeAsync(await bizClient.GetAsync("/api/BusinessAuth/tenants"));
            Assert.True(tenantsEnv.GetProperty("success").GetBoolean(), tenantsEnv.ToString());
            var tenantItems = tenantsEnv.GetProperty("data").EnumerateArray().ToList();
            var tenantCodes = tenantItems.Select(x => x.GetProperty("tenantCode").GetString()!).ToList();

            Assert.Contains("acct-select-01", tenantCodes);
            Assert.Contains("acct-select-02", tenantCodes);
            Assert.DoesNotContain("acct-disabled", tenantCodes);
            Assert.DoesNotContain("acct-expired", tenantCodes);

            var acct1Option = Assert.Single(tenantItems, x => x.GetProperty("tenantCode").GetString() == "acct-select-01");
            Assert.Equal("华东一号账套", acct1Option.GetProperty("tenantName").GetString());
            Assert.True(acct1Option.GetProperty("isInitialized").GetBoolean());
            Assert.False(acct1Option.TryGetProperty("databaseName", out _));
            Assert.False(acct1Option.TryGetProperty("connectionString", out _));
            Assert.False(acct1Option.TryGetProperty("dbPassword", out _));
            Assert.False(acct1Option.TryGetProperty("dbPasswordEncrypted", out _));
            Assert.False(acct1Option.TryGetProperty("dbServer", out _));

            // 4.1 关键字过滤（按名称与按编码忽略大小写）
            var filterByNameEnv = await ReadEnvelopeAsync(
                await bizClient.GetAsync($"/api/BusinessAuth/tenants?keyword={Uri.EscapeDataString("华东一号")}"));
            Assert.True(filterByNameEnv.GetProperty("success").GetBoolean(), filterByNameEnv.ToString());
            var filteredByName = filterByNameEnv.GetProperty("data").EnumerateArray().ToList();
            Assert.Single(filteredByName);
            Assert.Equal("acct-select-01", filteredByName[0].GetProperty("tenantCode").GetString());

            var filterByCodeEnv = await ReadEnvelopeAsync(
                await bizClient.GetAsync("/api/BusinessAuth/tenants?keyword=ACCT-SELECT-02"));
            Assert.True(filterByCodeEnv.GetProperty("success").GetBoolean(), filterByCodeEnv.ToString());
            var filteredByCode = filterByCodeEnv.GetProperty("data").EnumerateArray().ToList();
            Assert.Single(filteredByCode);
            Assert.Equal("acct-select-02", filteredByCode[0].GetProperty("tenantCode").GetString());
            Assert.Equal("华南二号账套", filteredByCode[0].GetProperty("tenantName").GetString());

            // 5. 创建业务用户并授予 business_admin 角色
            var createBizUserEnv = await ReadEnvelopeAsync(await dcClient.PostAsJsonAsync("/api/BusinessUser", new
            {
                userLoginName = "biz_selector",
                userPassword = "BizSelect@123",
                userShowName = "选账套测试员",
                isEnabled = true
            }));
            Assert.True(createBizUserEnv.GetProperty("success").GetBoolean(), createBizUserEnv.ToString());
            var bizUserId = createBizUserEnv.GetProperty("data").GetProperty("id").GetString()!;

            long businessAdminRoleId;
            using (var scope = dcFactory.Services.CreateScope())
            {
                var roleService = scope.ServiceProvider.GetRequiredService<IBusinessRoleService>();
                var roles = await roleService.QueryListAsync();
                businessAdminRoleId = Assert.Single(roles, r => r.RoleCode == "business_admin").Id;
            }

            var assignRoleEnv = await ReadEnvelopeAsync(await dcClient.PostAsJsonAsync(
                $"/api/BusinessUser/{bizUserId}/roles",
                new { roleIds = new[] { businessAdminRoleId } }));
            Assert.True(assignRoleEnv.GetProperty("success").GetBoolean(), assignRoleEnv.ToString());

            // 6. 使用从 /api/BusinessAuth/tenants 选出的 tenantCode 登录业务端
            var selectedTenantCode = acct1Option.GetProperty("tenantCode").GetString()!;
            var loginEnv = await ReadEnvelopeAsync(await bizClient.PostAsJsonAsync("/api/BusinessAuth/login", new
            {
                userLoginName = "biz_selector",
                userPassword = "BizSelect@123",
                tenantId = selectedTenantCode
            }));
            Assert.True(loginEnv.GetProperty("success").GetBoolean(), loginEnv.ToString());
            var loginData = loginEnv.GetProperty("data");
            Assert.Equal("acct-select-01", loginData.GetProperty("tenantId").GetString());
            Assert.Equal("华东一号账套", loginData.GetProperty("tenantName").GetString());

            // 6.1 验证匿名访问切换账套接口被拒绝（401）
            var anonSwitchEnv = await ReadEnvelopeAsync(await bizClient.PostAsJsonAsync("/api/BusinessAuth/switch-tenant", new
            {
                tenantId = "acct-select-02"
            }));
            Assert.False(anonSwitchEnv.GetProperty("success").GetBoolean());
            Assert.Equal(401, anonSwitchEnv.GetProperty("code").GetInt32());

            // 6.2 携带账套 1 令牌调用 /me 与写入物料，确认路由至账套 1
            bizClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", loginData.GetProperty("accessToken").GetString()!);

            var me1Env = await ReadEnvelopeAsync(await bizClient.GetAsync("/api/BusinessAuth/me"));
            Assert.True(me1Env.GetProperty("success").GetBoolean(), me1Env.ToString());
            Assert.Equal("acct-select-01", me1Env.GetProperty("data").GetProperty("tenantId").GetString());
            Assert.Equal("华东一号账套", me1Env.GetProperty("data").GetProperty("tenantName").GetString());

            var createMat1Env = await ReadEnvelopeAsync(await bizClient.PostAsJsonAsync("/api/Material", new
            {
                materialCode = "MAT-ACCT1-001",
                isEnabled = true
            }));
            Assert.True(createMat1Env.GetProperty("success").GetBoolean(), createMat1Env.ToString());

            // 7. 已登录用户切换至账套 2，验证新令牌绑定账套 2 且数据与账套 1 隔离
            var switchEnv = await ReadEnvelopeAsync(await bizClient.PostAsJsonAsync("/api/BusinessAuth/switch-tenant", new
            {
                tenantId = "acct-select-02"
            }));
            Assert.True(switchEnv.GetProperty("success").GetBoolean(), switchEnv.ToString());
            var switchData = switchEnv.GetProperty("data");
            Assert.Equal("acct-select-02", switchData.GetProperty("tenantId").GetString());
            Assert.Equal("华南二号账套", switchData.GetProperty("tenantName").GetString());

            bizClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", switchData.GetProperty("accessToken").GetString()!);

            var me2Env = await ReadEnvelopeAsync(await bizClient.GetAsync("/api/BusinessAuth/me"));
            Assert.True(me2Env.GetProperty("success").GetBoolean(), me2Env.ToString());
            Assert.Equal("acct-select-02", me2Env.GetProperty("data").GetProperty("tenantId").GetString());
            Assert.Equal("华南二号账套", me2Env.GetProperty("data").GetProperty("tenantName").GetString());

            var matList2Env = await ReadEnvelopeAsync(await bizClient.GetAsync("/api/Material/list"));
            Assert.True(matList2Env.GetProperty("success").GetBoolean(), matList2Env.ToString());
            Assert.Empty(matList2Env.GetProperty("data").EnumerateArray());

            // 7.1 切换至禁用/过期/不存在账套应被拒绝
            var switchDisabledEnv = await ReadEnvelopeAsync(await bizClient.PostAsJsonAsync("/api/BusinessAuth/switch-tenant", new
            {
                tenantId = "acct-disabled"
            }));
            Assert.False(switchDisabledEnv.GetProperty("success").GetBoolean());
            Assert.Equal(401, switchDisabledEnv.GetProperty("code").GetInt32());

            var switchUnknownEnv = await ReadEnvelopeAsync(await bizClient.PostAsJsonAsync("/api/BusinessAuth/switch-tenant", new
            {
                tenantId = "acct-not-exist"
            }));
            Assert.False(switchUnknownEnv.GetProperty("success").GetBoolean());
            Assert.Equal(400, switchUnknownEnv.GetProperty("code").GetInt32());

            // 8. 数据中心禁用账套 1 后，业务端可选账套列表实时移除该账套
            var disableAcct1Env = await ReadEnvelopeAsync(await dcClient.PostAsync($"/api/SysTenant/{acct1Id}/disable", null));
            Assert.True(disableAcct1Env.GetProperty("success").GetBoolean(), disableAcct1Env.ToString());

            bizClient.DefaultRequestHeaders.Authorization = null;
            var tenantsAfterDisableEnv = await ReadEnvelopeAsync(await bizClient.GetAsync("/api/BusinessAuth/tenants"));
            Assert.True(tenantsAfterDisableEnv.GetProperty("success").GetBoolean(), tenantsAfterDisableEnv.ToString());
            var codesAfterDisable = tenantsAfterDisableEnv.GetProperty("data")
                .EnumerateArray()
                .Select(x => x.GetProperty("tenantCode").GetString()!)
                .ToList();
            Assert.DoesNotContain("acct-select-01", codesAfterDisable);
            Assert.Contains("acct-select-02", codesAfterDisable);

            // 8.1 尝试用已禁用账套通过 X-Tenant-Id 请求头登录应被拒绝
            using var headerLoginReq = new HttpRequestMessage(HttpMethod.Post, "/api/BusinessAuth/login")
            {
                Content = JsonContent.Create(new
                {
                    userLoginName = "biz_selector",
                    userPassword = "BizSelect@123"
                })
            };
            headerLoginReq.Headers.Add("X-Tenant-Id", "acct-select-01");
            var headerDisabledLoginEnv = await ReadEnvelopeAsync(await bizClient.SendAsync(headerLoginReq));
            Assert.False(headerDisabledLoginEnv.GetProperty("success").GetBoolean());
            Assert.Equal(403, headerDisabledLoginEnv.GetProperty("code").GetInt32());
        }

        private static async Task<JsonElement> LoginSysAdminAsync(HttpClient dcClient)
        {
            var resp = await dcClient.PostAsJsonAsync("/api/SysUser/login", new
            {
                userLoginName = "admin",
                userPassword = "Admin@123"
            });
            var env = await ReadEnvelopeAsync(resp);
            Assert.True(env.GetProperty("success").GetBoolean(), env.ToString());
            return env.GetProperty("data");
        }

        private static async Task<JsonElement> ReadEnvelopeAsync(HttpResponseMessage response)
        {
            var raw = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(raw);
            return doc.RootElement.Clone();
        }
    }
}
