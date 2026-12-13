using SqlSugar;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Core.UnitOfWork;
using multiple.datacenter.template.Domain.SystemEntities;

namespace multiple.datacenter.template.Repository.System
{
    /// <summary>
    /// 用户菜单直接关联仓储实现（自动路由到数据中心数据库）。
    /// </summary>
    public class SysUserMenuRepository : BaseRepository<SysUserMenu>, ISysUserMenuRepository
    {
        /// <summary>
        /// 工作单元实例，用于在数据中心数据库上开启并管理事务。
        /// </summary>
        private readonly IUnitOfWork _unitOfWork;

        /// <summary>
        /// 初始化 <see cref="SysUserMenuRepository"/> 实例。
        /// </summary>
        /// <param name="db">SqlSugar 客户端实例（基类会自动切换至数据中心库）。</param>
        /// <param name="unitOfWork">工作单元服务，用于保障批量替换关联时的事务原子性。</param>
        /// <param name="currentUser">当前请求操作人上下文，可选。</param>
        public SysUserMenuRepository(
            ISqlSugarClient db,
            IUnitOfWork unitOfWork,
            ICurrentUser? currentUser = null)
            : base(db, currentUser)
        {
            _unitOfWork = unitOfWork;
        }

        /// <summary>
        /// 获取指定用户直接关联的全部未软删除菜单 ID（去重）。
        /// </summary>
        /// <param name="userId">用户主键 ID。</param>
        /// <returns>该用户直接授权的菜单主键 ID 列表。</returns>
        public Task<List<long>> GetMenuIdsByUserIdAsync(long userId)
        {
            return Db.Queryable<SysUserMenu>()
                .Where(um => !um.IsDeleted && um.UserId == userId)
                .Select(um => um.MenuId)
                .Distinct()
                .ToListAsync();
        }

        /// <summary>
        /// 批量获取多个用户各自直接关联的未软删除菜单 ID 集合。
        /// </summary>
        /// <param name="userIds">用户主键 ID 集合。</param>
        /// <returns>以用户 ID 为键、对应去重菜单 ID 列表为值的字典；若输入集合为空则返回空字典。</returns>
        public async Task<Dictionary<long, List<long>>> GetMenuIdsByUserIdsAsync(IEnumerable<long> userIds)
        {
            // 去重并短路空集合，避免执行无意义的 IN 查询
            var idList = userIds.Distinct().ToList();
            if (idList.Count == 0)
            {
                return [];
            }

            // 一次性查询所有目标用户的未删除关联记录，避免逐用户查询造成 N+1 问题
            var relations = await Db.Queryable<SysUserMenu>()
                .Where(um => !um.IsDeleted && idList.Contains(um.UserId))
                .ToListAsync();

            // 按用户 ID 分组并对菜单 ID 去重后返回字典映射
            return relations
                .GroupBy(um => um.UserId)
                .ToDictionary(
                    g => g.Key,
                    g => g.Select(um => um.MenuId).Distinct().ToList());
        }

        /// <summary>
        /// 全量替换指定用户的直接菜单关联（在数据中心库事务内执行差异更新，仅软删除已取消项并插入新增项）。
        /// </summary>
        /// <param name="userId">目标用户主键 ID。</param>
        /// <param name="menuIds">目标菜单主键 ID 集合（自动过滤非正数并去重）。</param>
        /// <returns>表示异步替换操作的任务。</returns>
        public async Task ReplaceUserMenusAsync(long userId, IEnumerable<long> menuIds)
        {
            // 清洗目标菜单集合：剔除无效 ID 并去重
            var targetMenuIds = menuIds.Where(id => id > 0).Distinct().ToHashSet();
            var operatorId = CurrentUser?.UserId;

            // 在数据中心库事务内完成差异更新，保证删旧与增新的一致性
            await _unitOfWork.ExecuteInDataCenterTransactionAsync(async () =>
            {
                // 1. 查询当前用户已存在的未删除直授菜单关联
                var existing = await Db.Queryable<SysUserMenu>()
                    .Where(um => !um.IsDeleted && um.UserId == userId)
                    .ToListAsync();

                // 2. 计算需要移除的关联记录主键（库中存在但目标集合已不包含）
                var existingMenuIds = existing.Select(um => um.MenuId).ToHashSet();
                var toRemoveIds = existing
                    .Where(um => !targetMenuIds.Contains(um.MenuId))
                    .Select(um => um.Id)
                    .ToList();

                // 3. 批量软删除被取消授权的旧关联记录
                var now = DateTime.Now;
                if (toRemoveIds.Count > 0)
                {
                    await Db.Updateable<SysUserMenu>()
                        .SetColumns(um => new SysUserMenu
                        {
                            IsDeleted = true,
                            UpdateBy = operatorId,
                            UpdateTime = now
                        })
                        .Where(um => toRemoveIds.Contains(um.Id) && !um.IsDeleted)
                        .ExecuteCommandAsync();
                }

                // 4. 计算并批量插入新增的直授菜单关联（目标集合包含但库中尚未存在）
                var toAdd = targetMenuIds
                    .Where(menuId => !existingMenuIds.Contains(menuId))
                    .Select(menuId => new SysUserMenu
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

        /// <summary>
        /// 按用户 ID 集合批量软删除对应的用户菜单关联记录。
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

            // 批量软删除并记录修改人及修改时间
            var operatorId = CurrentUser?.UserId;
            return await Db.Updateable<SysUserMenu>()
                .SetColumns(um => new SysUserMenu
                {
                    IsDeleted = true,
                    UpdateBy = operatorId,
                    UpdateTime = DateTime.Now
                })
                .Where(um => !um.IsDeleted && idList.Contains(um.UserId))
                .ExecuteCommandAsync();
        }

        /// <summary>
        /// 按菜单 ID 集合批量软删除对应的用户菜单关联记录。
        /// </summary>
        /// <param name="menuIds">菜单主键 ID 集合。</param>
        /// <returns>实际受影响的记录条数；若集合为空则直接返回 0。</returns>
        public async Task<int> SoftDeleteByMenuIdsAsync(IEnumerable<long> menuIds)
        {
            // 去重并短路空集合，避免执行无效更新
            var idList = menuIds.Distinct().ToList();
            if (idList.Count == 0)
            {
                return 0;
            }

            // 批量软删除并记录修改人及修改时间
            var operatorId = CurrentUser?.UserId;
            return await Db.Updateable<SysUserMenu>()
                .SetColumns(um => new SysUserMenu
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
