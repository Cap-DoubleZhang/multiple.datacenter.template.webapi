using SqlSugar;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Core.UnitOfWork;
using multiple.datacenter.template.Domain.SystemEntities;

namespace multiple.datacenter.template.Repository.Business.System
{
    /// <summary>
    /// 业务角色与业务菜单关联仓储实现（自动路由到当前请求的业务账套数据库）。
    /// </summary>
    public class BusinessRoleMenuRepository : BaseRepository<BusinessRoleMenu>, IBusinessRoleMenuRepository
    {
        private readonly IUnitOfWork _unitOfWork;

        /// <summary>
        /// 初始化 <see cref="BusinessRoleMenuRepository"/> 实例。
        /// </summary>
        public BusinessRoleMenuRepository(
            ISqlSugarClient db,
            IUnitOfWork unitOfWork,
            ICurrentUser? currentUser = null)
            : base(db, currentUser)
        {
            _unitOfWork = unitOfWork;
        }

        /// <inheritdoc />
        public Task<List<long>> GetMenuIdsByRoleIdAsync(long roleId)
        {
            return Db.Queryable<BusinessRoleMenu>()
                .Where(rm => !rm.IsDeleted && rm.RoleId == roleId)
                .Select(rm => rm.MenuId)
                .Distinct()
                .ToListAsync();
        }

        /// <inheritdoc />
        public async Task<Dictionary<long, List<long>>> GetMenuIdsByRoleIdsAsync(IEnumerable<long> roleIds)
        {
            var idList = roleIds.Distinct().ToList();
            if (idList.Count == 0)
            {
                return [];
            }

            var relations = await Db.Queryable<BusinessRoleMenu>()
                .Where(rm => !rm.IsDeleted && idList.Contains(rm.RoleId))
                .ToListAsync();

            return relations
                .GroupBy(rm => rm.RoleId)
                .ToDictionary(
                    g => g.Key,
                    g => g.Select(rm => rm.MenuId).Distinct().ToList());
        }

        /// <inheritdoc />
        public async Task ReplaceRoleMenusAsync(long roleId, IEnumerable<long> menuIds)
        {
            var targetMenuIds = menuIds.Where(id => id > 0).Distinct().ToHashSet();
            var operatorId = CurrentUser?.UserId;

            await _unitOfWork.ExecuteInDataCenterTransactionAsync(async () =>
            {
                var existing = await Db.Queryable<BusinessRoleMenu>()
                    .Where(rm => !rm.IsDeleted && rm.RoleId == roleId)
                    .ToListAsync();

                var existingMenuIds = existing.Select(rm => rm.MenuId).ToHashSet();
                var toRemoveIds = existing
                    .Where(rm => !targetMenuIds.Contains(rm.MenuId))
                    .Select(rm => rm.Id)
                    .ToList();

                var now = DateTime.Now;
                if (toRemoveIds.Count > 0)
                {
                    await Db.Updateable<BusinessRoleMenu>()
                        .SetColumns(rm => new BusinessRoleMenu
                        {
                            IsDeleted = true,
                            UpdateBy = operatorId,
                            UpdateTime = now
                        })
                        .Where(rm => toRemoveIds.Contains(rm.Id) && !rm.IsDeleted)
                        .ExecuteCommandAsync();
                }

                var toAdd = targetMenuIds
                    .Where(menuId => !existingMenuIds.Contains(menuId))
                    .Select(menuId => new BusinessRoleMenu
                    {
                        Id = SnowFlakeSingle.Instance.NextId(),
                        RoleId = roleId,
                        MenuId = menuId,
                        IsDeleted = false,
                        CreateBy = operatorId,
                        CreateTime = now
                    })
                    .ToList();

                if (toAdd.Count > 0)
                {
                    await Db.Insertable(toAdd).ExecuteCommandAsync();
                }
            });
        }

        /// <inheritdoc />
        public async Task<int> SoftDeleteByRoleIdsAsync(IEnumerable<long> roleIds)
        {
            var idList = roleIds.Distinct().ToList();
            if (idList.Count == 0)
            {
                return 0;
            }

            var operatorId = CurrentUser?.UserId;
            return await Db.Updateable<BusinessRoleMenu>()
                .SetColumns(rm => new BusinessRoleMenu
                {
                    IsDeleted = true,
                    UpdateBy = operatorId,
                    UpdateTime = DateTime.Now
                })
                .Where(rm => !rm.IsDeleted && idList.Contains(rm.RoleId))
                .ExecuteCommandAsync();
        }

        /// <inheritdoc />
        public async Task<int> SoftDeleteByMenuIdsAsync(IEnumerable<long> menuIds)
        {
            var idList = menuIds.Distinct().ToList();
            if (idList.Count == 0)
            {
                return 0;
            }

            var operatorId = CurrentUser?.UserId;
            return await Db.Updateable<BusinessRoleMenu>()
                .SetColumns(rm => new BusinessRoleMenu
                {
                    IsDeleted = true,
                    UpdateBy = operatorId,
                    UpdateTime = DateTime.Now
                })
                .Where(rm => !rm.IsDeleted && idList.Contains(rm.MenuId))
                .ExecuteCommandAsync();
        }
    }
}
