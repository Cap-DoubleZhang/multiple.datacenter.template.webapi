using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using multiple.datacenter.template.Controllers;

namespace multiple.datacenter.template.Tests
{
    public sealed class TemplateApiFactory : WebApplicationFactory<DataCenterController>, IDisposable
    {
        private readonly string _tempDir;
        private readonly bool _ownsTempDir;
        private readonly string _environmentName;
        private readonly string? _initKey;
        private readonly int _loginPermitLimit;
        private readonly IDictionary<string, string?>? _extraConfig;

        public string TempDir => _tempDir;

        public TemplateApiFactory(
            string environmentName = "Development",
            string? initKey = null,
            int loginPermitLimit = 100,
            IDictionary<string, string?>? extraConfig = null,
            string? sharedTempDir = null)
        {
            _environmentName = environmentName;
            _initKey = initKey;
            _loginPermitLimit = loginPermitLimit;
            _extraConfig = extraConfig;
            _ownsTempDir = string.IsNullOrWhiteSpace(sharedTempDir);
            _tempDir = _ownsTempDir
                ? Path.Combine(Path.GetTempPath(), $"multiple.datacenter.template-tests-{Guid.NewGuid():N}")
                : sharedTempDir!;
            Directory.CreateDirectory(_tempDir);
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(_environmentName);

            var dcDbPath = Path.Combine(_tempDir, "datacenter.db");
            var tenantADbPath = Path.Combine(_tempDir, "tenant-a.db");
            var tenantBDbPath = Path.Combine(_tempDir, "tenant-b.db");

            builder.ConfigureAppConfiguration((_, configBuilder) =>
            {
                var overrides = new Dictionary<string, string?>
                {
                    ["SqlSugar:DbType"] = "Sqlite",
                    ["SqlSugar:ConnectionString"] = $"Data Source={dcDbPath}",
                    ["SqlSugar:SnowflakeWorkerId"] = "1",
                    ["SqlSugar:EnableSqlLog"] = "false",
                    ["SqlSugar:Tenants:0:TenantId"] = "tenant-a",
                    ["SqlSugar:Tenants:0:DbType"] = "Sqlite",
                    ["SqlSugar:Tenants:0:ConnectionString"] = $"Data Source={tenantADbPath}",
                    ["SqlSugar:Tenants:1:TenantId"] = "tenant-b",
                    ["SqlSugar:Tenants:1:DbType"] = "Sqlite",
                    ["SqlSugar:Tenants:1:ConnectionString"] = $"Data Source={tenantBDbPath}",
                    ["DataCenter:InitKey"] = _initKey ?? string.Empty,
                    ["DataCenter:AllowAnonymousInitInDevelopment"] = "true",
                    ["RateLimiting:LoginPermitLimit"] = _loginPermitLimit.ToString(),
                    ["RateLimiting:LoginWindowSeconds"] = "60"
                };

                if (_extraConfig is not null)
                {
                    foreach (var kv in _extraConfig)
                    {
                        overrides[kv.Key] = kv.Value;
                    }
                }

                configBuilder.AddInMemoryCollection(overrides);
            });
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing && _ownsTempDir)
            {
                try
                {
                    if (Directory.Exists(_tempDir))
                    {
                        Directory.Delete(_tempDir, recursive: true);
                    }
                }
                catch
                {
                    // SQLite 连接池释放可能有短暂文件句柄延迟，忽略临时目录清理异常
                }
            }
        }
    }
}
