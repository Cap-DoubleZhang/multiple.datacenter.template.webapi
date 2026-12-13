using SqlSugar;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Core.UnitOfWork;
using multiple.datacenter.template.Domain.SystemEntities;

namespace multiple.datacenter.template.Repository.System
{
    /// <summary>
    /// 角色菜单关联仓储实现（自动路由到数据中心数据库）。
    /// </summary>
    public class SysRoleMenuRepository : BaseRepository<SysRoleMenu>, ISysRoleMenuRepository
    {
        /// <summary>
        /// 工作单元实例，用于在数据中心数据库上开启并管理事务。
        /// </summary>
        private readonly IUnitOfWork _unitOfWork;

        /// <summary>
        /// 初始化 <see cref="SysRoleMenuRepository"/> 实例。
        /// </summary>
        /// <param name="db">SqlSugar 客户端实例（基类会自动切换至数据中心库）。</param>
        /// <param name="unitOfWork">工作单元服务，用于保障批量替换关联时的事务原子性。</param>
        /// <param name="currentUser">当前请求操作人上下文，可选。</param>
        public SysRoleMenuRepository(
            ISqlSugarClient db,
            IUnitOfWork unitOfWork,
            ICurrentUser? currentUser = null)
            : base(db, currentUser)
        {
            _unitOfWork = unitOfWork;
        }

        /// <summary>
        /// 获取指定角色关联的全部未软删除菜单 ID（去重）。
        /// </summary>
        /// <param name="roleId">角色主键 ID。</param>
        /// <returns>该角色关联的菜单主键 ID 列表。</returns>
        public Task<List<long>> GetMenuIdsByRoleIdAsync(long roleId)
        {
            return Db.Queryable<SysRoleMenu>()
                .Where(rm => !rm.IsDeleted && rm.RoleId == roleId)
                .Select(rm => rm.MenuId)
                .Distinct()
                .ToListAsync();
        }

        /// <summary>
        /// 批量获取多个角色各自关联的未软删除菜单 ID 集合。
        /// </summary>
        /// <param name="roleIds">角色主键 ID 集合。</param>
        /// <returns>以角色 ID 为键、对应去重菜单 ID 列表为值的字典；若输入集合为空则返回空字典。</returns>
        public async Task<Dictionary<long, List<long>>> GetMenuIdsByRoleIdsAsync(IEnumerable<long> roleIds)
        {
            // 去重并短路空集合，避免执行无意义的 IN 查询
            var idList = roleIds.Distinct().ToList();
            if (idList.Count == 0)
            {
                return [];
            }

            // 一次性拉取目标角色的未删除关联记录，减少 N+1 数据库往返
            var relations = await Db.Queryable<SysRoleMenu>()
                .Where(rm => !rm.IsDeleted && idList.Contains(rm.RoleId))
                .ToListAsync();

            // 按角色 ID 分组并对菜单 ID 去重后构造映射字典
            return relations
                .GroupBy(rm => rm.RoleId)
                .ToDictionary(
                    g => g.Key,
                    g => g.Select(rm => rm.MenuId).Distinct().ToList());
        }

        /// <summary>
        /// 全量替换指定角色的菜单关联（在数据中心库事务内执行差异更新，保留交集记录并仅处理增删差集）。
        /// </summary>
        /// <param name="roleId">目标角色主键 ID。</param>
        /// <param name="menuIds">目标菜单主键 ID 集合（自动过滤非正数并去重）。</param>
        /// <returns>表示异步替换操作的任务。</returns>
        public async Task ReplaceRoleMenusAsync(long roleId, IEnumerable<long> menuIds)
        {
            // 清洗目标菜单集合：过滤无效 ID 并去重
            var targetMenuIds = menuIds.Where(id => id > 0).Distinct().ToHashSet();
            var operatorId = CurrentUser?.UserId;

            // 在数据中心库事务内执行差异同步，确保删旧与插新的原子性
            await _unitOfWork.ExecuteInDataCenterTransactionAsync(async () =>
            {
                // 1. 查询当前角色已存在的未删除菜单关联
                var existing = await Db.Queryable<SysRoleMenu>()
                    .Where(rm => !rm.IsDeleted && rm.RoleId == roleId)
                    .ToListAsync();

                // 2. 计算需要移除的旧关联记录主键（存在于库中但不在目标集合内）
                var existingMenuIds = existing.Select(rm => rm.MenuId).ToHashSet();
                var toRemoveIds = existing
                    .Where(rm => !targetMenuIds.Contains(rm.MenuId))
                    .Select(rm => rm.Id)
                    .ToList();

                // 3. 批量软删除不再保留的关联记录
                var now = DateTime.Now;
                if (toRemoveIds.Count > 0)
                {
                    await Db.Updateable<SysRoleMenu>()
                        .SetColumns(rm => new SysRoleMenu
                        {
                            IsDeleted = true,
                            UpdateBy = operatorId,
                            UpdateTime = now
                        })
                        .Where(rm => toRemoveIds.Contains(rm.Id) && !rm.IsDeleted)
                        .ExecuteCommandAsync();
                }

                // 4. 计算并批量插入新增的菜单关联（存在于目标集合但尚未入库）
                var toAdd = targetMenuIds
                    .Where(menuId => !existingMenuIds.Contains(menuId))
                    .Select(menuId => new SysRoleMenu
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

        /// <summary>
        /// 按角色 ID 集合批量软删除对应的角色菜单关联记录。
        /// </summary>
        /// <param name="roleIds">角色主键 ID 集合。</param>
        /// <returns>实际受影响的记录条数；若集合为空则直接返回 0。</returns>
        public async Task<int> SoftDeleteByRoleIdsAsync(IEnumerable<long> roleIds)
        {
            // 去重并短路空集合，避免无效更新
            var idList = roleIds.Distinct().ToList();
            if (idList.Count == 0)
            {
                return 0;
            }

            // 批量标记软删除并写入当前操作人及更新时间
            var operatorId = CurrentUser?.UserId;
            return await Db.Updateable<SysRoleMenu>()
                .SetColumns(rm => new SysRoleMenu
                {
                    IsDeleted = true,
                    UpdateBy = operatorId,
                    UpdateTime = DateTime.Now
                })
                .Where(rm => !rm.IsDeleted && idList.Contains(rm.RoleId))
                .ExecuteCommandAsync();
        }

        /// <summary>
        /// 按菜单 ID 集合批量软删除对应的角色菜单关联记录。
        /// </summary>
        /// <param name="menuIds">菜单主键 ID 集合。</param>
        /// <returns>实际受影响的记录条数；若集合为空则直接返回 0。</returns>
        public async Task<int> SoftDeleteByMenuIdsAsync(IEnumerable<long> menuIds)
        {
            // 去重并短路空集合，避免无效更新
            var idList = menuIds.Distinct().ToList();
            if (idList.Count == 0)
            {
                return 0;
            }

            // 批量标记软删除并写入当前操作人及更新时间
            var operatorId = CurrentUser?.UserId;
            return await Db.Updateable<SysRoleMenu>()
                .SetColumns(rm => new SysRoleMenu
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
