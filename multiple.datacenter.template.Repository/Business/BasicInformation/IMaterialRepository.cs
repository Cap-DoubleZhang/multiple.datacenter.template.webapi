using multiple.datacenter.template.Domain.BusinessEntities.BasicInformation;
using multiple.datacenter.template.Domain.SystemEntities;
using System;
using System.Collections.Generic;
using System.Text;

namespace multiple.datacenter.template.Repository.Business.BasicInformation
{
    public interface IMaterialRepository : IBaseRepository<Material>
    {
        /// <summary>
        /// 局部更新单个物料的启用/禁用状态并记录修改审计信息。
        /// </summary>
        /// <param name="id">物料主键 ID。</param>
        /// <param name="isEnabled">目标启用状态（<c>true</c>-启用，<c>false</c>-禁用）。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>更新成功返回 <c>true</c>；记录不存在或已软删除返回 <c>false</c>。</returns>
        Task<bool> UpdateEnabledStatusAsync(
            long id,
            bool isEnabled,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 批量局部更新多个物料的启用/禁用状态并记录修改审计信息。
        /// </summary>
        /// <param name="ids">目标物料主键 ID 集合。</param>
        /// <param name="isEnabled">目标启用状态（<c>true</c>-启用，<c>false</c>-禁用）。</param>
        /// <param name="cancellationToken">异步操作取消令牌。</param>
        /// <returns>实际更新的物料记录数。</returns>
        Task<int> UpdateEnabledStatusBatchAsync(
            IEnumerable<long> ids,
            bool isEnabled,
            CancellationToken cancellationToken = default);
    }
}
