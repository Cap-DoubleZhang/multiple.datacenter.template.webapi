using multiple.datacenter.template.Domain.SystemEntities;
using multiple.datacenter.template.Dto.Business.System;

namespace multiple.datacenter.template.IService.Business.System
{
    /// <summary>
    /// 业务菜单服务接口（业务账套表 <c>Business_Menu</c>）。
    /// </summary>
    /// <remarks>
    /// 继承 <see cref="IBaseService{TEntity, SearchTEntityDto, ResultTEntityDto, SaveTEntityDto}"/> 获得业务菜单实体的标准 CRUD 能力，
    /// 并提供树形菜单装配接口。
    /// </remarks>
    public interface IBusinessMenuService
        : IBaseService<BusinessMenu, BusinessMenuSearchDto, BusinessMenuResultDto, BusinessMenuSaveDto>
    {
        /// <summary>
        /// 获取当前账套的业务菜单树形结构。
        /// </summary>
        /// <param name="onlyEnabled">是否仅返回启用状态的菜单（为 <see langword="true"/> 时过滤禁用菜单）。</param>
        /// <returns>按父子层级与排序号组装好的顶级菜单树节点列表。</returns>
        Task<List<BusinessMenuTreeDto>> GetMenuTreeAsync(bool onlyEnabled = false);
    }
}
