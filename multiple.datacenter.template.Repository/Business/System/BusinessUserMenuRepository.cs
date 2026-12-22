using SqlSugar;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Core.UnitOfWork;
using multiple.datacenter.template.Domain.SystemEntities;

namespace multiple.datacenter.template.Repository.Business.System
{
    /// <summary>
    /// 业务用户与业务菜单直接关联仓储实现（自动路由到当前请求的业务账套数据库）。
    /// </summary>
    public class BusinessUserMenuRepository : BaseRepository<BusinessUserMenu>, IBusinessUserMenuRepository
    {
        private readonly IUnitOfWork _unitOfWork;

        /// <summary>
        /// 初始化 <see cref="BusinessUserMenuRepository"/> 实例。
        /// </summary>
        public BusinessUserMenuRepository(
            ISqlSugarClient db,
            IUnitOfWork unitOfWork,
            ICurrentUser? currentUser = null)
            : base(db, currentUser)
        {
            _unitOfWork = unitOfWork;
        }

        /// <inheritdoc />
        public Task<List<long>> GetMenuIdsByUserIdAsync(long userId)
        {
            return Db.Queryable<BusinessUserMenu>()
                .Where(um => !um.IsDeleted && um.UserId == userId)
                .Select(um => um.MenuId)
                .Distinct()
                .ToListAsync();
        }

        /// <inheritdoc />
        public async Task<Dictionary<long, List<long>>> GetMenuIdsByUserIdsAsync(IEnumerable<long> userIds)
        {
            var idList = userIds.Distinct().ToList();
            if (idList.Count == 0)
            {
                return [];
            }

            var relations = await Db.Queryable<BusinessUserMenu>()
                .Where(um => !um.IsDeleted && idList.Contains(um.UserId))
                .ToListAsync();

            return relations
                .GroupBy(um => um.UserId)
                .ToDictionary(
                    g => g.Key,
                    g => g.Select(um => um.MenuId).Distinct().ToList());
        }

        /// <inheritdoc />
        public async Task ReplaceUserMenusAsync(long userId, IEnumerable<long> menuIds)
        {
            var targetMenuIds = menuIds.Where(id => id > 0).Distinct().ToHashSet();
            var operatorId = CurrentUser?.UserId;

            await _unitOfWork.ExecuteInDataCenterTransactionAsync(async () =>
            {
                var existing = await Db.Queryable<BusinessUserMenu>()
                    .Where(um => !um.IsDeleted && um.UserId == userId)
                    .ToListAsync();

                var existingMenuIds = existing.Select(um => um.MenuId).ToHashSet();
                var toRemoveIds = existing
                    .Where(um => !targetMenuIds.Contains(um.MenuId))
                    .Select(um => um.Id)
                    .ToList();

                var now = DateTime.Now;
                if (toRemoveIds.Count > 0)
                {
                    await Db.Updateable<BusinessUserMenu>()
                        .SetColumns(um => new BusinessUserMenu
                        {
                            IsDeleted = true,
                            UpdateBy = operatorId,
                            UpdateTime = now
                        })
                        .Where(um => toRemoveIds.Contains(um.Id) && !um.IsDeleted)
                        .ExecuteCommandAsync();
                }

                var toAdd = targetMenuIds
                    .Where(menuId => !existingMenuIds.Contains(menuId))
                    .Select(menuId => new BusinessUserMenu
                    {
                        Id = SnowFlakeSingle.Instance.NextId(),
                        UserId = userId,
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
        public async Task<int> SoftDeleteByUserIdsAsync(IEnumerable<long> userIds)
        {
            var idList = userIds.Distinct().ToList();
            if (idList.Count == 0)
            {
                return 0;
            }

            var operatorId = CurrentUser?.UserId;
            return await Db.Updateable<BusinessUserMenu>()
                .SetColumns(um => new BusinessUserMenu
                {
                    IsDeleted = true,
                    UpdateBy = operatorId,
                    UpdateTime = DateTime.Now
                })
                .Where(um => !um.IsDeleted && idList.Contains(um.UserId))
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
            return await Db.Updateable<BusinessUserMenu>()
                .SetColumns(um => new BusinessUserMenu
                {
                    IsDeleted = true,
                    UpdateBy = operatorId,
                    UpdateTime = DateTime.Now
                })
                .Where(um => !um.IsDeleted && idList.Contains(um.MenuId))
                .ExecuteCommandAsync();
        }
    }
}
