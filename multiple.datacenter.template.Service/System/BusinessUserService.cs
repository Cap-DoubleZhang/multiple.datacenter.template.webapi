using SqlSugar;
using System.Linq.Expressions;
using System.Security.Cryptography;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Core.UnitOfWork;
using multiple.datacenter.template.Domain.SystemEntities;
using multiple.datacenter.template.Dto.System;
using multiple.datacenter.template.IService.System;
using multiple.datacenter.template.Repository.Business.System;
using multiple.datacenter.template.Repository.System;

namespace multiple.datacenter.template.Service.System
{
    /// <summary>
    /// 业务用户服务实现（操作数据中心库中的 Business_User 表）。
    /// 常规 CRUD 流程复用 <see cref="BaseService{TEntity, SearchTEntityDto, ResultTEntityDto, SaveTEntityDto}"/>，
    /// 并提供密码安全哈希、登录名唯一性校验以及单个/批量启用禁用状态管理能力。
    /// </summary>
    public class BusinessUserService
        : BaseService<BusinessUser, BusinessUserSearchDto, BusinessUserResultDto, BusinessUserSaveDto>,
          IBusinessUserService
    {
        /// <summary>
        /// 业务用户仓储实例。
        /// </summary>
        private readonly IBusinessUserRepository _businessUserRepository;

        /// <summary>
        /// 业务用户刷新令牌仓储实例（用于禁用、改密或删除用户时即时吊销全部刷新令牌）。
        /// </summary>
        private readonly IBusinessRefreshTokenRepository? _businessRefreshTokenRepository;

        /// <summary>
        /// 业务用户-角色关联仓储实例（删除业务用户时级联清理）。
        /// </summary>
        private readonly IBusinessUserRoleRepository? _businessUserRoleRepository;

        /// <summary>
        /// 业务用户-菜单关联仓储实例（删除业务用户时级联清理）。
        /// </summary>
        private readonly IBusinessUserMenuRepository? _businessUserMenuRepository;

        /// <summary>
        /// 工作单元实例（可选）。
        /// </summary>
        private readonly IUnitOfWork? _unitOfWork;

        /// <summary>
        /// 安全快照缓存服务（可选，用于单进程或宿主内即时失效缓存）。
        /// </summary>
        private readonly IUserSecurityService? _userSecurityService;

        /// <summary>
        /// 初始化业务用户服务实例。
        /// </summary>
        public BusinessUserService(
            IBusinessUserRepository businessUserRepository,
            IBusinessRefreshTokenRepository? businessRefreshTokenRepository = null,
            IBusinessUserRoleRepository? businessUserRoleRepository = null,
            IBusinessUserMenuRepository? businessUserMenuRepository = null,
            IUnitOfWork? unitOfWork = null,
            IUserSecurityService? userSecurityService = null)
            : base(businessUserRepository)
        {
            _businessUserRepository = businessUserRepository;
            _businessRefreshTokenRepository = businessRefreshTokenRepository;
            _businessUserRoleRepository = businessUserRoleRepository;
            _businessUserMenuRepository = businessUserMenuRepository;
            _unitOfWork = unitOfWork;
            _userSecurityService = userSecurityService;
        }

        /// <summary>
        /// 设置指定业务用户的启用或禁用状态。
        /// </summary>
        /// <param name="id">用户主键 ID</param>
        /// <param name="isEnabled">目标状态（<c>true</c>-启用，<c>false</c>-禁用）</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>更新后的用户结果 DTO；用户不存在或已软删除时返回 <c>null</c></returns>
        public async Task<BusinessUserResultDto?> SetEnabledAsync(
            long id,
            bool isEnabled,
            CancellationToken cancellationToken = default)
        {
            // 1. 局部更新启用/禁用状态（禁用时自动递增 TokenVersion），未命中有效记录时直接返回 null
            var updated = await _businessUserRepository.UpdateEnabledStatusAsync(id, isEnabled, cancellationToken);
            if (!updated)
            {
                return null;
            }

            if (!isEnabled && _businessRefreshTokenRepository is not null)
            {
                await _businessRefreshTokenRepository.RevokeAllByUserIdAsync(id, cancellationToken: cancellationToken);
            }

            _userSecurityService?.InvalidateUser(id);

            // 2. 回查最新记录（含已更新的 UpdateBy 与 UpdateTime）返回
            return await GetByIdAsync(id, cancellationToken);
        }

        /// <summary>
        /// 批量设置多个业务用户的启用或禁用状态。
        /// </summary>
        /// <param name="ids">目标用户主键 ID 集合</param>
        /// <param name="isEnabled">目标状态（<c>true</c>-启用，<c>false</c>-禁用）</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>实际更新的用户条数</returns>
        public async Task<int> SetEnabledBatchAsync(
            IEnumerable<long> ids,
            bool isEnabled,
            CancellationToken cancellationToken = default)
        {
            // 1. 去重并短路空集合
            var idList = (ids ?? []).Distinct().ToList();
            if (idList.Count == 0)
            {
                return 0;
            }

            // 2. 校验所有目标主键均为正整数
            if (idList.Any(id => id <= 0))
            {
                throw new ArgumentException("用户 ID 必须为正整数。", nameof(ids));
            }

            var affected = await _businessUserRepository.UpdateEnabledStatusBatchAsync(idList, isEnabled, cancellationToken);
            if (affected > 0)
            {
                if (!isEnabled && _businessRefreshTokenRepository is not null)
                {
                    await _businessRefreshTokenRepository.RevokeAllByUserIdsAsync(idList, cancellationToken: cancellationToken);
                }

                _userSecurityService?.InvalidateUsers(idList);
            }

            return affected;
        }

        /// <summary>
        /// 更新业务用户信息；若禁用账号或修改密码则自动吊销刷新令牌并失效安全缓存。
        /// </summary>
        public override async Task<BusinessUserResultDto?> UpdateAsync(
            long id,
            BusinessUserSaveDto input,
            CancellationToken cancellationToken = default)
        {
            var updated = await base.UpdateAsync(id, input, cancellationToken);
            if (updated is not null)
            {
                if ((!input.IsEnabled || !string.IsNullOrWhiteSpace(input.UserPassword)) &&
                    _businessRefreshTokenRepository is not null)
                {
                    await _businessRefreshTokenRepository.RevokeAllByUserIdAsync(id, cancellationToken: cancellationToken);
                }

                _userSecurityService?.InvalidateUser(id);
            }

            return updated;
        }

        /// <summary>
        /// 软删除单个业务用户，并级联清理其角色/菜单绑定、吊销全部刷新令牌及失效安全缓存。
        /// </summary>
        public override async Task<bool> DeleteAsync(long id, CancellationToken cancellationToken = default)
        {
            async Task<bool> DoDeleteAsync()
            {
                var deleted = await base.DeleteAsync(id, cancellationToken);
                if (deleted)
                {
                    if (_businessUserRoleRepository is not null)
                    {
                        await _businessUserRoleRepository.SoftDeleteByUserIdsAsync([id]);
                    }

                    if (_businessUserMenuRepository is not null)
                    {
                        await _businessUserMenuRepository.SoftDeleteByUserIdsAsync([id]);
                    }

                    if (_businessRefreshTokenRepository is not null)
                    {
                        await _businessRefreshTokenRepository.RevokeAllByUserIdAsync(id, cancellationToken: cancellationToken);
                    }
                }

                return deleted;
            }

            var result = _unitOfWork is not null
                ? await _unitOfWork.ExecuteInDataCenterTransactionAsync(DoDeleteAsync, cancellationToken)
                : await DoDeleteAsync();

            if (result)
            {
                _userSecurityService?.InvalidateUser(id);
            }

            return result;
        }

        /// <summary>
        /// 批量软删除业务用户，并级联清理角色/菜单绑定、吊销对应全部刷新令牌及失效安全缓存。
        /// </summary>
        public override async Task<int> DeleteBatchAsync(
            IEnumerable<long> ids,
            CancellationToken cancellationToken = default)
        {
            var idList = (ids ?? []).Distinct().ToList();
            if (idList.Count == 0)
            {
                return 0;
            }

            async Task<int> DoDeleteBatchAsync()
            {
                var deletedCount = await base.DeleteBatchAsync(idList, cancellationToken);
                if (deletedCount > 0)
                {
                    if (_businessUserRoleRepository is not null)
                    {
                        await _businessUserRoleRepository.SoftDeleteByUserIdsAsync(idList);
                    }

                    if (_businessUserMenuRepository is not null)
                    {
                        await _businessUserMenuRepository.SoftDeleteByUserIdsAsync(idList);
                    }

                    if (_businessRefreshTokenRepository is not null)
                    {
                        await _businessRefreshTokenRepository.RevokeAllByUserIdsAsync(idList, cancellationToken: cancellationToken);
                    }
                }

                return deletedCount;
            }

            var count = _unitOfWork is not null
                ? await _unitOfWork.ExecuteInDataCenterTransactionAsync(DoDeleteBatchAsync, cancellationToken)
                : await DoDeleteBatchAsync();

            if (count > 0)
            {
                _userSecurityService?.InvalidateUsers(idList);
            }

            return count;
        }

        /// <summary>
        /// 构造业务用户分页查询的动态筛选条件（支持关键字、登录名、姓名、手机号、邮箱模糊查询及启用状态筛选）。
        /// </summary>
        /// <param name="search">业务用户查询条件 DTO</param>
        /// <returns>组合后的筛选条件表达式</returns>
        protected override Expression<Func<BusinessUser, bool>>? BuildQueryExpression(BusinessUserSearchDto search)
        {
            var exp = Expressionable.Create<BusinessUser>();

            // 综合关键字模糊匹配登录名、姓名、手机号和邮箱
            if (!string.IsNullOrWhiteSpace(search.Keyword))
            {
                var keyword = search.Keyword.Trim();
                exp.And(u =>
                    u.UserLoginName.Contains(keyword) ||
                    (u.UserShowName != null && u.UserShowName.Contains(keyword)) ||
                    (u.Phone != null && u.Phone.Contains(keyword)) ||
                    (u.Email != null && u.Email.Contains(keyword)));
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

            if (!string.IsNullOrWhiteSpace(search.Phone))
            {
                var phone = search.Phone.Trim();
                exp.And(u => u.Phone != null && u.Phone.Contains(phone));
            }

            if (!string.IsNullOrWhiteSpace(search.Email))
            {
                var email = search.Email.Trim();
                exp.And(u => u.Email != null && u.Email.Contains(email));
            }

            if (search.IsEnabled.HasValue)
            {
                exp.And(u => u.IsEnabled == search.IsEnabled.Value);
            }

            return exp.ToExpression();
        }

        /// <summary>
        /// 新增前校验：登录名与密码必填（密码不少于 6 位），且登录名在数据中心库中唯一。
        /// </summary>
        /// <param name="input">新增用户入参 DTO</param>
        /// <returns>表示异步校验完成的任务</returns>
        protected override async Task ValidateCreateAsync(BusinessUserSaveDto input)
        {
            var loginName = input.UserLoginName?.Trim();
            if (string.IsNullOrWhiteSpace(loginName))
            {
                throw new ArgumentException("用户登录名不能为空。", nameof(input.UserLoginName));
            }

            if (string.IsNullOrWhiteSpace(input.UserPassword))
            {
                throw new ArgumentException("新增业务用户时密码不能为空。", nameof(input.UserPassword));
            }

            if (input.UserPassword.Length < 6)
            {
                throw new ArgumentException("用户密码长度不能少于 6 位。", nameof(input.UserPassword));
            }

            if (await _businessUserRepository.ExistsLoginNameAsync(loginName))
            {
                throw new InvalidOperationException($"业务用户登录名 '{loginName}' 已存在。");
            }
        }

        /// <summary>
        /// 构造待新增的业务用户实体，并对明文密码进行 PBKDF2-SHA256 加盐哈希。
        /// </summary>
        /// <param name="input">新增用户入参 DTO</param>
        /// <returns>构造完成的业务用户实体</returns>
        protected override Task<BusinessUser> MapToCreateEntityAsync(BusinessUserSaveDto input)
        {
            var entity = new BusinessUser
            {
                UserLoginName = input.UserLoginName.Trim(),
                UserPassword = HashPassword(input.UserPassword!),
                UserShowName = NormalizeOptional(input.UserShowName),
                Phone = NormalizeOptional(input.Phone),
                Email = NormalizeOptional(input.Email),
                IsEnabled = input.IsEnabled,
                Descripts = NormalizeOptional(input.Descripts)
            };

            return Task.FromResult(entity);
        }

        /// <summary>
        /// 修改前校验：登录名必填且不与其他未删除业务用户冲突；如提供新密码则校验长度不少于 6 位。
        /// </summary>
        /// <param name="id">待修改用户的主键 ID</param>
        /// <param name="input">修改用户入参 DTO</param>
        /// <param name="existing">数据库中现有的用户实体</param>
        /// <returns>表示异步校验完成的任务</returns>
        protected override async Task ValidateUpdateAsync(
            long id,
            BusinessUserSaveDto input,
            BusinessUser existing)
        {
            var loginName = input.UserLoginName?.Trim();
            if (string.IsNullOrWhiteSpace(loginName))
            {
                throw new ArgumentException("用户登录名不能为空。", nameof(input.UserLoginName));
            }

            if (!string.IsNullOrWhiteSpace(input.UserPassword) && input.UserPassword.Length < 6)
            {
                throw new ArgumentException("用户密码长度不能少于 6 位。", nameof(input.UserPassword));
            }

            if (await _businessUserRepository.ExistsLoginNameAsync(loginName, excludeId: id))
            {
                throw new InvalidOperationException($"业务用户登录名 '{loginName}' 已被其他用户使用。");
            }
        }

        /// <summary>
        /// 将修改入参写入现有业务用户实体；未传入新密码时保持原密码哈希不变。
        /// </summary>
        /// <param name="input">修改用户入参 DTO</param>
        /// <param name="existing">数据库中现有的用户实体</param>
        /// <returns>表示异步赋值完成的任务</returns>
        protected override Task ApplyUpdateAsync(BusinessUserSaveDto input, BusinessUser existing)
        {
            existing.UserLoginName = input.UserLoginName.Trim();
            existing.UserShowName = NormalizeOptional(input.UserShowName);
            existing.Phone = NormalizeOptional(input.Phone);
            existing.Email = NormalizeOptional(input.Email);
            existing.IsEnabled = input.IsEnabled;
            existing.Descripts = NormalizeOptional(input.Descripts);

            // 仅当调用方显式提供非空新密码时重新计算哈希，并递增令牌版本号使旧令牌立即失效
            var shouldBumpTokenVersion = !input.IsEnabled && existing.IsEnabled;
            if (!string.IsNullOrWhiteSpace(input.UserPassword))
            {
                existing.UserPassword = HashPassword(input.UserPassword);
                shouldBumpTokenVersion = true;
            }

            if (shouldBumpTokenVersion)
            {
                existing.TokenVersion = existing.TokenVersion <= 0 ? 2 : existing.TokenVersion + 1;
            }

            return Task.CompletedTask;
        }

        /// <summary>
        /// 规范化可选文本字段：去除首尾空白，若结果为空白则转为 <c>null</c>。
        /// </summary>
        /// <param name="value">原始字符串值</param>
        /// <returns>裁剪后的非空字符串或 <c>null</c></returns>
        private static string? NormalizeOptional(string? value)
        {
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }

        /// <summary>
        /// 使用 PBKDF2-SHA256 + 16 字节随机盐对密码进行不可逆哈希。
        /// </summary>
        /// <param name="password">待哈希的明文密码</param>
        /// <returns>格式化后的密码哈希字符串（格式：<c>PBKDF2$iterations$salt$hash</c>）</returns>
        private static string HashPassword(string password)
        {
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
    }
}
