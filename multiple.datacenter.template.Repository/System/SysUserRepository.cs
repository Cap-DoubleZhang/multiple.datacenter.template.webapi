using SqlSugar;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Domain.SystemEntities;

namespace multiple.datacenter.template.Repository.System
{
    /// <summary>
    /// 系统用户仓储实现（自动路由到数据中心数据库）。
    /// </summary>
    public class SysUserRepository : BaseRepository<SysUser>, ISysUserRepository
    {
        /// <summary>
        /// 初始化 <see cref="SysUserRepository"/> 实例。
        /// </summary>
        /// <param name="db">SqlSugar 客户端实例（基类会自动切换至数据中心库）。</param>
        /// <param name="currentUser">当前请求操作人上下文，可选。</param>
        public SysUserRepository(ISqlSugarClient db, ICurrentUser? currentUser = null) : base(db, currentUser)
        {
        }

        /// <summary>
        /// 按登录名查询未软删除的用户记录。
        /// </summary>
        /// <param name="userLoginName">用户登录名（自动裁剪首尾空白字符）。</param>
        /// <returns>匹配的用户实体；若不存在则返回 <c>null</c>。</returns>
        public Task<SysUser?> GetByLoginNameAsync(string userLoginName)
        {
            // 去除首尾空白后精确匹配登录名
            var normalized = userLoginName.Trim();
            return GetFirstAsync(u => u.UserLoginName == normalized);
        }

        /// <summary>
        /// 判断登录名是否已被占用（可排除指定用户 ID，用于编辑更新时的唯一性校验）。
        /// </summary>
        /// <param name="userLoginName">待检查的用户登录名。</param>
        /// <param name="excludeId">需要排除的用户主键 ID；为 <c>null</c> 时不排除任何记录。</param>
        /// <returns>登录名已存在返回 <c>true</c>，否则返回 <c>false</c>。</returns>
        public Task<bool> ExistsLoginNameAsync(string userLoginName, long? excludeId = null)
        {
            var normalized = userLoginName.Trim();
            // 根据是否存在排除主键构造对应的唯一性查询条件
            return excludeId.HasValue
                ? AnyAsync(u => u.UserLoginName == normalized && u.Id != excludeId.Value)
                : AnyAsync(u => u.UserLoginName == normalized);
        }

        /// <summary>
        /// 按主键集合查询未软删除的用户列表（按创建时间倒序排列）。
        /// </summary>
        /// <param name="userIds">用户主键 ID 集合。</param>
        /// <returns>匹配的用户实体列表；若输入集合为空则返回空列表。</returns>
        public Task<List<SysUser>> GetByIdsAsync(IEnumerable<long> userIds)
        {
            // 去重并短路空集合，避免执行无效的 IN 查询
            var idList = userIds.Distinct().ToList();
            if (idList.Count == 0)
            {
                return Task.FromResult(new List<SysUser>());
            }

            // 仅查询未删除的目标用户，并按创建时间倒序返回
            return Db.Queryable<SysUser>()
                .Where(u => !u.IsDeleted && idList.Contains(u.Id))
                .OrderByDescending(u => u.CreateTime)
                .ToListAsync();
        }

        /// <summary>
        /// 更新用户登录统计信息（累计登录次数、最近登录时间、最近登录 IP）。
        /// </summary>
        /// <param name="id">用户主键 ID。</param>
        /// <param name="loginTimes">更新后的累计登录次数。</param>
        /// <param name="lastLoginTime">本次登录时间（同时写入修改时间）。</param>
        /// <param name="lastLoginIp">本次登录的客户端 IP 地址，可选。</param>
        /// <returns>受影响行数大于 0 返回 <c>true</c>，否则返回 <c>false</c>。</returns>
        public async Task<bool> UpdateLoginInfoAsync(
            long id,
            int loginTimes,
            DateTime lastLoginTime,
            string? lastLoginIp)
        {
            // 仅局部更新登录统计相关列，避免覆盖密码、权限或状态等敏感字段
            var rows = await Db.Updateable<SysUser>()
                .SetColumns(u => new SysUser
                {
                    LoginTimes = loginTimes,
                    LastLoginTime = lastLoginTime,
                    LastLoginIP = lastLoginIp,
                    UpdateTime = lastLoginTime
                })
                .Where(u => u.Id == id && !u.IsDeleted)
                .ExecuteCommandAsync();

            return rows > 0;
        }

        /// <summary>
        /// 原子递增单个用户的令牌版本号（数据库端自增），使历史访问令牌立即失效。
        /// </summary>
        /// <param name="id">用户主键 ID。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>更新成功返回 <c>true</c>，否则返回 <c>false</c>。</returns>
        public async Task<bool> IncrementTokenVersionAsync(long id, CancellationToken cancellationToken = default)
        {
            var now = DateTime.Now;
            var operatorId = CurrentUser?.UserId;

            // 通过表达式在数据库侧执行 TokenVersion = TokenVersion + 1，避免并发读改写丢失递增
            var rows = await Db.Updateable<SysUser>()
                .SetColumns(u => new SysUser
                {
                    TokenVersion = u.TokenVersion + 1,
                    UpdateBy = operatorId,
                    UpdateTime = now
                })
                .Where(u => u.Id == id && !u.IsDeleted)
                .ExecuteCommandAsync(cancellationToken);

            return rows > 0;
        }

        /// <summary>
        /// 批量原子递增多个用户的令牌版本号（常用于角色权限变更或批量禁用用户场景）。
        /// </summary>
        /// <param name="ids">目标用户主键 ID 集合。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>实际受影响的用户条数；若集合为空则直接返回 0。</returns>
        public async Task<int> IncrementTokenVersionBatchAsync(
            IEnumerable<long> ids,
            CancellationToken cancellationToken = default)
        {
            // 去重并短路空集合，避免执行无效的批量更新
            var idList = ids.Distinct().ToList();
            if (idList.Count == 0)
            {
                return 0;
            }

            // 批量在数据库侧递增令牌版本号并记录操作人与操作时间
            var now = DateTime.Now;
            var operatorId = CurrentUser?.UserId;
            return await Db.Updateable<SysUser>()
                .SetColumns(u => new SysUser
                {
                    TokenVersion = u.TokenVersion + 1,
                    UpdateBy = operatorId,
                    UpdateTime = now
                })
                .Where(u => idList.Contains(u.Id) && !u.IsDeleted)
                .ExecuteCommandAsync(cancellationToken);
        }

        /// <summary>
        /// 原子更新用户密码哈希并同步递增令牌版本号，确保密码修改后旧令牌即刻失效。
        /// </summary>
        /// <param name="id">用户主键 ID。</param>
        /// <param name="passwordHash">新密码的哈希密文。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>更新成功返回 <c>true</c>，否则返回 <c>false</c>。</returns>
        public async Task<bool> UpdatePasswordAndBumpTokenVersionAsync(
            long id,
            string passwordHash,
            CancellationToken cancellationToken = default)
        {
            var now = DateTime.Now;
            var operatorId = CurrentUser?.UserId;

            // 在同一条 UPDATE 语句中完成改密与版本递增，保障安全状态切换的原子性
            var rows = await Db.Updateable<SysUser>()
                .SetColumns(u => new SysUser
                {
                    UserPassword = passwordHash,
                    TokenVersion = u.TokenVersion + 1,
                    UpdateBy = operatorId,
                    UpdateTime = now
                })
                .Where(u => u.Id == id && !u.IsDeleted)
                .ExecuteCommandAsync(cancellationToken);

            return rows > 0;
        }
    }
}
