using Mapster;
using SqlSugar;
using System.Linq.Expressions;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Core.UnitOfWork;
using multiple.datacenter.template.Domain.SystemEntities;
using multiple.datacenter.template.Dto;
using multiple.datacenter.template.Dto.System;
using multiple.datacenter.template.IService.System;
using multiple.datacenter.template.Repository.System;

namespace multiple.datacenter.template.Service.System
{
    /// <summary>
    /// 系统角色服务实现（操作数据中心库中的 Sys_Role 及关联表）
    /// </summary>
    public class SysRoleService
        : BaseService<SysRole, SysRoleSearchDto, SysRoleResultDto, SysRoleSaveDto>,
          ISysRoleService
    {
        /// <summary>
        /// 系统角色仓储实例。
        /// </summary>
        private readonly ISysRoleRepository _sysRoleRepository;

        /// <summary>
        /// 系统菜单仓储实例，用于校验待分配菜单存在性及组装角色菜单详情。
        /// </summary>
        private readonly ISysMenuRepository _sysMenuRepository;

        /// <summary>
        /// 系统用户仓储实例，用于查询角色下挂载的用户列表。
        /// </summary>
        private readonly ISysUserRepository _sysUserRepository;

        /// <summary>
        /// 角色与菜单关联仓储实例。
        /// </summary>
        private readonly ISysRoleMenuRepository _sysRoleMenuRepository;

        /// <summary>
        /// 用户与角色关联仓储实例。
        /// </summary>
        private readonly ISysUserRoleRepository _sysUserRoleRepository;

        /// <summary>
        /// 工作单元实例，用于控制数据中心库多表操作的事务边界。
        /// </summary>
        private readonly IUnitOfWork _unitOfWork;

        /// <summary>
        /// 用户安全快照缓存服务，用于在角色属性或授权变更时触发全量缓存失效。
        /// </summary>
        private readonly IUserSecurityService _userSecurityService;

        /// <summary>
        /// 初始化系统角色服务实例。
        /// </summary>
        /// <param name="sysRoleRepository">系统角色仓储</param>
        /// <param name="sysMenuRepository">系统菜单仓储</param>
        /// <param name="sysUserRepository">系统用户仓储</param>
        /// <param name="sysRoleMenuRepository">角色-菜单关联仓储</param>
        /// <param name="sysUserRoleRepository">用户-角色关联仓储</param>
        /// <param name="unitOfWork">工作单元</param>
        /// <param name="userSecurityService">用户安全快照缓存服务</param>
        public SysRoleService(
            ISysRoleRepository sysRoleRepository,
            ISysMenuRepository sysMenuRepository,
            ISysUserRepository sysUserRepository,
            ISysRoleMenuRepository sysRoleMenuRepository,
            ISysUserRoleRepository sysUserRoleRepository,
            IUnitOfWork unitOfWork,
            IUserSecurityService userSecurityService)
            : base(sysRoleRepository)
        {
            _sysRoleRepository = sysRoleRepository;
            _sysMenuRepository = sysMenuRepository;
            _sysUserRepository = sysUserRepository;
            _sysRoleMenuRepository = sysRoleMenuRepository;
            _sysUserRoleRepository = sysUserRoleRepository;
            _unitOfWork = unitOfWork;
            _userSecurityService = userSecurityService;
        }

        /// <summary>
        /// 角色分页查询默认按排序号升序排列。
        /// </summary>
        protected override bool IsOrderByAsc => true;

        /// <summary>
        /// 指定角色分页查询的排序字段为排序号（<see cref="SysRole.SortOrder"/>）。
        /// </summary>
        /// <returns>排序字段表达式</returns>
        protected override Expression<Func<SysRole, object>>? BuildOrderByExpression()
        {
            return r => r.SortOrder;
        }

        /// <summary>
        /// 异步查询全部未软删除角色，并批量补全每个角色关联的菜单 ID 列表。
        /// </summary>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>包含菜单关联信息的角色 DTO 列表</returns>
        public override async Task<List<SysRoleResultDto>> QueryListAsync(CancellationToken cancellationToken = default)
        {
            var result = await base.QueryListAsync(cancellationToken);
            // 批量回填角色关联的菜单 ID 列表，避免调用方逐个查询
            await EnrichRoleMenuIdsAsync(result);
            return result;
        }

        /// <summary>
        /// 异步分页查询角色列表，并为当前页角色批量补全关联的菜单 ID 列表。
        /// </summary>
        /// <param name="search">角色查询条件 DTO</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>包含菜单关联信息的角色分页结果 DTO</returns>
        public override async Task<PagedResultDto<SysRoleResultDto>> QueryPageAsync(
            SysRoleSearchDto search,
            CancellationToken cancellationToken = default)
        {
            var page = await base.QueryPageAsync(search, cancellationToken);
            await EnrichRoleMenuIdsAsync(page.Items);
            return page;
        }

        /// <summary>
        /// 根据主键 ID 异步查询单个角色详情，同时加载其已绑定的菜单 ID 列表。
        /// </summary>
        /// <param name="id">角色主键 ID</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>存在时返回角色详情 DTO，不存在时返回 <c>null</c></returns>
        public override async Task<SysRoleResultDto?> GetByIdAsync(
            long id,
            CancellationToken cancellationToken = default)
        {
            var dto = await base.GetByIdAsync(id, cancellationToken);
            if (dto is null)
            {
                return null;
            }

            dto.MenuIds = await _sysRoleMenuRepository.GetMenuIdsByRoleIdAsync(dto.Id);
            return dto;
        }

        /// <summary>
        /// 异步创建角色；若入参同时携带菜单 ID 集合，则在数据中心库事务内原子完成角色创建与初始菜单授权。
        /// </summary>
        /// <param name="input">角色保存入参 DTO</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>创建成功后的角色详情 DTO（含已绑定的菜单 ID）</returns>
        public override async Task<SysRoleResultDto> CreateAsync(
            SysRoleSaveDto input,
            CancellationToken cancellationToken = default)
        {
            // 1. 事务外前置校验待绑定菜单 ID 的合法性与存在性，尽早失败
            if (input.MenuIds is not null)
            {
                await ValidateMenuIdsExistAsync(input.MenuIds);
            }

            // 2. 在数据中心库事务内原子插入角色并同步写入角色-菜单关联
            var created = await _unitOfWork.ExecuteInDataCenterTransactionAsync(async () =>
            {
                var result = await base.CreateAsync(input, cancellationToken);

                if (input.MenuIds is not null)
                {
                    await _sysRoleMenuRepository.ReplaceRoleMenusAsync(result.Id, input.MenuIds);
                    result.MenuIds = input.MenuIds.Where(id => id > 0).Distinct().ToList();
                }

                return result;
            }, cancellationToken);

            return created;
        }

        /// <summary>
        /// 异步更新角色信息；若传入 <see cref="SysRoleSaveDto.MenuIds"/> 则同步覆盖角色菜单授权，事务提交后广播失效全量用户安全快照缓存。
        /// </summary>
        /// <param name="id">待更新角色的主键 ID</param>
        /// <param name="input">角色保存入参 DTO</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>更新成功返回最新角色详情 DTO，角色不存在时返回 <c>null</c></returns>
        public override async Task<SysRoleResultDto?> UpdateAsync(
            long id,
            SysRoleSaveDto input,
            CancellationToken cancellationToken = default)
        {
            // 1. 若本次请求显式传入菜单集合，预先校验菜单 ID 合法性与存在性
            if (input.MenuIds is not null)
            {
                await ValidateMenuIdsExistAsync(input.MenuIds);
            }

            // 2. 在数据中心库事务内原子更新角色基础字段与角色-菜单关联（未传 MenuIds 时保留既有绑定并回填返回值）
            var updated = await _unitOfWork.ExecuteInDataCenterTransactionAsync(async () =>
            {
                var result = await base.UpdateAsync(id, input, cancellationToken);
                if (result is null)
                {
                    return null;
                }

                if (input.MenuIds is not null)
                {
                    await _sysRoleMenuRepository.ReplaceRoleMenusAsync(result.Id, input.MenuIds);
                    result.MenuIds = input.MenuIds.Where(menuId => menuId > 0).Distinct().ToList();
                }
                else
                {
                    result.MenuIds = await _sysRoleMenuRepository.GetMenuIdsByRoleIdAsync(result.Id);
                }

                return result;
            }, cancellationToken);

            // 3. 角色启用状态、编码或菜单权限变更可能影响该角色下所有用户，提交后广播失效权限缓存
            if (updated is not null)
            {
                _userSecurityService.InvalidateAll();
            }

            return updated;
        }

        /// <summary>
        /// 异步软删除单个角色，在数据中心库事务内级联软删除用户-角色与角色-菜单关联，并广播失效全量用户权限缓存。
        /// </summary>
        /// <param name="id">待删除角色的主键 ID</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>删除成功返回 <c>true</c>，记录不存在时返回 <c>false</c></returns>
        public override async Task<bool> DeleteAsync(long id, CancellationToken cancellationToken = default)
        {
            // 1. 在数据中心库事务内原子软删除角色及其关联表记录
            var deleted = await _unitOfWork.ExecuteInDataCenterTransactionAsync(async () =>
            {
                var result = await base.DeleteAsync(id, cancellationToken);
                if (result)
                {
                    await _sysUserRoleRepository.SoftDeleteByRoleIdsAsync([id]);
                    await _sysRoleMenuRepository.SoftDeleteByRoleIdsAsync([id]);
                }

                return result;
            }, cancellationToken);

            // 2. 事务提交成功后立即失效全量权限缓存，防止被删角色的旧权限残留
            if (deleted)
            {
                _userSecurityService.InvalidateAll();
            }

            return deleted;
        }

        /// <summary>
        /// 异步批量软删除角色，在数据中心库事务内级联清理关联表并广播失效全量用户权限缓存。
        /// </summary>
        /// <param name="ids">待删除角色的主键 ID 集合</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>实际软删除的角色数量</returns>
        public override async Task<int> DeleteBatchAsync(
            IEnumerable<long> ids,
            CancellationToken cancellationToken = default)
        {
            // 1. 去重并短路空集合
            var idList = ids.Distinct().ToList();
            if (idList.Count == 0)
            {
                return 0;
            }

            // 2. 在数据中心库事务内原子执行角色批量软删除与关联关系清理
            var deletedCount = await _unitOfWork.ExecuteInDataCenterTransactionAsync(async () =>
            {
                var count = await base.DeleteBatchAsync(idList, cancellationToken);
                if (count > 0)
                {
                    await _sysUserRoleRepository.SoftDeleteByRoleIdsAsync(idList);
                    await _sysRoleMenuRepository.SoftDeleteByRoleIdsAsync(idList);
                }

                return count;
            }, cancellationToken);

            // 3. 有角色被删除时广播失效全量用户安全快照缓存
            if (deletedCount > 0)
            {
                _userSecurityService.InvalidateAll();
            }

            return deletedCount;
        }

        /// <summary>
        /// 异步获取指定角色已分配的菜单权限详情（包含菜单 ID 列表、扁平菜单集合与树形菜单结构）。
        /// </summary>
        /// <param name="roleId">角色主键 ID</param>
        /// <returns>角色菜单权限聚合结果 DTO</returns>
        public async Task<SysRoleMenuResultDto> GetRoleMenusAsync(long roleId)
        {
            // 1. 校验目标角色存在性
            var role = await _sysRoleRepository.GetByIdAsync(roleId);
            if (role is null)
            {
                throw new KeyNotFoundException($"未找到 ID 为 {roleId} 的角色。");
            }

            // 2. 查询角色已绑定的菜单 ID 及完整菜单实体，同时输出扁平列表与树形结构
            var menuIds = await _sysRoleMenuRepository.GetMenuIdsByRoleIdAsync(roleId);
            var menus = await _sysMenuRepository.GetByIdsAsync(menuIds);

            return new SysRoleMenuResultDto
            {
                RoleId = roleId,
                MenuIds = menus.Select(m => m.Id).ToList(),
                Menus = menus.Adapt<List<SysMenuResultDto>>(),
                MenuTree = SysMenuTreeHelper.BuildTree(menus)
            };
        }

        /// <summary>
        /// 异步全量覆盖分配指定角色的菜单权限，并在落库后广播失效全量用户安全快照缓存。
        /// </summary>
        /// <param name="roleId">角色主键 ID</param>
        /// <param name="menuIds">待分配的菜单 ID 集合（传空集合表示清空该角色所有菜单权限）</param>
        /// <returns>更新后的角色菜单权限聚合结果 DTO</returns>
        public async Task<SysRoleMenuResultDto> AssignMenusAsync(long roleId, IEnumerable<long> menuIds)
        {
            // 1. 校验角色存在性
            var role = await _sysRoleRepository.GetByIdAsync(roleId);
            if (role is null)
            {
                throw new KeyNotFoundException($"未找到 ID 为 {roleId} 的角色。");
            }

            // 2. 去重并校验所有待分配菜单 ID 存在有效
            var normalizedMenuIds = (menuIds ?? []).Distinct().ToList();
            await ValidateMenuIdsExistAsync(normalizedMenuIds);

            // 3. 全量替换角色-菜单关联并广播失效权限缓存，随后重新加载最新菜单树返回
            await _sysRoleMenuRepository.ReplaceRoleMenusAsync(roleId, normalizedMenuIds);
            _userSecurityService.InvalidateAll();

            return await GetRoleMenusAsync(roleId);
        }

        /// <summary>
        /// 异步查询已分配给指定角色的未软删除用户列表。
        /// </summary>
        /// <param name="roleId">角色主键 ID</param>
        /// <returns>该角色下的用户结果 DTO 列表</returns>
        public async Task<List<SysUserResultDto>> GetRoleUsersAsync(long roleId)
        {
            // 1. 校验目标角色存在性
            var role = await _sysRoleRepository.GetByIdAsync(roleId);
            if (role is null)
            {
                throw new KeyNotFoundException($"未找到 ID 为 {roleId} 的角色。");
            }

            // 2. 经由用户-角色关联表反查有效用户集合并映射 DTO
            var userIds = await _sysUserRoleRepository.GetUserIdsByRoleIdAsync(roleId);
            var users = await _sysUserRepository.GetByIdsAsync(userIds);
            return users.Adapt<List<SysUserResultDto>>();
        }

        /// <summary>
        /// 构造角色分页查询的动态筛选条件表达式（支持关键字、角色编码、角色名称模糊查询及启用状态筛选）。
        /// </summary>
        /// <param name="search">角色查询条件 DTO</param>
        /// <returns>组合后的筛选条件表达式</returns>
        protected override Expression<Func<SysRole, bool>>? BuildQueryExpression(SysRoleSearchDto search)
        {
            var exp = Expressionable.Create<SysRole>();

            // 综合关键字模糊匹配角色编码与角色名称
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

        /// <summary>
        /// 新增角色前置校验：校验角色编码、角色名称必填且角色编码在数据中心库中唯一。
        /// </summary>
        /// <param name="input">新增角色入参 DTO</param>
        /// <returns>表示异步校验完成的任务</returns>
        protected override async Task ValidateCreateAsync(SysRoleSaveDto input)
        {
            // 1. 校验角色编码与名称必填
            var roleCode = input.RoleCode?.Trim();
            if (string.IsNullOrWhiteSpace(roleCode))
            {
                throw new ArgumentException("角色编码不能为空。", nameof(input.RoleCode));
            }

            var roleName = input.RoleName?.Trim();
            if (string.IsNullOrWhiteSpace(roleName))
            {
                throw new ArgumentException("角色名称不能为空。", nameof(input.RoleName));
            }

            // 2. 校验角色编码唯一性
            if (await _sysRoleRepository.ExistsRoleCodeAsync(roleCode))
            {
                throw new InvalidOperationException($"角色编码 '{roleCode}' 已存在。");
            }
        }

        /// <summary>
        /// 将角色保存入参规范化（去除首尾空白）并映射为待新增的 <see cref="SysRole"/> 实体。
        /// </summary>
        /// <param name="input">新增角色入参 DTO</param>
        /// <returns>构造完成的角色实体</returns>
        protected override Task<SysRole> MapToCreateEntityAsync(SysRoleSaveDto input)
        {
            var entity = new SysRole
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

        /// <summary>
        /// 修改角色前置校验：校验角色编码与名称非空，且角色编码不与其他未删除角色冲突。
        /// </summary>
        /// <param name="id">待修改角色的主键 ID</param>
        /// <param name="input">修改角色入参 DTO</param>
        /// <param name="existing">数据库中现有的角色实体</param>
        /// <returns>表示异步校验完成的任务</returns>
        protected override async Task ValidateUpdateAsync(long id, SysRoleSaveDto input, SysRole existing)
        {
            // 1. 校验角色编码与名称必填
            var roleCode = input.RoleCode?.Trim();
            if (string.IsNullOrWhiteSpace(roleCode))
            {
                throw new ArgumentException("角色编码不能为空。", nameof(input.RoleCode));
            }

            var roleName = input.RoleName?.Trim();
            if (string.IsNullOrWhiteSpace(roleName))
            {
                throw new ArgumentException("角色名称不能为空。", nameof(input.RoleName));
            }

            // 2. 排除当前角色自身后校验角色编码唯一性
            if (await _sysRoleRepository.ExistsRoleCodeAsync(roleCode, excludeId: id))
            {
                throw new InvalidOperationException($"角色编码 '{roleCode}' 已被其他角色使用。");
            }
        }

        /// <summary>
        /// 将规范化后的角色修改入参写入现有角色实体。
        /// </summary>
        /// <param name="input">修改角色入参 DTO</param>
        /// <param name="existing">数据库中现有的角色实体</param>
        /// <returns>表示异步赋值完成的任务</returns>
        protected override Task ApplyUpdateAsync(SysRoleSaveDto input, SysRole existing)
        {
            existing.RoleCode = input.RoleCode.Trim();
            existing.RoleName = input.RoleName.Trim();
            existing.DataScope = input.DataScope;
            existing.SortOrder = input.SortOrder;
            existing.IsEnabled = input.IsEnabled;
            existing.Descripts = input.Descripts?.Trim();
            return Task.CompletedTask;
        }

        /// <summary>
        /// 批量查询并填充角色 DTO 集合的已绑定菜单 ID 列表，避免循环单查产生 N+1 问题。
        /// </summary>
        /// <param name="roles">待填充菜单 ID 的角色结果 DTO 列表</param>
        /// <returns>表示异步填充完成的任务</returns>
        private async Task EnrichRoleMenuIdsAsync(List<SysRoleResultDto> roles)
        {
            if (roles.Count == 0)
            {
                return;
            }

            var roleMenuMap = await _sysRoleMenuRepository.GetMenuIdsByRoleIdsAsync(roles.Select(r => r.Id));
            foreach (var role in roles)
            {
                role.MenuIds = roleMenuMap.TryGetValue(role.Id, out var menuIds) ? menuIds : [];
            }
        }

        /// <summary>
        /// 校验菜单 ID 集合中每个 ID 均为正整数且对应菜单真实存在（未软删除）。
        /// </summary>
        /// <param name="menuIds">待校验的菜单 ID 集合</param>
        /// <returns>表示异步校验完成的任务</returns>
        private async Task ValidateMenuIdsExistAsync(IEnumerable<long> menuIds)
        {
            // 1. 去重并短路空集合（空集合合法，表示不绑定或清空菜单）
            var idList = menuIds.Distinct().ToList();
            if (idList.Count == 0)
            {
                return;
            }

            // 2. 边界校验：所有菜单 ID 必须为正整数
            if (idList.Any(id => id <= 0))
            {
                throw new ArgumentException("菜单 ID 必须为正整数。", nameof(menuIds));
            }

            // 3. 批量反查数据库，找出缺失或已被软删除的菜单 ID 并明确报错
            var menus = await _sysMenuRepository.GetByIdsAsync(idList);
            var existingIds = menus.Select(m => m.Id).ToHashSet();
            var missingIds = idList.Where(id => !existingIds.Contains(id)).ToList();
            if (missingIds.Count > 0)
            {
                throw new ArgumentException($"以下菜单 ID 不存在或已被删除：{string.Join(", ", missingIds)}。", nameof(menuIds));
            }
        }
    }
}
