using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using multiple.business.template;

namespace multiple.datacenter.template.Tests
{
    public sealed class BusinessApiFactory : WebApplicationFactory<BusinessApiMarker>
    {
        private readonly string _sharedTempDir;
        private readonly string _environmentName;
        private readonly int _loginPermitLimit;

        public BusinessApiFactory(
            string sharedTempDir,
            string environmentName = "Development",
            int loginPermitLimit = 100)
        {
            _sharedTempDir = sharedTempDir;
            _environmentName = environmentName;
            _loginPermitLimit = loginPermitLimit;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(_environmentName);

            var dcDbPath = Path.Combine(_sharedTempDir, "datacenter.db");
            var tenantADbPath = Path.Combine(_sharedTempDir, "tenant-a.db");
            var tenantBDbPath = Path.Combine(_sharedTempDir, "tenant-b.db");

            builder.ConfigureAppConfiguration((_, configBuilder) =>
            {
                var overrides = new Dictionary<string, string?>
                {
                    ["SqlSugar:DbType"] = "Sqlite",
                    ["SqlSugar:ConnectionString"] = $"Data Source={dcDbPath}",
                    ["SqlSugar:SnowflakeWorkerId"] = "2",
                    ["SqlSugar:EnableSqlLog"] = "false",
                    ["SqlSugar:Tenants:0:TenantId"] = "tenant-a",
                    ["SqlSugar:Tenants:0:DbType"] = "Sqlite",
                    ["SqlSugar:Tenants:0:ConnectionString"] = $"Data Source={tenantADbPath}",
                    ["SqlSugar:Tenants:1:TenantId"] = "tenant-b",
                    ["SqlSugar:Tenants:1:DbType"] = "Sqlite",
                    ["SqlSugar:Tenants:1:ConnectionString"] = $"Data Source={tenantBDbPath}",
                    ["RateLimiting:LoginPermitLimit"] = _loginPermitLimit.ToString(),
                    ["RateLimiting:LoginWindowSeconds"] = "60"
                };

                configBuilder.AddInMemoryCollection(overrides);
            });
        }
    }
}
