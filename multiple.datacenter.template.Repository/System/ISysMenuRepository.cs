using multiple.datacenter.template.Domain.SystemEntities;

namespace multiple.datacenter.template.Repository.System
{
    /// <summary>
    /// 系统菜单仓储接口（数据中心表），定义菜单编码校验、树形子级检查及有序批量查询契约。
    /// </summary>
    public interface ISysMenuRepository : IBaseRepository<SysMenu>
    {
        /// <summary>
        /// 按菜单编码查询未软删除的菜单记录。
        /// </summary>
        /// <param name="menuCode">菜单唯一编码（实现中会自动去除首尾空白字符）。</param>
        /// <returns>匹配的菜单实体；若不存在则返回 <c>null</c>。</returns>
        Task<SysMenu?> GetByMenuCodeAsync(string menuCode);

        /// <summary>
        /// 判断指定菜单编码是否已存在（可排除指定菜单 ID，用于编辑更新时的唯一性校验）。
        /// </summary>
        /// <param name="menuCode">待检查的菜单编码。</param>
        /// <param name="excludeId">需要排除的菜单主键 ID；为 <c>null</c> 时检查全部未删除菜单。</param>
        /// <returns>编码已存在返回 <c>true</c>，否则返回 <c>false</c>。</returns>
        Task<bool> ExistsMenuCodeAsync(string menuCode, long? excludeId = null);

        /// <summary>
        /// 判断指定父级菜单下是否存在未软删除的子菜单。
        /// </summary>
        /// <param name="parentId">父菜单主键 ID。</param>
        /// <returns>存在子菜单返回 <c>true</c>，否则返回 <c>false</c>。</returns>
        Task<bool> HasChildrenAsync(long parentId);

        /// <summary>
        /// 判断指定菜单集合中是否存在任意未软删除的外部子菜单（排除集合自身包含的节点，常用于批量删除前校验）。
        /// </summary>
        /// <param name="parentIds">待检查的菜单主键 ID 集合。</param>
        /// <returns>存在集合之外的子节点返回 <c>true</c>，否则返回 <c>false</c>。</returns>
        Task<bool> HasExternalChildrenAsync(IEnumerable<long> parentIds);

        /// <summary>
        /// 按主键集合查询未软删除的菜单列表（按排序号与主键升序排列）。
        /// </summary>
        /// <param name="menuIds">菜单主键 ID 集合。</param>
        /// <param name="onlyEnabled">是否仅返回启用状态的菜单；默认 <c>false</c> 返回全部状态。</param>
        /// <returns>有序的菜单实体列表。</returns>
        Task<List<SysMenu>> GetByIdsAsync(IEnumerable<long> menuIds, bool onlyEnabled = false);

        /// <summary>
        /// 获取全部未软删除的菜单列表（按排序号与主键升序排列）。
        /// </summary>
        /// <param name="onlyEnabled">是否仅返回启用状态的菜单；默认 <c>false</c> 返回全部状态。</param>
        /// <returns>有序的全部菜单实体列表。</returns>
        Task<List<SysMenu>> GetAllOrderedAsync(bool onlyEnabled = false);
    }
}
