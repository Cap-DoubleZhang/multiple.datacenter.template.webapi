using multiple.datacenter.template.Domain.SystemEntities;
using multiple.datacenter.template.Dto.System;

namespace multiple.datacenter.template.IService.System
{
    /// <summary>
    /// 业务用户服务接口（数据中心表）。
    /// 常规增删改查已由 <see cref="IBaseService{TEntity, SearchTEntityDto, ResultTEntityDto, SaveTEntityDto}"/> 提供，
    /// 并扩展单个及批量启用/禁用状态管理能力。
    /// </summary>
    public interface IBusinessUserService
        : IBaseService<BusinessUser, BusinessUserSearchDto, BusinessUserResultDto, BusinessUserSaveDto>
    {
        /// <summary>
        /// 设置指定业务用户的启用或禁用状态。
        /// </summary>
        /// <param name="id">用户主键 ID。</param>
        /// <param name="isEnabled">目标状态（<c>true</c>-启用，<c>false</c>-禁用）。</param>
        /// <param name="cancellationToken">异步取消令牌。</param>
        /// <returns>状态变更后的用户详情 DTO；用户不存在或已软删除时返回 <c>null</c>。</returns>
        Task<BusinessUserResultDto?> SetEnabledAsync(
            long id,
            bool isEnabled,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 批量设置多个业务用户的启用或禁用状态。
        /// </summary>
        /// <param name="ids">目标用户主键 ID 集合。</param>
        /// <param name="isEnabled">目标状态（<c>true</c>-启用，<c>false</c>-禁用）。</param>
        /// <param name="cancellationToken">异步取消令牌。</param>
        /// <returns>实际更新的用户条数。</returns>
        Task<int> SetEnabledBatchAsync(
            IEnumerable<long> ids,
            bool isEnabled,
            CancellationToken cancellationToken = default);
    }
}
