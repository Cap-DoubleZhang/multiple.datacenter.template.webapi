using SqlSugar;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Core.UnitOfWork;
using multiple.datacenter.template.Domain.SystemEntities;

namespace multiple.datacenter.template.Repository.System
{
    /// <summary>
    /// 用户角色关联仓储实现（自动路由到数据中心数据库）。
    /// </summary>
    public class SysUserRoleRepository : BaseRepository<SysUserRole>, ISysUserRoleRepository
    {
        /// <summary>
        /// 工作单元实例，用于在数据中心数据库上开启并管理事务。
        /// </summary>
        private readonly IUnitOfWork _unitOfWork;

        /// <summary>
        /// 初始化 <see cref="SysUserRoleRepository"/> 实例。
        /// </summary>
        /// <param name="db">SqlSugar 客户端实例（基类会自动切换至数据中心库）。</param>
        /// <param name="unitOfWork">工作单元服务，用于保障批量替换关联时的事务原子性。</param>
        /// <param name="currentUser">当前请求操作人上下文，可选。</param>
        public SysUserRoleRepository(
            ISqlSugarClient db,
            IUnitOfWork unitOfWork,
            ICurrentUser? currentUser = null)
            : base(db, currentUser)
        {
            _unitOfWork = unitOfWork;
        }

        /// <summary>
        /// 获取指定用户关联的全部未软删除角色 ID（去重）。
        /// </summary>
        /// <param name="userId">用户主键 ID。</param>
        /// <returns>该用户拥有的角色主键 ID 列表。</returns>
        public Task<List<long>> GetRoleIdsByUserIdAsync(long userId)
        {
            return Db.Queryable<SysUserRole>()
                .Where(ur => !ur.IsDeleted && ur.UserId == userId)
                .Select(ur => ur.RoleId)
                .Distinct()
                .ToListAsync();
        }

        /// <summary>
        /// 批量获取多个用户各自关联的未软删除角色 ID 集合。
        /// </summary>
        /// <param name="userIds">用户主键 ID 集合。</param>
        /// <returns>以用户 ID 为键、对应去重角色 ID 列表为值的字典；若输入集合为空则返回空字典。</returns>
        public async Task<Dictionary<long, List<long>>> GetRoleIdsByUserIdsAsync(IEnumerable<long> userIds)
        {
            // 去重并短路空集合，避免执行无意义的 IN 查询
            var idList = userIds.Distinct().ToList();
            if (idList.Count == 0)
            {
                return [];
            }

            // 一次性拉取所有目标用户的未删除关联记录，避免 N+1 查询
            var relations = await Db.Queryable<SysUserRole>()
                .Where(ur => !ur.IsDeleted && idList.Contains(ur.UserId))
                .ToListAsync();

            // 按用户 ID 分组并对角色 ID 去重后构造映射字典
            return relations
                .GroupBy(ur => ur.UserId)
                .ToDictionary(
                    g => g.Key,
                    g => g.Select(ur => ur.RoleId).Distinct().ToList());
        }

        /// <summary>
        /// 获取指定角色关联的全部未软删除用户 ID（去重，常用于角色权限变更后刷新关联用户会话或缓存）。
        /// </summary>
        /// <param name="roleId">角色主键 ID。</param>
        /// <returns>拥有该角色的用户主键 ID 列表。</returns>
        public Task<List<long>> GetUserIdsByRoleIdAsync(long roleId)
        {
            return Db.Queryable<SysUserRole>()
                .Where(ur => !ur.IsDeleted && ur.RoleId == roleId)
                .Select(ur => ur.UserId)
                .Distinct()
                .ToListAsync();
        }

        /// <summary>
        /// 全量替换指定用户的角色关联（在数据中心库事务内执行差异更新，保留交集并仅处理增删差集）。
        /// </summary>
        /// <param name="userId">目标用户主键 ID。</param>
        /// <param name="roleIds">目标角色主键 ID 集合（自动过滤非正数并去重）。</param>
        /// <returns>表示异步替换操作的任务。</returns>
        public async Task ReplaceUserRolesAsync(long userId, IEnumerable<long> roleIds)
        {
            // 清洗目标角色集合：过滤无效 ID 并去重
            var targetRoleIds = roleIds.Where(id => id > 0).Distinct().ToHashSet();
            var operatorId = CurrentUser?.UserId;

            // 在数据中心库事务内执行差异同步，确保删旧与插新的原子性
            await _unitOfWork.ExecuteInDataCenterTransactionAsync(async () =>
            {
                // 1. 查询当前用户已存在的未删除角色关联
                var existing = await Db.Queryable<SysUserRole>()
                    .Where(ur => !ur.IsDeleted && ur.UserId == userId)
                    .ToListAsync();

                // 2. 计算需要移除的旧关联记录主键（库中存在但目标集合已不包含）
                var existingRoleIds = existing.Select(ur => ur.RoleId).ToHashSet();
                var toRemoveIds = existing
                    .Where(ur => !targetRoleIds.Contains(ur.RoleId))
                    .Select(ur => ur.Id)
                    .ToList();

                // 3. 批量软删除不再保留的角色关联
                var now = DateTime.Now;
                if (toRemoveIds.Count > 0)
                {
                    await Db.Updateable<SysUserRole>()
                        .SetColumns(ur => new SysUserRole
                        {
                            IsDeleted = true,
                            UpdateBy = operatorId,
                            UpdateTime = now
                        })
                        .Where(ur => toRemoveIds.Contains(ur.Id) && !ur.IsDeleted)
                        .ExecuteCommandAsync();
                }

                // 4. 计算并批量插入新增的用户角色关联（目标集合包含但库中尚未存在）
                var toAdd = targetRoleIds
                    .Where(roleId => !existingRoleIds.Contains(roleId))
                    .Select(roleId => new SysUserRole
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

        /// <summary>
        /// 按用户 ID 集合批量软删除对应的用户角色关联记录。
        /// </summary>
        /// <param name="userIds">用户主键 ID 集合。</param>
        /// <returns>实际受影响的记录条数；若集合为空则直接返回 0。</returns>
        public async Task<int> SoftDeleteByUserIdsAsync(IEnumerable<long> userIds)
        {
            // 去重并短路空集合，避免执行无效更新
            var idList = userIds.Distinct().ToList();
            if (idList.Count == 0)
            {
                return 0;
            }

            // 批量标记软删除并写入修改人及修改时间
            var operatorId = CurrentUser?.UserId;
            return await Db.Updateable<SysUserRole>()
                .SetColumns(ur => new SysUserRole
                {
                    IsDeleted = true,
                    UpdateBy = operatorId,
                    UpdateTime = DateTime.Now
                })
                .Where(ur => !ur.IsDeleted && idList.Contains(ur.UserId))
                .ExecuteCommandAsync();
        }

        /// <summary>
        /// 按角色 ID 集合批量软删除对应的用户角色关联记录。
        /// </summary>
        /// <param name="roleIds">角色主键 ID 集合。</param>
        /// <returns>实际受影响的记录条数；若集合为空则直接返回 0。</returns>
        public async Task<int> SoftDeleteByRoleIdsAsync(IEnumerable<long> roleIds)
        {
            // 去重并短路空集合，避免执行无效更新
            var idList = roleIds.Distinct().ToList();
            if (idList.Count == 0)
            {
                return 0;
            }

            // 批量标记软删除并写入修改人及修改时间
            var operatorId = CurrentUser?.UserId;
            return await Db.Updateable<SysUserRole>()
                .SetColumns(ur => new SysUserRole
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
