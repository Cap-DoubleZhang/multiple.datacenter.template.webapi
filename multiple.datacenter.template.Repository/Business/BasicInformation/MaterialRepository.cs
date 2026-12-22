using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Domain.BusinessEntities.BasicInformation;
using SqlSugar;

namespace multiple.datacenter.template.Repository.Business.BasicInformation
{
    public class MaterialRepository : BaseRepository<Material>, IMaterialRepository
    {
        public MaterialRepository(ISqlSugarClient db, ICurrentUser? currentUser = null) : base(db, currentUser)
        {
        }

        public async Task<bool> UpdateEnabledStatusAsync(long id, bool isEnabled, CancellationToken cancellationToken = default)
        {
            var now = DateTime.Now;
            var operatorId = CurrentUser?.UserId;

            // 仅局部更新启用状态及审计字段
            var rows = await Db.Updateable<Material>()
                .SetColumns(u => new Material
                {
                    IsEnabled = isEnabled,
                    UpdateBy = operatorId,
                    UpdateTime = now
                })
                .Where(u => u.Id == id && !u.IsDeleted)
                .ExecuteCommandAsync(cancellationToken);

            return rows > 0;
        }

        public async Task<int> UpdateEnabledStatusBatchAsync(IEnumerable<long> ids, bool isEnabled, CancellationToken cancellationToken = default)
        {
            var idList = ids.Distinct().ToList();
            if (idList.Count == 0)
            {
                return 0;
            }

            var now = DateTime.Now;
            var operatorId = CurrentUser?.UserId;

            return await Db.Updateable<Material>()
                .SetColumns(u => new Material
                {
                    IsEnabled = isEnabled,
                    UpdateBy = operatorId,
                    UpdateTime = now
                })
                .Where(u => idList.Contains(u.Id) && !u.IsDeleted)
                .ExecuteCommandAsync(cancellationToken);
        }
    }
}
