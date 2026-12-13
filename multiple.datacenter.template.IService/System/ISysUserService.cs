using multiple.datacenter.template.Domain.SystemEntities;
using multiple.datacenter.template.Dto.System;

namespace multiple.datacenter.template.IService.System
{
    /// <summary>
    /// 系统用户服务接口（数据中心表）。
    /// 常规增删改查已由 <see cref="IBaseService{TEntity, SearchTEntityDto, ResultTEntityDto, SaveTEntityDto}"/> 提供，
    /// 并扩展用户登录、刷新令牌轮换、退出登录、修改/重置密码以及用户角色与菜单关联能力。
    /// </summary>
    public interface ISysUserService
        : IBaseService<SysUser, SysUserSearchDto, SysUserResultDto, SysUserSaveDto>
    {
        /// <summary>
        /// 校验系统用户登录凭证，成功后更新登录次数、最近登录时间与最近登录 IP，并签发访问令牌与刷新令牌。
        /// </summary>
        /// <param name="input">登录入参（登录名、密码及可选账套 ID）</param>
        /// <param name="clientIp">客户端 IP 地址（可选）</param>
        /// <param name="tenantId">已校验通过的账套（租户）ID（可选，非空时写入 JWT Claim）</param>
        /// <param name="tenantClaimType">JWT 中存放租户 ID 的 Claim 名称（可选）</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>包含访问令牌、刷新令牌、过期时间、用户信息、角色及菜单权限的登录结果</returns>
        Task<SysUserLoginResultDto> LoginAsync(
            SysUserLoginDto input,
            string? clientIp = null,
            string? tenantId = null,
            string? tenantClaimType = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 使用刷新令牌轮换新的访问令牌与刷新令牌（旧刷新令牌单次消费并立即吊销）。
        /// </summary>
        /// <param name="refreshToken">客户端持有的有效刷新令牌明文。</param>
        /// <param name="clientIp">本次刷新请求的客户端 IP 地址（可选，用于审计记录）。</param>
        /// <param name="tenantClaimType">JWT 中存放租户 ID 的 Claim 名称（可选，用于在续签时延续原账套上下文）。</param>
        /// <param name="cancellationToken">异步取消令牌。</param>
        /// <returns>包含新签发的访问令牌、刷新令牌、过期时间以及最新用户与权限信息的登录结果。</returns>
        Task<SysUserLoginResultDto> RefreshTokenAsync(
            string refreshToken,
            string? clientIp = null,
            string? tenantClaimType = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 退出登录：递增用户令牌版本号并吊销该用户全部刷新令牌，使既有访问令牌立即失效。
        /// </summary>
        /// <param name="userId">待登出的用户主键 ID。</param>
        /// <param name="clientIp">本次登出请求的客户端 IP 地址（可选）。</param>
        /// <param name="cancellationToken">异步取消令牌。</param>
        /// <returns>表示异步登出操作完成的任务。</returns>
        Task LogoutAsync(
            long userId,
            string? clientIp = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 当前登录用户修改密码：校验原密码后更新哈希、递增令牌版本号并吊销刷新令牌。
        /// </summary>
        /// <param name="userId">当前登录用户的主键 ID。</param>
        /// <param name="input">修改密码入参（包含原密码与新密码）。</param>
        /// <param name="clientIp">发起修改密码请求的客户端 IP 地址（可选）。</param>
        /// <param name="cancellationToken">异步取消令牌。</param>
        /// <returns>表示异步修改密码操作完成的任务。</returns>
        Task ChangePasswordAsync(
            long userId,
            ChangePasswordDto input,
            string? clientIp = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 管理员重置指定用户密码：更新密码哈希、递增令牌版本号并吊销该用户刷新令牌。
        /// </summary>
        /// <param name="userId">被重置密码的目标用户主键 ID。</param>
        /// <param name="input">管理员重置密码入参（包含新密码）。</param>
        /// <param name="clientIp">发起重置请求的客户端 IP 地址（可选）。</param>
        /// <param name="cancellationToken">异步取消令牌。</param>
        /// <returns>表示异步重置密码操作完成的任务。</returns>
        Task ResetPasswordAsync(
            long userId,
            ResetPasswordDto input,
            string? clientIp = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 获取指定用户已关联的角色列表。
        /// </summary>
        /// <param name="userId">用户主键 ID。</param>
        /// <param name="cancellationToken">异步取消令牌。</param>
        /// <returns>该用户当前拥有的角色结果 DTO 列表。</returns>
        Task<List<SysRoleResultDto>> GetUserRolesAsync(long userId, CancellationToken cancellationToken = default);

        /// <summary>
        /// 为指定用户分配角色（全量覆盖用户角色关联）。
        /// </summary>
        /// <param name="userId">目标用户主键 ID。</param>
        /// <param name="roleIds">待分配的角色主键 ID 集合（传空集合时清空该用户全部角色）。</param>
        /// <param name="cancellationToken">异步取消令牌。</param>
        /// <returns>分配完成后该用户最新关联的角色结果 DTO 列表。</returns>
        Task<List<SysRoleResultDto>> AssignRolesAsync(
            long userId,
            IEnumerable<long> roleIds,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 获取指定用户的角色与菜单权限汇总（合并角色继承菜单与用户直接关联菜单）。
        /// </summary>
        /// <param name="userId">用户主键 ID。</param>
        /// <param name="cancellationToken">异步取消令牌。</param>
        /// <returns>包含角色集合、全部权限码集合、按钮权限码集合、菜单平铺列表及菜单树的权限汇总 DTO。</returns>
        Task<SysUserPermissionResultDto> GetUserPermissionsAsync(
            long userId,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 为指定用户直接分配菜单（全量覆盖 <c>Sys_User_Menu</c> 关联）。
        /// </summary>
        /// <param name="userId">目标用户主键 ID。</param>
        /// <param name="menuIds">待直接分配给用户的菜单主键 ID 集合（传空集合时清空用户直属菜单）。</param>
        /// <param name="cancellationToken">异步取消令牌。</param>
        /// <returns>分配完成后该用户最新的角色与菜单权限汇总 DTO。</returns>
        Task<SysUserPermissionResultDto> AssignMenusAsync(
            long userId,
            IEnumerable<long> menuIds,
            CancellationToken cancellationToken = default);
    }
}
