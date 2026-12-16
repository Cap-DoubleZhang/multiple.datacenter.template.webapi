using Mapster;
using SqlSugar;
using System.Linq.Expressions;
using System.Security.Claims;
using System.Security.Cryptography;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Core;
using multiple.datacenter.template.Core.UnitOfWork;
using multiple.datacenter.template.Domain.SystemEntities;
using multiple.datacenter.template.Dto;
using multiple.datacenter.template.Dto.System;
using multiple.datacenter.template.IService.System;
using multiple.datacenter.template.Repository.System;

namespace multiple.datacenter.template.Service.System
{
    /// <summary>
    /// 系统用户服务实现（操作数据中心库中的 Sys_User 及用户-角色、用户-菜单、刷新令牌表）。
    /// 常规 CRUD 流程复用 <see cref="BaseService{TEntity, SearchTEntityDto, ResultTEntityDto, SaveTEntityDto}"/>，
    /// 本类扩展登录鉴权、刷新令牌轮换、退出登录、修改/重置密码、用户角色分配、用户直接菜单分配与合并权限计算逻辑。
    /// </summary>
    public class SysUserService
        : BaseService<SysUser, SysUserSearchDto, SysUserResultDto, SysUserSaveDto>,
          ISysUserService
    {
        /// <summary>
        /// 按钮类型的菜单类型编码（1-目录，2-菜单，3-按钮）。
        /// </summary>
        private const int ButtonMenuType = 3;

        /// <summary>
        /// 系统用户仓储实例。
        /// </summary>
        private readonly ISysUserRepository _sysUserRepository;

        /// <summary>
        /// 系统角色仓储实例。
        /// </summary>
        private readonly ISysRoleRepository _sysRoleRepository;

        /// <summary>
        /// 系统菜单仓储实例。
        /// </summary>
        private readonly ISysMenuRepository _sysMenuRepository;

        /// <summary>
        /// 用户与角色关联仓储实例。
        /// </summary>
        private readonly ISysUserRoleRepository _sysUserRoleRepository;

        /// <summary>
        /// 角色与菜单关联仓储实例。
        /// </summary>
        private readonly ISysRoleMenuRepository _sysRoleMenuRepository;

        /// <summary>
        /// 用户与直接菜单关联仓储实例。
        /// </summary>
        private readonly ISysUserMenuRepository _sysUserMenuRepository;

        /// <summary>
        /// 用户刷新令牌仓储实例。
        /// </summary>
        private readonly ISysRefreshTokenRepository _sysRefreshTokenRepository;

        /// <summary>
        /// JWT 访问令牌与刷新令牌签发及哈希计算服务。
        /// </summary>
        private readonly IJwtTokenService _jwtTokenService;

        /// <summary>
        /// 工作单元实例，用于控制数据中心库多表操作的事务边界。
        /// </summary>
        private readonly IUnitOfWork _unitOfWork;

        /// <summary>
        /// 用户安全快照缓存服务，用于在用户状态、凭证或授权变更后及时失效缓存。
        /// </summary>
        private readonly IUserSecurityService _userSecurityService;

        /// <summary>
        /// 运行时账套连接提供器，用于在刷新令牌时校验绑定账套是否仍可用。
        /// </summary>
        private readonly ITenantConnectionProvider? _tenantConnectionProvider;

        /// <summary>
        /// 初始化系统用户服务实例。
        /// </summary>
        /// <param name="sysUserRepository">系统用户仓储</param>
        /// <param name="sysRoleRepository">系统角色仓储</param>
        /// <param name="sysMenuRepository">系统菜单仓储</param>
        /// <param name="sysUserRoleRepository">用户-角色关联仓储</param>
        /// <param name="sysRoleMenuRepository">角色-菜单关联仓储</param>
        /// <param name="sysUserMenuRepository">用户-菜单关联仓储</param>
        /// <param name="sysRefreshTokenRepository">刷新令牌仓储</param>
        /// <param name="jwtTokenService">JWT 令牌签发服务</param>
        /// <param name="unitOfWork">工作单元</param>
        /// <param name="userSecurityService">用户安全快照缓存服务</param>
        /// <param name="tenantConnectionProvider">运行时账套连接提供器（可选）</param>
        public SysUserService(
            ISysUserRepository sysUserRepository,
            ISysRoleRepository sysRoleRepository,
            ISysMenuRepository sysMenuRepository,
            ISysUserRoleRepository sysUserRoleRepository,
            ISysRoleMenuRepository sysRoleMenuRepository,
            ISysUserMenuRepository sysUserMenuRepository,
            ISysRefreshTokenRepository sysRefreshTokenRepository,
            IJwtTokenService jwtTokenService,
            IUnitOfWork unitOfWork,
            IUserSecurityService userSecurityService,
            ITenantConnectionProvider? tenantConnectionProvider = null)
            : base(sysUserRepository)
        {
            _sysUserRepository = sysUserRepository;
            _sysRoleRepository = sysRoleRepository;
            _sysMenuRepository = sysMenuRepository;
            _sysUserRoleRepository = sysUserRoleRepository;
            _sysRoleMenuRepository = sysRoleMenuRepository;
            _sysUserMenuRepository = sysUserMenuRepository;
            _sysRefreshTokenRepository = sysRefreshTokenRepository;
            _jwtTokenService = jwtTokenService;
            _unitOfWork = unitOfWork;
            _userSecurityService = userSecurityService;
            _tenantConnectionProvider = tenantConnectionProvider;
        }

        /// <summary>
        /// 异步查询全部未软删除用户，并批量补全角色与直连菜单关联信息。
        /// </summary>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>包含角色与直连菜单信息的用户 DTO 列表</returns>
        public override async Task<List<SysUserResultDto>> QueryListAsync(CancellationToken cancellationToken = default)
        {
            var list = await base.QueryListAsync(cancellationToken);
            await EnrichUserDtosAsync(list);
            return list;
        }

        /// <summary>
        /// 异步分页查询用户列表，并为当前页用户批量补全角色与直连菜单信息。
        /// </summary>
        /// <param name="search">用户查询条件 DTO</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>包含关联信息的分页结果 DTO</returns>
        public override async Task<PagedResultDto<SysUserResultDto>> QueryPageAsync(
            SysUserSearchDto search,
            CancellationToken cancellationToken = default)
        {
            var page = await base.QueryPageAsync(search, cancellationToken);
            await EnrichUserDtosAsync(page.Items);
            return page;
        }

        /// <summary>
        /// 根据主键 ID 异步查询单个用户详情，并补全其角色与直连菜单信息。
        /// </summary>
        /// <param name="id">用户主键 ID</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>存在时返回用户详情 DTO，不存在时返回 <c>null</c></returns>
        public override async Task<SysUserResultDto?> GetByIdAsync(
            long id,
            CancellationToken cancellationToken = default)
        {
            var dto = await base.GetByIdAsync(id, cancellationToken);
            if (dto is null)
            {
                return null;
            }

            await EnrichUserDtosAsync([dto]);
            return dto;
        }

        /// <summary>
        /// 异步创建用户；若入参携带角色 ID 或直连菜单 ID，则在数据中心库事务内原子完成用户入库与初始授权绑定。
        /// </summary>
        /// <param name="input">用户保存入参 DTO</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>创建成功并补全关联信息后的用户 DTO</returns>
        public override async Task<SysUserResultDto> CreateAsync(
            SysUserSaveDto input,
            CancellationToken cancellationToken = default)
        {
            // 1. 事务外前置校验角色与菜单 ID 存在性，提前拒绝非法授权参数
            if (input.RoleIds is not null)
            {
                await ValidateRoleIdsExistAsync(input.RoleIds);
            }

            if (input.MenuIds is not null)
            {
                await ValidateMenuIdsExistAsync(input.MenuIds);
            }

            // 2. 在数据中心库事务内原子创建用户记录并写入初始角色、直连菜单绑定
            var created = await _unitOfWork.ExecuteInDataCenterTransactionAsync(async () =>
            {
                var result = await base.CreateAsync(input, cancellationToken);

                if (input.RoleIds is not null)
                {
                    await _sysUserRoleRepository.ReplaceUserRolesAsync(result.Id, input.RoleIds);
                }

                if (input.MenuIds is not null)
                {
                    await _sysUserMenuRepository.ReplaceUserMenusAsync(result.Id, input.MenuIds);
                }

                return result;
            }, cancellationToken);

            // 3. 回填角色详情与直连菜单 ID 后返回
            await EnrichUserDtosAsync([created]);
            return created;
        }

        /// <summary>
        /// 异步更新用户信息及可选的角色/直连菜单绑定；当禁用用户或重置密码时，在同一事务内递增令牌版本号并吊销全部刷新令牌以强制旧会话下线。
        /// </summary>
        /// <param name="id">待更新用户的主键 ID</param>
        /// <param name="input">用户保存入参 DTO</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>更新成功返回补全关联信息后的用户 DTO，用户不存在时返回 <c>null</c></returns>
        public override async Task<SysUserResultDto?> UpdateAsync(
            long id,
            SysUserSaveDto input,
            CancellationToken cancellationToken = default)
        {
            // 1. 若本次修改携带角色或直连菜单集合，先校验目标 ID 均有效存在
            if (input.RoleIds is not null)
            {
                await ValidateRoleIdsExistAsync(input.RoleIds);
            }

            if (input.MenuIds is not null)
            {
                await ValidateMenuIdsExistAsync(input.MenuIds);
            }

            // 2. 查询更新前状态，判断是否触发“从启用变为禁用”或“修改了密码”，据此决定是否吊销存量令牌
            var existingBeforeUpdate = await _sysUserRepository.GetByIdAsync(id, cancellationToken);
            if (existingBeforeUpdate is null)
            {
                return null;
            }

            var shouldInvalidateTokens =
                (!input.IsEnabled && existingBeforeUpdate.IsEnabled) ||
                !string.IsNullOrWhiteSpace(input.UserPassword);

            // 3. 在数据中心库事务内原子更新用户字段、关联表以及必要的令牌失效操作
            var updated = await _unitOfWork.ExecuteInDataCenterTransactionAsync(async () =>
            {
                var result = await base.UpdateAsync(id, input, cancellationToken);
                if (result is null)
                {
                    return null;
                }

                if (input.RoleIds is not null)
                {
                    await _sysUserRoleRepository.ReplaceUserRolesAsync(result.Id, input.RoleIds);
                }

                if (input.MenuIds is not null)
                {
                    await _sysUserMenuRepository.ReplaceUserMenusAsync(result.Id, input.MenuIds);
                }

                if (shouldInvalidateTokens)
                {
                    // 递增 TokenVersion 使存量 AccessToken 失效，同时吊销所有 RefreshToken
                    await _sysUserRepository.IncrementTokenVersionAsync(result.Id, cancellationToken);
                    await _sysRefreshTokenRepository.RevokeAllByUserIdAsync(result.Id, cancellationToken: cancellationToken);
                }

                return result;
            }, cancellationToken);

            if (updated is null)
            {
                return null;
            }

            // 4. 清除该用户安全快照缓存并补全最新关联信息返回
            _userSecurityService.InvalidateUser(updated.Id);
            await EnrichUserDtosAsync([updated]);
            return updated;
        }

        /// <summary>
        /// 异步软删除单个用户，在数据中心库事务内级联软删除用户-角色与用户-菜单关联、吊销全部刷新令牌，并失效该用户安全快照缓存。
        /// </summary>
        /// <param name="id">待删除用户的主键 ID</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>删除成功返回 <c>true</c>，记录不存在时返回 <c>false</c></returns>
        public override async Task<bool> DeleteAsync(long id, CancellationToken cancellationToken = default)
        {
            // 1. 在数据中心库事务内原子执行用户软删除、关联关系清理与刷新令牌全量吊销
            var deleted = await _unitOfWork.ExecuteInDataCenterTransactionAsync(async () =>
            {
                var result = await base.DeleteAsync(id, cancellationToken);
                if (result)
                {
                    await _sysUserRoleRepository.SoftDeleteByUserIdsAsync([id]);
                    await _sysUserMenuRepository.SoftDeleteByUserIdsAsync([id]);
                    await _sysRefreshTokenRepository.RevokeAllByUserIdAsync(id, cancellationToken: cancellationToken);
                }

                return result;
            }, cancellationToken);

            // 2. 清除安全快照缓存，防止已删用户凭借未过期的 AccessToken 继续访问
            if (deleted)
            {
                _userSecurityService.InvalidateUser(id);
            }

            return deleted;
        }

        /// <summary>
        /// 异步批量软删除用户，在数据中心库事务内级联清理关联表并吊销所涉及用户的全部刷新令牌，随后批量失效安全快照缓存。
        /// </summary>
        /// <param name="ids">待删除用户的主键 ID 集合</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>实际软删除的用户数量</returns>
        public override async Task<int> DeleteBatchAsync(
            IEnumerable<long> ids,
            CancellationToken cancellationToken = default)
        {
            // 1. 去重并短路空集合
            var idList = ids.Distinct().ToList();
            if (idList.Count == 0)
            {
                return 0;
            }

            // 2. 在数据中心库事务内原子执行批量软删除、关联清理与刷新令牌吊销
            var deletedCount = await _unitOfWork.ExecuteInDataCenterTransactionAsync(async () =>
            {
                var count = await base.DeleteBatchAsync(idList, cancellationToken);
                if (count > 0)
                {
                    await _sysUserRoleRepository.SoftDeleteByUserIdsAsync(idList);
                    await _sysUserMenuRepository.SoftDeleteByUserIdsAsync(idList);
                    await _sysRefreshTokenRepository.RevokeAllByUserIdsAsync(idList, cancellationToken: cancellationToken);
                }

                return count;
            }, cancellationToken);

            // 3. 批量失效受影响用户的安全快照缓存
            if (deletedCount > 0)
            {
                _userSecurityService.InvalidateUsers(idList);
            }

            return deletedCount;
        }

        /// <summary>
        /// 异步执行用户名密码登录校验，更新登录审计统计、持久化刷新令牌并签发 JWT 访问令牌与用户权限视图。
        /// </summary>
        /// <param name="input">登录入参 DTO（包含登录名、明文密码及可选租户/账套 ID）</param>
        /// <param name="clientIp">客户端来源 IP（可选，用于登录审计与刷新令牌溯源）</param>
        /// <param name="tenantId">外部上下文解析出的租户/账套 ID（优先级高于入参中的 TenantId）</param>
        /// <param name="tenantClaimType">写入 JWT 的租户声明类型名称（可选）</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>包含访问令牌、刷新令牌、用户信息、角色、菜单树及权限码的登录结果 DTO</returns>
        public async Task<SysUserLoginResultDto> LoginAsync(
            SysUserLoginDto input,
            string? clientIp = null,
            string? tenantId = null,
            string? tenantClaimType = null,
            CancellationToken cancellationToken = default)
        {
            // 0. 登录参数必填校验与首尾空白规范化
            var loginName = input.UserLoginName?.Trim();
            if (string.IsNullOrWhiteSpace(loginName))
            {
                throw new ArgumentException("用户登录名不能为空。", nameof(input.UserLoginName));
            }

            if (string.IsNullOrWhiteSpace(input.UserPassword))
            {
                throw new ArgumentException("用户密码不能为空。", nameof(input.UserPassword));
            }

            // 1. 从数据中心库查询未删除用户（无论当前请求是否指定账套）
            var user = await _sysUserRepository.GetByLoginNameAsync(loginName);

            // 2. 统一校验账号与密码，避免暴露用户名是否存在
            if (user is null || !VerifyPassword(input.UserPassword, user.UserPassword))
            {
                throw new Exception("用户名或密码错误。");
            }

            // 3. 校验用户启用状态，禁用用户不允许登录
            if (!user.IsEnabled)
            {
                throw new InvalidOperationException("该用户已被禁用，不允许登录。");
            }

            // 4. 记录本次登录统计信息（登录次数 +1、最近登录时间与 IP）并签发刷新令牌
            var loginTime = DateTime.Now;
            var normalizedIp = string.IsNullOrWhiteSpace(clientIp) ? null : clientIp.Trim();
            var nextLoginTimes = user.LoginTimes + 1;
            var effectiveTenantId = !string.IsNullOrWhiteSpace(tenantId)
                ? tenantId.Trim()
                : (string.IsNullOrWhiteSpace(input.TenantId) ? null : input.TenantId.Trim());

            var refreshToken = _jwtTokenService.GenerateRefreshToken();

            // 5. 在数据中心库事务内原子更新登录统计并持久化刷新令牌哈希（仅存哈希，不落明文）
            await _unitOfWork.ExecuteInDataCenterTransactionAsync(async () =>
            {
                await _sysUserRepository.UpdateLoginInfoAsync(
                    user.Id,
                    nextLoginTimes,
                    loginTime,
                    normalizedIp);

                await _sysRefreshTokenRepository.InsertAsync(new SysRefreshToken
                {
                    UserId = user.Id,
                    TokenHash = refreshToken.TokenHash,
                    TenantId = effectiveTenantId,
                    ExpiresAt = refreshToken.ExpiresAt,
                    IsRevoked = false,
                    CreatedByIp = normalizedIp,
                    CreateBy = user.Id
                }, cancellationToken);
            }, cancellationToken);

            // 同步内存实体中的最新登录审计字段，并签发 AccessToken 与聚合权限结果
            user.LoginTimes = nextLoginTimes;
            user.LastLoginTime = loginTime;
            user.LastLoginIP = normalizedIp;
            user.UpdateTime = loginTime;

            return await IssueLoginResultAsync(
                user,
                effectiveTenantId,
                tenantClaimType,
                refreshToken,
                loginTime);
        }

        /// <summary>
        /// 异步使用刷新令牌换取新的访问令牌与刷新令牌（实现一次性轮换及已吊销令牌重放泄露防护）。
        /// </summary>
        /// <param name="refreshToken">客户端提交的原始刷新令牌字符串</param>
        /// <param name="clientIp">客户端来源 IP（可选，用于吊销与新令牌审计）</param>
        /// <param name="tenantClaimType">写入 JWT 的租户声明类型名称（可选）</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>轮换后的最新登录令牌与用户权限结果 DTO</returns>
        public async Task<SysUserLoginResultDto> RefreshTokenAsync(
            string refreshToken,
            string? clientIp = null,
            string? tenantClaimType = null,
            CancellationToken cancellationToken = default)
        {
            // 1. 参数校验与刷新令牌哈希查询
            if (string.IsNullOrWhiteSpace(refreshToken))
            {
                throw new ArgumentException("刷新令牌不能为空。", nameof(refreshToken));
            }

            var normalizedIp = string.IsNullOrWhiteSpace(clientIp) ? null : clientIp.Trim();
            var tokenHash = _jwtTokenService.ComputeTokenHash(refreshToken);
            var storedToken = await _sysRefreshTokenRepository.GetByTokenHashAsync(tokenHash, cancellationToken);

            if (storedToken is null)
            {
                throw new UnauthorizedAccessException("刷新令牌无效，请重新登录。");
            }

            // 2. 重放攻击防护：检测到已吊销令牌被重复使用，视为可能泄露，立即吊销该用户所有刷新令牌并失效旧 AccessToken
            if (storedToken.IsRevoked)
            {
                await _unitOfWork.ExecuteInDataCenterTransactionAsync(async () =>
                {
                    await _sysRefreshTokenRepository.RevokeAllByUserIdAsync(storedToken.UserId, normalizedIp, cancellationToken);
                    await _sysUserRepository.IncrementTokenVersionAsync(storedToken.UserId, cancellationToken);
                }, cancellationToken);

                _userSecurityService.InvalidateUser(storedToken.UserId);
                throw new UnauthorizedAccessException("刷新令牌已失效，请重新登录。");
            }

            // 3. 过期校验：令牌超时后将其标记为已吊销并要求重新登录
            if (storedToken.ExpiresAt <= DateTime.Now)
            {
                await _sysRefreshTokenRepository.RevokeAsync(storedToken.Id, normalizedIp, cancellationToken: cancellationToken);
                throw new UnauthorizedAccessException("刷新令牌已过期，请重新登录。");
            }

            // 4. 用户与绑定账套状态校验：若用户已被删除或禁用，或绑定账套已失效，则拒绝续期
            var user = await _sysUserRepository.GetByIdAsync(storedToken.UserId, cancellationToken);
            if (user is null || !user.IsEnabled)
            {
                await _sysRefreshTokenRepository.RevokeAllByUserIdAsync(storedToken.UserId, normalizedIp, cancellationToken);
                _userSecurityService.InvalidateUser(storedToken.UserId);
                throw new UnauthorizedAccessException("当前用户不存在或已被禁用，请重新登录。");
            }

            if (!string.IsNullOrWhiteSpace(storedToken.TenantId) && _tenantConnectionProvider is not null)
            {
                var resolution = _tenantConnectionProvider.Resolve(storedToken.TenantId);
                if (!resolution.IsAvailable)
                {
                    await _sysRefreshTokenRepository.RevokeAsync(storedToken.Id, normalizedIp, cancellationToken: cancellationToken);
                    throw new UnauthorizedAccessException($"账套 '{storedToken.TenantId}' 不可用或已禁用，请重新登录。");
                }
            }

            // 5. 令牌轮换：在数据中心库事务内原子吊销旧令牌（通过受影响行数防并发重复消费）并签发新刷新令牌
            var nextRefreshToken = _jwtTokenService.GenerateRefreshToken();

            await _unitOfWork.ExecuteInDataCenterTransactionAsync(async () =>
            {
                var revoked = await _sysRefreshTokenRepository.RevokeAsync(
                    storedToken.Id,
                    normalizedIp,
                    nextRefreshToken.TokenHash,
                    cancellationToken);

                if (!revoked)
                {
                    throw new UnauthorizedAccessException("刷新令牌已被使用，请重新登录。");
                }

                await _sysRefreshTokenRepository.InsertAsync(new SysRefreshToken
                {
                    UserId = user.Id,
                    TokenHash = nextRefreshToken.TokenHash,
                    TenantId = storedToken.TenantId,
                    ExpiresAt = nextRefreshToken.ExpiresAt,
                    IsRevoked = false,
                    CreatedByIp = normalizedIp,
                    CreateBy = user.Id
                }, cancellationToken);
            }, cancellationToken);

            // 6. 沿用原刷新令牌绑定的租户上下文签发新的 AccessToken 与权限集合
            return await IssueLoginResultAsync(
                user,
                storedToken.TenantId,
                tenantClaimType,
                nextRefreshToken,
                DateTime.Now);
        }

        /// <summary>
        /// 异步退出登录：在数据中心库事务内递增用户令牌版本号以立即作废存量访问令牌、吊销全部刷新令牌，并清除用户安全快照缓存。
        /// </summary>
        /// <param name="userId">退出登录的用户主键 ID</param>
        /// <param name="clientIp">客户端来源 IP（可选，用于吊销审计）</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>表示异步退出完成的任务</returns>
        public async Task LogoutAsync(
            long userId,
            string? clientIp = null,
            CancellationToken cancellationToken = default)
        {
            // 1. 校验用户存在性并规范化客户端 IP
            await EnsureUserExistsAsync(userId, cancellationToken);
            var normalizedIp = string.IsNullOrWhiteSpace(clientIp) ? null : clientIp.Trim();

            // 2. 在数据中心库事务内原子递增 TokenVersion 并吊销所有刷新令牌
            await _unitOfWork.ExecuteInDataCenterTransactionAsync(async () =>
            {
                await _sysUserRepository.IncrementTokenVersionAsync(userId, cancellationToken);
                await _sysRefreshTokenRepository.RevokeAllByUserIdAsync(userId, normalizedIp, cancellationToken);
            }, cancellationToken);

            // 3. 立即失效该用户的安全快照缓存，使新版本号马上参与鉴权校验
            _userSecurityService.InvalidateUser(userId);
        }

        /// <summary>
        /// 异步修改用户自身密码：校验原密码与新密码规则后更新 PBKDF2 哈希、递增令牌版本号、吊销全部刷新令牌并刷新安全缓存。
        /// </summary>
        /// <param name="userId">当前操作用户的主键 ID</param>
        /// <param name="input">修改密码入参 DTO（含原密码与新密码）</param>
        /// <param name="clientIp">客户端来源 IP（可选）</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>表示异步修改完成的任务</returns>
        public async Task ChangePasswordAsync(
            long userId,
            ChangePasswordDto input,
            string? clientIp = null,
            CancellationToken cancellationToken = default)
        {
            // 1. 入参合法性与密码强度边界校验（长度不少于 6 位且不得与原密码一致）
            ArgumentNullException.ThrowIfNull(input);

            if (string.IsNullOrWhiteSpace(input.OldPassword))
            {
                throw new ArgumentException("原密码不能为空。", nameof(input.OldPassword));
            }

            if (string.IsNullOrWhiteSpace(input.NewPassword) || input.NewPassword.Length < 6)
            {
                throw new ArgumentException("新密码长度不能少于 6 位。", nameof(input.NewPassword));
            }

            if (string.Equals(input.OldPassword, input.NewPassword, StringComparison.Ordinal))
            {
                throw new ArgumentException("新密码不能与原密码相同。", nameof(input.NewPassword));
            }

            // 2. 校验用户存在性及原密码正确性
            var user = await _sysUserRepository.GetByIdAsync(userId, cancellationToken);
            if (user is null)
            {
                throw new KeyNotFoundException($"未找到 ID 为 {userId} 的用户。");
            }

            if (!VerifyPassword(input.OldPassword, user.UserPassword))
            {
                throw new ArgumentException("原密码不正确。", nameof(input.OldPassword));
            }

            // 3. 计算新密码哈希，并在事务内原子落库、递增 TokenVersion 与吊销存量刷新令牌（强制重新登录）
            var newPasswordHash = HashPassword(input.NewPassword);
            var normalizedIp = string.IsNullOrWhiteSpace(clientIp) ? null : clientIp.Trim();

            await _unitOfWork.ExecuteInDataCenterTransactionAsync(async () =>
            {
                await _sysUserRepository.UpdatePasswordAndBumpTokenVersionAsync(userId, newPasswordHash, cancellationToken);
                await _sysRefreshTokenRepository.RevokeAllByUserIdAsync(userId, normalizedIp, cancellationToken);
            }, cancellationToken);

            // 4. 清除安全快照缓存
            _userSecurityService.InvalidateUser(userId);
        }

        /// <summary>
        /// 异步由管理员强制重置指定用户密码：跳过原密码校验，直接更新密码哈希、递增令牌版本号并强制该用户全端下线。
        /// </summary>
        /// <param name="userId">被重置密码的目标用户主键 ID</param>
        /// <param name="input">重置密码入参 DTO（含新密码）</param>
        /// <param name="clientIp">操作者客户端 IP（可选）</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>表示异步重置完成的任务</returns>
        public async Task ResetPasswordAsync(
            long userId,
            ResetPasswordDto input,
            string? clientIp = null,
            CancellationToken cancellationToken = default)
        {
            // 1. 校验新密码长度要求及目标用户存在性
            ArgumentNullException.ThrowIfNull(input);

            if (string.IsNullOrWhiteSpace(input.NewPassword) || input.NewPassword.Length < 6)
            {
                throw new ArgumentException("新密码长度不能少于 6 位。", nameof(input.NewPassword));
            }

            await EnsureUserExistsAsync(userId, cancellationToken);

            // 2. 在数据中心库事务内原子更新密码哈希、递增 TokenVersion 并吊销所有刷新令牌
            var newPasswordHash = HashPassword(input.NewPassword);
            var normalizedIp = string.IsNullOrWhiteSpace(clientIp) ? null : clientIp.Trim();

            await _unitOfWork.ExecuteInDataCenterTransactionAsync(async () =>
            {
                await _sysUserRepository.UpdatePasswordAndBumpTokenVersionAsync(userId, newPasswordHash, cancellationToken);
                await _sysRefreshTokenRepository.RevokeAllByUserIdAsync(userId, normalizedIp, cancellationToken);
            }, cancellationToken);

            // 3. 清除目标用户安全快照缓存
            _userSecurityService.InvalidateUser(userId);
        }

        /// <summary>
        /// 异步获取指定用户已绑定的角色列表，并批量补全每个角色关联的菜单 ID 列表。
        /// </summary>
        /// <param name="userId">用户主键 ID</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>用户绑定的角色 DTO 列表</returns>
        public async Task<List<SysRoleResultDto>> GetUserRolesAsync(
            long userId,
            CancellationToken cancellationToken = default)
        {
            // 1. 校验用户存在性并查询已绑定角色
            await EnsureUserExistsAsync(userId, cancellationToken);
            var roleIds = await _sysUserRoleRepository.GetRoleIdsByUserIdAsync(userId);
            var roles = await _sysRoleRepository.GetByIdsAsync(roleIds);
            var roleDtos = roles.Adapt<List<SysRoleResultDto>>();

            // 2. 批量补全各角色关联的菜单 ID，避免 N+1 查询
            if (roleDtos.Count > 0)
            {
                var roleMenuMap = await _sysRoleMenuRepository.GetMenuIdsByRoleIdsAsync(roleDtos.Select(r => r.Id));
                foreach (var role in roleDtos)
                {
                    role.MenuIds = roleMenuMap.TryGetValue(role.Id, out var menuIds) ? menuIds : [];
                }
            }

            return roleDtos;
        }

        /// <summary>
        /// 异步全量覆盖分配指定用户的角色列表，并立即失效该用户的安全快照缓存。
        /// </summary>
        /// <param name="userId">用户主键 ID</param>
        /// <param name="roleIds">待分配的角色 ID 集合（传空集合表示清空用户所有角色）</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>更新后的用户角色 DTO 列表</returns>
        public async Task<List<SysRoleResultDto>> AssignRolesAsync(
            long userId,
            IEnumerable<long> roleIds,
            CancellationToken cancellationToken = default)
        {
            // 1. 校验用户存在性及待分配角色 ID 合法性
            await EnsureUserExistsAsync(userId, cancellationToken);
            var normalizedRoleIds = (roleIds ?? []).Distinct().ToList();
            await ValidateRoleIdsExistAsync(normalizedRoleIds);

            // 2. 全量替换用户-角色关联，失效该用户安全快照缓存并返回最新角色列表
            await _sysUserRoleRepository.ReplaceUserRolesAsync(userId, normalizedRoleIds);
            _userSecurityService.InvalidateUser(userId);
            return await GetUserRolesAsync(userId, cancellationToken);
        }

        /// <summary>
        /// 异步获取指定用户的有效合并权限视图（包含启用角色、角色继承菜单、用户直连菜单、有效菜单树、全部权限标识列表与按钮权限标识列表）。
        /// </summary>
        /// <param name="userId">用户主键 ID</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>用户合并权限结果 DTO</returns>
        public async Task<SysUserPermissionResultDto> GetUserPermissionsAsync(
            long userId,
            CancellationToken cancellationToken = default)
        {
            await EnsureUserExistsAsync(userId, cancellationToken);
            return await BuildUserPermissionsAsync(userId);
        }

        /// <summary>
        /// 异步全量覆盖分配指定用户的直连菜单权限，并立即失效该用户的安全快照缓存。
        /// </summary>
        /// <param name="userId">用户主键 ID</param>
        /// <param name="menuIds">待分配的直连菜单 ID 集合（传空集合表示清空用户直连菜单）</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>重新计算后的用户合并权限结果 DTO</returns>
        public async Task<SysUserPermissionResultDto> AssignMenusAsync(
            long userId,
            IEnumerable<long> menuIds,
            CancellationToken cancellationToken = default)
        {
            // 1. 校验用户存在性及待分配菜单 ID 合法性
            await EnsureUserExistsAsync(userId, cancellationToken);
            var normalizedMenuIds = (menuIds ?? []).Distinct().ToList();
            await ValidateMenuIdsExistAsync(normalizedMenuIds);

            // 2. 替换用户-菜单直连绑定，失效该用户安全快照缓存并重新聚合有效权限返回
            await _sysUserMenuRepository.ReplaceUserMenusAsync(userId, normalizedMenuIds);
            _userSecurityService.InvalidateUser(userId);
            return await BuildUserPermissionsAsync(userId);
        }

        /// <summary>
        /// 构造系统用户分页查询的动态筛选条件（支持关键字、登录名、昵称模糊查询与启用状态筛选）。
        /// </summary>
        /// <param name="search">用户查询条件 DTO</param>
        /// <returns>组合后的用户筛选条件表达式</returns>
        protected override Expression<Func<SysUser, bool>>? BuildQueryExpression(SysUserSearchDto search)
        {
            var exp = Expressionable.Create<SysUser>();

            // 综合关键字模糊匹配登录名与显示名称
            if (!string.IsNullOrWhiteSpace(search.Keyword))
            {
                var keyword = search.Keyword.Trim();
                exp.And(u =>
                    u.UserLoginName.Contains(keyword) ||
                    (u.UserShowName != null && u.UserShowName.Contains(keyword)));
            }

            if (!string.IsNullOrWhiteSpace(search.UserLoginName))
            {
                var loginName = search.UserLoginName.Trim();
                exp.And(u => u.UserLoginName.Contains(loginName));
            }

            if (!string.IsNullOrWhiteSpace(search.UserShowName))
            {
                var showName = search.UserShowName.Trim();
                exp.And(u => u.UserShowName != null && u.UserShowName.Contains(showName));
            }

            if (search.IsEnabled.HasValue)
            {
                exp.And(u => u.IsEnabled == search.IsEnabled.Value);
            }

            return exp.ToExpression();
        }

        /// <summary>
        /// 新增前校验：登录名与密码必填，且登录名在数据中心库中唯一。
        /// </summary>
        /// <param name="input">新增用户入参 DTO</param>
        /// <returns>表示异步校验完成的任务</returns>
        protected override async Task ValidateCreateAsync(SysUserSaveDto input)
        {
            // 1. 校验登录名与初始密码必填
            var loginName = input.UserLoginName?.Trim();
            if (string.IsNullOrWhiteSpace(loginName))
            {
                throw new ArgumentException("用户登录名不能为空。", nameof(input.UserLoginName));
            }

            if (string.IsNullOrWhiteSpace(input.UserPassword))
            {
                throw new ArgumentException("新增用户时密码不能为空。", nameof(input.UserPassword));
            }

            // 2. 校验登录名全局唯一性
            if (await _sysUserRepository.ExistsLoginNameAsync(loginName))
            {
                throw new InvalidOperationException($"登录名 '{loginName}' 已存在。");
            }
        }

        /// <summary>
        /// 构造待新增的系统用户实体，并对明文密码进行 PBKDF2 哈希（初始化登录次数为 0、令牌版本号为 1）。
        /// </summary>
        /// <param name="input">新增用户入参 DTO</param>
        /// <returns>构造完成的系统用户实体</returns>
        protected override Task<SysUser> MapToCreateEntityAsync(SysUserSaveDto input)
        {
            var entity = new SysUser
            {
                UserLoginName = input.UserLoginName.Trim(),
                UserPassword = HashPassword(input.UserPassword!),
                UserShowName = input.UserShowName?.Trim(),
                IsEnabled = input.IsEnabled,
                Descripts = input.Descripts?.Trim(),
                LoginTimes = 0,
                TokenVersion = 1
            };

            return Task.FromResult(entity);
        }

        /// <summary>
        /// 修改前校验：登录名非空且不能与其他未删除用户冲突。
        /// </summary>
        /// <param name="id">待修改用户的主键 ID</param>
        /// <param name="input">修改用户入参 DTO</param>
        /// <param name="existing">数据库中现有的用户实体</param>
        /// <returns>表示异步校验完成的任务</returns>
        protected override async Task ValidateUpdateAsync(long id, SysUserSaveDto input, SysUser existing)
        {
            // 1. 校验登录名必填
            var loginName = input.UserLoginName?.Trim();
            if (string.IsNullOrWhiteSpace(loginName))
            {
                throw new ArgumentException("用户登录名不能为空。", nameof(input.UserLoginName));
            }

            // 2. 排除当前用户自身后校验登录名唯一性
            if (await _sysUserRepository.ExistsLoginNameAsync(loginName, excludeId: id))
            {
                throw new InvalidOperationException($"登录名 '{loginName}' 已被其他用户使用。");
            }
        }

        /// <summary>
        /// 将修改入参写入现有用户实体；未传入新密码时保留原密码不变。
        /// </summary>
        /// <param name="input">修改用户入参 DTO</param>
        /// <param name="existing">数据库中现有的用户实体</param>
        /// <returns>表示异步赋值完成的任务</returns>
        protected override Task ApplyUpdateAsync(SysUserSaveDto input, SysUser existing)
        {
            existing.UserLoginName = input.UserLoginName.Trim();
            existing.UserShowName = input.UserShowName?.Trim();
            existing.IsEnabled = input.IsEnabled;
            existing.Descripts = input.Descripts?.Trim();

            // 仅当调用方显式提供非空新密码时才重新计算密码哈希，避免覆盖原有密码
            if (!string.IsNullOrWhiteSpace(input.UserPassword))
            {
                existing.UserPassword = HashPassword(input.UserPassword);
            }

            return Task.CompletedTask;
        }

        /// <summary>
        /// 聚合用户有效权限、签发 JWT 访问令牌并组装完整的登录/续期返回结果 DTO。
        /// </summary>
        /// <param name="user">已通过认证的用户实体</param>
        /// <param name="effectiveTenantId">本次会话生效的租户/账套 ID（可为空）</param>
        /// <param name="tenantClaimType">写入 JWT 的租户声明类型名称（可为空）</param>
        /// <param name="refreshToken">已生成并持久化的刷新令牌结果</param>
        /// <param name="loginTime">本次登录或令牌刷新时间</param>
        /// <returns>组装完成的登录结果 DTO</returns>
        private async Task<SysUserLoginResultDto> IssueLoginResultAsync(
            SysUser user,
            string? effectiveTenantId,
            string? tenantClaimType,
            RefreshTokenResult refreshToken,
            DateTime loginTime)
        {
            // 1. 实时计算用户启用角色、合并菜单树与权限码，并将启用角色编码封装为 Role Claims
            var permissions = await BuildUserPermissionsAsync(user.Id);
            var roleClaims = permissions.Roles
                .Where(r => r.IsEnabled && !string.IsNullOrWhiteSpace(r.RoleCode))
                .Select(r => new Claim(ClaimTypes.Role, r.RoleCode))
                .ToList();

            // 2. 签发携带 TokenVersion 与租户声明的 JWT AccessToken（历史数据版本号小于等于 0 时兜底为 1）
            var tokenVersion = user.TokenVersion <= 0 ? 1 : user.TokenVersion;
            var token = _jwtTokenService.GenerateAccessToken(new JwtTokenIssueRequest
            {
                UserId = user.Id,
                UserLoginName = user.UserLoginName,
                UserShowName = user.UserShowName,
                TenantId = effectiveTenantId,
                TenantClaimType = tenantClaimType,
                TokenVersion = tokenVersion,
                AdditionalClaims = roleClaims
            });

            // 3. 补全用户 DTO 的角色与直连菜单摘要，封装最终登录响应
            var userDto = user.Adapt<SysUserResultDto>();
            await EnrichUserDtosAsync([userDto]);

            return new SysUserLoginResultDto
            {
                AccessToken = token.AccessToken,
                TokenType = token.TokenType,
                ExpiresIn = token.ExpiresIn,
                ExpiresAt = token.ExpiresAt,
                RefreshToken = refreshToken.Token,
                RefreshTokenExpiresAt = refreshToken.ExpiresAt,
                TenantId = effectiveTenantId,
                User = userDto,
                Roles = permissions.Roles,
                Menus = permissions.MenuTree,
                Permissions = permissions.Permissions,
                LoginTime = loginTime
            };
        }

        /// <summary>
        /// 聚合指定用户的角色列表、角色继承菜单、用户直连菜单以及合并去重后的有效菜单树、全部权限码与按钮权限码。
        /// </summary>
        /// <param name="userId">用户主键 ID</param>
        /// <returns>用户合并权限结果 DTO</returns>
        private async Task<SysUserPermissionResultDto> BuildUserPermissionsAsync(long userId)
        {
            // 1. 加载用户绑定的角色并过滤仅保留启用状态的角色
            var roleIds = await _sysUserRoleRepository.GetRoleIdsByUserIdAsync(userId);
            var enabledRoles = await _sysRoleRepository.GetByIdsAsync(roleIds, onlyEnabled: true);
            var enabledRoleIds = enabledRoles.Select(r => r.Id).ToList();

            // 2. 汇总启用角色继承的菜单 ID 集合，并与用户直连菜单 ID 取去重并集
            var roleMenuMap = await _sysRoleMenuRepository.GetMenuIdsByRoleIdsAsync(enabledRoleIds);
            var roleMenuIds = roleMenuMap.Values
                .SelectMany(ids => ids)
                .Distinct()
                .ToList();

            var directMenuIds = await _sysUserMenuRepository.GetMenuIdsByUserIdAsync(userId);

            var effectiveMenuIds = roleMenuIds
                .Concat(directMenuIds)
                .Distinct()
                .ToList();

            // 3. 查询合并后的启用菜单实体，并补全角色 DTO 的 MenuIds
            var effectiveMenus = await _sysMenuRepository.GetByIdsAsync(effectiveMenuIds, onlyEnabled: true);
            var roleDtos = enabledRoles.Adapt<List<SysRoleResultDto>>();
            foreach (var roleDto in roleDtos)
            {
                roleDto.MenuIds = roleMenuMap.TryGetValue(roleDto.Id, out var ids) ? ids : [];
            }

            // 4. 提取忽略大小写去重后的全部权限标识码与按钮权限标识码，并组装前端展示所需的层级菜单树
            var permissions = effectiveMenus
                .Where(m => !string.IsNullOrWhiteSpace(m.PermCode))
                .Select(m => m.PermCode!.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var buttonPermissions = effectiveMenus
                .Where(m => m.MenuType == ButtonMenuType && !string.IsNullOrWhiteSpace(m.PermCode))
                .Select(m => m.PermCode!.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            return new SysUserPermissionResultDto
            {
                UserId = userId,
                Roles = roleDtos,
                RoleMenuIds = roleMenuIds,
                DirectMenuIds = directMenuIds,
                Menus = effectiveMenus.Adapt<List<SysMenuResultDto>>(),
                MenuTree = SysMenuTreeHelper.BuildTree(effectiveMenus),
                Permissions = permissions,
                ButtonPermissions = buttonPermissions
            };
        }

        /// <summary>
        /// 批量填充用户 DTO 的角色与直接关联菜单 ID，避免 N+1 查询。
        /// </summary>
        /// <param name="users">待填充关联信息的用户结果 DTO 列表</param>
        /// <returns>表示异步填充完成的任务</returns>
        private async Task EnrichUserDtosAsync(List<SysUserResultDto> users)
        {
            if (users.Count == 0)
            {
                return;
            }

            // 1. 批量拉取用户-角色映射与用户-直连菜单映射
            var userIds = users.Select(u => u.Id).ToList();
            var userRoleMap = await _sysUserRoleRepository.GetRoleIdsByUserIdsAsync(userIds);
            var userDirectMenuMap = await _sysUserMenuRepository.GetMenuIdsByUserIdsAsync(userIds);

            // 2. 收集全部涉及的角色 ID，一次性批量加载角色实体及其关联的菜单 ID，构建角色 DTO 字典
            var allRoleIds = userRoleMap.Values
                .SelectMany(ids => ids)
                .Distinct()
                .ToList();

            var roles = await _sysRoleRepository.GetByIdsAsync(allRoleIds);
            var roleMenuMap = await _sysRoleMenuRepository.GetMenuIdsByRoleIdsAsync(roles.Select(r => r.Id));
            var roleDtoMap = roles.ToDictionary(
                r => r.Id,
                r =>
                {
                    var dto = r.Adapt<SysRoleResultDto>();
                    dto.MenuIds = roleMenuMap.TryGetValue(r.Id, out var menuIds) ? menuIds : [];
                    return dto;
                });

            // 3. 逐个回填每个用户的有效角色列表（按排序号升序）、角色 ID 列表及直连菜单 ID 列表
            foreach (var user in users)
            {
                if (userRoleMap.TryGetValue(user.Id, out var assignedRoleIds))
                {
                    var validRoles = assignedRoleIds
                        .Where(roleDtoMap.ContainsKey)
                        .Select(roleId => roleDtoMap[roleId])
                        .OrderBy(r => r.SortOrder)
                        .ToList();
                    user.Roles = validRoles;
                    user.RoleIds = validRoles.Select(r => r.Id).ToList();
                }
                else
                {
                    user.Roles = [];
                    user.RoleIds = [];
                }

                user.DirectMenuIds = userDirectMenuMap.TryGetValue(user.Id, out var directMenus)
                    ? directMenus
                    : [];
            }
        }

        /// <summary>
        /// 校验指定用户存在且未被软删除，不存在时抛出 <see cref="KeyNotFoundException"/>。
        /// </summary>
        /// <param name="userId">待校验的用户主键 ID</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>表示异步校验完成的任务</returns>
        private async Task EnsureUserExistsAsync(long userId, CancellationToken cancellationToken = default)
        {
            var user = await _sysUserRepository.GetByIdAsync(userId, cancellationToken);
            if (user is null)
            {
                throw new KeyNotFoundException($"未找到 ID 为 {userId} 的用户。");
            }
        }

        /// <summary>
        /// 校验角色 ID 集合中所有 ID 均为正整数且对应角色真实存在（未软删除）。
        /// </summary>
        /// <param name="roleIds">待校验的角色 ID 集合</param>
        /// <returns>表示异步校验完成的任务</returns>
        private async Task ValidateRoleIdsExistAsync(IEnumerable<long> roleIds)
        {
            // 1. 去重并短路空集合
            var idList = roleIds.Distinct().ToList();
            if (idList.Count == 0)
            {
                return;
            }

            // 2. 边界校验：所有角色 ID 必须为正整数
            if (idList.Any(id => id <= 0))
            {
                throw new ArgumentException("角色 ID 必须为正整数。", nameof(roleIds));
            }

            // 3. 批量反查数据库并报告所有不存在或已软删除的角色 ID
            var roles = await _sysRoleRepository.GetByIdsAsync(idList);
            var existingIds = roles.Select(r => r.Id).ToHashSet();
            var missingIds = idList.Where(id => !existingIds.Contains(id)).ToList();
            if (missingIds.Count > 0)
            {
                throw new ArgumentException($"以下角色 ID 不存在或已被删除：{string.Join(", ", missingIds)}。", nameof(roleIds));
            }
        }

        /// <summary>
        /// 校验菜单 ID 集合中所有 ID 均为正整数且对应菜单真实存在（未软删除）。
        /// </summary>
        /// <param name="menuIds">待校验的菜单 ID 集合</param>
        /// <returns>表示异步校验完成的任务</returns>
        private async Task ValidateMenuIdsExistAsync(IEnumerable<long> menuIds)
        {
            // 1. 去重并短路空集合
            var idList = menuIds.Distinct().ToList();
            if (idList.Count == 0)
            {
                return;
            }

            // 2. 边界校验：所有菜单 ID 必须为正整数
            if (idList.Any(id => id <= 0))
            {
                throw new ArgumentException("菜单 ID 必须为正整数。", nameof(menuIds));
            }

            // 3. 批量反查数据库并报告所有不存在或已软删除的菜单 ID
            var menus = await _sysMenuRepository.GetByIdsAsync(idList);
            var existingIds = menus.Select(m => m.Id).ToHashSet();
            var missingIds = idList.Where(id => !existingIds.Contains(id)).ToList();
            if (missingIds.Count > 0)
            {
                throw new ArgumentException($"以下菜单 ID 不存在或已被删除：{string.Join(", ", missingIds)}。", nameof(menuIds));
            }
        }

        /// <summary>
        /// 使用 PBKDF2-SHA256 + 16 字节随机盐对密码进行不可逆哈希。
        /// </summary>
        /// <param name="password">待哈希的明文密码</param>
        /// <returns>格式化后的密码哈希字符串（格式：<c>PBKDF2$iterations$salt$hash</c>）</returns>
        private static string HashPassword(string password)
        {
            // 生成密码学安全的 16 字节随机盐，并以 100,000 次迭代派生 32 字节摘要
            const int iterations = 100_000;
            var salt = RandomNumberGenerator.GetBytes(16);
            var hash = Rfc2898DeriveBytes.Pbkdf2(
                password,
                salt,
                iterations,
                HashAlgorithmName.SHA256,
                32);

            return $"PBKDF2${iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
        }

        /// <summary>
        /// 校验明文密码与数据库存储的 PBKDF2-SHA256 哈希是否一致（使用常量时间比较防止时序攻击）。
        /// </summary>
        /// <param name="password">用户输入的明文密码</param>
        /// <param name="storedHash">数据库保存的哈希字符串（格式：<c>PBKDF2$iterations$salt$hash</c>）</param>
        /// <returns>匹配返回 <c>true</c>，否则返回 <c>false</c></returns>
        private static bool VerifyPassword(string password, string? storedHash)
        {
            // 1. 校验存储哈希非空且符合四段式 PBKDF2 格式与正整数迭代次数要求
            if (string.IsNullOrWhiteSpace(storedHash))
            {
                return false;
            }

            var parts = storedHash.Split('$');
            if (parts.Length != 4 ||
                !string.Equals(parts[0], "PBKDF2", StringComparison.Ordinal) ||
                !int.TryParse(parts[1], out var iterations) ||
                iterations <= 0)
            {
                return false;
            }

            // 2. 解码盐值与目标摘要，使用相同参数重新派生并以固定时间比对防止侧信道时序泄露
            try
            {
                var salt = Convert.FromBase64String(parts[2]);
                var expectedHash = Convert.FromBase64String(parts[3]);
                var actualHash = Rfc2898DeriveBytes.Pbkdf2(
                    password,
                    salt,
                    iterations,
                    HashAlgorithmName.SHA256,
                    expectedHash.Length);

                return CryptographicOperations.FixedTimeEquals(actualHash, expectedHash);
            }
            catch (FormatException)
            {
                return false;
            }
        }
    }
}
