using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace multiple.datacenter.template.Tests
{
    public sealed class TemplateIntegrationTests
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        [Fact]
        public async Task DataCenterInit_InProduction_RequiresInitKeyOrAdmin()
        {
            using var factory = new TemplateApiFactory(
                environmentName: "Production",
                initKey: "prod-secret-init-key");
            using var client = factory.CreateClient();

            // 1. 匿名无 X-Init-Key 调用会被拒绝（401）
            var unauthResp = await client.PostAsJsonAsync("/api/DataCenter/init", new { });
            var unauthJson = await ReadEnvelopeAsync(unauthResp);
            Assert.False(unauthJson.GetProperty("success").GetBoolean());
            Assert.Equal(401, unauthJson.GetProperty("code").GetInt32());
            Assert.False(string.IsNullOrWhiteSpace(unauthJson.GetProperty("traceId").GetString()));

            // 2. 携带错误 X-Init-Key 同样被拒绝
            using var wrongKeyReq = new HttpRequestMessage(HttpMethod.Post, "/api/DataCenter/init")
            {
                Content = JsonContent.Create(new { })
            };
            wrongKeyReq.Headers.Add("X-Init-Key", "wrong-key");
            var wrongKeyResp = await client.SendAsync(wrongKeyReq);
            var wrongKeyJson = await ReadEnvelopeAsync(wrongKeyResp);
            Assert.False(wrongKeyJson.GetProperty("success").GetBoolean());
            Assert.Equal(401, wrongKeyJson.GetProperty("code").GetInt32());

            // 3. 携带正确 X-Init-Key 成功初始化
            using var validKeyReq = new HttpRequestMessage(HttpMethod.Post, "/api/DataCenter/init")
            {
                Content = JsonContent.Create(new { })
            };
            validKeyReq.Headers.Add("X-Init-Key", "prod-secret-init-key");
            var validKeyResp = await client.SendAsync(validKeyReq);
            var validKeyJson = await ReadEnvelopeAsync(validKeyResp);
            Assert.True(validKeyJson.GetProperty("success").GetBoolean());
            Assert.True(validKeyJson.GetProperty("data").GetProperty("adminCreated").GetBoolean());

            // 4. 健康检查 /health 正常返回 Healthy
            var healthResp = await client.GetAsync("/health");
            healthResp.EnsureSuccessStatusCode();
            var healthBody = await healthResp.Content.ReadAsStringAsync();
            using var healthDoc = JsonDocument.Parse(healthBody);
            Assert.Equal("Healthy", healthDoc.RootElement.GetProperty("status").GetString());
        }

        [Fact]
        public async Task AuthLifecycle_RefreshRotation_Logout_And_ChangePassword_InvalidateTokensImmediately()
        {
            using var factory = new TemplateApiFactory();
            using var client = factory.CreateClient();

            await InitializeDataCenterAsync(client);

            // 1. 管理员登录并获得 AccessToken + RefreshToken
            var loginData = await LoginAsync(client, "admin", "Admin@123");
            var accessToken1 = loginData.GetProperty("accessToken").GetString()!;
            var refreshToken1 = loginData.GetProperty("refreshToken").GetString()!;
            Assert.False(string.IsNullOrWhiteSpace(accessToken1));
            Assert.False(string.IsNullOrWhiteSpace(refreshToken1));

            // 2. 使用 RefreshToken 轮换新令牌
            var refreshResp = await client.PostAsJsonAsync("/api/SysUser/refresh-token", new { refreshToken = refreshToken1 });
            var refreshEnv = await ReadEnvelopeAsync(refreshResp);
            Assert.True(refreshEnv.GetProperty("success").GetBoolean());
            var accessToken2 = refreshEnv.GetProperty("data").GetProperty("accessToken").GetString()!;
            var refreshToken2 = refreshEnv.GetProperty("data").GetProperty("refreshToken").GetString()!;
            Assert.NotEqual(refreshToken1, refreshToken2);

            // 3. 携带新 AccessToken 访问 /me 成功，且 long ID 序列化为字符串
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken2);
            var meResp = await client.GetAsync("/api/SysUser/me");
            var meEnv = await ReadEnvelopeAsync(meResp);
            Assert.True(meEnv.GetProperty("success").GetBoolean());
            Assert.Equal(JsonValueKind.String, meEnv.GetProperty("data").GetProperty("id").ValueKind);

            // 4. 退出登录后，原本有效的 AccessToken2 立即被拒绝（TokenVersion 已递增）
            var logoutResp = await client.PostAsync("/api/SysUser/logout", null);
            var logoutEnv = await ReadEnvelopeAsync(logoutResp);
            Assert.True(logoutEnv.GetProperty("success").GetBoolean());

            var meAfterLogoutResp = await client.GetAsync("/api/SysUser/me");
            var meAfterLogoutEnv = await ReadEnvelopeAsync(meAfterLogoutResp);
            Assert.False(meAfterLogoutEnv.GetProperty("success").GetBoolean());
            Assert.Equal(401, meAfterLogoutEnv.GetProperty("code").GetInt32());

            // 5. 退出登录后旧 RefreshToken2 也已被吊销
            client.DefaultRequestHeaders.Authorization = null;
            var reuseRefreshResp = await client.PostAsJsonAsync("/api/SysUser/refresh-token", new { refreshToken = refreshToken2 });
            var reuseRefreshEnv = await ReadEnvelopeAsync(reuseRefreshResp);
            Assert.False(reuseRefreshEnv.GetProperty("success").GetBoolean());
            Assert.Equal(401, reuseRefreshEnv.GetProperty("code").GetInt32());

            // 6. 重新登录 -> 修改密码 -> 旧 Token 立即失效 -> 新密码可登录
            var reloginData = await LoginAsync(client, "admin", "Admin@123");
            var accessToken3 = reloginData.GetProperty("accessToken").GetString()!;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken3);

            var changePwdResp = await client.PostAsJsonAsync("/api/SysUser/change-password", new
            {
                oldPassword = "Admin@123",
                newPassword = "NewAdmin@456"
            });
            var changePwdEnv = await ReadEnvelopeAsync(changePwdResp);
            Assert.True(changePwdEnv.GetProperty("success").GetBoolean());

            var meAfterPwdChange = await ReadEnvelopeAsync(await client.GetAsync("/api/SysUser/me"));
            Assert.False(meAfterPwdChange.GetProperty("success").GetBoolean());
            Assert.Equal(401, meAfterPwdChange.GetProperty("code").GetInt32());

            client.DefaultRequestHeaders.Authorization = null;
            var newPwdLogin = await LoginAsync(client, "admin", "NewAdmin@456");
            Assert.False(string.IsNullOrWhiteSpace(newPwdLogin.GetProperty("accessToken").GetString()));
        }

        [Fact]
        public async Task RbacPermissions_And_AuditFields_WorkEndToEnd()
        {
            using var factory = new TemplateApiFactory();
            using var client = factory.CreateClient();

            await InitializeDataCenterAsync(client);

            var adminLogin = await LoginAsync(client, "admin", "Admin@123");
            var adminToken = adminLogin.GetProperty("accessToken").GetString()!;
            var adminUserId = adminLogin.GetProperty("user").GetProperty("id").GetString()!;

            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

            // 1. 管理员创建一个无任何角色的普通用户，校验 CreateBy 自动填充为管理员 ID
            var createUserResp = await client.PostAsJsonAsync("/api/SysUser", new
            {
                userLoginName = "alice",
                userPassword = "Alice@123",
                userShowName = "普通用户Alice",
                isEnabled = true
            });
            var createUserEnv = await ReadEnvelopeAsync(createUserResp);
            Assert.True(createUserEnv.GetProperty("success").GetBoolean());
            var aliceId = createUserEnv.GetProperty("data").GetProperty("id").GetString()!;
            Assert.Equal(adminUserId, createUserEnv.GetProperty("data").GetProperty("createBy").GetString());

            // 2. 更新该用户，校验 UpdateBy 自动填充为管理员 ID
            var updateUserResp = await client.PostAsJsonAsync($"/api/SysUser/update/{aliceId}", new
            {
                userLoginName = "alice",
                userShowName = "Alice更新后",
                isEnabled = true
            });
            var updateUserEnv = await ReadEnvelopeAsync(updateUserResp);
            Assert.True(updateUserEnv.GetProperty("success").GetBoolean());
            Assert.Equal(adminUserId, updateUserEnv.GetProperty("data").GetProperty("updateBy").GetString());

            // 3. 普通用户 Alice 登录：可访问 /me，但无权访问用户列表、角色列表（403）
            client.DefaultRequestHeaders.Authorization = null;
            var aliceLogin = await LoginAsync(client, "alice", "Alice@123");
            var aliceToken = aliceLogin.GetProperty("accessToken").GetString()!;

            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", aliceToken);
            var aliceMeEnv = await ReadEnvelopeAsync(await client.GetAsync("/api/SysUser/me"));
            Assert.True(aliceMeEnv.GetProperty("success").GetBoolean());

            var aliceListDeniedEnv = await ReadEnvelopeAsync(await client.GetAsync("/api/SysUser/list"));
            Assert.False(aliceListDeniedEnv.GetProperty("success").GetBoolean());
            Assert.Equal(403, aliceListDeniedEnv.GetProperty("code").GetInt32());

            // 4. 管理员为 Alice 直接授予 system:user（包含 sys:user:list 权限码）
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
            var menusEnv = await ReadEnvelopeAsync(await client.GetAsync("/api/SysMenu/list"));
            Assert.True(menusEnv.GetProperty("success").GetBoolean());
            var userListMenuId = menusEnv.GetProperty("data").EnumerateArray()
                .First(m => m.GetProperty("permCode").GetString() == "sys:user:list")
                .GetProperty("id").GetString()!;

            var assignMenuResp = await client.PostAsJsonAsync($"/api/SysUser/{aliceId}/menus", new
            {
                menuIds = new[] { userListMenuId }
            });
            var assignMenuEnv = await ReadEnvelopeAsync(assignMenuResp);
            Assert.True(assignMenuEnv.GetProperty("success").GetBoolean());

            // 5. 缓存即时失效：Alice 无需重新登录即可访问 GET /api/SysUser/list，但仍不能创建用户（403）
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", aliceToken);
            var aliceListAllowedEnv = await ReadEnvelopeAsync(await client.GetAsync("/api/SysUser/list"));
            Assert.True(aliceListAllowedEnv.GetProperty("success").GetBoolean());

            var aliceCreateDeniedEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/SysUser", new
            {
                userLoginName = "bob",
                userPassword = "Bob@123",
                isEnabled = true
            }));
            Assert.False(aliceCreateDeniedEnv.GetProperty("success").GetBoolean());
            Assert.Equal(403, aliceCreateDeniedEnv.GetProperty("code").GetInt32());
        }

        [Fact]
        public async Task GetCurrentUserMenus_ReturnsSeparateButtonPermissions()
        {
            using var factory = new TemplateApiFactory();
            using var client = factory.CreateClient();

            await InitializeDataCenterAsync(client);

            // 1. 管理员调用 GET /api/SysUser/me/menus：buttonPermissions 仅包含 MenuType=3 的权限码，permissions 仍包含全部权限码
            var adminLogin = await LoginAsync(client, "admin", "Admin@123");
            var adminToken = adminLogin.GetProperty("accessToken").GetString()!;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

            var adminMenusEnv = await ReadEnvelopeAsync(await client.GetAsync("/api/SysUser/me/menus"));
            Assert.True(adminMenusEnv.GetProperty("success").GetBoolean());
            var adminMenusData = adminMenusEnv.GetProperty("data");

            var adminPermissions = adminMenusData.GetProperty("permissions")
                .EnumerateArray()
                .Select(x => x.GetString()!)
                .ToList();
            var adminButtonPermissions = adminMenusData.GetProperty("buttonPermissions")
                .EnumerateArray()
                .Select(x => x.GetString()!)
                .ToList();

            Assert.Contains("sys:user:list", adminPermissions);
            Assert.Contains("sys:user:create", adminPermissions);
            Assert.DoesNotContain("sys:user:list", adminButtonPermissions);
            Assert.DoesNotContain("sys:role:list", adminButtonPermissions);
            Assert.Contains("sys:user:create", adminButtonPermissions);
            Assert.Contains("sys:role:create", adminButtonPermissions);
            Assert.Contains("sys:datacenter:init", adminButtonPermissions);
            Assert.True(adminMenusData.GetProperty("menuTree").GetArrayLength() > 0);
            Assert.True(adminMenusData.GetProperty("menus").GetArrayLength() > 0);

            // 2. 创建普通用户，未分配菜单时 buttonPermissions 为空
            var createUserResp = await client.PostAsJsonAsync("/api/SysUser", new
            {
                userLoginName = "btn_tester",
                userPassword = "Tester@123",
                userShowName = "按钮权限测试用户",
                isEnabled = true
            });
            var createUserEnv = await ReadEnvelopeAsync(createUserResp);
            Assert.True(createUserEnv.GetProperty("success").GetBoolean());
            var testerId = createUserEnv.GetProperty("data").GetProperty("id").GetString()!;

            var allMenusEnv = await ReadEnvelopeAsync(await client.GetAsync("/api/SysMenu/list"));
            Assert.True(allMenusEnv.GetProperty("success").GetBoolean());
            var allMenus = allMenusEnv.GetProperty("data").EnumerateArray().ToList();
            var userListMenuId = allMenus
                .First(m => m.GetProperty("permCode").GetString() == "sys:user:list")
                .GetProperty("id").GetString()!;
            var userCreateButtonId = allMenus
                .First(m => m.GetProperty("permCode").GetString() == "sys:user:create")
                .GetProperty("id").GetString()!;

            client.DefaultRequestHeaders.Authorization = null;
            var testerLogin = await LoginAsync(client, "btn_tester", "Tester@123");
            var testerToken = testerLogin.GetProperty("accessToken").GetString()!;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", testerToken);

            var emptyMenusEnv = await ReadEnvelopeAsync(await client.GetAsync("/api/SysUser/me/menus"));
            Assert.True(emptyMenusEnv.GetProperty("success").GetBoolean());
            Assert.Empty(emptyMenusEnv.GetProperty("data").GetProperty("buttonPermissions").EnumerateArray());

            // 3. 为普通用户同时分配页面菜单（MenuType=2）和按钮权限（MenuType=3），验证 buttonPermissions 仅返回按钮权限码
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
            var assignResp = await client.PostAsJsonAsync($"/api/SysUser/{testerId}/menus", new
            {
                menuIds = new[] { userListMenuId, userCreateButtonId }
            });
            var assignEnv = await ReadEnvelopeAsync(assignResp);
            Assert.True(assignEnv.GetProperty("success").GetBoolean());

            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", testerToken);
            var testerMenusEnv = await ReadEnvelopeAsync(await client.GetAsync("/api/SysUser/me/menus"));
            Assert.True(testerMenusEnv.GetProperty("success").GetBoolean());
            var testerMenusData = testerMenusEnv.GetProperty("data");

            var testerPermissions = testerMenusData.GetProperty("permissions")
                .EnumerateArray()
                .Select(x => x.GetString()!)
                .ToList();
            var testerButtonPermissions = testerMenusData.GetProperty("buttonPermissions")
                .EnumerateArray()
                .Select(x => x.GetString()!)
                .ToList();

            Assert.Contains("sys:user:list", testerPermissions);
            Assert.Contains("sys:user:create", testerPermissions);
            Assert.Equal(["sys:user:create"], testerButtonPermissions);
        }

        [Fact]
        public async Task RateLimiting_OnLogin_Returns429EnvelopeWhenExceeded()
        {
            using var factory = new TemplateApiFactory(loginPermitLimit: 2);
            using var client = factory.CreateClient();

            await InitializeDataCenterAsync(client);

            for (var i = 0; i < 2; i++)
            {
                var resp = await client.PostAsJsonAsync("/api/SysUser/login", new
                {
                    userLoginName = "admin",
                    userPassword = "WrongPassword"
                });
                var env = await ReadEnvelopeAsync(resp);
                Assert.Equal(400, env.GetProperty("code").GetInt32());
            }

            // 第 3 次触发限流，返回统一包装 429
            var limitedResp = await client.PostAsJsonAsync("/api/SysUser/login", new
            {
                userLoginName = "admin",
                userPassword = "WrongPassword"
            });
            var limitedEnv = await ReadEnvelopeAsync(limitedResp);
            Assert.False(limitedEnv.GetProperty("success").GetBoolean());
            Assert.Equal(429, limitedEnv.GetProperty("code").GetInt32());
            Assert.False(string.IsNullOrWhiteSpace(limitedEnv.GetProperty("traceId").GetString()));
        }

        [Fact]
        public async Task SwaggerDocument_InDevelopment_GeneratesValidOpenApiWithEnvelopeAndBearerAuth()
        {
            using var factory = new TemplateApiFactory(environmentName: "Development");
            using var client = factory.CreateClient();

            var response = await client.GetAsync("/swagger/v1/swagger.json");
            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            // 验证 Bearer 安全方案及文档级安全要求已生成
            var securitySchemes = root.GetProperty("components").GetProperty("securitySchemes");
            Assert.True(securitySchemes.TryGetProperty("Bearer", out var bearerScheme));
            Assert.Equal("http", bearerScheme.GetProperty("type").GetString());
            Assert.Equal("bearer", bearerScheme.GetProperty("scheme").GetString());

            var security = root.GetProperty("security");
            Assert.Contains(security.EnumerateArray(), item => item.TryGetProperty("Bearer", out _));

            // 验证 ApiResponseOperationFilter 正确包装了接口响应结构
            var meResponseSchema = root
                .GetProperty("paths")
                .GetProperty("/api/SysUser/me")
                .GetProperty("get")
                .GetProperty("responses")
                .GetProperty("200")
                .GetProperty("content")
                .GetProperty("application/json")
                .GetProperty("schema");
            var envelopeProps = meResponseSchema.GetProperty("properties");
            Assert.True(envelopeProps.TryGetProperty("success", out _));
            Assert.True(envelopeProps.TryGetProperty("code", out _));
            Assert.True(envelopeProps.TryGetProperty("message", out _));
            Assert.True(envelopeProps.TryGetProperty("data", out _));
            Assert.True(envelopeProps.TryGetProperty("traceId", out _));
        }

        private static async Task InitializeDataCenterAsync(HttpClient client)
        {
            var resp = await client.PostAsJsonAsync("/api/DataCenter/init", new { });
            var env = await ReadEnvelopeAsync(resp);
            Assert.True(env.GetProperty("success").GetBoolean());
        }

        private static async Task<JsonElement> LoginAsync(HttpClient client, string userName, string password)
        {
            var resp = await client.PostAsJsonAsync("/api/SysUser/login", new
            {
                userLoginName = userName,
                userPassword = password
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
