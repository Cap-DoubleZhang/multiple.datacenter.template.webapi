using Microsoft.Extensions.DependencyInjection;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using multiple.datacenter.template.IService.Business.System;
using Xunit;

namespace multiple.datacenter.template.Tests
{
    public sealed class BusinessAuthAndRbacTests
    {
        [Fact]
        public async Task BusinessUser_Login_ReadOnlyInBusinessApi_RbacEnforcement_MaterialCrud_Refresh_And_Logout_WorkEndToEnd()
        {
            using var dcFactory = new TemplateApiFactory();
            using var dcClient = dcFactory.CreateClient();
            using var bizFactory = new BusinessApiFactory(dcFactory.TempDir);
            using var bizClient = bizFactory.CreateClient();

            // 1. 数据中心初始化（确认 7 张业务用户/RBAC 表全部建在数据中心库，并初始化默认菜单与 business_admin 角色）
            var dcInitEnv = await ReadEnvelopeAsync(await dcClient.PostAsJsonAsync("/api/DataCenter/init", new { }));
            Assert.True(dcInitEnv.GetProperty("success").GetBoolean(), dcInitEnv.ToString());
            var dcInitData = dcInitEnv.GetProperty("data");
            var dcTables = dcInitData
                .GetProperty("initializedTables")
                .EnumerateArray()
                .Select(x => x.GetString())
                .ToList();
            Assert.Contains("Business_User", dcTables);
            Assert.Contains("Business_Refresh_Token", dcTables);
            Assert.Contains("Business_Menu", dcTables);
            Assert.Contains("Business_Role", dcTables);
            Assert.Contains("Business_Role_Menu", dcTables);
            Assert.Contains("Business_User_Role", dcTables);
            Assert.Contains("Business_User_Menu", dcTables);
            Assert.Equal(20, dcInitData.GetProperty("defaultBusinessMenusCreatedCount").GetInt32());
            Assert.True(dcInitData.GetProperty("defaultBusinessRoleCreated").GetBoolean());

            var sysAdminLogin = await LoginSysAdminAsync(dcClient);
            dcClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", sysAdminLogin.GetProperty("accessToken").GetString()!);

            // 2. 数据中心创建并自动初始化业务账套 acct-biz-01（账套库仅建业务数据表如 Material）
            var createTenantEnv = await ReadEnvelopeAsync(await dcClient.PostAsJsonAsync("/api/SysTenant", new
            {
                tenantCode = "acct-biz-01",
                tenantName = "业务登录测试账套",
                databaseName = "tenant_acct_biz_01",
                autoInitializeDatabase = true,
                isEnabled = true
            }));
            Assert.True(createTenantEnv.GetProperty("success").GetBoolean(), createTenantEnv.ToString());

            // 3. 数据中心创建两个业务用户：biz_admin 与 biz_viewer
            var createBizAdminEnv = await ReadEnvelopeAsync(await dcClient.PostAsJsonAsync("/api/BusinessUser", new
            {
                userLoginName = "biz_admin",
                userPassword = "BizAdmin@123",
                userShowName = "业务管理员张三",
                isEnabled = true
            }));
            Assert.True(createBizAdminEnv.GetProperty("success").GetBoolean(), createBizAdminEnv.ToString());
            var bizAdminId = createBizAdminEnv.GetProperty("data").GetProperty("id").GetString()!;

            var createBizViewerEnv = await ReadEnvelopeAsync(await dcClient.PostAsJsonAsync("/api/BusinessUser", new
            {
                userLoginName = "biz_viewer",
                userPassword = "BizViewer@123",
                userShowName = "物料专员李四",
                isEnabled = true
            }));
            Assert.True(createBizViewerEnv.GetProperty("success").GetBoolean(), createBizViewerEnv.ToString());
            var bizViewerId = createBizViewerEnv.GetProperty("data").GetProperty("id").GetString()!;

            // 4. 数据中心直接为 biz_admin 分配 business_admin 角色（无需 X-Tenant-Id）
            long defaultAdminRoleId;
            using (var scope = dcFactory.Services.CreateScope())
            {
                var roleService = scope.ServiceProvider.GetRequiredService<IBusinessRoleService>();
                var roles = await roleService.QueryListAsync();
                defaultAdminRoleId = Assert.Single(roles, r => r.RoleCode == "business_admin").Id;
            }

            var assignAdminRoleEnv = await ReadEnvelopeAsync(await dcClient.PostAsJsonAsync(
                $"/api/BusinessUser/{bizAdminId}/roles",
                new { roleIds = new[] { defaultAdminRoleId } }));
            Assert.True(assignAdminRoleEnv.GetProperty("success").GetBoolean(), assignAdminRoleEnv.ToString());
            Assert.Contains(
                "business_admin",
                assignAdminRoleEnv.GetProperty("data").GetProperty("roleCodes").EnumerateArray().Select(x => x.GetString()));

            // 5. 业务端校验：未提供账套或密码错误被拒绝；不泄露数据中心 SysUser 控制器
            var missingTenantLoginEnv = await ReadEnvelopeAsync(await bizClient.PostAsJsonAsync("/api/BusinessAuth/login", new
            {
                userLoginName = "biz_admin",
                userPassword = "BizAdmin@123"
            }));
            Assert.False(missingTenantLoginEnv.GetProperty("success").GetBoolean());
            Assert.Equal(400, missingTenantLoginEnv.GetProperty("code").GetInt32());

            var wrongPwdEnv = await ReadEnvelopeAsync(await bizClient.PostAsJsonAsync("/api/BusinessAuth/login", new
            {
                userLoginName = "biz_admin",
                userPassword = "WrongPassword",
                tenantId = "acct-biz-01"
            }));
            Assert.False(wrongPwdEnv.GetProperty("success").GetBoolean());
            Assert.Equal(400, wrongPwdEnv.GetProperty("code").GetInt32());

            var leakedSysUserEnv = await ReadEnvelopeAsync(await bizClient.GetAsync("/api/SysUser/list"));
            Assert.False(leakedSysUserEnv.GetProperty("success").GetBoolean());
            Assert.Equal(404, leakedSysUserEnv.GetProperty("code").GetInt32());

            // 6. biz_admin 登录 multiple.business.template
            var adminBizLogin = await LoginBusinessUserAsync(bizClient, "biz_admin", "BizAdmin@123", "acct-biz-01");
            var adminBizToken = adminBizLogin.GetProperty("accessToken").GetString()!;
            Assert.Equal("acct-biz-01", adminBizLogin.GetProperty("tenantId").GetString());
            Assert.Contains("business_admin", adminBizLogin.GetProperty("roleCodes").EnumerateArray().Select(x => x.GetString()));
            Assert.Contains("business:material:list", adminBizLogin.GetProperty("permissions").EnumerateArray().Select(x => x.GetString()));
            Assert.Contains("business:material:detail", adminBizLogin.GetProperty("permissions").EnumerateArray().Select(x => x.GetString()));
            Assert.Contains("business:material:create", adminBizLogin.GetProperty("buttonPermissions").EnumerateArray().Select(x => x.GetString()));
            Assert.DoesNotContain("business:material:detail", adminBizLogin.GetProperty("buttonPermissions").EnumerateArray().Select(x => x.GetString()));
            Assert.True(adminBizLogin.GetProperty("menuTree").GetArrayLength() >= 2);

            bizClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminBizToken);

            // 6.1 验证业务端对 BusinessUser 仅允许只读查询，禁止新增/编辑/删除/禁用/改密
            var bizUserListEnv = await ReadEnvelopeAsync(await bizClient.GetAsync("/api/BusinessUser/list"));
            Assert.True(bizUserListEnv.GetProperty("success").GetBoolean(), bizUserListEnv.ToString());
            Assert.Equal(2, bizUserListEnv.GetProperty("data").GetArrayLength());

            var bizUserDetailEnv = await ReadEnvelopeAsync(await bizClient.GetAsync($"/api/BusinessUser/{bizViewerId}"));
            Assert.True(bizUserDetailEnv.GetProperty("success").GetBoolean(), bizUserDetailEnv.ToString());
            Assert.Equal("biz_viewer", bizUserDetailEnv.GetProperty("data").GetProperty("userLoginName").GetString());

            var deniedCreateBizUserEnv = await ReadEnvelopeAsync(await bizClient.PostAsJsonAsync("/api/BusinessUser", new
            {
                userLoginName = "illegal_biz_create",
                userPassword = "Password@123"
            }));
            Assert.False(deniedCreateBizUserEnv.GetProperty("success").GetBoolean());
            Assert.Equal(405, deniedCreateBizUserEnv.GetProperty("code").GetInt32());

            Assert.Equal(404, (await ReadEnvelopeAsync(await bizClient.PostAsJsonAsync($"/api/BusinessUser/update/{bizViewerId}", new { userLoginName = "biz_viewer" }))).GetProperty("code").GetInt32());
            Assert.Equal(404, (await ReadEnvelopeAsync(await bizClient.PostAsync($"/api/BusinessUser/delete/{bizViewerId}", null))).GetProperty("code").GetInt32());
            Assert.Equal(404, (await ReadEnvelopeAsync(await bizClient.PostAsync($"/api/BusinessUser/{bizViewerId}/disable", null))).GetProperty("code").GetInt32());
            Assert.Equal(404, (await ReadEnvelopeAsync(await bizClient.PostAsJsonAsync("/api/BusinessAuth/change-password", new { oldPassword = "BizAdmin@123", newPassword = "NewPassword@123" }))).GetProperty("code").GetInt32());

            // 6.2 biz_admin 管理业务菜单/角色/权限并创建物料
            var bizMenuListEnv = await ReadEnvelopeAsync(await bizClient.GetAsync("/api/BusinessMenu/list"));
            Assert.True(bizMenuListEnv.GetProperty("success").GetBoolean(), bizMenuListEnv.ToString());
            var allBizMenus = bizMenuListEnv.GetProperty("data").EnumerateArray().ToList();
            var materialPageMenuId = long.Parse(allBizMenus
                .First(m => m.GetProperty("menuCode").GetString() == "business:basic-info:material")
                .GetProperty("id").GetString()!);
            var materialCreateBtnId = long.Parse(allBizMenus
                .First(m => m.GetProperty("menuCode").GetString() == "business:basic-info:material:create")
                .GetProperty("id").GetString()!);

            var createRoleEnv = await ReadEnvelopeAsync(await bizClient.PostAsJsonAsync("/api/BusinessRole", new
            {
                roleCode = "material_reader",
                roleName = "物料只读角色",
                dataScope = 1,
                sortOrder = 2,
                isEnabled = true,
                menuIds = new[] { materialPageMenuId }
            }));
            Assert.True(createRoleEnv.GetProperty("success").GetBoolean(), createRoleEnv.ToString());
            var readerRoleId = long.Parse(createRoleEnv.GetProperty("data").GetProperty("id").GetString()!);

            Assert.True((await ReadEnvelopeAsync(await bizClient.PostAsJsonAsync(
                $"/api/BusinessPermission/users/{bizViewerId}/roles",
                new { roleIds = new[] { readerRoleId } }))).GetProperty("success").GetBoolean());

            Assert.True((await ReadEnvelopeAsync(await bizClient.PostAsJsonAsync(
                $"/api/BusinessPermission/users/{bizViewerId}/menus",
                new { menuIds = new[] { materialCreateBtnId } }))).GetProperty("success").GetBoolean());

            var createMaterialEnv = await ReadEnvelopeAsync(await bizClient.PostAsJsonAsync("/api/Material", new
            {
                materialCode = "MAT-2026-001",
                isEnabled = true
            }));
            Assert.True(createMaterialEnv.GetProperty("success").GetBoolean(), createMaterialEnv.ToString());
            var materialId = createMaterialEnv.GetProperty("data").GetProperty("id").GetString()!;

            // 7. biz_viewer 登录业务端，验证细粒度权限（查/增物料 200，删/禁用物料与查角色 403）
            bizClient.DefaultRequestHeaders.Authorization = null;
            var viewerLogin = await LoginBusinessUserAsync(bizClient, "biz_viewer", "BizViewer@123", "acct-biz-01");
            var viewerToken1 = viewerLogin.GetProperty("accessToken").GetString()!;
            var viewerRefresh1 = viewerLogin.GetProperty("refreshToken").GetString()!;
            bizClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", viewerToken1);

            var viewerMeEnv = await ReadEnvelopeAsync(await bizClient.GetAsync("/api/BusinessAuth/me"));
            Assert.True(viewerMeEnv.GetProperty("success").GetBoolean(), viewerMeEnv.ToString());
            Assert.Equal("acct-biz-01", viewerMeEnv.GetProperty("data").GetProperty("tenantId").GetString());
            Assert.Equal("biz_viewer", viewerMeEnv.GetProperty("data").GetProperty("user").GetProperty("userLoginName").GetString());

            var viewerMenusEnv = await ReadEnvelopeAsync(await bizClient.GetAsync("/api/BusinessAuth/me/menus"));
            Assert.True(viewerMenusEnv.GetProperty("success").GetBoolean(), viewerMenusEnv.ToString());
            Assert.Equal(
                ["business:material:create"],
                viewerMenusEnv.GetProperty("data").GetProperty("buttonPermissions").EnumerateArray().Select(x => x.GetString()!).ToList());

            Assert.True((await ReadEnvelopeAsync(await bizClient.GetAsync("/api/Material/list"))).GetProperty("success").GetBoolean());
            Assert.True((await ReadEnvelopeAsync(await bizClient.PostAsJsonAsync("/api/Material", new { materialCode = "MAT-2026-002", isEnabled = true }))).GetProperty("success").GetBoolean());
            Assert.Equal(403, (await ReadEnvelopeAsync(await bizClient.PostAsync($"/api/Material/delete/{materialId}", null))).GetProperty("code").GetInt32());
            Assert.Equal(403, (await ReadEnvelopeAsync(await bizClient.PostAsync($"/api/Material/{materialId}/disable", null))).GetProperty("code").GetInt32());
            Assert.Equal(403, (await ReadEnvelopeAsync(await bizClient.GetAsync("/api/BusinessRole/list"))).GetProperty("code").GetInt32());

            // 8. 刷新令牌单次轮换与退出登录
            bizClient.DefaultRequestHeaders.Authorization = null;
            var refreshEnv = await ReadEnvelopeAsync(await bizClient.PostAsJsonAsync("/api/BusinessAuth/refresh-token", new
            {
                refreshToken = viewerRefresh1
            }));
            Assert.True(refreshEnv.GetProperty("success").GetBoolean(), refreshEnv.ToString());
            var viewerToken2 = refreshEnv.GetProperty("data").GetProperty("accessToken").GetString()!;
            var viewerRefresh2 = refreshEnv.GetProperty("data").GetProperty("refreshToken").GetString()!;
            Assert.NotEqual(viewerRefresh1, viewerRefresh2);

            bizClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", viewerToken2);
            Assert.True((await ReadEnvelopeAsync(await bizClient.GetAsync("/api/BusinessAuth/me"))).GetProperty("success").GetBoolean());

            var logoutEnv = await ReadEnvelopeAsync(await bizClient.PostAsync("/api/BusinessAuth/logout", null));
            Assert.True(logoutEnv.GetProperty("success").GetBoolean(), logoutEnv.ToString());

            var meAfterLogoutEnv = await ReadEnvelopeAsync(await bizClient.GetAsync("/api/BusinessAuth/me"));
            Assert.False(meAfterLogoutEnv.GetProperty("success").GetBoolean());
            Assert.Equal(401, meAfterLogoutEnv.GetProperty("code").GetInt32());

            bizClient.DefaultRequestHeaders.Authorization = null;
            var refreshAfterLogoutEnv = await ReadEnvelopeAsync(await bizClient.PostAsJsonAsync("/api/BusinessAuth/refresh-token", new
            {
                refreshToken = viewerRefresh2
            }));
            Assert.False(refreshAfterLogoutEnv.GetProperty("success").GetBoolean());
            Assert.Equal(401, refreshAfterLogoutEnv.GetProperty("code").GetInt32());

            // 9. 数据中心修改业务用户密码并禁用后，业务端按数据中心最新状态生效
            var updatePwdInDcEnv = await ReadEnvelopeAsync(await dcClient.PostAsJsonAsync($"/api/BusinessUser/update/{bizViewerId}", new
            {
                userLoginName = "biz_viewer",
                userPassword = "BizViewer@456",
                userShowName = "物料专员李四",
                isEnabled = true
            }));
            Assert.True(updatePwdInDcEnv.GetProperty("success").GetBoolean(), updatePwdInDcEnv.ToString());

            var newPwdLogin = await LoginBusinessUserAsync(bizClient, "biz_viewer", "BizViewer@456", "acct-biz-01");
            Assert.False(string.IsNullOrWhiteSpace(newPwdLogin.GetProperty("accessToken").GetString()));

            var disableViewerEnv = await ReadEnvelopeAsync(await dcClient.PostAsync($"/api/BusinessUser/{bizViewerId}/disable", null));
            Assert.True(disableViewerEnv.GetProperty("success").GetBoolean(), disableViewerEnv.ToString());

            var disabledLoginEnv = await ReadEnvelopeAsync(await bizClient.PostAsJsonAsync("/api/BusinessAuth/login", new
            {
                userLoginName = "biz_viewer",
                userPassword = "BizViewer@456",
                tenantId = "acct-biz-01"
            }));
            Assert.False(disabledLoginEnv.GetProperty("success").GetBoolean());
            Assert.Equal(401, disabledLoginEnv.GetProperty("code").GetInt32());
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

        private static async Task<JsonElement> LoginBusinessUserAsync(
            HttpClient bizClient,
            string loginName,
            string password,
            string tenantId)
        {
            var resp = await bizClient.PostAsJsonAsync("/api/BusinessAuth/login", new
            {
                userLoginName = loginName,
                userPassword = password,
                tenantId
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
