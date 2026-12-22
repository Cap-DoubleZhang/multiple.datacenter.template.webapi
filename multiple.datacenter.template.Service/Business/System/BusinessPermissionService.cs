using Mapster;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Dto.Business.System;
using multiple.datacenter.template.IService.Business.System;
using multiple.datacenter.template.Repository.Business.System;
using multiple.datacenter.template.Repository.System;

namespace multiple.datacenter.template.Service.Business.System
{
    /// <summary>
    /// 业务权限管理服务实现：在当前业务账套下串联 <c>Business_User</c>（数据中心库）与
    /// <c>Business_Role</c>、<c>Business_Menu</c>、<c>Business_Role_Menu</c>、<c>Business_User_Role</c>、<c>Business_User_Menu</c>（账套库）。
    /// </summary>
    public class BusinessPermissionService : IBusinessPermissionService
    {
        private readonly IBusinessUserRepository _businessUserRepository;
        private readonly IBusinessRoleRepository _businessRoleRepository;
        private readonly IBusinessMenuRepository _businessMenuRepository;
        private readonly IBusinessRoleMenuRepository _businessRoleMenuRepository;
        private readonly IBusinessUserRoleRepository _businessUserRoleRepository;
        private readonly IBusinessUserMenuRepository _businessUserMenuRepository;
        private readonly IUserSecurityService? _userSecurityService;

        /// <summary>
        /// 初始化业务权限管理服务实例。
        /// </summary>
        public BusinessPermissionService(
            IBusinessUserRepository businessUserRepository,
            IBusinessRoleRepository businessRoleRepository,
            IBusinessMenuRepository businessMenuRepository,
            IBusinessRoleMenuRepository businessRoleMenuRepository,
            IBusinessUserRoleRepository businessUserRoleRepository,
            IBusinessUserMenuRepository businessUserMenuRepository,
            IUserSecurityService? userSecurityService = null)
        {
            _businessUserRepository = businessUserRepository;
            _businessRoleRepository = businessRoleRepository;
            _businessMenuRepository = businessMenuRepository;
            _businessRoleMenuRepository = businessRoleMenuRepository;
            _businessUserRoleRepository = businessUserRoleRepository;
            _businessUserMenuRepository = businessUserMenuRepository;
            _userSecurityService = userSecurityService;
        }

        /// <inheritdoc />
        public async Task<BusinessUserPermissionResultDto> GetUserPermissionsAsync(
            long businessUserId,
            CancellationToken cancellationToken = default)
        {
            var user = await _businessUserRepository.GetByIdAsync(businessUserId, cancellationToken);
            if (user is null)
            {
                throw new KeyNotFoundException($"未找到 ID 为 {businessUserId} 的业务用户。");
            }

            // 1. 读取该业务用户在当前账套下的角色与启用角色
            var roleIds = await _businessUserRoleRepository.GetRoleIdsByUserIdAsync(businessUserId);
            var roles = await _businessRoleRepository.GetByIdsAsync(roleIds);
            var enabledRoles = roles.Where(r => r.IsEnabled).ToList();
            var enabledRoleIds = enabledRoles.Select(r => r.Id).ToList();

            var roleMenuMap = await _businessRoleMenuRepository.GetMenuIdsByRoleIdsAsync(roleIds);
            var roleDtos = roles.Adapt<List<BusinessRoleResultDto>>();
            foreach (var roleDto in roleDtos)
            {
                roleDto.MenuIds = roleMenuMap.TryGetValue(roleDto.Id, out var ids) ? ids : [];
            }

            // 2. 合并“启用角色绑定的菜单”与“用户直授菜单”，并仅保留启用状态的菜单
            var roleMenuIds = enabledRoleIds
                .Where(roleMenuMap.ContainsKey)
                .SelectMany(id => roleMenuMap[id])
                .Distinct();
            var directMenuIds = await _businessUserMenuRepository.GetMenuIdsByUserIdAsync(businessUserId);
            var effectiveMenuIds = roleMenuIds.Concat(directMenuIds).Distinct().ToList();
            var effectiveMenus = await _businessMenuRepository.GetByIdsAsync(effectiveMenuIds, onlyEnabled: true);

            // 3. 聚合全部权限标识与按钮级权限标识（MenuType = 3）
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

            return new BusinessUserPermissionResultDto
            {
                UserId = businessUserId,
                RoleIds = roles.Select(r => r.Id).ToList(),
                RoleCodes = roleCodes,
                Roles = roleDtos,
                DirectMenuIds = directMenuIds,
                MenuIds = effectiveMenus.Select(m => m.Id).ToList(),
                Menus = effectiveMenus.Adapt<List<BusinessMenuResultDto>>(),
                MenuTree = BusinessMenuTreeHelper.BuildTree(effectiveMenus),
                Permissions = permissions,
                ButtonPermissions = buttonPermissions
            };
        }

        /// <inheritdoc />
        public async Task<BusinessUserPermissionResultDto> AssignUserRolesAsync(
            long businessUserId,
            IEnumerable<long> roleIds,
            CancellationToken cancellationToken = default)
        {
            var user = await _businessUserRepository.GetByIdAsync(businessUserId, cancellationToken);
            if (user is null)
            {
                throw new KeyNotFoundException($"未找到 ID 为 {businessUserId} 的业务用户。");
            }

            var targetRoleIds = await ValidateRoleIdsExistAsync(roleIds);
            await _businessUserRoleRepository.ReplaceUserRolesAsync(businessUserId, targetRoleIds);
            _userSecurityService?.InvalidateUser(businessUserId);
            return await GetUserPermissionsAsync(businessUserId, cancellationToken);
        }

        /// <inheritdoc />
        public async Task<BusinessUserPermissionResultDto> AssignUserMenusAsync(
            long businessUserId,
            IEnumerable<long> menuIds,
            CancellationToken cancellationToken = default)
        {
            var user = await _businessUserRepository.GetByIdAsync(businessUserId, cancellationToken);
            if (user is null)
            {
                throw new KeyNotFoundException($"未找到 ID 为 {businessUserId} 的业务用户。");
            }

            var targetMenuIds = await ValidateMenuIdsExistAsync(menuIds);
            await _businessUserMenuRepository.ReplaceUserMenusAsync(businessUserId, targetMenuIds);
            _userSecurityService?.InvalidateUser(businessUserId);
            return await GetUserPermissionsAsync(businessUserId, cancellationToken);
        }

        /// <inheritdoc />
        public async Task<bool> HasPermissionAsync(
            long businessUserId,
            string permissionCode,
            CancellationToken cancellationToken = default)
        {
            if (businessUserId <= 0 || string.IsNullOrWhiteSpace(permissionCode))
            {
                return false;
            }

            var user = await _businessUserRepository.GetByIdAsync(businessUserId, cancellationToken);
            if (user is null || !user.IsEnabled)
            {
                return false;
            }

            var permResult = await GetUserPermissionsAsync(businessUserId, cancellationToken);
            if (permResult.RoleCodes.Contains(PermissionCodes.BusinessAdminRoleCode, StringComparer.OrdinalIgnoreCase))
            {
                return true;
            }

            return permResult.Permissions.Contains(permissionCode.Trim(), StringComparer.OrdinalIgnoreCase);
        }

        private async Task<List<long>> ValidateRoleIdsExistAsync(IEnumerable<long> roleIds)
        {
            var normalized = (roleIds ?? []).Distinct().ToList();
            if (normalized.Any(id => id <= 0))
            {
                throw new ArgumentException("业务角色 ID 必须为正整数。", nameof(roleIds));
            }

            if (normalized.Count == 0)
            {
                return [];
            }

            var existingRoles = await _businessRoleRepository.GetByIdsAsync(normalized);
            var existingIdSet = existingRoles.Select(r => r.Id).ToHashSet();
            var missingIds = normalized.Where(id => !existingIdSet.Contains(id)).ToList();
            if (missingIds.Count > 0)
            {
                throw new ArgumentException($"以下业务角色 ID 不存在：{string.Join(", ", missingIds)}。", nameof(roleIds));
            }

            return normalized;
        }

        private async Task<List<long>> ValidateMenuIdsExistAsync(IEnumerable<long> menuIds)
        {
            var normalized = (menuIds ?? []).Distinct().ToList();
            if (normalized.Any(id => id <= 0))
            {
                throw new ArgumentException("业务菜单 ID 必须为正整数。", nameof(menuIds));
            }

            if (normalized.Count == 0)
            {
                return [];
            }

            var existingMenus = await _businessMenuRepository.GetByIdsAsync(normalized);
            var existingIdSet = existingMenus.Select(m => m.Id).ToHashSet();
            var missingIds = normalized.Where(id => !existingIdSet.Contains(id)).ToList();
            if (missingIds.Count > 0)
            {
                throw new ArgumentException($"以下业务菜单 ID 不存在：{string.Join(", ", missingIds)}。", nameof(menuIds));
            }

            return normalized;
        }
    }
}
