using Mapster;
using multiple.datacenter.template.Domain.SystemEntities;
using multiple.datacenter.template.Dto.System;

namespace multiple.datacenter.template.Service.System
{
    /// <summary>
    /// 系统菜单树构造辅助类
    /// </summary>
    internal static class SysMenuTreeHelper
    {
        /// <summary>
        /// 将菜单实体集合按排序号组装为层级菜单树（孤立节点自动作为根节点返回，避免权限丢失）。
        /// </summary>
        /// <param name="menus">待组装的扁平菜单实体集合</param>
        /// <returns>按排序号及主键升序排列的树形菜单根节点列表</returns>
        public static List<SysMenuTreeDto> BuildTree(IEnumerable<SysMenu> menus)
        {
            // 1. 按 SortOrder 升序、Id 升序稳定排序，保证同级菜单展示顺序一致
            var ordered = menus
                .OrderBy(m => m.SortOrder)
                .ThenBy(m => m.Id)
                .ToList();

            // 2. 预先转换为树节点 DTO 并构建 ID 索引表，实现 O(1) 父节点查找
            var nodeMap = new Dictionary<long, SysMenuTreeDto>(ordered.Count);
            foreach (var menu in ordered)
            {
                var node = menu.Adapt<SysMenuTreeDto>();
                node.Children = [];
                nodeMap[node.Id] = node;
            }

            // 3. 挂载父子关系：父节点在当前权限集合内则挂载到其 Children，否则提升为根节点避免菜单遗漏
            var roots = new List<SysMenuTreeDto>();
            foreach (var menu in ordered)
            {
                var node = nodeMap[menu.Id];
                if (menu.ParentId > 0 && nodeMap.TryGetValue(menu.ParentId, out var parent))
                {
                    parent.Children.Add(node);
                }
                else
                {
                    roots.Add(node);
                }
            }

            return roots;
        }
    }
}
