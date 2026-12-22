using Mapster;
using multiple.datacenter.template.Domain.SystemEntities;
using multiple.datacenter.template.Dto.Business.System;

namespace multiple.datacenter.template.Service.Business.System
{
    /// <summary>
    /// 业务菜单树构造辅助类
    /// </summary>
    internal static class BusinessMenuTreeHelper
    {
        /// <summary>
        /// 将业务菜单实体集合按排序号组装为层级菜单树（孤立节点自动作为根节点返回，避免节点遗漏）。
        /// </summary>
        /// <param name="menus">待组装的扁平菜单实体集合</param>
        /// <returns>按排序号及主键升序排列的树形菜单根节点列表</returns>
        public static List<BusinessMenuTreeDto> BuildTree(IEnumerable<BusinessMenu> menus)
        {
            var ordered = menus
                .OrderBy(m => m.SortOrder)
                .ThenBy(m => m.Id)
                .ToList();

            var nodeMap = new Dictionary<long, BusinessMenuTreeDto>(ordered.Count);
            foreach (var menu in ordered)
            {
                var node = menu.Adapt<BusinessMenuTreeDto>();
                node.Children = [];
                nodeMap[node.Id] = node;
            }

            var roots = new List<BusinessMenuTreeDto>();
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
