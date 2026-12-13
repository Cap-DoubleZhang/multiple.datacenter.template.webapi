using multiple.datacenter.template.Domain.SystemEntities;

namespace multiple.datacenter.template.Repository.System
{
    /// <summary>
    /// 系统角色仓储接口（数据中心表），定义角色编码查询、唯一性校验及批量有序查询契约。
    /// </summary>
    public interface ISysRoleRepository : IBaseRepository<SysRole>
    {
        /// <summary>
        /// 按角色编码查询未软删除的角色记录。
        /// </summary>
        /// <param name="roleCode">角色唯一编码（实现中会自动去除首尾空白字符）。</param>
        /// <returns>匹配的角色实体；若不存在则返回 <c>null</c>。</returns>
        Task<SysRole?> GetByRoleCodeAsync(string roleCode);

        /// <summary>
        /// 判断角色编码是否已存在（可排除指定角色 ID，用于编辑更新时的唯一性校验）。
        /// </summary>
        /// <param name="roleCode">待检查的角色编码。</param>
        /// <param name="excludeId">需要排除的角色主键 ID；为 <c>null</c> 时检查全部未删除角色。</param>
        /// <returns>编码已存在返回 <c>true</c>，否则返回 <c>false</c>。</returns>
        Task<bool> ExistsRoleCodeAsync(string roleCode, long? excludeId = null);

        /// <summary>
        /// 按主键集合查询未软删除的角色列表（按排序号升序、创建时间倒序排列）。
        /// </summary>
        /// <param name="roleIds">角色主键 ID 集合。</param>
        /// <param name="onlyEnabled">是否仅返回启用状态的角色；默认 <c>false</c> 返回全部状态。</param>
        /// <returns>有序的角色实体列表。</returns>
        Task<List<SysRole>> GetByIdsAsync(IEnumerable<long> roleIds, bool onlyEnabled = false);
    }
}
