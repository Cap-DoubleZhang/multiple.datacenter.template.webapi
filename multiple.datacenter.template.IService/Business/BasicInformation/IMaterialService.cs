using multiple.datacenter.template.Domain.BusinessEntities.BasicInformation;
using multiple.datacenter.template.Dto.Business.BasicInformation;

namespace multiple.datacenter.template.IService.Business.BasicInformation
{
    public interface IMaterialService : IBaseService<Material, MaterialSearchDto, MaterialResultDto, MaterialSaveDto>
    {
        /// <summary>
        /// 设置指定物料的启用或禁用状态。
        /// </summary>
        /// <param name="id">物料主键 ID。</param>
        /// <param name="isEnabled">目标状态（<c>true</c>-启用，<c>false</c>-禁用）。</param>
        /// <param name="cancellationToken">异步取消令牌。</param>
        /// <returns>状态变更后的物料详情 DTO；物料不存在或已软删除时返回 <c>null</c>。</returns>
        Task<MaterialResultDto?> SetEnabledAsync(
            long id,
            bool isEnabled,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 批量设置多个物料的启用或禁用状态。
        /// </summary>
        /// <param name="ids">目标物料主键 ID 集合。</param>
        /// <param name="isEnabled">目标状态（<c>true</c>-启用，<c>false</c>-禁用）。</param>
        /// <param name="cancellationToken">异步取消令牌。</param>
        /// <returns>实际更新的物料条数。</returns>
        Task<int> SetEnabledBatchAsync(
            IEnumerable<long> ids,
            bool isEnabled,
            CancellationToken cancellationToken = default);
    }
}
