using multiple.datacenter.template.Domain.SystemEntities;
using multiple.datacenter.template.Dto.System;

namespace multiple.datacenter.template.IService.System
{
    /// <summary>
    /// 系统账套服务接口（数据中心表 Sys_Tenant）。
    /// 常规增删改查已由 <see cref="IBaseService{TEntity, SearchTEntityDto, ResultTEntityDto, SaveTEntityDto}"/> 提供，
    /// 并扩展账套启停控制、独立数据库初始化/同步业务表以及连接连通性测试能力。
    /// </summary>
    public interface ISysTenantService
        : IBaseService<SysTenant, SysTenantSearchDto, SysTenantResultDto, SysTenantSaveDto>
    {
        /// <summary>
        /// 设置指定账套的启用或禁用状态，并立即刷新运行时多租户缓存。
        /// </summary>
        /// <param name="id">账套主键 ID。</param>
        /// <param name="isEnabled">目标状态（<c>true</c>-启用，<c>false</c>-禁用）。</param>
        /// <param name="cancellationToken">异步取消令牌。</param>
        /// <returns>状态变更后的账套详情 DTO；账套不存在或已软删除时返回 <c>null</c>。</returns>
        Task<SysTenantResultDto?> SetEnabledAsync(
            long id,
            bool isEnabled,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 批量设置多个账套的启用或禁用状态，并立即刷新运行时多租户缓存。
        /// </summary>
        /// <param name="ids">目标账套主键 ID 集合。</param>
        /// <param name="isEnabled">目标状态（<c>true</c>-启用，<c>false</c>-禁用）。</param>
        /// <param name="cancellationToken">异步取消令牌。</param>
        /// <returns>实际更新的账套条数。</returns>
        Task<int> SetEnabledBatchAsync(
            IEnumerable<long> ids,
            bool isEnabled,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 为指定账套创建物理数据库（若不存在）并同步全部业务实体表结构（幂等操作）。
        /// </summary>
        /// <param name="id">账套主键 ID。</param>
        /// <param name="cancellationToken">异步取消令牌。</param>
        /// <returns>初始化结果 DTO；账套不存在或已软删除时返回 <c>null</c>。</returns>
        Task<SysTenantInitResultDto?> InitializeDatabaseAsync(
            long id,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 测试指定账套独立数据库的连接连通性。
        /// </summary>
        /// <param name="id">账套主键 ID。</param>
        /// <param name="cancellationToken">异步取消令牌。</param>
        /// <returns>连通性测试结果 DTO；账套不存在或已软删除时返回 <c>null</c>。</returns>
        Task<SysTenantConnectionTestResultDto?> TestConnectionAsync(
            long id,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 保存前测试目标数据库服务器连接连通性与数据库账号密码有效性（支持默认服务器与自定义其他服务器）。
        /// </summary>
        /// <param name="input">待测试的服务器与凭证配置入参。</param>
        /// <param name="cancellationToken">异步取消令牌。</param>
        /// <returns>连通性测试结果 DTO。</returns>
        Task<SysTenantConnectionTestResultDto> TestConnectionAsync(
            SysTenantConnectionTestRequestDto input,
            CancellationToken cancellationToken = default);
    }
}
