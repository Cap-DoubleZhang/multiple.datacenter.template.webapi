using SqlSugar;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Domain.SystemEntities;

namespace multiple.datacenter.template.Repository.System
{
    /// <summary>
    /// 业务用户仓储实现（自动路由到数据中心数据库）。
    /// </summary>
    public class BusinessUserRepository : BaseRepository<BusinessUser>, IBusinessUserRepository
    {
        /// <summary>
        /// 初始化 <see cref="BusinessUserRepository"/> 实例。
        /// </summary>
        /// <param name="db">SqlSugar 客户端实例（基类会自动切换至数据中心库）。</param>
        /// <param name="currentUser">当前请求操作人上下文，可选。</param>
        public BusinessUserRepository(ISqlSugarClient db, ICurrentUser? currentUser = null)
            : base(db, currentUser)
        {
        }

        /// <summary>
        /// 按登录名查询未软删除的业务用户记录。
        /// </summary>
        /// <param name="userLoginName">用户登录名（自动裁剪首尾空白字符）。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>匹配的用户实体；若不存在则返回 <c>null</c>。</returns>
        public Task<BusinessUser?> GetByLoginNameAsync(
            string userLoginName,
            CancellationToken cancellationToken = default)
        {
            var normalized = userLoginName.Trim();
            return GetFirstAsync(u => u.UserLoginName == normalized, cancellationToken);
        }

        /// <summary>
        /// 判断登录名是否已被占用（可排除指定用户 ID，用于编辑更新时的唯一性校验）。
        /// </summary>
        /// <param name="userLoginName">待检查的用户登录名。</param>
        /// <param name="excludeId">需要排除的用户主键 ID；为 <c>null</c> 时不排除任何记录。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>登录名已存在返回 <c>true</c>，否则返回 <c>false</c>。</returns>
        public Task<bool> ExistsLoginNameAsync(
            string userLoginName,
            long? excludeId = null,
            CancellationToken cancellationToken = default)
        {
            var normalized = userLoginName.Trim();
            return excludeId.HasValue
                ? AnyAsync(u => u.UserLoginName == normalized && u.Id != excludeId.Value, cancellationToken)
                : AnyAsync(u => u.UserLoginName == normalized, cancellationToken);
        }

        /// <summary>
        /// 局部更新单个业务用户的启用/禁用状态并记录修改人与修改时间。
        /// </summary>
        /// <param name="id">用户主键 ID。</param>
        /// <param name="isEnabled">目标启用状态（<c>true</c>-启用，<c>false</c>-禁用）。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>受影响行数大于 0 返回 <c>true</c>，否则返回 <c>false</c>。</returns>
        public async Task<bool> UpdateEnabledStatusAsync(
            long id,
            bool isEnabled,
            CancellationToken cancellationToken = default)
        {
            var now = DateTime.Now;
            var operatorId = CurrentUser?.UserId;

            // 仅局部更新启用状态、审计字段；禁用时递增 TokenVersion 立即令旧令牌失效
            var rows = await Db.Updateable<BusinessUser>()
                .SetColumns(u => new BusinessUser
                {
                    IsEnabled = isEnabled,
                    TokenVersion = isEnabled ? u.TokenVersion : (u.TokenVersion <= 0 ? 2 : u.TokenVersion + 1),
                    UpdateBy = operatorId,
                    UpdateTime = now
                })
                .Where(u => u.Id == id && !u.IsDeleted)
                .ExecuteCommandAsync(cancellationToken);

            return rows > 0;
        }

        /// <summary>
        /// 批量局部更新多个业务用户的启用/禁用状态并记录修改人与修改时间。
        /// </summary>
        /// <param name="ids">目标用户主键 ID 集合。</param>
        /// <param name="isEnabled">目标启用状态（<c>true</c>-启用，<c>false</c>-禁用）。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>实际受影响的记录条数；若集合为空则直接返回 0。</returns>
        public async Task<int> UpdateEnabledStatusBatchAsync(
            IEnumerable<long> ids,
            bool isEnabled,
            CancellationToken cancellationToken = default)
        {
            var idList = ids.Distinct().ToList();
            if (idList.Count == 0)
            {
                return 0;
            }

            var now = DateTime.Now;
            var operatorId = CurrentUser?.UserId;

            return await Db.Updateable<BusinessUser>()
                .SetColumns(u => new BusinessUser
                {
                    IsEnabled = isEnabled,
                    TokenVersion = isEnabled ? u.TokenVersion : (u.TokenVersion <= 0 ? 2 : u.TokenVersion + 1),
                    UpdateBy = operatorId,
                    UpdateTime = now
                })
                .Where(u => idList.Contains(u.Id) && !u.IsDeleted)
                .ExecuteCommandAsync(cancellationToken);
        }

        /// <summary>
        /// 按主键集合批量查询未软删除的业务用户列表（按创建时间倒序排列）。
        /// </summary>
        /// <param name="ids">业务用户主键 ID 集合。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>匹配的业务用户实体列表；输入为空时返回空列表。</returns>
        public Task<List<BusinessUser>> GetByIdsAsync(
            IEnumerable<long> ids,
            CancellationToken cancellationToken = default)
        {
            var idList = ids.Distinct().ToList();
            if (idList.Count == 0)
            {
                return Task.FromResult(new List<BusinessUser>());
            }

            return Db.Queryable<BusinessUser>()
                .Where(u => !u.IsDeleted && idList.Contains(u.Id))
                .OrderByDescending(u => u.CreateTime)
                .ToListAsync(cancellationToken);
        }

        /// <inheritdoc />
        public async Task<bool> IncrementTokenVersionAsync(long id, CancellationToken cancellationToken = default)
        {
            var now = DateTime.Now;
            var operatorId = CurrentUser?.UserId;

            var rows = await Db.Updateable<BusinessUser>()
                .SetColumns(u => new BusinessUser
                {
                    TokenVersion = u.TokenVersion <= 0 ? 2 : u.TokenVersion + 1,
                    UpdateBy = operatorId,
                    UpdateTime = now
                })
                .Where(u => u.Id == id && !u.IsDeleted)
                .ExecuteCommandAsync(cancellationToken);

            return rows > 0;
        }

        /// <inheritdoc />
        public async Task<bool> UpdateLoginInfoAsync(
            long id,
            string? clientIp,
            CancellationToken cancellationToken = default)
        {
            var now = DateTime.Now;

            var rows = await Db.Updateable<BusinessUser>()
                .SetColumns(u => new BusinessUser
                {
                    LoginTimes = u.LoginTimes + 1,
                    LastLoginTime = now,
                    LastLoginIP = clientIp,
                    UpdateTime = now
                })
                .Where(u => u.Id == id && !u.IsDeleted)
                .ExecuteCommandAsync(cancellationToken);

            return rows > 0;
        }
    }
}
