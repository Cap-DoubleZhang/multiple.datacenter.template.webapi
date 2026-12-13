using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Repository.System;

namespace multiple.datacenter.template.Service.System
{
    /// <summary>
    /// 基于 <see cref="IMemoryCache"/> 的用户安全快照与权限缓存服务。
    /// 支持按用户精确失效与全量广播失效（角色/菜单权限变更时调用），显著减少每次请求的多表权限查询开销。
    /// </summary>
    public sealed class UserSecurityService : IUserSecurityService, IDisposable
    {
        /// <summary>
        /// 单条用户安全快照在内存缓存中的绝对过期时长（5 分钟）。
        /// </summary>
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);

        /// <summary>
        /// 内存缓存键前缀，用于隔离用户安全快照与其他业务缓存项。
        /// </summary>
        private const string CacheKeyPrefix = "user_security_snapshot:";

        /// <summary>
        /// 进程内内存缓存实例。
        /// </summary>
        private readonly IMemoryCache _memoryCache;

        /// <summary>
        /// 依赖注入作用域工厂（本服务通常以单例注册，查询数据库时需通过作用域工厂解析 Scoped 仓储）。
        /// </summary>
        private readonly IServiceScopeFactory _serviceScopeFactory;

        /// <summary>
        /// 保护全局缓存失效令牌源轮换的互斥锁对象。
        /// </summary>
        private readonly object _resetLock = new();

        /// <summary>
        /// 用于实现全量缓存广播失效的取消令牌源；触发取消时所有绑定该令牌的缓存项将立即过期。
        /// </summary>
        private CancellationTokenSource _resetTokenSource = new();

        /// <summary>
        /// 初始化用户安全快照缓存服务实例。
        /// </summary>
        /// <param name="memoryCache">内存缓存实例</param>
        /// <param name="serviceScopeFactory">依赖注入作用域工厂</param>
        public UserSecurityService(
            IMemoryCache memoryCache,
            IServiceScopeFactory serviceScopeFactory)
        {
            _memoryCache = memoryCache;
            _serviceScopeFactory = serviceScopeFactory;
        }

        /// <summary>
        /// 异步获取指定用户的安全快照（包含存在性、启用状态、令牌版本号、角色编码与权限码集合）；优先命中内存缓存，未命中时回源数据库并写入缓存。
        /// </summary>
        /// <param name="userId">用户主键 ID</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>用户安全快照对象</returns>
        public async Task<UserSecuritySnapshot> GetSecuritySnapshotAsync(
            long userId,
            CancellationToken cancellationToken = default)
        {
            // 1. 非法用户 ID 直接短路返回不存在快照，避免穿透查询与脏缓存写入
            if (userId <= 0)
            {
                return new UserSecuritySnapshot { UserId = userId, Exists = false };
            }

            // 2. 优先尝试从内存缓存读取，命中直接返回
            var cacheKey = GetCacheKey(userId);
            if (_memoryCache.TryGetValue(cacheKey, out UserSecuritySnapshot? cached) && cached is not null)
            {
                return cached;
            }

            // 3. 缓存未命中时回源数据中心库聚合用户状态与权限快照
            var snapshot = await LoadSnapshotFromDatabaseAsync(userId, cancellationToken);

            // 4. 在锁保护下捕获当前全局失效令牌，确保写入的缓存项可被 InvalidateAll 统一广播驱逐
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

        /// <summary>
        /// 精确清除单个用户的安全快照缓存（适用于用户信息修改、密码变更、单用户授权变更或强制下线场景）。
        /// </summary>
        /// <param name="userId">待失效缓存的用户主键 ID</param>
        public void InvalidateUser(long userId)
        {
            if (userId > 0)
            {
                _memoryCache.Remove(GetCacheKey(userId));
            }
        }

        /// <summary>
        /// 批量精确清除多个用户的安全快照缓存（内部自动去重）。
        /// </summary>
        /// <param name="userIds">待失效缓存的用户主键 ID 集合</param>
        public void InvalidateUsers(IEnumerable<long> userIds)
        {
            foreach (var userId in userIds.Distinct())
            {
                InvalidateUser(userId);
            }
        }

        /// <summary>
        /// 广播失效所有用户的安全快照缓存（适用于角色或菜单权限发生全局变更的场景）。
        /// </summary>
        public void InvalidateAll()
        {
            // 1. 在锁内原子替换为新的令牌源，使后续新写入的缓存绑定新令牌
            CancellationTokenSource previous;
            lock (_resetLock)
            {
                previous = _resetTokenSource;
                _resetTokenSource = new CancellationTokenSource();
            }

            // 2. 在锁外取消并释放旧令牌源，触发所有历史缓存条目立即过期且避免锁内回调死锁
            try
            {
                previous.Cancel();
            }
            finally
            {
                previous.Dispose();
            }
        }

        /// <summary>
        /// 释放内部持有的全局缓存失效 <see cref="CancellationTokenSource"/> 资源。
        /// </summary>
        public void Dispose()
        {
            _resetTokenSource.Dispose();
        }

        /// <summary>
        /// 在独立的依赖注入作用域内从数据库加载并聚合用户的完整安全快照。
        /// </summary>
        /// <param name="userId">用户主键 ID</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>从数据库实时计算的用户安全快照</returns>
        private async Task<UserSecuritySnapshot> LoadSnapshotFromDatabaseAsync(
            long userId,
            CancellationToken cancellationToken)
        {
            // 1. 创建独立 DI 作用域解析 Scoped 仓储，查询用户基础记录
            using var scope = _serviceScopeFactory.CreateScope();
            var userRepo = scope.ServiceProvider.GetRequiredService<ISysUserRepository>();
            var user = await userRepo.GetByIdAsync(userId, cancellationToken);

            // 用户不存在或已被软删除时返回不可用快照，防止继续放行旧 Token
            if (user is null)
            {
                return new UserSecuritySnapshot
                {
                    UserId = userId,
                    Exists = false,
                    IsEnabled = false
                };
            }

            // 2. 解析角色与菜单关联仓储，筛选用户已关联且处于启用状态的角色
            var userRoleRepo = scope.ServiceProvider.GetRequiredService<ISysUserRoleRepository>();
            var roleRepo = scope.ServiceProvider.GetRequiredService<ISysRoleRepository>();
            var roleMenuRepo = scope.ServiceProvider.GetRequiredService<ISysRoleMenuRepository>();
            var userMenuRepo = scope.ServiceProvider.GetRequiredService<ISysUserMenuRepository>();
            var menuRepo = scope.ServiceProvider.GetRequiredService<ISysMenuRepository>();

            var roleIds = await userRoleRepo.GetRoleIdsByUserIdAsync(userId);
            var enabledRoles = await roleRepo.GetByIdsAsync(roleIds, onlyEnabled: true);
            var enabledRoleIds = enabledRoles.Select(r => r.Id).ToList();

            // 3. 合并“启用角色继承菜单”与“用户直连菜单”的并集，并过滤仅保留启用状态的菜单
            var roleMenuMap = await roleMenuRepo.GetMenuIdsByRoleIdsAsync(enabledRoleIds);
            var roleMenuIds = roleMenuMap.Values.SelectMany(ids => ids).Distinct();
            var directMenuIds = await userMenuRepo.GetMenuIdsByUserIdAsync(userId);
            var effectiveMenuIds = roleMenuIds.Concat(directMenuIds).Distinct().ToList();
            var effectiveMenus = await menuRepo.GetByIdsAsync(effectiveMenuIds, onlyEnabled: true);

            // 4. 提取去重且忽略大小写的角色编码集合与权限码集合
            var roleCodes = enabledRoles
                .Where(r => !string.IsNullOrWhiteSpace(r.RoleCode))
                .Select(r => r.RoleCode.Trim())
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var permissions = effectiveMenus
                .Where(m => !string.IsNullOrWhiteSpace(m.PermCode))
                .Select(m => m.PermCode!.Trim())
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            // 5. 组装并返回最终安全快照（历史数据 TokenVersion 小于等于 0 时兜底为 1）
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

        /// <summary>
        /// 构造指定用户在内存缓存中的唯一缓存键。
        /// </summary>
        /// <param name="userId">用户主键 ID</param>
        /// <returns>带前缀的缓存键字符串</returns>
        private static string GetCacheKey(long userId) => CacheKeyPrefix + userId;
    }
}
