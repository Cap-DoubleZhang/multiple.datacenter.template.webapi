using multiple.datacenter.template.Domain.BusinessEntities.BasicInformation;
using multiple.datacenter.template.Domain.SystemEntities;
using multiple.datacenter.template.Dto.Business.BasicInformation;
using multiple.datacenter.template.Dto.System;
using multiple.datacenter.template.IService.Business.BasicInformation;
using multiple.datacenter.template.IService.System;
using multiple.datacenter.template.Repository.Business.BasicInformation;
using multiple.datacenter.template.Repository.System;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;

namespace multiple.datacenter.template.Service.Business.BasicInformation
{
    public class MaterialService : BaseService<Material, MaterialSearchDto, MaterialResultDto, MaterialSaveDto>,
          IMaterialService
    {
        /// <summary>
        /// 业务用户仓储实例。
        /// </summary>
        private readonly IMaterialRepository _materialRepository;

        /// <summary>
        /// 初始化业务用户服务实例。
        /// </summary>
        /// <param name="materialRepository">业务用户仓储</param>
        public MaterialService(IMaterialRepository materialRepository)
            : base(materialRepository)
        {
            _materialRepository = materialRepository;
        }

        public async Task<MaterialResultDto?> SetEnabledAsync(long id, bool isEnabled, CancellationToken cancellationToken = default)
        {
            // 1. 局部更新启用/禁用状态，未命中有效记录时直接返回 null
            var updated = await _materialRepository.UpdateEnabledStatusAsync(id, isEnabled, cancellationToken);
            if (!updated)
            {
                return null;
            }

            // 2. 回查最新记录（含已更新的 UpdateBy 与 UpdateTime）返回
            return await GetByIdAsync(id, cancellationToken);
        }

        public async Task<int> SetEnabledBatchAsync(IEnumerable<long> ids, bool isEnabled, CancellationToken cancellationToken = default)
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

            return await _materialRepository.UpdateEnabledStatusBatchAsync(idList, isEnabled, cancellationToken);
        }
    }
}
