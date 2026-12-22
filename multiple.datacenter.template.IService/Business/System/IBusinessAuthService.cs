using multiple.datacenter.template.Dto.Business.System;

namespace multiple.datacenter.template.IService.Business.System
{
    /// <summary>
    /// 业务用户认证服务接口：负责在业务端基于数据中心 <c>Business_User</c> 与账套 RBAC 完成登录、令牌轮换、退出登录与改密。
    /// </summary>
    public interface IBusinessAuthService
    {
        /// <summary>
        /// 获取可供业务端登录或切换选择的有效账套列表（仅返回启用且未过期的账套，支持按编码/名称关键字过滤）。
        /// </summary>
        /// <param name="keyword">可选筛选关键字（按账套编码或账套名称模糊匹配，忽略大小写）。</param>
        /// <param name="cancellationToken">异步取消令牌。</param>
        /// <returns>可选账套列表。</returns>
        Task<List<BusinessTenantOptionDto>> GetSelectableTenantsAsync(
            string? keyword = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 业务用户登录：校验账套状态、业务用户状态与密码，签发绑定账套的 JWT 访问令牌与刷新令牌，并返回当前账套菜单与权限。
        /// </summary>
        Task<BusinessLoginResultDto> LoginAsync(
            BusinessLoginRequestDto input,
            string? clientIp = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 已登录业务用户切换至指定有效账套，重新签发绑定目标账套的访问令牌与刷新令牌。
        /// </summary>
        /// <param name="businessUserId">当前登录业务用户主键 ID。</param>
        /// <param name="tenantId">目标账套编码。</param>
        /// <param name="clientIp">客户端 IP 地址。</param>
        /// <param name="cancellationToken">异步取消令牌。</param>
        /// <returns>切换账套后的新令牌、用户信息与业务权限菜单。</returns>
        Task<BusinessLoginResultDto> SwitchTenantAsync(
            long businessUserId,
            string tenantId,
            string? clientIp = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 使用刷新令牌轮换新的访问令牌与刷新令牌（支持单次消费与复用检测）。
        /// </summary>
        Task<BusinessLoginResultDto> RefreshTokenAsync(
            string refreshToken,
            string? clientIp = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 业务用户退出登录：递增令牌版本号并吊销该用户全部刷新令牌，同时失效安全快照缓存。
        /// </summary>
        Task LogoutAsync(
            long businessUserId,
            string? clientIp = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 获取当前登录业务用户的基础信息及角色/权限摘要。
        /// </summary>
        Task<BusinessCurrentUserDto> GetCurrentUserAsync(
            long businessUserId,
            string tenantId,
            CancellationToken cancellationToken = default);
    }
}
