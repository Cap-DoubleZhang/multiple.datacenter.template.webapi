using multiple.datacenter.template.Domain.SystemEntities;
using multiple.datacenter.template.Dto.System;

namespace multiple.datacenter.template.IService.System
{
    /// <summary>
    /// 系统角色服务接口（数据中心表）。
    /// </summary>
    /// <remarks>
    /// 继承 <see cref="IBaseService{TEntity, SearchTEntityDto, ResultTEntityDto, SaveTEntityDto}"/> 提供角色基础增删改查能力，
    /// 并扩展角色与菜单授权关系、角色下属用户查询等 RBAC 权限管理方法。
    /// </remarks>
    public interface ISysRoleService
        : IBaseService<SysRole, SysRoleSearchDto, SysRoleResultDto, SysRoleSaveDto>
    {
        /// <summary>
        /// 获取指定角色关联的菜单信息（包含菜单 ID 列表、平铺菜单列表与树形菜单结构）。
        /// </summary>
        /// <param name="roleId">角色主键 ID。</param>
        /// <returns>角色已分配菜单的聚合结果 DTO。</returns>
        Task<SysRoleMenuResultDto> GetRoleMenusAsync(long roleId);

        /// <summary>
        /// 为指定角色分配菜单（全量覆盖角色菜单关联关系）。
        /// </summary>
        /// <param name="roleId">目标角色主键 ID。</param>
        /// <param name="menuIds">待分配的菜单主键 ID 集合（传空集合时清空该角色所有菜单授权）。</param>
        /// <returns>更新后的角色菜单聚合结果 DTO。</returns>
        Task<SysRoleMenuResultDto> AssignMenusAsync(long roleId, IEnumerable<long> menuIds);

        /// <summary>
        /// 获取指定角色下已关联的用户列表。
        /// </summary>
        /// <param name="roleId">角色主键 ID。</param>
        /// <returns>拥有该角色的系统用户结果 DTO 列表。</returns>
        Task<List<SysUserResultDto>> GetRoleUsersAsync(long roleId);
    }
}
