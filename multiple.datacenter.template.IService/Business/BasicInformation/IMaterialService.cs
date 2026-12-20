using multiple.datacenter.template.Domain.BusinessEntities.BasicInformation;
using multiple.datacenter.template.Domain.SystemEntities;
using multiple.datacenter.template.Dto.Business.BasicInformation;
using multiple.datacenter.template.Dto.System;
using System;
using System.Collections.Generic;
using System.Text;

namespace multiple.datacenter.template.IService.Business.BasicInformation
{
    public interface IMaterialService : IBaseService<Material, MaterialSearchDto, MaterialResultDto, MaterialSaveDto>
    {
        /// <summary>
        /// 设置指定业务用户的启用或禁用状态。
        /// </summary>
        /// <param name="id">用户主键 ID。</param>
        /// <param name="isEnabled">目标状态（<c>true</c>-启用，<c>false</c>-禁用）。</param>
        /// <param name="cancellationToken">异步取消令牌。</param>
        /// <returns>状态变更后的用户详情 DTO；用户不存在或已软删除时返回 <c>null</c>。</returns>
        Task<MaterialResultDto?> SetEnabledAsync(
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
