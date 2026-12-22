using Mapster;
using SqlSugar;
using System.Linq.Expressions;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Core.UnitOfWork;
using multiple.datacenter.template.Domain.SystemEntities;
using multiple.datacenter.template.Dto;
using multiple.datacenter.template.Dto.Business.System;
using multiple.datacenter.template.Dto.System;
using multiple.datacenter.template.IService.Business.System;
using multiple.datacenter.template.Repository.Business.System;
using multiple.datacenter.template.Repository.System;

namespace multiple.datacenter.template.Service.Business.System
{
    /// <summary>
    /// 业务角色服务实现（操作当前账套库中的 <c>Business_Role</c> 及角色-菜单、用户-角色关联表）
    /// </summary>
    public class BusinessRoleService
        : BaseService<BusinessRole, BusinessRoleSearchDto, BusinessRoleResultDto, BusinessRoleSaveDto>,
          IBusinessRoleService
    {
        private readonly IBusinessRoleRepository _businessRoleRepository;
        private readonly IBusinessMenuRepository _businessMenuRepository;
        private readonly IBusinessRoleMenuRepository _businessRoleMenuRepository;
        private readonly IBusinessUserRoleRepository _businessUserRoleRepository;
        private readonly IBusinessUserRepository _businessUserRepository;
        private readonly IUnitOfWork _unitOfWork;
        private readonly IUserSecurityService? _userSecurityService;

        /// <summary>
        /// 初始化业务角色服务实例。
        /// </summary>
        public BusinessRoleService(
            IBusinessRoleRepository businessRoleRepository,
            IBusinessMenuRepository businessMenuRepository,
            IBusinessRoleMenuRepository businessRoleMenuRepository,
            IBusinessUserRoleRepository businessUserRoleRepository,
            IBusinessUserRepository businessUserRepository,
            IUnitOfWork unitOfWork,
            IUserSecurityService? userSecurityService = null)
            : base(businessRoleRepository)
        {
            _businessRoleRepository = businessRoleRepository;
            _businessMenuRepository = businessMenuRepository;
            _businessRoleMenuRepository = businessRoleMenuRepository;
            _businessUserRoleRepository = businessUserRoleRepository;
            _businessUserRepository = businessUserRepository;
            _unitOfWork = unitOfWork;
            _userSecurityService = userSecurityService;
        }

        /// <summary>
        /// 角色分页查询默认按排序号升序排列。
        /// </summary>
        protected override bool IsOrderByAsc => true;

        /// <inheritdoc />
        protected override Expression<Func<BusinessRole, object>>? BuildOrderByExpression()
        {
            return r => r.SortOrder;
        }

        /// <inheritdoc />
        public override async Task<List<BusinessRoleResultDto>> QueryListAsync(CancellationToken cancellationToken = default)
        {
            var result = await base.QueryListAsync(cancellationToken);
            await EnrichRoleMenuIdsAsync(result);
            return result;
        }

        /// <inheritdoc />
        public override async Task<PagedResultDto<BusinessRoleResultDto>> QueryPageAsync(
            BusinessRoleSearchDto search,
            CancellationToken cancellationToken = default)
        {
            var page = await base.QueryPageAsync(search, cancellationToken);
            await EnrichRoleMenuIdsAsync(page.Items);
            return page;
        }

        /// <inheritdoc />
        public override async Task<BusinessRoleResultDto?> GetByIdAsync(
            long id,
            CancellationToken cancellationToken = default)
        {
            var dto = await base.GetByIdAsync(id, cancellationToken);
            if (dto is null)
            {
                return null;
            }

            dto.MenuIds = await _businessRoleMenuRepository.GetMenuIdsByRoleIdAsync(dto.Id);
            return dto;
        }

        /// <inheritdoc />
        public override async Task<BusinessRoleResultDto> CreateAsync(
            BusinessRoleSaveDto input,
            CancellationToken cancellationToken = default)
        {
            if (input.MenuIds is not null)
            {
                await ValidateMenuIdsExistAsync(input.MenuIds);
            }

            return await _unitOfWork.ExecuteInDataCenterTransactionAsync(async () =>
            {
                var result = await base.CreateAsync(input, cancellationToken);
                if (input.MenuIds is not null)
                {
                    await _businessRoleMenuRepository.ReplaceRoleMenusAsync(result.Id, input.MenuIds);
                    result.MenuIds = input.MenuIds.Where(id => id > 0).Distinct().ToList();
                }

                return result;
            }, cancellationToken);
        }

        /// <inheritdoc />
        public override async Task<BusinessRoleResultDto?> UpdateAsync(
            long id,
            BusinessRoleSaveDto input,
            CancellationToken cancellationToken = default)
        {
            if (input.MenuIds is not null)
            {
                await ValidateMenuIdsExistAsync(input.MenuIds);
            }

            var updated = await _unitOfWork.ExecuteInDataCenterTransactionAsync(async () =>
            {
                var result = await base.UpdateAsync(id, input, cancellationToken);
                if (result is null)
                {
                    return null;
                }

                if (input.MenuIds is not null)
                {
                    await _businessRoleMenuRepository.ReplaceRoleMenusAsync(id, input.MenuIds);
                    result.MenuIds = input.MenuIds.Where(menuId => menuId > 0).Distinct().ToList();
                }
                else
                {
                    result.MenuIds = await _businessRoleMenuRepository.GetMenuIdsByRoleIdAsync(id);
                }

                return result;
            }, cancellationToken);

            if (updated is not null)
            {
                _userSecurityService?.InvalidateAll();
            }

            return updated;
        }

        /// <inheritdoc />
        public override async Task<bool> DeleteAsync(long id, CancellationToken cancellationToken = default)
        {
            var deleted = await _unitOfWork.ExecuteInDataCenterTransactionAsync(async () =>
            {
                var result = await base.DeleteAsync(id, cancellationToken);
                if (result)
                {
                    await _businessRoleMenuRepository.SoftDeleteByRoleIdsAsync([id]);
                    await _businessUserRoleRepository.SoftDeleteByRoleIdsAsync([id]);
                }

                return result;
            }, cancellationToken);

            if (deleted)
            {
                _userSecurityService?.InvalidateAll();
            }

            return deleted;
        }

        /// <inheritdoc />
        public override async Task<int> DeleteBatchAsync(
            IEnumerable<long> ids,
            CancellationToken cancellationToken = default)
        {
            var idList = ids.Distinct().ToList();
            if (idList.Count == 0)
            {
                return 0;
            }

            var deletedCount = await _unitOfWork.ExecuteInDataCenterTransactionAsync(async () =>
            {
                var count = await base.DeleteBatchAsync(idList, cancellationToken);
                if (count > 0)
                {
                    await _businessRoleMenuRepository.SoftDeleteByRoleIdsAsync(idList);
                    await _businessUserRoleRepository.SoftDeleteByRoleIdsAsync(idList);
                }

                return count;
            }, cancellationToken);

            if (deletedCount > 0)
            {
                _userSecurityService?.InvalidateAll();
            }

            return deletedCount;
        }

        /// <inheritdoc />
        public async Task<BusinessRoleMenuResultDto> GetRoleMenusAsync(long roleId)
        {
            var role = await _businessRoleRepository.GetByIdAsync(roleId);
            if (role is null)
            {
                throw new KeyNotFoundException($"未找到 ID 为 {roleId} 的业务角色。");
            }

            var menuIds = await _businessRoleMenuRepository.GetMenuIdsByRoleIdAsync(roleId);
            var menus = await _businessMenuRepository.GetByIdsAsync(menuIds);

            return new BusinessRoleMenuResultDto
            {
                RoleId = roleId,
                MenuIds = menus.Select(m => m.Id).ToList(),
                Menus = menus.Adapt<List<BusinessMenuResultDto>>(),
                MenuTree = BusinessMenuTreeHelper.BuildTree(menus)
            };
        }

        /// <inheritdoc />
        public async Task<BusinessRoleMenuResultDto> AssignMenusAsync(long roleId, IEnumerable<long> menuIds)
        {
            var role = await _businessRoleRepository.GetByIdAsync(roleId);
            if (role is null)
            {
                throw new KeyNotFoundException($"未找到 ID 为 {roleId} 的业务角色。");
            }

            var targetMenuIds = await ValidateMenuIdsExistAsync(menuIds);
            await _businessRoleMenuRepository.ReplaceRoleMenusAsync(roleId, targetMenuIds);
            _userSecurityService?.InvalidateAll();
            return await GetRoleMenusAsync(roleId);
        }

        /// <inheritdoc />
        public async Task<List<BusinessUserResultDto>> GetRoleUsersAsync(long roleId)
        {
            var role = await _businessRoleRepository.GetByIdAsync(roleId);
            if (role is null)
            {
                throw new KeyNotFoundException($"未找到 ID 为 {roleId} 的业务角色。");
            }

            var userIds = await _businessUserRoleRepository.GetUserIdsByRoleIdAsync(roleId);
            var users = await _businessUserRepository.GetByIdsAsync(userIds);
            return users.Adapt<List<BusinessUserResultDto>>();
        }

        /// <inheritdoc />
        protected override Expression<Func<BusinessRole, bool>>? BuildQueryExpression(BusinessRoleSearchDto search)
        {
            var exp = Expressionable.Create<BusinessRole>();

            if (!string.IsNullOrWhiteSpace(search.Keyword))
            {
                var keyword = search.Keyword.Trim();
                exp.And(r => r.RoleCode.Contains(keyword) || r.RoleName.Contains(keyword));
            }

            if (!string.IsNullOrWhiteSpace(search.RoleCode))
            {
                var roleCode = search.RoleCode.Trim();
                exp.And(r => r.RoleCode.Contains(roleCode));
            }

            if (!string.IsNullOrWhiteSpace(search.RoleName))
            {
                var roleName = search.RoleName.Trim();
                exp.And(r => r.RoleName.Contains(roleName));
            }

            if (search.IsEnabled.HasValue)
            {
                exp.And(r => r.IsEnabled == search.IsEnabled.Value);
            }

            return exp.ToExpression();
        }

        /// <inheritdoc />
        protected override async Task ValidateCreateAsync(BusinessRoleSaveDto input)
        {
            ValidateCommonFields(input);

            var roleCode = input.RoleCode.Trim();
            if (await _businessRoleRepository.ExistsRoleCodeAsync(roleCode))
            {
                throw new InvalidOperationException($"业务角色编码 '{roleCode}' 已存在。");
            }
        }

        /// <inheritdoc />
        protected override Task<BusinessRole> MapToCreateEntityAsync(BusinessRoleSaveDto input)
        {
            var entity = new BusinessRole
            {
                RoleCode = input.RoleCode.Trim(),
                RoleName = input.RoleName.Trim(),
                DataScope = input.DataScope,
                SortOrder = input.SortOrder,
                IsEnabled = input.IsEnabled,
                Descripts = input.Descripts?.Trim()
            };

            return Task.FromResult(entity);
        }

        /// <inheritdoc />
        protected override async Task ValidateUpdateAsync(long id, BusinessRoleSaveDto input, BusinessRole existing)
        {
            ValidateCommonFields(input);

            var roleCode = input.RoleCode.Trim();
            if (await _businessRoleRepository.ExistsRoleCodeAsync(roleCode, excludeId: id))
            {
                throw new InvalidOperationException($"业务角色编码 '{roleCode}' 已被其他角色使用。");
            }
        }

        /// <inheritdoc />
        protected override Task ApplyUpdateAsync(BusinessRoleSaveDto input, BusinessRole existing)
        {
            existing.RoleCode = input.RoleCode.Trim();
            existing.RoleName = input.RoleName.Trim();
            existing.DataScope = input.DataScope;
            existing.SortOrder = input.SortOrder;
            existing.IsEnabled = input.IsEnabled;
            existing.Descripts = input.Descripts?.Trim();
            return Task.CompletedTask;
        }

        private async Task EnrichRoleMenuIdsAsync(List<BusinessRoleResultDto> roles)
        {
            if (roles.Count == 0)
            {
                return;
            }

            var menuMap = await _businessRoleMenuRepository.GetMenuIdsByRoleIdsAsync(roles.Select(r => r.Id));
            foreach (var role in roles)
            {
                role.MenuIds = menuMap.TryGetValue(role.Id, out var ids) ? ids : [];
            }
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

        private static void ValidateCommonFields(BusinessRoleSaveDto input)
        {
            if (string.IsNullOrWhiteSpace(input.RoleCode))
            {
                throw new ArgumentException("角色编码不能为空。", nameof(input.RoleCode));
            }

            if (string.IsNullOrWhiteSpace(input.RoleName))
            {
                throw new ArgumentException("角色名称不能为空。", nameof(input.RoleName));
            }

            if (input.DataScope is < 1 or > 10)
            {
                throw new ArgumentException("数据权限范围取值无效。", nameof(input.DataScope));
            }
        }
    }
}
