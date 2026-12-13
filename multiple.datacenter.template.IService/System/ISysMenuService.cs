using multiple.datacenter.template.Domain.SystemEntities;
using multiple.datacenter.template.Dto.System;

namespace multiple.datacenter.template.IService.System
{
    /// <summary>
    /// 系统菜单服务接口（数据中心表）。
    /// </summary>
    /// <remarks>
    /// 继承 <see cref="IBaseService{TEntity, SearchTEntityDto, ResultTEntityDto, SaveTEntityDto}"/> 获得菜单实体的标准 CRUD 能力，
    /// 并提供面向前端导航与权限配置场景的树形菜单装配接口。
    /// </remarks>
    public interface ISysMenuService
        : IBaseService<SysMenu, SysMenuSearchDto, SysMenuResultDto, SysMenuSaveDto>
    {
        /// <summary>
        /// 获取系统菜单树形结构。
        /// </summary>
        /// <param name="onlyEnabled">是否仅返回启用状态的菜单（为 <see langword="true"/> 时过滤禁用菜单）。</param>
        /// <returns>按父子层级与排序号组装好的顶级菜单树节点列表。</returns>
        Task<List<SysMenuTreeDto>> GetMenuTreeAsync(bool onlyEnabled = false);
    }
}
