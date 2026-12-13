using SqlSugar;
using System.Linq.Expressions;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Core.UnitOfWork;
using multiple.datacenter.template.Domain.SystemEntities;
using multiple.datacenter.template.Dto.System;
using multiple.datacenter.template.IService.System;
using multiple.datacenter.template.Repository.System;

namespace multiple.datacenter.template.Service.System
{
    /// <summary>
    /// 系统菜单服务实现（操作数据中心库中的 Sys_Menu 及关联表）
    /// </summary>
    public class SysMenuService
        : BaseService<SysMenu, SysMenuSearchDto, SysMenuResultDto, SysMenuSaveDto>,
          ISysMenuService
    {
        /// <summary>
        /// 系统菜单仓储实例。
        /// </summary>
        private readonly ISysMenuRepository _sysMenuRepository;

        /// <summary>
        /// 角色与菜单关联仓储实例。
        /// </summary>
        private readonly ISysRoleMenuRepository _sysRoleMenuRepository;

        /// <summary>
        /// 用户与直接菜单关联仓储实例。
        /// </summary>
        private readonly ISysUserMenuRepository _sysUserMenuRepository;

        /// <summary>
        /// 工作单元实例，用于控制数据中心库多表操作的事务边界。
        /// </summary>
        private readonly IUnitOfWork _unitOfWork;

        /// <summary>
        /// 用户安全快照缓存服务，用于在菜单变更时触发全量权限缓存失效。
        /// </summary>
        private readonly IUserSecurityService _userSecurityService;

        /// <summary>
        /// 初始化系统菜单服务实例。
        /// </summary>
        /// <param name="sysMenuRepository">系统菜单仓储</param>
        /// <param name="sysRoleMenuRepository">角色-菜单关联仓储</param>
        /// <param name="sysUserMenuRepository">用户-菜单关联仓储</param>
        /// <param name="unitOfWork">工作单元</param>
        /// <param name="userSecurityService">用户安全快照缓存服务</param>
        public SysMenuService(
            ISysMenuRepository sysMenuRepository,
            ISysRoleMenuRepository sysRoleMenuRepository,
            ISysUserMenuRepository sysUserMenuRepository,
            IUnitOfWork unitOfWork,
            IUserSecurityService userSecurityService)
            : base(sysMenuRepository)
        {
            _sysMenuRepository = sysMenuRepository;
            _sysRoleMenuRepository = sysRoleMenuRepository;
            _sysUserMenuRepository = sysUserMenuRepository;
            _unitOfWork = unitOfWork;
            _userSecurityService = userSecurityService;
        }

        /// <summary>
        /// 菜单分页查询默认按排序号升序排列。
        /// </summary>
        protected override bool IsOrderByAsc => true;

        /// <summary>
        /// 指定菜单分页查询的排序字段为排序号（<see cref="SysMenu.SortOrder"/>）。
        /// </summary>
        /// <returns>排序字段表达式</returns>
        protected override Expression<Func<SysMenu, object>>? BuildOrderByExpression()
        {
            return m => m.SortOrder;
        }

        /// <summary>
        /// 异步获取全量或仅启用状态的系统菜单树。
        /// </summary>
        /// <param name="onlyEnabled">是否仅包含启用状态的菜单，默认 <c>false</c></param>
        /// <returns>按排序号组装后的树形菜单节点列表</returns>
        public async Task<List<SysMenuTreeDto>> GetMenuTreeAsync(bool onlyEnabled = false)
        {
            var menus = await _sysMenuRepository.GetAllOrderedAsync(onlyEnabled);
            return SysMenuTreeHelper.BuildTree(menus);
        }

        /// <summary>
        /// 异步更新指定菜单，更新成功后广播失效所有用户的安全快照缓存（确保权限码与启用状态即时生效）。
        /// </summary>
        /// <param name="id">待更新菜单的主键 ID</param>
        /// <param name="input">菜单保存入参 DTO</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>更新成功返回最新菜单 DTO，菜单不存在时返回 <c>null</c></returns>
        public override async Task<SysMenuResultDto?> UpdateAsync(
            long id,
            SysMenuSaveDto input,
            CancellationToken cancellationToken = default)
        {
            var updated = await base.UpdateAsync(id, input, cancellationToken);
            // 菜单的权限编码或启用状态可能影响任意角色/用户，更新成功后广播失效全量权限缓存
            if (updated is not null)
            {
                _userSecurityService.InvalidateAll();
            }

            return updated;
        }

        /// <summary>
        /// 异步软删除单个菜单；若存在子菜单则拒绝删除，删除时在数据中心库事务内级联清理角色-菜单与用户-菜单关联，并刷新全量权限缓存。
        /// </summary>
        /// <param name="id">待删除菜单的主键 ID</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>删除成功返回 <c>true</c>，记录不存在时返回 <c>false</c></returns>
        public override async Task<bool> DeleteAsync(long id, CancellationToken cancellationToken = default)
        {
            // 1. 树形完整性校验：禁止直接删除仍挂载子菜单的节点，避免产生悬空子节点
            if (await _sysMenuRepository.HasChildrenAsync(id))
            {
                throw new InvalidOperationException("当前菜单下存在子菜单，请先删除子菜单后再操作。");
            }

            // 2. 在数据中心库事务内原子执行菜单软删除及关联表级联软删除
            var deleted = await _unitOfWork.ExecuteInDataCenterTransactionAsync(async () =>
            {
                var result = await base.DeleteAsync(id, cancellationToken);
                if (result)
                {
                    await _sysRoleMenuRepository.SoftDeleteByMenuIdsAsync([id]);
                    await _sysUserMenuRepository.SoftDeleteByMenuIdsAsync([id]);
                }

                return result;
            }, cancellationToken);

            // 3. 事务提交成功后广播失效全量用户权限缓存
            if (deleted)
            {
                _userSecurityService.InvalidateAll();
            }

            return deleted;
        }

        /// <summary>
        /// 异步批量软删除菜单；校验不存在列表外的残余子菜单后，在数据中心库事务内级联清理关联表并广播失效权限缓存。
        /// </summary>
        /// <param name="ids">待删除菜单的主键 ID 集合</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>实际软删除的菜单数量</returns>
        public override async Task<int> DeleteBatchAsync(
            IEnumerable<long> ids,
            CancellationToken cancellationToken = default)
        {
            // 1. 去重并短路空集合，避免无效数据库交互
            var idList = ids.Distinct().ToList();
            if (idList.Count == 0)
            {
                return 0;
            }

            // 2. 校验待删除集合之外是否存在引用这些节点作为父级的子菜单，允许父子节点同批一并删除
            if (await _sysMenuRepository.HasExternalChildrenAsync(idList))
            {
                throw new InvalidOperationException("待删除菜单中存在未包含在本次删除列表内的子菜单，请先删除子菜单。");
            }

            // 3. 在数据中心库事务内原子执行菜单批量软删除与角色/用户菜单关联清理
            var deletedCount = await _unitOfWork.ExecuteInDataCenterTransactionAsync(async () =>
            {
                var count = await base.DeleteBatchAsync(idList, cancellationToken);
                if (count > 0)
                {
                    await _sysRoleMenuRepository.SoftDeleteByMenuIdsAsync(idList);
                    await _sysUserMenuRepository.SoftDeleteByMenuIdsAsync(idList);
                }

                return count;
            }, cancellationToken);

            // 4. 有实际删除发生时，广播失效全量用户安全快照缓存
            if (deletedCount > 0)
            {
                _userSecurityService.InvalidateAll();
            }

            return deletedCount;
        }

        /// <summary>
        /// 构造菜单分页查询的动态筛选条件表达式（支持关键字、名称、编码、父级 ID、类型、可见性与启用状态筛选）。
        /// </summary>
        /// <param name="search">菜单查询条件 DTO</param>
        /// <returns>组合后的筛选条件表达式</returns>
        protected override Expression<Func<SysMenu, bool>>? BuildQueryExpression(SysMenuSearchDto search)
        {
            var exp = Expressionable.Create<SysMenu>();

            // 综合关键字模糊匹配菜单名称、菜单编码与权限标识
            if (!string.IsNullOrWhiteSpace(search.Keyword))
            {
                var keyword = search.Keyword.Trim();
                exp.And(m =>
                    m.MenuName.Contains(keyword) ||
                    m.MenuCode.Contains(keyword) ||
                    (m.PermCode != null && m.PermCode.Contains(keyword)));
            }

            if (!string.IsNullOrWhiteSpace(search.MenuName))
            {
                var menuName = search.MenuName.Trim();
                exp.And(m => m.MenuName.Contains(menuName));
            }

            if (!string.IsNullOrWhiteSpace(search.MenuCode))
            {
                var menuCode = search.MenuCode.Trim();
                exp.And(m => m.MenuCode.Contains(menuCode));
            }

            // 精确维度筛选：父级菜单、菜单类型、显隐状态与启用状态
            if (search.ParentId.HasValue)
            {
                exp.And(m => m.ParentId == search.ParentId.Value);
            }

            if (search.MenuType.HasValue)
            {
                exp.And(m => m.MenuType == search.MenuType.Value);
            }

            if (search.IsVisible.HasValue)
            {
                exp.And(m => m.IsVisible == search.IsVisible.Value);
            }

            if (search.IsEnabled.HasValue)
            {
                exp.And(m => m.IsEnabled == search.IsEnabled.Value);
            }

            return exp.ToExpression();
        }

        /// <summary>
        /// 新增菜单前置校验：校验必填基础字段、菜单编码全局唯一性及非根节点的父级菜单存在性。
        /// </summary>
        /// <param name="input">新增菜单入参 DTO</param>
        /// <returns>表示异步校验完成的任务</returns>
        protected override async Task ValidateCreateAsync(SysMenuSaveDto input)
        {
            // 1. 校验名称、编码、父级 ID 边界与菜单类型枚举值
            ValidateCommonFields(input);

            // 2. 校验菜单编码唯一性
            var menuCode = input.MenuCode.Trim();
            if (await _sysMenuRepository.ExistsMenuCodeAsync(menuCode))
            {
                throw new InvalidOperationException($"菜单编码 '{menuCode}' 已存在。");
            }

            // 3. 当指定了父级菜单（ParentId 大于 0）时，校验目标父菜单真实存在
            if (input.ParentId > 0)
            {
                var parent = await _sysMenuRepository.GetByIdAsync(input.ParentId);
                if (parent is null)
                {
                    throw new ArgumentException($"父级菜单 ID '{input.ParentId}' 不存在。", nameof(input.ParentId));
                }
            }
        }

        /// <summary>
        /// 将菜单保存入参规范化（去除首尾空白）并映射为待新增的 <see cref="SysMenu"/> 实体。
        /// </summary>
        /// <param name="input">新增菜单入参 DTO</param>
        /// <returns>构造完成的菜单实体</returns>
        protected override Task<SysMenu> MapToCreateEntityAsync(SysMenuSaveDto input)
        {
            var entity = new SysMenu
            {
                ParentId = input.ParentId,
                MenuName = input.MenuName.Trim(),
                MenuCode = input.MenuCode.Trim(),
                MenuType = input.MenuType,
                RoutePath = input.RoutePath?.Trim(),
                Component = input.Component?.Trim(),
                PermCode = input.PermCode?.Trim(),
                Icon = input.Icon?.Trim(),
                SortOrder = input.SortOrder,
                IsVisible = input.IsVisible,
                IsEnabled = input.IsEnabled,
                Descripts = input.Descripts?.Trim()
            };

            return Task.FromResult(entity);
        }

        /// <summary>
        /// 修改菜单前置校验：校验基础字段、菜单编码防重（排除自身）、禁止自关联及向上追溯父链防止产生树形环路。
        /// </summary>
        /// <param name="id">待修改菜单的主键 ID</param>
        /// <param name="input">修改菜单入参 DTO</param>
        /// <param name="existing">数据库中现有的菜单实体</param>
        /// <returns>表示异步校验完成的任务</returns>
        protected override async Task ValidateUpdateAsync(long id, SysMenuSaveDto input, SysMenu existing)
        {
            // 1. 校验基础字段合法性
            ValidateCommonFields(input);

            // 2. 校验菜单编码未被其他菜单占用
            var menuCode = input.MenuCode.Trim();
            if (await _sysMenuRepository.ExistsMenuCodeAsync(menuCode, excludeId: id))
            {
                throw new InvalidOperationException($"菜单编码 '{menuCode}' 已被其他菜单使用。");
            }

            // 3. 禁止将自身设为父级菜单
            if (input.ParentId == id)
            {
                throw new ArgumentException("父级菜单不能设置为当前菜单自身。", nameof(input.ParentId));
            }

            // 4. 校验目标父菜单存在性，并沿祖先链检测是否形成循环引用
            if (input.ParentId > 0)
            {
                var allMenus = await _sysMenuRepository.GetAllOrderedAsync();
                var menuLookup = allMenus.ToDictionary(m => m.Id, m => m.ParentId);
                if (!menuLookup.ContainsKey(input.ParentId))
                {
                    throw new ArgumentException($"父级菜单 ID '{input.ParentId}' 不存在。", nameof(input.ParentId));
                }

                // 向上追溯父级链，防止形成循环引用
                var visited = new HashSet<long> { id };
                var currentParentId = input.ParentId;
                while (currentParentId > 0)
                {
                    if (!visited.Add(currentParentId))
                    {
                        throw new ArgumentException("不能将父级菜单设置为当前菜单的子节点，防止产生循环引用。", nameof(input.ParentId));
                    }

                    if (!menuLookup.TryGetValue(currentParentId, out currentParentId))
                    {
                        break;
                    }
                }
            }
        }

        /// <summary>
        /// 将规范化后的菜单保存入参字段写入现有菜单实体。
        /// </summary>
        /// <param name="input">修改菜单入参 DTO</param>
        /// <param name="existing">数据库中现有的菜单实体</param>
        /// <returns>表示异步赋值完成的任务</returns>
        protected override Task ApplyUpdateAsync(SysMenuSaveDto input, SysMenu existing)
        {
            existing.ParentId = input.ParentId;
            existing.MenuName = input.MenuName.Trim();
            existing.MenuCode = input.MenuCode.Trim();
            existing.MenuType = input.MenuType;
            existing.RoutePath = input.RoutePath?.Trim();
            existing.Component = input.Component?.Trim();
            existing.PermCode = input.PermCode?.Trim();
            existing.Icon = input.Icon?.Trim();
            existing.SortOrder = input.SortOrder;
            existing.IsVisible = input.IsVisible;
            existing.IsEnabled = input.IsEnabled;
            existing.Descripts = input.Descripts?.Trim();
            return Task.CompletedTask;
        }

        /// <summary>
        /// 校验菜单新增与修改场景共用的基础字段合法性（名称、编码必填，父级 ID 非负，菜单类型取值合法）。
        /// </summary>
        /// <param name="input">菜单保存入参 DTO</param>
        private static void ValidateCommonFields(SysMenuSaveDto input)
        {
            if (string.IsNullOrWhiteSpace(input.MenuName))
            {
                throw new ArgumentException("菜单名称不能为空。", nameof(input.MenuName));
            }

            if (string.IsNullOrWhiteSpace(input.MenuCode))
            {
                throw new ArgumentException("菜单编码不能为空。", nameof(input.MenuCode));
            }

            if (input.ParentId < 0)
            {
                throw new ArgumentException("父级菜单 ID 不能小于 0。", nameof(input.ParentId));
            }

            if (input.MenuType is < 1 or > 3)
            {
                throw new ArgumentException("菜单类型必须为 1（目录）、2（菜单）或 3（按钮）。", nameof(input.MenuType));
            }
        }
    }
}
