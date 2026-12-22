using SqlSugar;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Core.UnitOfWork;
using multiple.datacenter.template.Domain.SystemEntities;

namespace multiple.datacenter.template.Repository.Business.System
{
    /// <summary>
    /// 业务用户与业务角色关联仓储实现（自动路由到当前请求的业务账套数据库）。
    /// </summary>
    public class BusinessUserRoleRepository : BaseRepository<BusinessUserRole>, IBusinessUserRoleRepository
    {
        private readonly IUnitOfWork _unitOfWork;

        /// <summary>
        /// 初始化 <see cref="BusinessUserRoleRepository"/> 实例。
        /// </summary>
        public BusinessUserRoleRepository(
            ISqlSugarClient db,
            IUnitOfWork unitOfWork,
            ICurrentUser? currentUser = null)
            : base(db, currentUser)
        {
            _unitOfWork = unitOfWork;
        }

        /// <inheritdoc />
        public Task<List<long>> GetRoleIdsByUserIdAsync(long userId)
        {
            return Db.Queryable<BusinessUserRole>()
                .Where(ur => !ur.IsDeleted && ur.UserId == userId)
                .Select(ur => ur.RoleId)
                .Distinct()
                .ToListAsync();
        }

        /// <inheritdoc />
        public async Task<Dictionary<long, List<long>>> GetRoleIdsByUserIdsAsync(IEnumerable<long> userIds)
        {
            var idList = userIds.Distinct().ToList();
            if (idList.Count == 0)
            {
                return [];
            }

            var relations = await Db.Queryable<BusinessUserRole>()
                .Where(ur => !ur.IsDeleted && idList.Contains(ur.UserId))
                .ToListAsync();

            return relations
                .GroupBy(ur => ur.UserId)
                .ToDictionary(
                    g => g.Key,
                    g => g.Select(ur => ur.RoleId).Distinct().ToList());
        }

        /// <inheritdoc />
        public Task<List<long>> GetUserIdsByRoleIdAsync(long roleId)
        {
            return Db.Queryable<BusinessUserRole>()
                .Where(ur => !ur.IsDeleted && ur.RoleId == roleId)
                .Select(ur => ur.UserId)
                .Distinct()
                .ToListAsync();
        }

        /// <inheritdoc />
        public async Task ReplaceUserRolesAsync(long userId, IEnumerable<long> roleIds)
        {
            var targetRoleIds = roleIds.Where(id => id > 0).Distinct().ToHashSet();
            var operatorId = CurrentUser?.UserId;

            await _unitOfWork.ExecuteInDataCenterTransactionAsync(async () =>
            {
                var existing = await Db.Queryable<BusinessUserRole>()
                    .Where(ur => !ur.IsDeleted && ur.UserId == userId)
                    .ToListAsync();

                var existingRoleIds = existing.Select(ur => ur.RoleId).ToHashSet();
                var toRemoveIds = existing
                    .Where(ur => !targetRoleIds.Contains(ur.RoleId))
                    .Select(ur => ur.Id)
                    .ToList();

                var now = DateTime.Now;
                if (toRemoveIds.Count > 0)
                {
                    await Db.Updateable<BusinessUserRole>()
                        .SetColumns(ur => new BusinessUserRole
                        {
                            IsDeleted = true,
                            UpdateBy = operatorId,
                            UpdateTime = now
                        })
                        .Where(ur => toRemoveIds.Contains(ur.Id) && !ur.IsDeleted)
                        .ExecuteCommandAsync();
                }

                var toAdd = targetRoleIds
                    .Where(roleId => !existingRoleIds.Contains(roleId))
                    .Select(roleId => new BusinessUserRole
                    {
                        Id = SnowFlakeSingle.Instance.NextId(),
                        UserId = userId,
                        RoleId = roleId,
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
            return await Db.Updateable<BusinessUserRole>()
                .SetColumns(ur => new BusinessUserRole
                {
                    IsDeleted = true,
                    UpdateBy = operatorId,
                    UpdateTime = DateTime.Now
                })
                .Where(ur => !ur.IsDeleted && idList.Contains(ur.UserId))
                .ExecuteCommandAsync();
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
            return await Db.Updateable<BusinessUserRole>()
                .SetColumns(ur => new BusinessUserRole
                {
                    IsDeleted = true,
                    UpdateBy = operatorId,
                    UpdateTime = DateTime.Now
                })
                .Where(ur => !ur.IsDeleted && idList.Contains(ur.RoleId))
                .ExecuteCommandAsync();
        }
    }
}
