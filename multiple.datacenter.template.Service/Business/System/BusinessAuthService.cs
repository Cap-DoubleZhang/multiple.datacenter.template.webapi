using Mapster;
using Microsoft.Extensions.Options;
using System.Security.Claims;
using System.Security.Cryptography;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Core;
using multiple.datacenter.template.Core.UnitOfWork;
using multiple.datacenter.template.Domain.SystemEntities;
using multiple.datacenter.template.Dto.Business.System;
using multiple.datacenter.template.Dto.System;
using multiple.datacenter.template.IService.Business.System;
using multiple.datacenter.template.Repository.Business.System;
using multiple.datacenter.template.Repository.System;

namespace multiple.datacenter.template.Service.Business.System
{
    /// <summary>
    /// 业务用户认证服务实现（全部认证与业务 RBAC 均基于数据中心库）：
    /// 1. 认证数据中心 <c>Business_User</c> 账号密码与状态；
    /// 2. 校验目标账套（租户）可用性并从数据中心加载 <c>Business_Role</c> / <c>Business_Menu</c> 权限；
    /// 3. 签发绑定 <c>tenant_id</c> 与 <c>user_type=business</c> 的 JWT 访问令牌，并在 <c>Business_Refresh_Token</c> 落库刷新令牌哈希。
    /// 注：业务端不提供修改/新增/改密等写操作，业务用户变更统一在数据中心管理。
    /// </summary>
    public class BusinessAuthService : IBusinessAuthService
    {
        private readonly IBusinessUserRepository _businessUserRepository;
        private readonly IBusinessRefreshTokenRepository _refreshTokenRepository;
        private readonly IBusinessRoleRepository _businessRoleRepository;
        private readonly IBusinessMenuRepository _businessMenuRepository;
        private readonly IBusinessRoleMenuRepository _businessRoleMenuRepository;
        private readonly IBusinessUserRoleRepository _businessUserRoleRepository;
        private readonly IBusinessUserMenuRepository _businessUserMenuRepository;
        private readonly IJwtTokenService _jwtTokenService;
        private readonly ITenantConnectionProvider _tenantConnectionProvider;
        private readonly IOptionsMonitor<SqlSugarOptions> _sqlSugarOptions;
        private readonly IUnitOfWork _unitOfWork;
        private readonly IUserSecurityService _userSecurityService;

        /// <summary>
        /// 初始化业务用户认证服务实例。
        /// </summary>
        public BusinessAuthService(
            IBusinessUserRepository businessUserRepository,
            IBusinessRefreshTokenRepository refreshTokenRepository,
            IBusinessRoleRepository businessRoleRepository,
            IBusinessMenuRepository businessMenuRepository,
            IBusinessRoleMenuRepository businessRoleMenuRepository,
            IBusinessUserRoleRepository businessUserRoleRepository,
            IBusinessUserMenuRepository businessUserMenuRepository,
            IJwtTokenService jwtTokenService,
            ITenantConnectionProvider tenantConnectionProvider,
            IOptionsMonitor<SqlSugarOptions> sqlSugarOptions,
            IUnitOfWork unitOfWork,
            IUserSecurityService userSecurityService)
        {
            _businessUserRepository = businessUserRepository;
            _refreshTokenRepository = refreshTokenRepository;
            _businessRoleRepository = businessRoleRepository;
            _businessMenuRepository = businessMenuRepository;
            _businessRoleMenuRepository = businessRoleMenuRepository;
            _businessUserRoleRepository = businessUserRoleRepository;
            _businessUserMenuRepository = businessUserMenuRepository;
            _jwtTokenService = jwtTokenService;
            _tenantConnectionProvider = tenantConnectionProvider;
            _sqlSugarOptions = sqlSugarOptions;
            _unitOfWork = unitOfWork;
            _userSecurityService = userSecurityService;
        }

        /// <inheritdoc />
        public Task<List<BusinessTenantOptionDto>> GetSelectableTenantsAsync(
            string? keyword = null,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // 强制刷新一次运行时账套缓存，确保数据中心管理端跨进程新增/启停/修改账套后业务登录页立即可见且后续登录命中最新缓存
            var availableTenants = _tenantConnectionProvider.GetAvailableTenants(forceRefresh: true);
            var trimmedKeyword = keyword?.Trim();

            var options = availableTenants
                .Where(t =>
                    string.IsNullOrWhiteSpace(trimmedKeyword) ||
                    t.TenantId.Contains(trimmedKeyword, StringComparison.OrdinalIgnoreCase) ||
                    t.TenantName.Contains(trimmedKeyword, StringComparison.OrdinalIgnoreCase))
                .Select(t => new BusinessTenantOptionDto
                {
                    TenantCode = t.TenantId,
                    TenantName = string.IsNullOrWhiteSpace(t.TenantName) ? t.TenantId : t.TenantName,
                    IsInitialized = t.IsInitialized
                })
                .ToList();

            return Task.FromResult(options);
        }

        /// <inheritdoc />
        public async Task<BusinessLoginResultDto> LoginAsync(
            BusinessLoginRequestDto input,
            string? clientIp = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(input);

            var loginName = input.UserLoginName?.Trim();
            if (string.IsNullOrWhiteSpace(loginName))
            {
                throw new ArgumentException("登录名不能为空。", nameof(input.UserLoginName));
            }

            if (string.IsNullOrWhiteSpace(input.UserPassword))
            {
                throw new ArgumentException("密码不能为空。", nameof(input.UserPassword));
            }

            var tenantResolution = ResolveAndValidateTenant(input.TenantId);

            // 1. 校验数据中心 Business_User 存在性、启用状态及 PBKDF2 密码哈希
            var user = await _businessUserRepository.GetByLoginNameAsync(loginName, cancellationToken);
            if (user is null || !VerifyPassword(input.UserPassword, user.UserPassword))
            {
                throw new ArgumentException("登录名或密码错误。");
            }

            if (!user.IsEnabled)
            {
                throw new UnauthorizedAccessException("当前业务账号已被禁用，请联系管理员。");
            }

            // 2. 更新登录审计字段并从数据中心加载业务权限与菜单树
            await _businessUserRepository.UpdateLoginInfoAsync(user.Id, clientIp, cancellationToken);
            user.LoginTimes += 1;
            user.LastLoginTime = DateTime.Now;
            user.LastLoginIP = clientIp;

            var permissionsSnapshot = await LoadBusinessPermissionsAsync(user.Id);

            // 3. 签发访问令牌与刷新令牌，并在数据中心持久化刷新令牌哈希
            var refreshToken = _jwtTokenService.GenerateRefreshToken();
            await _refreshTokenRepository.InsertAsync(new BusinessRefreshToken
            {
                UserId = user.Id,
                TokenHash = refreshToken.TokenHash,
                TenantId = tenantResolution.TenantId,
                ExpiresAt = refreshToken.ExpiresAt,
                IsRevoked = false,
                CreatedByIp = clientIp
            }, cancellationToken);

            return BuildLoginResult(user, tenantResolution, permissionsSnapshot, refreshToken);
        }

        /// <inheritdoc />
        public async Task<BusinessLoginResultDto> SwitchTenantAsync(
            long businessUserId,
            string tenantId,
            string? clientIp = null,
            CancellationToken cancellationToken = default)
        {
            if (businessUserId <= 0)
            {
                throw new UnauthorizedAccessException("未识别当前登录用户信息。");
            }

            var tenantResolution = ResolveAndValidateTenant(tenantId);

            var user = await _businessUserRepository.GetByIdAsync(businessUserId, cancellationToken);
            if (user is null || !user.IsEnabled)
            {
                throw new UnauthorizedAccessException("当前业务账号不存在或已被禁用，请重新登录。");
            }

            var permissionsSnapshot = await LoadBusinessPermissionsAsync(user.Id);

            var refreshToken = _jwtTokenService.GenerateRefreshToken();
            await _refreshTokenRepository.InsertAsync(new BusinessRefreshToken
            {
                UserId = user.Id,
                TokenHash = refreshToken.TokenHash,
                TenantId = tenantResolution.TenantId,
                ExpiresAt = refreshToken.ExpiresAt,
                IsRevoked = false,
                CreatedByIp = clientIp
            }, cancellationToken);

            return BuildLoginResult(user, tenantResolution, permissionsSnapshot, refreshToken);
        }

        /// <inheritdoc />
        public async Task<BusinessLoginResultDto> RefreshTokenAsync(
            string refreshToken,
            string? clientIp = null,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(refreshToken))
            {
                throw new ArgumentException("刷新令牌不能为空。", nameof(refreshToken));
            }

            var tokenHash = _jwtTokenService.ComputeTokenHash(refreshToken);
            var storedToken = await _refreshTokenRepository.GetByTokenHashAsync(tokenHash, cancellationToken);
            if (storedToken is null)
            {
                throw new UnauthorizedAccessException("无效的刷新令牌，请重新登录。");
            }

            // 复用检测：已被吊销的刷新令牌再次被使用时，立即吊销该用户全部会话并递增 TokenVersion
            if (storedToken.IsRevoked)
            {
                await _unitOfWork.ExecuteInDataCenterTransactionAsync(async () =>
                {
                    await _refreshTokenRepository.RevokeAllByUserIdAsync(storedToken.UserId, clientIp, cancellationToken);
                    await _businessUserRepository.IncrementTokenVersionAsync(storedToken.UserId, cancellationToken);
                }, cancellationToken);
                _userSecurityService.InvalidateUser(storedToken.UserId);
                throw new UnauthorizedAccessException("刷新令牌已失效，检测到异常复用，请重新登录。");
            }

            if (storedToken.ExpiresAt <= DateTime.Now)
            {
                await _refreshTokenRepository.RevokeAsync(storedToken.Id, clientIp, cancellationToken: cancellationToken);
                throw new UnauthorizedAccessException("刷新令牌已过期，请重新登录。");
            }

            var tenantResolution = ResolveAndValidateTenant(storedToken.TenantId);
            var user = await _businessUserRepository.GetByIdAsync(storedToken.UserId, cancellationToken);
            if (user is null || !user.IsEnabled)
            {
                await _refreshTokenRepository.RevokeAllByUserIdAsync(storedToken.UserId, clientIp, cancellationToken);
                _userSecurityService.InvalidateUser(storedToken.UserId);
                throw new UnauthorizedAccessException("当前业务账号不存在或已被禁用，请重新登录。");
            }

            var nextRefreshToken = _jwtTokenService.GenerateRefreshToken();
            var rotated = await _unitOfWork.ExecuteInDataCenterTransactionAsync(async () =>
            {
                var revoked = await _refreshTokenRepository.RevokeAsync(
                    storedToken.Id,
                    clientIp,
                    nextRefreshToken.TokenHash,
                    cancellationToken);
                if (!revoked)
                {
                    return false;
                }

                await _refreshTokenRepository.InsertAsync(new BusinessRefreshToken
                {
                    UserId = user.Id,
                    TokenHash = nextRefreshToken.TokenHash,
                    TenantId = tenantResolution.TenantId,
                    ExpiresAt = nextRefreshToken.ExpiresAt,
                    IsRevoked = false,
                    CreatedByIp = clientIp
                }, cancellationToken);

                return true;
            }, cancellationToken);

            if (!rotated)
            {
                throw new UnauthorizedAccessException("刷新令牌已被使用，请重新登录。");
            }

            var permissionsSnapshot = await LoadBusinessPermissionsAsync(user.Id);
            return BuildLoginResult(user, tenantResolution, permissionsSnapshot, nextRefreshToken);
        }

        /// <inheritdoc />
        public async Task LogoutAsync(
            long businessUserId,
            string? clientIp = null,
            CancellationToken cancellationToken = default)
        {
            if (businessUserId <= 0)
            {
                throw new UnauthorizedAccessException("未识别当前登录用户信息。");
            }

            await _unitOfWork.ExecuteInDataCenterTransactionAsync(async () =>
            {
                await _businessUserRepository.IncrementTokenVersionAsync(businessUserId, cancellationToken);
                await _refreshTokenRepository.RevokeAllByUserIdAsync(businessUserId, clientIp, cancellationToken);
            }, cancellationToken);

            _userSecurityService.InvalidateUser(businessUserId);
        }

        /// <inheritdoc />
        public async Task<BusinessCurrentUserDto> GetCurrentUserAsync(
            long businessUserId,
            string tenantId,
            CancellationToken cancellationToken = default)
        {
            var user = await _businessUserRepository.GetByIdAsync(businessUserId, cancellationToken);
            if (user is null)
            {
                throw new KeyNotFoundException($"未找到 ID 为 {businessUserId} 的业务用户。");
            }

            var tenantResolution = ResolveAndValidateTenant(tenantId);
            var permissionsSnapshot = await LoadBusinessPermissionsAsync(user.Id);

            return new BusinessCurrentUserDto
            {
                TenantId = tenantResolution.TenantId,
                TenantName = string.IsNullOrWhiteSpace(tenantResolution.TenantName)
                    ? tenantResolution.TenantId
                    : tenantResolution.TenantName,
                User = user.Adapt<BusinessUserResultDto>(),
                RoleCodes = permissionsSnapshot.RoleCodes,
                Permissions = permissionsSnapshot.Permissions,
                ButtonPermissions = permissionsSnapshot.ButtonPermissions
            };
        }

        private TenantConnectionResolution ResolveAndValidateTenant(string? tenantId)
        {
            if (string.IsNullOrWhiteSpace(tenantId))
            {
                throw new ArgumentException("业务登录必须指定账套编码（TenantId 或 X-Tenant-Id 请求头）。", nameof(tenantId));
            }

            var resolution = _tenantConnectionProvider.Resolve(tenantId.Trim());
            if (!resolution.IsFound || resolution.ConnectionConfig is null)
            {
                throw new ArgumentException($"账套 '{tenantId.Trim()}' 不存在或未配置。");
            }

            if (resolution.IsExpired)
            {
                throw new UnauthorizedAccessException($"账套 '{resolution.TenantId}' 已过期，无法登录。");
            }

            if (!resolution.IsEnabled)
            {
                throw new UnauthorizedAccessException($"账套 '{resolution.TenantId}' 已被禁用，无法登录。");
            }

            return resolution;
        }

        private BusinessLoginResultDto BuildLoginResult(
            BusinessUser user,
            TenantConnectionResolution tenantResolution,
            BusinessPermissionSnapshot permissionsSnapshot,
            RefreshTokenResult refreshToken)
        {
            var tenantId = tenantResolution.TenantId;
            var tenantName = string.IsNullOrWhiteSpace(tenantResolution.TenantName)
                ? tenantId
                : tenantResolution.TenantName;

            var extraClaims = new List<Claim>
            {
                new(JwtClaimTypes.UserType, JwtClaimTypes.BusinessUserType)
            };
            foreach (var roleCode in permissionsSnapshot.RoleCodes)
            {
                extraClaims.Add(new Claim(ClaimTypes.Role, roleCode));
            }

            var accessToken = _jwtTokenService.GenerateAccessToken(new JwtTokenIssueRequest
            {
                UserId = user.Id,
                UserLoginName = user.UserLoginName,
                UserShowName = user.UserShowName,
                TenantId = tenantId,
                TenantClaimType = _sqlSugarOptions.CurrentValue.TenantClaimType,
                TokenVersion = user.TokenVersion <= 0 ? 1 : user.TokenVersion,
                AdditionalClaims = extraClaims
            });

            return new BusinessLoginResultDto
            {
                AccessToken = accessToken.AccessToken,
                TokenType = accessToken.TokenType,
                ExpiresIn = accessToken.ExpiresIn,
                ExpiresAt = accessToken.ExpiresAt,
                RefreshToken = refreshToken.Token,
                RefreshTokenExpiresAt = refreshToken.ExpiresAt,
                TenantId = tenantId,
                TenantName = tenantName,
                User = user.Adapt<BusinessUserResultDto>(),
                RoleCodes = permissionsSnapshot.RoleCodes,
                Permissions = permissionsSnapshot.Permissions,
                ButtonPermissions = permissionsSnapshot.ButtonPermissions,
                Menus = permissionsSnapshot.Menus,
                MenuTree = permissionsSnapshot.MenuTree
            };
        }

        private async Task<BusinessPermissionSnapshot> LoadBusinessPermissionsAsync(long businessUserId)
        {
            var roleIds = await _businessUserRoleRepository.GetRoleIdsByUserIdAsync(businessUserId);
            var enabledRoles = await _businessRoleRepository.GetByIdsAsync(roleIds, onlyEnabled: true);
            var enabledRoleIds = enabledRoles.Select(r => r.Id).ToList();

            var roleMenuMap = await _businessRoleMenuRepository.GetMenuIdsByRoleIdsAsync(enabledRoleIds);
            var roleMenuIds = roleMenuMap.Values.SelectMany(ids => ids).Distinct();
            var directMenuIds = await _businessUserMenuRepository.GetMenuIdsByUserIdAsync(businessUserId);
            var effectiveMenuIds = roleMenuIds.Concat(directMenuIds).Distinct().ToList();
            var effectiveMenus = await _businessMenuRepository.GetByIdsAsync(effectiveMenuIds, onlyEnabled: true);

            var roleCodes = enabledRoles
                .Where(r => !string.IsNullOrWhiteSpace(r.RoleCode))
                .Select(r => r.RoleCode.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var permissions = effectiveMenus
                .Where(m => !string.IsNullOrWhiteSpace(m.PermCode))
                .Select(m => m.PermCode!.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var buttonPermissions = effectiveMenus
                .Where(m => m.MenuType == 3 && !string.IsNullOrWhiteSpace(m.PermCode))
                .Select(m => m.PermCode!.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            return new BusinessPermissionSnapshot
            {
                RoleCodes = roleCodes,
                Permissions = permissions,
                ButtonPermissions = buttonPermissions,
                Menus = effectiveMenus.Adapt<List<BusinessMenuResultDto>>(),
                MenuTree = BusinessMenuTreeHelper.BuildTree(effectiveMenus)
            };
        }

        private static bool VerifyPassword(string plainPassword, string storedHash)
        {
            if (string.IsNullOrWhiteSpace(storedHash))
            {
                return false;
            }

            var parts = storedHash.Split('$', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 4 ||
                !string.Equals(parts[0], "PBKDF2", StringComparison.Ordinal) ||
                !int.TryParse(parts[1], out var iterations) ||
                iterations <= 0)
            {
                return false;
            }

            byte[] salt;
            byte[] expectedHash;
            try
            {
                salt = Convert.FromBase64String(parts[2]);
                expectedHash = Convert.FromBase64String(parts[3]);
            }
            catch (FormatException)
            {
                return false;
            }

            var actualHash = Rfc2898DeriveBytes.Pbkdf2(
                plainPassword,
                salt,
                iterations,
                HashAlgorithmName.SHA256,
                expectedHash.Length);

            return CryptographicOperations.FixedTimeEquals(actualHash, expectedHash);
        }

        private sealed class BusinessPermissionSnapshot
        {
            public List<string> RoleCodes { get; init; } = [];
            public List<string> Permissions { get; init; } = [];
            public List<string> ButtonPermissions { get; init; } = [];
            public List<BusinessMenuResultDto> Menus { get; init; } = [];
            public List<BusinessMenuTreeDto> MenuTree { get; init; } = [];
        }
    }
}
