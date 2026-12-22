using SqlSugar;
using System.Linq.Expressions;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Core.UnitOfWork;
using multiple.datacenter.template.Domain.SystemEntities;
using multiple.datacenter.template.Dto.Business.System;
using multiple.datacenter.template.IService.Business.System;
using multiple.datacenter.template.Repository.Business.System;

namespace multiple.datacenter.template.Service.Business.System
{
    /// <summary>
    /// 业务菜单服务实现（操作当前账套库中的 <c>Business_Menu</c> 表）
    /// </summary>
    public class BusinessMenuService
        : BaseService<BusinessMenu, BusinessMenuSearchDto, BusinessMenuResultDto, BusinessMenuSaveDto>,
          IBusinessMenuService
    {
        /// <summary>
        /// 业务菜单仓储实例。
        /// </summary>
        private readonly IBusinessMenuRepository _businessMenuRepository;

        /// <summary>
        /// 业务角色与菜单关联仓储实例。
        /// </summary>
        private readonly IBusinessRoleMenuRepository _businessRoleMenuRepository;

        /// <summary>
        /// 业务用户与直接菜单关联仓储实例。
        /// </summary>
        private readonly IBusinessUserMenuRepository _businessUserMenuRepository;

        /// <summary>
        /// 工作单元实例，用于控制当前账套库多表操作的事务边界。
        /// </summary>
        private readonly IUnitOfWork _unitOfWork;
        private readonly IUserSecurityService? _userSecurityService;

        /// <summary>
        /// 初始化业务菜单服务实例。
        /// </summary>
        public BusinessMenuService(
            IBusinessMenuRepository businessMenuRepository,
            IBusinessRoleMenuRepository businessRoleMenuRepository,
            IBusinessUserMenuRepository businessUserMenuRepository,
            IUnitOfWork unitOfWork,
            IUserSecurityService? userSecurityService = null)
            : base(businessMenuRepository)
        {
            _businessMenuRepository = businessMenuRepository;
            _businessRoleMenuRepository = businessRoleMenuRepository;
            _businessUserMenuRepository = businessUserMenuRepository;
            _unitOfWork = unitOfWork;
            _userSecurityService = userSecurityService;
        }

        /// <summary>
        /// 菜单分页查询默认按排序号升序排列。
        /// </summary>
        protected override bool IsOrderByAsc => true;

        /// <summary>
        /// 指定菜单分页查询的排序字段为排序号（<see cref="BusinessMenu.SortOrder"/>）。
        /// </summary>
        /// <returns>排序字段表达式</returns>
        protected override Expression<Func<BusinessMenu, object>>? BuildOrderByExpression()
        {
            return m => m.SortOrder;
        }

        /// <summary>
        /// 异步获取全量或仅启用状态的业务菜单树。
        /// </summary>
        /// <param name="onlyEnabled">是否仅包含启用状态的菜单，默认 <c>false</c></param>
        /// <returns>按排序号组装后的树形菜单节点列表</returns>
        public async Task<List<BusinessMenuTreeDto>> GetMenuTreeAsync(bool onlyEnabled = false)
        {
            var menus = await _businessMenuRepository.GetAllOrderedAsync(onlyEnabled);
            return BusinessMenuTreeHelper.BuildTree(menus);
        }

        /// <inheritdoc />
        public override async Task<BusinessMenuResultDto?> UpdateAsync(
            long id,
            BusinessMenuSaveDto input,
            CancellationToken cancellationToken = default)
        {
            var updated = await base.UpdateAsync(id, input, cancellationToken);
            if (updated is not null)
            {
                _userSecurityService?.InvalidateAll();
            }

            return updated;
        }

        /// <summary>
        /// 异步软删除单个业务菜单；若存在子菜单则拒绝删除，删除时在当前账套库事务内级联清理角色-菜单与用户-菜单关联。
        /// </summary>
        /// <param name="id">待删除菜单的主键 ID</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>删除成功返回 <c>true</c>，记录不存在时返回 <c>false</c></returns>
        public override async Task<bool> DeleteAsync(long id, CancellationToken cancellationToken = default)
        {
            if (await _businessMenuRepository.HasChildrenAsync(id))
            {
                throw new InvalidOperationException("当前菜单下存在子菜单，请先删除子菜单后再操作。");
            }

            var deleted = await _unitOfWork.ExecuteInDataCenterTransactionAsync(async () =>
            {
                var result = await base.DeleteAsync(id, cancellationToken);
                if (result)
                {
                    await _businessRoleMenuRepository.SoftDeleteByMenuIdsAsync([id]);
                    await _businessUserMenuRepository.SoftDeleteByMenuIdsAsync([id]);
                }

                return result;
            }, cancellationToken);

            if (deleted)
            {
                _userSecurityService?.InvalidateAll();
            }

            return deleted;
        }

        /// <summary>
        /// 异步批量软删除业务菜单；若存在未被包含在本次删除集合内的子菜单则拒绝删除，删除时级联清理角色-菜单与用户-菜单关联。
        /// </summary>
        /// <param name="ids">待删除菜单的主键 ID 集合</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>实际软删除的菜单数量</returns>
        public override async Task<int> DeleteBatchAsync(
            IEnumerable<long> ids,
            CancellationToken cancellationToken = default)
        {
            var idList = ids.Distinct().ToList();
            if (idList.Count == 0)
            {
                return 0;
            }

            if (await _businessMenuRepository.HasExternalChildrenAsync(idList))
            {
                throw new InvalidOperationException("待删除菜单中存在未包含在本次删除列表内的子菜单，请先删除子菜单。");
            }

            var deletedCount = await _unitOfWork.ExecuteInDataCenterTransactionAsync(async () =>
            {
                var count = await base.DeleteBatchAsync(idList, cancellationToken);
                if (count > 0)
                {
                    await _businessRoleMenuRepository.SoftDeleteByMenuIdsAsync(idList);
                    await _businessUserMenuRepository.SoftDeleteByMenuIdsAsync(idList);
                }

                return count;
            }, cancellationToken);

            if (deletedCount > 0)
            {
                _userSecurityService?.InvalidateAll();
            }

            return deletedCount;
        }

        /// <summary>
        /// 构造业务菜单分页查询的动态筛选条件表达式（支持关键字、名称、编码、父级 ID、类型、可见性与启用状态筛选）。
        /// </summary>
        /// <param name="search">业务菜单查询条件 DTO</param>
        /// <returns>组合后的筛选条件表达式</returns>
        protected override Expression<Func<BusinessMenu, bool>>? BuildQueryExpression(BusinessMenuSearchDto search)
        {
            var exp = Expressionable.Create<BusinessMenu>();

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
        /// 新增菜单前置校验：校验必填基础字段、菜单编码唯一性及非根节点的父级菜单存在性。
        /// </summary>
        /// <param name="input">新增菜单入参 DTO</param>
        /// <returns>表示异步校验完成的任务</returns>
        protected override async Task ValidateCreateAsync(BusinessMenuSaveDto input)
        {
            ValidateCommonFields(input);

            var menuCode = input.MenuCode.Trim();
            if (await _businessMenuRepository.ExistsMenuCodeAsync(menuCode))
            {
                throw new InvalidOperationException($"菜单编码 '{menuCode}' 已存在。");
            }

            if (input.ParentId > 0)
            {
                var parent = await _businessMenuRepository.GetByIdAsync(input.ParentId);
                if (parent is null)
                {
                    throw new ArgumentException($"父级菜单 ID '{input.ParentId}' 不存在。", nameof(input.ParentId));
                }
            }
        }

        /// <summary>
        /// 将菜单保存入参规范化（去除首尾空白）并映射为待新增的 <see cref="BusinessMenu"/> 实体。
        /// </summary>
        /// <param name="input">新增菜单入参 DTO</param>
        /// <returns>构造完成的菜单实体</returns>
        protected override Task<BusinessMenu> MapToCreateEntityAsync(BusinessMenuSaveDto input)
        {
            var entity = new BusinessMenu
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
        protected override async Task ValidateUpdateAsync(long id, BusinessMenuSaveDto input, BusinessMenu existing)
        {
            ValidateCommonFields(input);

            var menuCode = input.MenuCode.Trim();
            if (await _businessMenuRepository.ExistsMenuCodeAsync(menuCode, excludeId: id))
            {
                throw new InvalidOperationException($"菜单编码 '{menuCode}' 已被其他菜单使用。");
            }

            if (input.ParentId == id)
            {
                throw new ArgumentException("父级菜单不能设置为当前菜单自身。", nameof(input.ParentId));
            }

            if (input.ParentId > 0)
            {
                var allMenus = await _businessMenuRepository.GetAllOrderedAsync();
                var menuLookup = allMenus.ToDictionary(m => m.Id, m => m.ParentId);
                if (!menuLookup.ContainsKey(input.ParentId))
                {
                    throw new ArgumentException($"父级菜单 ID '{input.ParentId}' 不存在。", nameof(input.ParentId));
                }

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
        protected override Task ApplyUpdateAsync(BusinessMenuSaveDto input, BusinessMenu existing)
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
        private static void ValidateCommonFields(BusinessMenuSaveDto input)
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
