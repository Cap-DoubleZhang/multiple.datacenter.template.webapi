using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Repository.Business.System;
using multiple.datacenter.template.Repository.System;

namespace multiple.datacenter.template.Service.Business.System
{
    /// <summary>
    /// 面向业务端（<c>multiple.business.template</c>）的业务用户实时安全快照与权限缓存服务。
    /// 统一从数据中心库读取 <c>Business_User</c>、<c>Business_Role</c>、<c>Business_Menu</c> 及关联表并缓存，
    /// 支持按用户精确失效与全量广播失效。
    /// </summary>
    public sealed class BusinessUserSecurityService : IUserSecurityService, IDisposable
    {
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);
        private const string CacheKeyPrefix = "business_user_security_snapshot:";

        private readonly IMemoryCache _memoryCache;
        private readonly IServiceScopeFactory _serviceScopeFactory;

        private readonly object _resetLock = new();
        private CancellationTokenSource _resetTokenSource = new();

        /// <summary>
        /// 初始化业务用户安全快照缓存服务。
        /// </summary>
        public BusinessUserSecurityService(
            IMemoryCache memoryCache,
            IServiceScopeFactory serviceScopeFactory)
        {
            _memoryCache = memoryCache;
            _serviceScopeFactory = serviceScopeFactory;
        }

        /// <inheritdoc />
        public async Task<UserSecuritySnapshot> GetSecuritySnapshotAsync(
            long userId,
            CancellationToken cancellationToken = default)
        {
            if (userId <= 0)
            {
                return new UserSecuritySnapshot { UserId = userId, Exists = false };
            }

            var cacheKey = GetCacheKey(userId);
            if (_memoryCache.TryGetValue(cacheKey, out UserSecuritySnapshot? cached) && cached is not null)
            {
                return cached;
            }

            var snapshot = await LoadSnapshotFromDatabaseAsync(userId, cancellationToken);

            CancellationToken expirationToken;
            lock (_resetLock)
            {
                expirationToken = _resetTokenSource.Token;
            }

            var entryOptions = new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = CacheDuration
            };
            entryOptions.AddExpirationToken(new CancellationChangeToken(expirationToken));

            _memoryCache.Set(cacheKey, snapshot, entryOptions);
            return snapshot;
        }

        /// <inheritdoc />
        public void InvalidateUser(long userId)
        {
            if (userId > 0)
            {
                _memoryCache.Remove(GetCacheKey(userId));
            }
        }

        /// <inheritdoc />
        public void InvalidateUsers(IEnumerable<long> userIds)
        {
            foreach (var userId in userIds.Distinct())
            {
                InvalidateUser(userId);
            }
        }

        /// <inheritdoc />
        public void InvalidateAll()
        {
            CancellationTokenSource previous;
            lock (_resetLock)
            {
                previous = _resetTokenSource;
                _resetTokenSource = new CancellationTokenSource();
            }

            try
            {
                previous.Cancel();
            }
            finally
            {
                previous.Dispose();
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            _resetTokenSource.Dispose();
        }

        private async Task<UserSecuritySnapshot> LoadSnapshotFromDatabaseAsync(
            long userId,
            CancellationToken cancellationToken)
        {
            using var scope = _serviceScopeFactory.CreateScope();
            var businessUserRepo = scope.ServiceProvider.GetRequiredService<IBusinessUserRepository>();
            var user = await businessUserRepo.GetByIdAsync(userId, cancellationToken);

            if (user is null)
            {
                return new UserSecuritySnapshot
                {
                    UserId = userId,
                    Exists = false,
                    IsEnabled = false
                };
            }

            var userRoleRepo = scope.ServiceProvider.GetRequiredService<IBusinessUserRoleRepository>();
            var roleRepo = scope.ServiceProvider.GetRequiredService<IBusinessRoleRepository>();
            var roleMenuRepo = scope.ServiceProvider.GetRequiredService<IBusinessRoleMenuRepository>();
            var userMenuRepo = scope.ServiceProvider.GetRequiredService<IBusinessUserMenuRepository>();
            var menuRepo = scope.ServiceProvider.GetRequiredService<IBusinessMenuRepository>();

            var roleIds = await userRoleRepo.GetRoleIdsByUserIdAsync(userId);
            var enabledRoles = await roleRepo.GetByIdsAsync(roleIds, onlyEnabled: true);
            var enabledRoleIds = enabledRoles.Select(r => r.Id).ToList();

            var roleMenuMap = await roleMenuRepo.GetMenuIdsByRoleIdsAsync(enabledRoleIds);
            var roleMenuIds = roleMenuMap.Values.SelectMany(ids => ids).Distinct();
            var directMenuIds = await userMenuRepo.GetMenuIdsByUserIdAsync(userId);
            var effectiveMenuIds = roleMenuIds.Concat(directMenuIds).Distinct().ToList();
            var effectiveMenus = await menuRepo.GetByIdsAsync(effectiveMenuIds, onlyEnabled: true);

            var roleCodes = enabledRoles
                .Where(r => !string.IsNullOrWhiteSpace(r.RoleCode))
                .Select(r => r.RoleCode.Trim())
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var permissions = effectiveMenus
                .Where(m => !string.IsNullOrWhiteSpace(m.PermCode))
                .Select(m => m.PermCode!.Trim())
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            return new UserSecuritySnapshot
            {
                UserId = user.Id,
                Exists = true,
                IsEnabled = user.IsEnabled,
                TokenVersion = user.TokenVersion <= 0 ? 1 : user.TokenVersion,
                RoleCodes = roleCodes,
                Permissions = permissions
            };
        }

        private static string GetCacheKey(long userId) => CacheKeyPrefix + userId;
    }
}
