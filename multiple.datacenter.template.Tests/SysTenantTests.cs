using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SqlSugar;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using multiple.datacenter.template.Common.Tenancy;
using multiple.datacenter.template.Core;
using multiple.datacenter.template.Domain.SystemEntities;
using multiple.datacenter.template.Dto.Business.System;
using multiple.datacenter.template.IService.Business.System;
using Xunit;

namespace multiple.datacenter.template.Tests
{
    public sealed class SysTenantTests
    {
        [Fact]
        public void TenantConnectionStringBuilder_GeneratesExpectedStrings_And_RejectsUnsafeInputs()
        {
            // 1. SqlServer：保留服务器与凭证，仅替换 Initial Catalog
            var sqlServerOptions = new SqlSugarOptions
            {
                DbType = DbType.SqlServer,
                ConnectionString = "Data Source=127.0.0.1;Initial Catalog=DataCenter;User ID=sa;Password=Secret123;TrustServerCertificate=True;"
            };
            var sqlServerConn = TenantConnectionStringBuilder.BuildConnectionString(sqlServerOptions, "Tenant_2026");
            Assert.Contains("Initial Catalog=Tenant_2026", sqlServerConn, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Data Source=127.0.0.1", sqlServerConn, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("User ID=sa", sqlServerConn, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("DataCenter", sqlServerConn, StringComparison.OrdinalIgnoreCase);

            // 2. Sqlite：复用数据中心文件目录并自动追加 .db 后缀
            var tempDir = Path.Combine(Path.GetTempPath(), "dc-conn-builder-test");
            var sqliteOptions = new SqlSugarOptions
            {
                DbType = DbType.Sqlite,
                ConnectionString = $"Data Source={Path.Combine(tempDir, "datacenter.db")}"
            };
            var sqliteConn = TenantConnectionStringBuilder.BuildConnectionString(sqliteOptions, "acct_01");
            var expectedPath = Path.Combine(tempDir, "acct_01.db");
            Assert.Equal(expectedPath, TenantConnectionStringBuilder.TryExtractSqliteFilePath(sqliteConn));

            // 3. MySql：替换 Database
            var mysqlOptions = new SqlSugarOptions
            {
                DbType = DbType.MySql,
                ConnectionString = "Server=localhost;Port=3306;Database=dc_main;Uid=root;Pwd=root;"
            };
            var mysqlConn = TenantConnectionStringBuilder.BuildConnectionString(mysqlOptions, "erp_tenant_a");
            Assert.Contains("Database=erp_tenant_a", mysqlConn, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Server=localhost", mysqlConn, StringComparison.OrdinalIgnoreCase);

            // 4. 安全性与冲突校验
            Assert.Throws<ArgumentException>(() =>
                TenantConnectionStringBuilder.ValidateAndNormalizeTenantCode(TenancyConstants.DataCenterConfigId));
            Assert.Throws<ArgumentException>(() =>
                TenantConnectionStringBuilder.ValidateAndNormalizeTenantCode("bad;tenant=1"));
            Assert.Throws<ArgumentException>(() =>
                TenantConnectionStringBuilder.ValidateAndNormalizeDatabaseName("../evil", sqliteOptions));
            Assert.Throws<ArgumentException>(() =>
                TenantConnectionStringBuilder.ValidateAndNormalizeDatabaseName("datacenter", sqliteOptions));
            Assert.Throws<ArgumentException>(() =>
                TenantConnectionStringBuilder.ValidateAndNormalizeDatabaseName("DataCenter", sqlServerOptions));
        }

        [Fact]
        public async Task SysTenant_Create_AutoInit_DynamicRouting_And_Lifecycle_WorkEndToEnd()
        {
            using var factory = new TemplateApiFactory();
            using var client = factory.CreateClient();

            // 1. 初始化数据中心，确认 Sys_Tenant 表已自动创建且初始账套数为静态配置的 2 个
            var initEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/DataCenter/init", new { }));
            Assert.True(initEnv.GetProperty("success").GetBoolean(), initEnv.ToString());
            var initializedTables = initEnv.GetProperty("data")
                .GetProperty("initializedTables")
                .EnumerateArray()
                .Select(x => x.GetString())
                .ToList();
            Assert.Contains("Sys_Tenant", initializedTables);

            var statusBeforeEnv = await ReadEnvelopeAsync(await client.GetAsync("/api/DataCenter/status"));
            Assert.True(statusBeforeEnv.GetProperty("success").GetBoolean());
            Assert.Equal(2, statusBeforeEnv.GetProperty("data").GetProperty("configuredTenantCount").GetInt32());
            var tenantTableStatus = statusBeforeEnv.GetProperty("data")
                .GetProperty("tables")
                .EnumerateArray()
                .First(t => t.GetProperty("tableName").GetString() == "Sys_Tenant");
            Assert.True(tenantTableStatus.GetProperty("exists").GetBoolean());

            // 2. 管理员登录数据中心
            var adminLogin = await LoginAsync(client, "admin", "Admin@123");
            var adminToken = adminLogin.GetProperty("accessToken").GetString()!;
            var adminUserId = adminLogin.GetProperty("user").GetProperty("id").GetString()!;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

            // 3. 新建账套（默认 autoInitializeDatabase = true，自动建库并同步业务表）
            var createAcct1Env = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/SysTenant", new
            {
                tenantCode = "acct-2026",
                tenantName = "2026年度总账套",
                databaseName = "tenant_acct_2026",
                contactName = "张财务",
                contactPhone = "13800138000",
                isEnabled = true,
                descripts = "主营业务账套"
            }));
            Assert.True(createAcct1Env.GetProperty("success").GetBoolean(), createAcct1Env.ToString());
            var acct1Data = createAcct1Env.GetProperty("data");
            var acct1Id = acct1Data.GetProperty("id").GetString()!;
            Assert.Equal(JsonValueKind.String, acct1Data.GetProperty("id").ValueKind);
            Assert.Equal("acct-2026", acct1Data.GetProperty("tenantCode").GetString());
            Assert.Equal("2026年度总账套", acct1Data.GetProperty("tenantName").GetString());
            Assert.Equal("tenant_acct_2026", acct1Data.GetProperty("databaseName").GetString());
            Assert.Equal("Sqlite", acct1Data.GetProperty("dbType").GetString());
            Assert.True(acct1Data.GetProperty("isInitialized").GetBoolean());
            Assert.NotEqual(JsonValueKind.Null, acct1Data.GetProperty("initializedTime").ValueKind);
            Assert.True(acct1Data.GetProperty("isEnabled").GetBoolean());
            Assert.Equal(adminUserId, acct1Data.GetProperty("createBy").GetString());
            Assert.False(acct1Data.TryGetProperty("connectionString", out _));

            // 3.1 数据中心状态接口实时反映新增后的账套总数（2 静态 + 1 动态 = 3）
            var statusAfterCreateEnv = await ReadEnvelopeAsync(await client.GetAsync("/api/DataCenter/status"));
            Assert.True(statusAfterCreateEnv.GetProperty("success").GetBoolean());
            Assert.Equal(3, statusAfterCreateEnv.GetProperty("data").GetProperty("configuredTenantCount").GetInt32());

            // 3.2 连接测试应返回连通
            var testConn1Env = await ReadEnvelopeAsync(await client.PostAsync($"/api/SysTenant/{acct1Id}/test-connection", null));
            Assert.True(testConn1Env.GetProperty("success").GetBoolean(), testConn1Env.ToString());
            Assert.True(testConn1Env.GetProperty("data").GetProperty("connected").GetBoolean());

            // 3.3 验证新建账套立即生效：可直接携带新账套登录并触发动态 SqlSugarClient 路由
            using var tenantClient = factory.CreateClient();
            var tenantLogin = await LoginAsync(tenantClient, "admin", "Admin@123", tenantId: "acct-2026");
            var tenantToken = tenantLogin.GetProperty("accessToken").GetString()!;
            var tenantRefreshToken = tenantLogin.GetProperty("refreshToken").GetString()!;
            Assert.Equal("acct-2026", tenantLogin.GetProperty("tenantId").GetString());

            tenantClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tenantToken);
            var meInTenantEnv = await ReadEnvelopeAsync(await tenantClient.GetAsync("/api/SysUser/me"));
            Assert.True(meInTenantEnv.GetProperty("success").GetBoolean(), meInTenantEnv.ToString());

            // 通过作用域直接验证 ISqlSugarClient 实际指向新建账套的独立物理数据库
            using (var scope = factory.Services.CreateScope())
            {
                var tenantContext = scope.ServiceProvider.GetRequiredService<ITenantContext>();
                tenantContext.TenantId = "acct-2026";
                var db = scope.ServiceProvider.GetRequiredService<ISqlSugarClient>();
                Assert.Equal("acct-2026", db.CurrentConnectionConfig.ConfigId.ToString());
                Assert.Contains("tenant_acct_2026.db", db.CurrentConnectionConfig.ConnectionString, StringComparison.OrdinalIgnoreCase);
                Assert.True(db.Ado.IsValidConnection());
            }

            // 4. 新建账套（延迟初始化：autoInitializeDatabase = false）
            var createAcct2Env = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/SysTenant", new
            {
                tenantCode = "acct-branch",
                tenantName = "分公司账套",
                databaseName = "tenant_branch_raw",
                isEnabled = true,
                autoInitializeDatabase = false
            }));
            Assert.True(createAcct2Env.GetProperty("success").GetBoolean(), createAcct2Env.ToString());
            var acct2Id = createAcct2Env.GetProperty("data").GetProperty("id").GetString()!;
            Assert.False(createAcct2Env.GetProperty("data").GetProperty("isInitialized").GetBoolean());

            // 4.1 未初始化前测试连接返回 false（且不会误创建空文件）
            var testBeforeInitEnv = await ReadEnvelopeAsync(await client.PostAsync($"/api/SysTenant/{acct2Id}/test-connection", null));
            Assert.True(testBeforeInitEnv.GetProperty("success").GetBoolean());
            Assert.False(testBeforeInitEnv.GetProperty("data").GetProperty("connected").GetBoolean());

            // 4.2 未初始化前允许修改数据库名
            var updateBeforeInitEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync($"/api/SysTenant/update/{acct2Id}", new
            {
                tenantCode = "acct-branch",
                tenantName = "分公司账套-已调整",
                databaseName = "tenant_branch_v2",
                isEnabled = true
            }));
            Assert.True(updateBeforeInitEnv.GetProperty("success").GetBoolean(), updateBeforeInitEnv.ToString());
            Assert.Equal("tenant_branch_v2", updateBeforeInitEnv.GetProperty("data").GetProperty("databaseName").GetString());

            // 4.3 手动调用独立初始化接口建库同步表，之后连接测试成功，且禁止再修改数据库名
            var manualInitEnv = await ReadEnvelopeAsync(await client.PostAsync($"/api/SysTenant/{acct2Id}/init", null));
            Assert.True(manualInitEnv.GetProperty("success").GetBoolean(), manualInitEnv.ToString());
            Assert.Equal("tenant_branch_v2", manualInitEnv.GetProperty("data").GetProperty("databaseName").GetString());

            var testAfterInitEnv = await ReadEnvelopeAsync(await client.PostAsync($"/api/SysTenant/{acct2Id}/test-connection", null));
            Assert.True(testAfterInitEnv.GetProperty("success").GetBoolean());
            Assert.True(testAfterInitEnv.GetProperty("data").GetProperty("connected").GetBoolean());

            var modifyDbAfterInitEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync($"/api/SysTenant/update/{acct2Id}", new
            {
                tenantCode = "acct-branch",
                tenantName = "分公司账套-已调整",
                databaseName = "tenant_branch_v3",
                isEnabled = true
            }));
            Assert.False(modifyDbAfterInitEnv.GetProperty("success").GetBoolean());
            Assert.Equal(409, modifyDbAfterInitEnv.GetProperty("code").GetInt32());

            // 5. 唯一性与非法参数校验
            // 5.1 重复账套编码（忽略大小写）-> 409
            var dupCodeEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/SysTenant", new
            {
                tenantCode = "ACCT-2026",
                tenantName = "重复编码账套",
                databaseName = "tenant_dup_code"
            }));
            Assert.False(dupCodeEnv.GetProperty("success").GetBoolean());
            Assert.Equal(409, dupCodeEnv.GetProperty("code").GetInt32());

            // 5.2 重复数据库名（忽略大小写）-> 409
            var dupDbEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/SysTenant", new
            {
                tenantCode = "acct-dup-db",
                tenantName = "重复库名账套",
                databaseName = "TENANT_ACCT_2026"
            }));
            Assert.False(dupDbEnv.GetProperty("success").GetBoolean());
            Assert.Equal(409, dupDbEnv.GetProperty("code").GetInt32());

            // 5.3 与静态配置账套冲突 -> 409
            var staticConflictEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/SysTenant", new
            {
                tenantCode = "tenant-a",
                tenantName = "与静态配置冲突",
                databaseName = "tenant_static_conflict"
            }));
            Assert.False(staticConflictEnv.GetProperty("success").GetBoolean());
            Assert.Equal(409, staticConflictEnv.GetProperty("code").GetInt32());

            // 5.4 与数据中心库名冲突 -> 400
            var dcConflictEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/SysTenant", new
            {
                tenantCode = "acct-dc-conflict",
                tenantName = "与数据中心同名",
                databaseName = "datacenter"
            }));
            Assert.False(dcConflictEnv.GetProperty("success").GetBoolean());
            Assert.Equal(400, dcConflictEnv.GetProperty("code").GetInt32());

            // 6. 禁用账套后，原有绑定的 JWT 访问、刷新令牌以及新登录均应立即被拦截
            var disableEnv = await ReadEnvelopeAsync(await client.PostAsync($"/api/SysTenant/{acct1Id}/disable", null));
            Assert.True(disableEnv.GetProperty("success").GetBoolean());
            Assert.False(disableEnv.GetProperty("data").GetProperty("isEnabled").GetBoolean());

            var blockedReqEnv = await ReadEnvelopeAsync(await tenantClient.GetAsync("/api/SysUser/me"));
            Assert.False(blockedReqEnv.GetProperty("success").GetBoolean());
            Assert.Equal(403, blockedReqEnv.GetProperty("code").GetInt32());

            using var loginCheckClient = factory.CreateClient();
            var blockedLoginEnv = await ReadEnvelopeAsync(await loginCheckClient.PostAsJsonAsync("/api/SysUser/login", new
            {
                userLoginName = "admin",
                userPassword = "Admin@123",
                tenantId = "acct-2026"
            }));
            Assert.False(blockedLoginEnv.GetProperty("success").GetBoolean());
            Assert.Equal(400, blockedLoginEnv.GetProperty("code").GetInt32());

            var blockedRefreshEnv = await ReadEnvelopeAsync(await loginCheckClient.PostAsJsonAsync("/api/SysUser/refresh-token", new
            {
                refreshToken = tenantRefreshToken
            }));
            Assert.False(blockedRefreshEnv.GetProperty("success").GetBoolean());
            Assert.Equal(401, blockedRefreshEnv.GetProperty("code").GetInt32());

            // 6.1 重新启用后立即恢复访问
            var enableEnv = await ReadEnvelopeAsync(await client.PostAsync($"/api/SysTenant/{acct1Id}/enable", null));
            Assert.True(enableEnv.GetProperty("success").GetBoolean());
            Assert.True(enableEnv.GetProperty("data").GetProperty("isEnabled").GetBoolean());

            var recoveredReqEnv = await ReadEnvelopeAsync(await tenantClient.GetAsync("/api/SysUser/me"));
            Assert.True(recoveredReqEnv.GetProperty("success").GetBoolean(), recoveredReqEnv.ToString());

            // 7. 过期账套校验：将到期时间设置为过去时间后，路由与登录均被拒绝
            var expireUpdateEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync($"/api/SysTenant/update/{acct2Id}", new
            {
                tenantCode = "acct-branch",
                tenantName = "分公司账套-已过期",
                databaseName = "tenant_branch_v2",
                expireTime = DateTime.Now.AddMinutes(-5),
                isEnabled = true
            }));
            Assert.True(expireUpdateEnv.GetProperty("success").GetBoolean(), expireUpdateEnv.ToString());

            var expiredLoginEnv = await ReadEnvelopeAsync(await loginCheckClient.PostAsJsonAsync("/api/SysUser/login", new
            {
                userLoginName = "admin",
                userPassword = "Admin@123",
                tenantId = "acct-branch"
            }));
            Assert.False(expiredLoginEnv.GetProperty("success").GetBoolean());
            Assert.Equal(400, expiredLoginEnv.GetProperty("code").GetInt32());

            using var expiredHeaderReq = new HttpRequestMessage(HttpMethod.Get, "/api/SysUser/me");
            expiredHeaderReq.Headers.Add("X-Tenant-Id", "acct-branch");
            var expiredHeaderEnv = await ReadEnvelopeAsync(await loginCheckClient.SendAsync(expiredHeaderReq));
            Assert.False(expiredHeaderEnv.GetProperty("success").GetBoolean());
            Assert.Equal(403, expiredHeaderEnv.GetProperty("code").GetInt32());

            // 8. 分页查询、列表、批量启停与软删除
            var pageEnv = await ReadEnvelopeAsync(await client.GetAsync("/api/SysTenant?keyword=2026&isInitialized=true&pageIndex=1&pageSize=10"));
            Assert.True(pageEnv.GetProperty("success").GetBoolean());
            Assert.Equal(1, pageEnv.GetProperty("data").GetProperty("totalCount").GetInt32());

            var batchDisableEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/SysTenant/disable/batch", new[] { acct1Id, acct2Id }));
            Assert.True(batchDisableEnv.GetProperty("success").GetBoolean());
            Assert.Equal(2, batchDisableEnv.GetProperty("data").GetProperty("affectedCount").GetInt32());

            var batchEnableEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/SysTenant/enable/batch", new[] { acct1Id, acct2Id }));
            Assert.True(batchEnableEnv.GetProperty("success").GetBoolean());
            Assert.Equal(2, batchEnableEnv.GetProperty("data").GetProperty("affectedCount").GetInt32());

            var deleteEnv = await ReadEnvelopeAsync(await client.PostAsync($"/api/SysTenant/delete/{acct1Id}", null));
            Assert.True(deleteEnv.GetProperty("success").GetBoolean());

            var afterDeleteLoginEnv = await ReadEnvelopeAsync(await loginCheckClient.PostAsJsonAsync("/api/SysUser/login", new
            {
                userLoginName = "admin",
                userPassword = "Admin@123",
                tenantId = "acct-2026"
            }));
            Assert.False(afterDeleteLoginEnv.GetProperty("success").GetBoolean());
            Assert.Equal(400, afterDeleteLoginEnv.GetProperty("code").GetInt32());
        }

        [Fact]
        public async Task SysTenant_RbacPermissions_EnforcedProperly()
        {
            using var factory = new TemplateApiFactory();
            using var client = factory.CreateClient();

            var initEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/DataCenter/init", new { }));
            Assert.True(initEnv.GetProperty("success").GetBoolean());

            var adminLogin = await LoginAsync(client, "admin", "Admin@123");
            var adminToken = adminLogin.GetProperty("accessToken").GetString()!;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

            // 1. 确认默认菜单包含账套管理及其按钮权限
            var menusEnv = await ReadEnvelopeAsync(await client.GetAsync("/api/SysMenu/list"));
            var menus = menusEnv.GetProperty("data").EnumerateArray().ToList();
            var tenantListMenuId = menus.First(m => m.GetProperty("permCode").GetString() == "sys:tenant:list").GetProperty("id").GetString()!;
            var tenantCreateMenuId = menus.First(m => m.GetProperty("permCode").GetString() == "sys:tenant:create").GetProperty("id").GetString()!;
            var tenantInitMenuId = menus.First(m => m.GetProperty("permCode").GetString() == "sys:tenant:init").GetProperty("id").GetString()!;

            // 2. 创建无权限普通用户
            var createOpEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/SysUser", new
            {
                userLoginName = "tenant_op",
                userPassword = "TenantOp@123",
                userShowName = "账套运维员",
                isEnabled = true
            }));
            Assert.True(createOpEnv.GetProperty("success").GetBoolean());
            var opUserId = createOpEnv.GetProperty("data").GetProperty("id").GetString()!;

            using var opClient = factory.CreateClient();
            var opLogin = await LoginAsync(opClient, "tenant_op", "TenantOp@123");
            opClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Bearer",
                opLogin.GetProperty("accessToken").GetString()!);

            // 无权限时查询与新增均被拒绝 (403)
            var deniedListEnv = await ReadEnvelopeAsync(await opClient.GetAsync("/api/SysTenant/list"));
            Assert.False(deniedListEnv.GetProperty("success").GetBoolean());
            Assert.Equal(403, deniedListEnv.GetProperty("code").GetInt32());

            var deniedCreateEnv = await ReadEnvelopeAsync(await opClient.PostAsJsonAsync("/api/SysTenant", new
            {
                tenantCode = "op-acct",
                tenantName = "无权新建账套",
                databaseName = "tenant_op_denied"
            }));
            Assert.False(deniedCreateEnv.GetProperty("success").GetBoolean());
            Assert.Equal(403, deniedCreateEnv.GetProperty("code").GetInt32());

            // 3. 授予查询 + 新增 + 初始化权限后允许对应操作，但禁用接口仍返回 403
            var assignEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync($"/api/SysUser/{opUserId}/menus", new
            {
                menuIds = new[] { tenantListMenuId, tenantCreateMenuId, tenantInitMenuId }
            }));
            Assert.True(assignEnv.GetProperty("success").GetBoolean());

            var allowedCreateEnv = await ReadEnvelopeAsync(await opClient.PostAsJsonAsync("/api/SysTenant", new
            {
                tenantCode = "op-acct",
                tenantName = "授权新建账套",
                databaseName = "tenant_op_allowed",
                autoInitializeDatabase = false
            }));
            Assert.True(allowedCreateEnv.GetProperty("success").GetBoolean(), allowedCreateEnv.ToString());
            var createdTenantId = allowedCreateEnv.GetProperty("data").GetProperty("id").GetString()!;

            var allowedInitEnv = await ReadEnvelopeAsync(await opClient.PostAsync($"/api/SysTenant/{createdTenantId}/init", null));
            Assert.True(allowedInitEnv.GetProperty("success").GetBoolean(), allowedInitEnv.ToString());

            var deniedDisableEnv = await ReadEnvelopeAsync(await opClient.PostAsync($"/api/SysTenant/{createdTenantId}/disable", null));
            Assert.False(deniedDisableEnv.GetProperty("success").GetBoolean());
            Assert.Equal(403, deniedDisableEnv.GetProperty("code").GetInt32());
        }

        [Fact]
        public void TenantCredentialProtector_Encrypts_Decrypts_And_DetectsTampering()
        {
            const string key = "unit-test-encryption-key-2026-secret";
            const string plaintext = "P@ss;word=123!中文#";

            var cipher1 = TenantCredentialProtector.Protect(plaintext, key);
            var cipher2 = TenantCredentialProtector.Protect(plaintext, key);

            Assert.NotNull(cipher1);
            Assert.NotNull(cipher2);
            Assert.StartsWith("v1:", cipher1, StringComparison.Ordinal);
            Assert.NotEqual(cipher1, cipher2); // 每次加密使用随机 Nonce
            Assert.DoesNotContain(plaintext, cipher1, StringComparison.Ordinal);

            Assert.Equal(plaintext, TenantCredentialProtector.Unprotect(cipher1, key));
            Assert.Equal(plaintext, TenantCredentialProtector.Unprotect(cipher2, key));

            // 空值透传 null
            Assert.Null(TenantCredentialProtector.Protect(null, key));
            Assert.Null(TenantCredentialProtector.Protect(string.Empty, key));
            Assert.Null(TenantCredentialProtector.Unprotect(null, key));

            // 错误密钥无法解密
            Assert.Throws<InvalidOperationException>(() =>
                TenantCredentialProtector.Unprotect(cipher1, "wrong-encryption-key"));

            // 密文篡改会被 GCM 认证标签拦截
            var rawBytes = Convert.FromBase64String(cipher1["v1:".Length..]);
            rawBytes[^1] ^= 0xFF;
            var tampered = "v1:" + Convert.ToBase64String(rawBytes);
            Assert.Throws<InvalidOperationException>(() =>
                TenantCredentialProtector.Unprotect(tampered, key));
        }

        [Fact]
        public void TenantConnectionStringBuilder_CustomServer_SupportsMultipleEngines_And_RejectsUnsafeInputs()
        {
            var sqlServerDcOptions = new SqlSugarOptions
            {
                DbType = DbType.SqlServer,
                ConnectionString = "Data Source=127.0.0.1;Initial Catalog=DataCenter;User ID=sa;Password=DcSecret123;MultipleActiveResultSets=True;Encrypt=True;TrustServerCertificate=True;"
            };

            // 1. 同引擎跨服务器（SqlServer -> 其他 SqlServer 实例，继承安全连接选项，完全替换主机/端口/库名/账号/密码）
            var remoteSqlServerConn = TenantConnectionStringBuilder.BuildConnectionString(
                sqlServerDcOptions,
                new TenantDatabaseTarget
                {
                    DatabaseName = "DataCenter", // 不同服务器允许与数据中心库同名
                    UseCustomServer = true,
                    DbType = DbType.SqlServer,
                    DbServer = "10.0.0.20",
                    DbPort = 1434,
                    DbUserName = "tenant_sa",
                    DbPassword = "P@ss;word=123"
                });
            Assert.Contains("Data Source=10.0.0.20,1434", remoteSqlServerConn, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Initial Catalog=DataCenter", remoteSqlServerConn, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("User ID=tenant_sa", remoteSqlServerConn, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("P@ss;word=123", remoteSqlServerConn, StringComparison.Ordinal);
            Assert.Contains("TrustServerCertificate=True", remoteSqlServerConn, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("127.0.0.1", remoteSqlServerConn, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("DcSecret123", remoteSqlServerConn, StringComparison.Ordinal);

            // 2. 跨引擎（数据中心 SqlServer -> 账套 MySql / PostgreSQL）
            var mysqlConn = TenantConnectionStringBuilder.BuildConnectionString(
                sqlServerDcOptions,
                new TenantDatabaseTarget
                {
                    DatabaseName = "erp_mysql_01",
                    UseCustomServer = true,
                    DbType = DbType.MySql,
                    DbServer = "10.0.0.30",
                    DbPort = 3307,
                    DbUserName = "erp_user",
                    DbPassword = "MySql@Password1"
                });
            Assert.Contains("Server=10.0.0.30", mysqlConn, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Port=3307", mysqlConn, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Database=erp_mysql_01", mysqlConn, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Uid=erp_user", mysqlConn, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Pwd=MySql@Password1", mysqlConn, StringComparison.Ordinal);
            Assert.DoesNotContain("MultipleActiveResultSets", mysqlConn, StringComparison.OrdinalIgnoreCase);

            var pgConn = TenantConnectionStringBuilder.BuildConnectionString(
                sqlServerDcOptions,
                new TenantDatabaseTarget
                {
                    DatabaseName = "erp_pg_01",
                    UseCustomServer = true,
                    DbType = DbType.PostgreSQL,
                    DbServer = "10.0.0.40",
                    DbPort = 5432,
                    DbUserName = "pg_user",
                    DbPassword = "Pg@Password1"
                });
            Assert.Contains("Host=10.0.0.40", pgConn, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Port=5432", pgConn, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Database=erp_pg_01", pgConn, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Username=pg_user", pgConn, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Password=Pg@Password1", pgConn, StringComparison.Ordinal);

            // 3. 保存前探活连接（SqlServer 连 master，PostgreSQL 连 postgres，MySql 不指定 Database）
            var sqlProbe = TenantConnectionStringBuilder.BuildServerProbeConnectionConfig(
                sqlServerDcOptions,
                new TenantDatabaseTarget
                {
                    DatabaseName = "future_db",
                    UseCustomServer = true,
                    DbType = DbType.SqlServer,
                    DbServer = "10.0.0.20",
                    DbPort = 1433,
                    DbUserName = "tenant_sa",
                    DbPassword = "Pwd123"
                });
            Assert.Contains("Initial Catalog=master", sqlProbe.ConnectionString, StringComparison.OrdinalIgnoreCase);

            var mysqlProbe = TenantConnectionStringBuilder.BuildServerProbeConnectionConfig(
                sqlServerDcOptions,
                new TenantDatabaseTarget
                {
                    DatabaseName = "future_mysql_db",
                    UseCustomServer = true,
                    DbType = DbType.MySql,
                    DbServer = "10.0.0.30",
                    DbUserName = "erp_user",
                    DbPassword = "Pwd123"
                });
            Assert.DoesNotContain("future_mysql_db", mysqlProbe.ConnectionString, StringComparison.OrdinalIgnoreCase);

            // 4. 安全性与非法参数校验
            // 指向与数据中心相同的服务器（127.0.0.1:1433）且库名为 DataCenter 时应被拒绝
            Assert.Throws<ArgumentException>(() =>
                TenantConnectionStringBuilder.BuildConnectionString(
                    sqlServerDcOptions,
                    new TenantDatabaseTarget
                    {
                        DatabaseName = "DataCenter",
                        UseCustomServer = true,
                        DbType = DbType.SqlServer,
                        DbServer = "127.0.0.1",
                        DbPort = 1433,
                        DbUserName = "sa",
                        DbPassword = "Pwd123"
                    }));

            // 服务器地址包含连接串分隔符注入
            Assert.Throws<ArgumentException>(() =>
                TenantConnectionStringBuilder.ValidateAndNormalizeCustomServer("10.0.0.1;User ID=evil", DbType.SqlServer));

            // 端口越界或 SQLite 配置端口
            Assert.Throws<ArgumentException>(() =>
                TenantConnectionStringBuilder.ValidateCustomPort(70000, DbType.SqlServer));
            Assert.Throws<ArgumentException>(() =>
                TenantConnectionStringBuilder.ValidateCustomPort(1433, DbType.Sqlite));

            // 网络库缺少账号或密码
            Assert.Throws<ArgumentException>(() =>
                TenantConnectionStringBuilder.ValidateAndNormalizeCustomUserName("", DbType.SqlServer));
            Assert.Throws<ArgumentException>(() =>
                TenantConnectionStringBuilder.ValidateCustomPassword("", DbType.SqlServer, isRequired: true));

            // 不支持的数据库类型名称
            Assert.Throws<ArgumentException>(() =>
                TenantConnectionStringBuilder.ParseEffectiveDbType("UnknownDb", sqlServerDcOptions));
        }

        [Fact]
        public async Task SysTenant_CustomServer_Create_Encrypt_AuditMask_UpdateCredentials_And_DynamicRouting_WorkEndToEnd()
        {
            var otherServerDir = Path.Combine(Path.GetTempPath(), $"dc-other-server-{Guid.NewGuid():N}");
            Directory.CreateDirectory(otherServerDir);

            try
            {
                using var factory = new TemplateApiFactory();
                using var client = factory.CreateClient();

                var initEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/DataCenter/init", new { }));
                Assert.True(initEnv.GetProperty("success").GetBoolean(), initEnv.ToString());

                var adminLogin = await LoginAsync(client, "admin", "Admin@123");
                var adminToken = adminLogin.GetProperty("accessToken").GetString()!;
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

                // 1. 先在默认数据中心服务器创建一个账套（库名 shared_biz_db）
                var defaultTenantEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/SysTenant", new
                {
                    tenantCode = "default-srv-acct",
                    tenantName = "同服账套",
                    databaseName = "shared_biz_db",
                    isEnabled = true
                }));
                Assert.True(defaultTenantEnv.GetProperty("success").GetBoolean(), defaultTenantEnv.ToString());
                var defaultTenantData = defaultTenantEnv.GetProperty("data");
                Assert.False(defaultTenantData.GetProperty("useCustomServer").GetBoolean());
                Assert.False(defaultTenantData.GetProperty("hasDbPassword").GetBoolean());

                // 2. 保存前连接测试接口（POST /api/SysTenant/test-connection）探测其他服务器
                var probeEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/SysTenant/test-connection", new
                {
                    useCustomServer = true,
                    dbType = "Sqlite",
                    dbServer = otherServerDir,
                    databaseName = "shared_biz_db",
                    dbUserName = "remote_admin",
                    dbPassword = "Remote@Secret;99"
                }));
                Assert.True(probeEnv.GetProperty("success").GetBoolean(), probeEnv.ToString());
                Assert.True(probeEnv.GetProperty("data").GetProperty("connected").GetBoolean());
                Assert.True(probeEnv.GetProperty("data").GetProperty("useCustomServer").GetBoolean());
                Assert.Equal(otherServerDir, probeEnv.GetProperty("data").GetProperty("dbServer").GetString());

                // 3. 在其他服务器新建账套，允许使用与默认服务器相同的数据库名 shared_biz_db，并配置账号密码
                var remoteCreateEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/SysTenant", new
                {
                    tenantCode = "remote-srv-acct",
                    tenantName = "异地独立服务器账套",
                    databaseName = "shared_biz_db",
                    useCustomServer = true,
                    dbType = "Sqlite",
                    dbServer = otherServerDir,
                    dbUserName = "remote_admin",
                    dbPassword = "Remote@Secret;99",
                    isEnabled = true
                }));
                Assert.True(remoteCreateEnv.GetProperty("success").GetBoolean(), remoteCreateEnv.ToString());
                var remoteData = remoteCreateEnv.GetProperty("data");
                var remoteId = remoteData.GetProperty("id").GetString()!;

                // 3.1 验证接口响应包含服务器信息与 hasDbPassword=true，但绝不泄露密码明文或密文
                Assert.True(remoteData.GetProperty("useCustomServer").GetBoolean());
                Assert.Equal("Sqlite", remoteData.GetProperty("dbType").GetString());
                Assert.Equal(otherServerDir, remoteData.GetProperty("dbServer").GetString());
                Assert.Equal("remote_admin", remoteData.GetProperty("dbUserName").GetString());
                Assert.True(remoteData.GetProperty("hasDbPassword").GetBoolean());
                Assert.True(remoteData.GetProperty("isInitialized").GetBoolean());
                Assert.False(remoteData.TryGetProperty("dbPassword", out _));
                Assert.False(remoteData.TryGetProperty("dbPasswordEncrypted", out _));
                Assert.DoesNotContain("Remote@Secret;99", remoteCreateEnv.ToString(), StringComparison.Ordinal);

                // 3.2 验证落库密文为 AES-256-GCM 密文且可正确解密，且独立物理库文件确实生成在目标服务器目录
                var expectedRemoteDbFile = Path.Combine(otherServerDir, "shared_biz_db.db");
                Assert.True(File.Exists(expectedRemoteDbFile));

                using (var scope = factory.Services.CreateScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<ISqlSugarClient>().GetDataCenterDb();
                    var options = scope.ServiceProvider.GetRequiredService<IOptionsMonitor<SqlSugarOptions>>().CurrentValue;
                    var persisted = await db.Queryable<SysTenant>()
                        .FirstAsync(t => t.TenantCode == "remote-srv-acct");
                    Assert.NotNull(persisted);
                    Assert.True(persisted.UseCustomServer);
                    Assert.StartsWith("v1:", persisted.DbPasswordEncrypted, StringComparison.Ordinal);
                    Assert.NotEqual("Remote@Secret;99", persisted.DbPasswordEncrypted);
                    Assert.Equal(
                        "Remote@Secret;99",
                        TenantCredentialProtector.Unprotect(persisted.DbPasswordEncrypted, options.CredentialEncryptionKey));
                }

                // 3.3 验证审计日志中 dbPassword 已自动脱敏，不泄露密码明文
                var auditEnv = await ReadEnvelopeAsync(await client.GetAsync("/api/SysAuditLog?module=账套管理&pageIndex=1&pageSize=20"));
                Assert.True(auditEnv.GetProperty("success").GetBoolean());
                var auditItems = auditEnv.GetProperty("data").GetProperty("items").ToString();
                Assert.DoesNotContain("Remote@Secret;99", auditItems, StringComparison.Ordinal);
                Assert.Contains("******", auditItems, StringComparison.Ordinal);

                // 3.4 验证运行时路由指向独立服务器目录下的物理库
                using (var scope = factory.Services.CreateScope())
                {
                    var tenantContext = scope.ServiceProvider.GetRequiredService<ITenantContext>();
                    tenantContext.TenantId = "remote-srv-acct";
                    var db = scope.ServiceProvider.GetRequiredService<ISqlSugarClient>();
                    Assert.Equal("remote-srv-acct", db.CurrentConnectionConfig.ConfigId.ToString());
                    Assert.Equal(
                        expectedRemoteDbFile,
                        TenantConnectionStringBuilder.TryExtractSqliteFilePath(db.CurrentConnectionConfig.ConnectionString));
                    Assert.True(db.Ado.IsValidConnection());
                }

                // 4. 在同一自定义服务器上重复使用相同数据库名应返回 409 冲突
                var sameRemoteDupEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/SysTenant", new
                {
                    tenantCode = "remote-srv-dup",
                    tenantName = "同异地服务器重库名",
                    databaseName = "shared_biz_db",
                    useCustomServer = true,
                    dbType = "Sqlite",
                    dbServer = otherServerDir,
                    dbUserName = "remote_admin",
                    dbPassword = "AnotherPassword1",
                    autoInitializeDatabase = false
                }));
                Assert.False(sameRemoteDupEnv.GetProperty("success").GetBoolean());
                Assert.Equal(409, sameRemoteDupEnv.GetProperty("code").GetInt32());

                // 5. 已初始化账套不允许切换服务器，但允许修改账号并在密码留空时保留原有加密密码，或轮换新密码
                var switchServerEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync($"/api/SysTenant/update/{remoteId}", new
                {
                    tenantCode = "remote-srv-acct",
                    tenantName = "尝试切换服务器",
                    databaseName = "shared_biz_db",
                    useCustomServer = false,
                    isEnabled = true
                }));
                Assert.False(switchServerEnv.GetProperty("success").GetBoolean());
                Assert.Equal(409, switchServerEnv.GetProperty("code").GetInt32());

                // 留空密码修改账号 -> 保留原加密密码
                var keepPwdUpdateEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync($"/api/SysTenant/update/{remoteId}", new
                {
                    tenantCode = "remote-srv-acct",
                    tenantName = "异地独立服务器账套-改账号",
                    databaseName = "shared_biz_db",
                    useCustomServer = true,
                    dbType = "Sqlite",
                    dbServer = otherServerDir,
                    dbUserName = "remote_admin_v2",
                    isEnabled = true
                }));
                Assert.True(keepPwdUpdateEnv.GetProperty("success").GetBoolean(), keepPwdUpdateEnv.ToString());
                Assert.Equal("remote_admin_v2", keepPwdUpdateEnv.GetProperty("data").GetProperty("dbUserName").GetString());
                Assert.True(keepPwdUpdateEnv.GetProperty("data").GetProperty("hasDbPassword").GetBoolean());

                using (var scope = factory.Services.CreateScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<ISqlSugarClient>().GetDataCenterDb();
                    var options = scope.ServiceProvider.GetRequiredService<IOptionsMonitor<SqlSugarOptions>>().CurrentValue;
                    var persisted = await db.Queryable<SysTenant>().FirstAsync(t => t.TenantCode == "remote-srv-acct");
                    Assert.Equal(
                        "Remote@Secret;99",
                        TenantCredentialProtector.Unprotect(persisted.DbPasswordEncrypted, options.CredentialEncryptionKey));
                }

                // 显式提供新密码 -> 重新加密更新
                var rotatePwdEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync($"/api/SysTenant/update/{remoteId}", new
                {
                    tenantCode = "remote-srv-acct",
                    tenantName = "异地独立服务器账套-轮换密码",
                    databaseName = "shared_biz_db",
                    useCustomServer = true,
                    dbType = "Sqlite",
                    dbServer = otherServerDir,
                    dbUserName = "remote_admin_v2",
                    dbPassword = "Rotated@NewPwd2026",
                    isEnabled = true
                }));
                Assert.True(rotatePwdEnv.GetProperty("success").GetBoolean(), rotatePwdEnv.ToString());

                using (var scope = factory.Services.CreateScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<ISqlSugarClient>().GetDataCenterDb();
                    var options = scope.ServiceProvider.GetRequiredService<IOptionsMonitor<SqlSugarOptions>>().CurrentValue;
                    var persisted = await db.Queryable<SysTenant>().FirstAsync(t => t.TenantCode == "remote-srv-acct");
                    Assert.Equal(
                        "Rotated@NewPwd2026",
                        TenantCredentialProtector.Unprotect(persisted.DbPasswordEncrypted, options.CredentialEncryptionKey));
                }

                // 6. 新建跨引擎远程 SqlServer 账套（延迟初始化），验证 TenantConnectionProvider 运行时解密并生成准确连接配置
                var sqlServerRemoteEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/SysTenant", new
                {
                    tenantCode = "remote-mssql-acct",
                    tenantName = "远程 SQL Server 账套",
                    databaseName = "ErpProd2026",
                    useCustomServer = true,
                    dbType = "SqlServer",
                    dbServer = "10.88.0.15",
                    dbPort = 1434,
                    dbUserName = "erp_sa",
                    dbPassword = "SqlServer@2026!",
                    autoInitializeDatabase = false,
                    isEnabled = true
                }));
                Assert.True(sqlServerRemoteEnv.GetProperty("success").GetBoolean(), sqlServerRemoteEnv.ToString());
                var mssqlData = sqlServerRemoteEnv.GetProperty("data");
                Assert.Equal("SqlServer", mssqlData.GetProperty("dbType").GetString());
                Assert.Equal("10.88.0.15", mssqlData.GetProperty("dbServer").GetString());
                Assert.Equal(1434, mssqlData.GetProperty("dbPort").GetInt32());
                Assert.Equal("erp_sa", mssqlData.GetProperty("dbUserName").GetString());
                Assert.True(mssqlData.GetProperty("hasDbPassword").GetBoolean());

                var provider = factory.Services.GetRequiredService<ITenantConnectionProvider>();
                var resolution = provider.Resolve("remote-mssql-acct");
                Assert.True(resolution.IsAvailable);
                Assert.Equal(DbType.SqlServer, resolution.ConnectionConfig!.DbType);
                Assert.Contains("Data Source=10.88.0.15,1434", resolution.ConnectionConfig.ConnectionString, StringComparison.OrdinalIgnoreCase);
                Assert.Contains("Initial Catalog=ErpProd2026", resolution.ConnectionConfig.ConnectionString, StringComparison.OrdinalIgnoreCase);
                Assert.Contains("User ID=erp_sa", resolution.ConnectionConfig.ConnectionString, StringComparison.OrdinalIgnoreCase);
                Assert.Contains("Password=SqlServer@2026!", resolution.ConnectionConfig.ConnectionString, StringComparison.Ordinal);

                // 7. 验证列表筛选支持 useCustomServer 与 keyword 匹配服务器地址
                var customFilterEnv = await ReadEnvelopeAsync(await client.GetAsync("/api/SysTenant?useCustomServer=true&keyword=10.88.0.15&pageIndex=1&pageSize=10"));
                Assert.True(customFilterEnv.GetProperty("success").GetBoolean());
                Assert.Equal(1, customFilterEnv.GetProperty("data").GetProperty("totalCount").GetInt32());
                Assert.Equal("remote-mssql-acct", customFilterEnv.GetProperty("data").GetProperty("items")[0].GetProperty("tenantCode").GetString());
            }
            finally
            {
                try
                {
                    if (Directory.Exists(otherServerDir))
                    {
                        Directory.Delete(otherServerDir, recursive: true);
                    }
                }
                catch
                {
                    // SQLite 连接池释放可能有短暂文件句柄延迟，忽略临时目录清理异常
                }
            }
        }

        [Fact]
        public void TenantBusinessEntityInitialization_OnlyCreatesBusinessEntityTables_WithoutSeedData()
        {
            var businessTypes = SqlSugarSetup.GetTenantBusinessEntityTypes(
                typeof(multiple.datacenter.template.Domain.EntityExtend).Assembly,
                typeof(multiple.datacenter.template.Domain.EntityExtend));

            Assert.NotEmpty(businessTypes);
            Assert.All(businessTypes, t => Assert.True(SqlSugarSetup.IsBusinessEntity(t)));
            Assert.Contains(businessTypes, t => t.Name == "Material");
            Assert.DoesNotContain(businessTypes, t => t == typeof(BusinessMenu));
            Assert.DoesNotContain(businessTypes, t => t == typeof(BusinessRole));
            Assert.DoesNotContain(businessTypes, t => t == typeof(BusinessRoleMenu));
            Assert.DoesNotContain(businessTypes, t => t == typeof(BusinessUserRole));
            Assert.DoesNotContain(businessTypes, t => t == typeof(BusinessUserMenu));
            Assert.DoesNotContain(businessTypes, t => t == typeof(SysTenant) || t == typeof(SysUser));

            var tempDir = Path.Combine(Path.GetTempPath(), $"tenant-biz-init-{Guid.NewGuid():N}");
            var dbPath = Path.Combine(tempDir, "biz_tenant.db");
            try
            {
                var tenantConfig = new ConnectionConfig
                {
                    ConfigId = "biz-test",
                    DbType = DbType.Sqlite,
                    ConnectionString = $"Data Source={dbPath}",
                    IsAutoCloseConnection = true
                };

                var initializedTables = SqlSugarSetup.InitializeTenantDatabase(tenantConfig, businessTypes);
                Assert.Contains("Material", initializedTables);
                Assert.DoesNotContain("Business_Menu", initializedTables);
                Assert.DoesNotContain("Business_Role", initializedTables);

                using var db = new SqlSugarClient(tenantConfig);
                Assert.True(db.DbMaintenance.IsAnyTable("Material", isCache: false));
                Assert.False(db.DbMaintenance.IsAnyTable("Business_Menu", isCache: false));
                Assert.False(db.DbMaintenance.IsAnyTable("Business_Role", isCache: false));
                Assert.False(db.DbMaintenance.IsAnyTable("Sys_Tenant", isCache: false));
                Assert.False(db.DbMaintenance.IsAnyTable("Sys_User", isCache: false));

                var columns = db.DbMaintenance.GetColumnInfosByTableName("Material", isCache: false)
                    .Select(c => c.DbColumnName)
                    .ToList();
                Assert.Contains("MaterialCode", columns, StringComparer.OrdinalIgnoreCase);
                Assert.Contains("IsEnabled", columns, StringComparer.OrdinalIgnoreCase);
                Assert.Equal(0, db.Queryable<multiple.datacenter.template.Domain.BusinessEntities.BasicInformation.Material>().Count());
            }
            finally
            {
                try
                {
                    if (Directory.Exists(tempDir))
                    {
                        Directory.Delete(tempDir, recursive: true);
                    }
                }
                catch
                {
                    // 忽略 SQLite 临时目录清理延迟异常
                }
            }
        }

        [Fact]
        public async Task DataCenter_Initialize_SeedsBusinessMenusAndRoles_And_BusinessRbacServicesWorkOnDataCenterDb()
        {
            using var factory = new TemplateApiFactory();
            using var client = factory.CreateClient();

            // 1. 初始化数据中心，确认所有业务用户及业务 RBAC 表全部建在数据中心库中并幂等初始化默认菜单与 business_admin 角色
            var dcInitEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/DataCenter/init", new { }));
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
            Assert.Equal("business_admin", dcInitData.GetProperty("defaultBusinessRoleCode").GetString());

            // 1.1 重复初始化保持幂等
            var reInitEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/DataCenter/init", new { }));
            Assert.True(reInitEnv.GetProperty("success").GetBoolean(), reInitEnv.ToString());
            Assert.Equal(0, reInitEnv.GetProperty("data").GetProperty("defaultBusinessMenusCreatedCount").GetInt32());
            Assert.False(reInitEnv.GetProperty("data").GetProperty("defaultBusinessRoleCreated").GetBoolean());

            var adminLogin = await LoginAsync(client, "admin", "Admin@123");
            var adminToken = adminLogin.GetProperty("accessToken").GetString()!;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

            // 2. 账套初始化仅创建业务数据表（如 Material），不再在账套库建 Business_Menu / Business_Role
            var createTenantEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/SysTenant", new
            {
                tenantCode = "acct-menu-01",
                tenantName = "物料业务测试账套",
                databaseName = "tenant_acct_menu_01",
                autoInitializeDatabase = false,
                isEnabled = true
            }));
            Assert.True(createTenantEnv.GetProperty("success").GetBoolean(), createTenantEnv.ToString());
            var tenantId = createTenantEnv.GetProperty("data").GetProperty("id").GetString()!;

            var tenantInitEnv = await ReadEnvelopeAsync(await client.PostAsync($"/api/SysTenant/{tenantId}/init", null));
            Assert.True(tenantInitEnv.GetProperty("success").GetBoolean(), tenantInitEnv.ToString());
            var tenantTables = tenantInitEnv.GetProperty("data")
                .GetProperty("initializedTables")
                .EnumerateArray()
                .Select(x => x.GetString())
                .ToList();
            Assert.Contains("Material", tenantTables);
            Assert.DoesNotContain("Business_Menu", tenantTables);
            Assert.DoesNotContain("Business_Role", tenantTables);

            // 3. 即使切换到业务账套上下文，IBusinessMenuService / IBusinessRoleService / IBusinessPermissionService 仍稳定路由到数据中心库
            using var scope = factory.Services.CreateScope();
            var tenantContext = scope.ServiceProvider.GetRequiredService<ITenantContext>();
            tenantContext.TenantId = "acct-menu-01";

            var menuService = scope.ServiceProvider.GetRequiredService<IBusinessMenuService>();
            var tree = await menuService.GetMenuTreeAsync();

            var basicInfoNode = Assert.Single(tree, m => m.MenuCode == "business:basic-info");
            Assert.Equal("基础信息", basicInfoNode.MenuName);
            Assert.Equal(1, basicInfoNode.MenuType);

            var materialNode = Assert.Single(basicInfoNode.Children, m => m.MenuCode == "business:basic-info:material");
            Assert.Equal("物料管理", materialNode.MenuName);
            Assert.Equal(2, materialNode.MenuType);
            Assert.Equal("/basic-info/material", materialNode.RoutePath);
            Assert.Equal("basic-info/material/index", materialNode.Component);
            Assert.Equal("business:material:list", materialNode.PermCode);

            var materialDetailNode = Assert.Single(materialNode.Children, m => m.MenuCode == "business:basic-info:material:detail");
            Assert.Equal("物料详情", materialDetailNode.MenuName);
            Assert.Equal(2, materialDetailNode.MenuType);
            Assert.Equal("/basic-info/material/detail/:id", materialDetailNode.RoutePath);
            Assert.Equal("basic-info/material/detail", materialDetailNode.Component);
            Assert.Equal("business:material:detail", materialDetailNode.PermCode);
            Assert.False(materialDetailNode.IsVisible);

            var materialButtons = materialNode.Children.Where(c => c.MenuType == 3).ToList();
            var buttonMenuCodes = materialButtons.Select(c => c.MenuCode).ToList();
            Assert.Contains("business:basic-info:material:create", buttonMenuCodes);
            Assert.Contains("business:basic-info:material:update", buttonMenuCodes);
            Assert.Contains("business:basic-info:material:delete", buttonMenuCodes);
            Assert.Contains("business:basic-info:material:disable", buttonMenuCodes);

            var buttonPermCodes = materialButtons.Select(c => c.PermCode).ToList();
            Assert.Equal(4, buttonPermCodes.Count);
            Assert.Contains("business:material:create", buttonPermCodes);
            Assert.Contains("business:material:update", buttonPermCodes);
            Assert.Contains("business:material:delete", buttonPermCodes);
            Assert.Contains("business:material:disable", buttonPermCodes);

            // 4.1 验证业务菜单新增、防重、防环路与含子节点删除保护
            var createdDir = await menuService.CreateAsync(new BusinessMenuSaveDto
            {
                ParentId = 0,
                MenuCode = "business:warehouse",
                MenuName = "仓储管理",
                MenuType = 1,
                RoutePath = "/warehouse",
                SortOrder = 2,
                IsVisible = true,
                IsEnabled = true
            });
            Assert.True(createdDir.Id > 0);

            await Assert.ThrowsAsync<InvalidOperationException>(() => menuService.CreateAsync(new BusinessMenuSaveDto
            {
                ParentId = 0,
                MenuCode = "business:warehouse",
                MenuName = "重复编码",
                MenuType = 1
            }));

            var createdChild = await menuService.CreateAsync(new BusinessMenuSaveDto
            {
                ParentId = createdDir.Id,
                MenuCode = "business:warehouse:stock",
                MenuName = "库存查询",
                MenuType = 2,
                RoutePath = "/warehouse/stock",
                Component = "warehouse/stock/index",
                PermCode = "business:stock:list",
                SortOrder = 1,
                IsVisible = true,
                IsEnabled = true
            });

            await Assert.ThrowsAsync<ArgumentException>(() => menuService.UpdateAsync(createdDir.Id, new BusinessMenuSaveDto
            {
                ParentId = createdChild.Id,
                MenuCode = "business:warehouse",
                MenuName = "仓储管理",
                MenuType = 1
            }));

            await Assert.ThrowsAsync<InvalidOperationException>(() => menuService.DeleteAsync(createdDir.Id));

            var deletedCount = await menuService.DeleteBatchAsync([createdDir.Id, createdChild.Id]);
            Assert.Equal(2, deletedCount);

            // 5. 验证业务权限管理（业务角色、角色-菜单绑定、业务用户-角色/直授菜单绑定、权限聚合与级联清理）
            var createBizUserEnv = await ReadEnvelopeAsync(await client.PostAsJsonAsync("/api/BusinessUser", new
            {
                userLoginName = "biz_perm_alice",
                userPassword = "AlicePassword@123",
                userShowName = "业务权限测试用户",
                isEnabled = true
            }));
            Assert.True(createBizUserEnv.GetProperty("success").GetBoolean(), createBizUserEnv.ToString());
            var bizUserId = long.Parse(createBizUserEnv.GetProperty("data").GetProperty("id").GetString()!);

            var roleService = scope.ServiceProvider.GetRequiredService<IBusinessRoleService>();
            var permService = scope.ServiceProvider.GetRequiredService<IBusinessPermissionService>();

            // 5.1 账套初始化默认创建了 business_admin 角色并绑定全部 20 条默认业务菜单
            var allRoles = await roleService.QueryListAsync();
            var defaultAdminRole = Assert.Single(allRoles, r => r.RoleCode == "business_admin");
            Assert.Equal(20, defaultAdminRole.MenuIds.Count);
            var adminRoleMenus = await roleService.GetRoleMenusAsync(defaultAdminRole.Id);
            Assert.Equal(20, adminRoleMenus.MenuIds.Count);
            Assert.Contains(adminRoleMenus.MenuTree, n => n.MenuCode == "business:system");
            Assert.Contains(adminRoleMenus.MenuTree, n => n.MenuCode == "business:basic-info");

            // 5.2 新建自定义业务角色并绑定“物料管理”页面菜单（MenuType=2），同时为用户直授“新增物料”按钮（MenuType=3）
            var materialCreateBtn = Assert.Single(materialNode.Children, c => c.PermCode == "business:material:create");
            var operatorRole = await roleService.CreateAsync(new BusinessRoleSaveDto
            {
                RoleCode = "material_viewer",
                RoleName = "物料查看员",
                DataScope = 1,
                SortOrder = 2,
                IsEnabled = true,
                MenuIds = [materialNode.Id]
            });
            Assert.Equal([materialNode.Id], operatorRole.MenuIds);

            await permService.AssignUserRolesAsync(bizUserId, [operatorRole.Id]);
            var permResult = await permService.AssignUserMenusAsync(bizUserId, [materialCreateBtn.Id]);

            Assert.Equal([operatorRole.Id], permResult.RoleIds);
            Assert.Contains("material_viewer", permResult.RoleCodes);
            Assert.Equal([materialCreateBtn.Id], permResult.DirectMenuIds);
            Assert.Contains("business:material:list", permResult.Permissions);
            Assert.Contains("business:material:create", permResult.Permissions);
            Assert.DoesNotContain("business:material:delete", permResult.Permissions);
            Assert.Equal(["business:material:create"], permResult.ButtonPermissions);

            Assert.True(await permService.HasPermissionAsync(bizUserId, "business:material:list"));
            Assert.True(await permService.HasPermissionAsync(bizUserId, "business:material:create"));
            Assert.False(await permService.HasPermissionAsync(bizUserId, "business:material:delete"));

            // 5.3 验证角色下业务用户跨库查询
            var roleUsers = await roleService.GetRoleUsersAsync(operatorRole.Id);
            var boundUser = Assert.Single(roleUsers);
            Assert.Equal(bizUserId, boundUser.Id);
            Assert.Equal("biz_perm_alice", boundUser.UserLoginName);

            // 5.4 禁用角色后，角色继承的权限立即失效，直授菜单权限保留
            await roleService.UpdateAsync(operatorRole.Id, new BusinessRoleSaveDto
            {
                RoleCode = "material_viewer",
                RoleName = "物料查看员",
                DataScope = 1,
                SortOrder = 2,
                IsEnabled = false
            });
            var afterDisableRole = await permService.GetUserPermissionsAsync(bizUserId);
            Assert.DoesNotContain("business:material:list", afterDisableRole.Permissions);
            Assert.Contains("business:material:create", afterDisableRole.Permissions);

            // 5.5 软删除角色会级联清理角色-用户与角色-菜单关联
            Assert.True(await roleService.DeleteAsync(operatorRole.Id));
            var afterDeleteRole = await permService.GetUserPermissionsAsync(bizUserId);
            Assert.Empty(afterDeleteRole.RoleIds);

            // 5.6 授予默认 business_admin 角色后具备全部权限
            await permService.AssignUserRolesAsync(bizUserId, [defaultAdminRole.Id]);
            Assert.True(await permService.HasPermissionAsync(bizUserId, "business:material:delete"));
            Assert.True(await permService.HasPermissionAsync(bizUserId, "business:role:assign-menu"));
        }

        private static async Task<JsonElement> LoginAsync(
            HttpClient client,
            string username,
            string password,
            string? tenantId = null)
        {
            var resp = await client.PostAsJsonAsync("/api/SysUser/login", new
            {
                userLoginName = username,
                userPassword = password,
                tenantId
            });
            var env = await ReadEnvelopeAsync(resp);
            Assert.True(env.GetProperty("success").GetBoolean(), $"登录失败: {env}");
            return env.GetProperty("data").Clone();
        }

        private static async Task<JsonElement> ReadEnvelopeAsync(HttpResponseMessage response)
        {
            var raw = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(raw);
            return doc.RootElement.Clone();
        }
    }
}
