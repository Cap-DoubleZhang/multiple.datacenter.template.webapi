using Microsoft.AspNetCore.Authorization;

namespace multiple.datacenter.template.Common.Auth
{
    /// <summary>
    /// 基于权限标识（PermCode）的接口鉴权特性。
    /// 标记在控制器或 Action 上后，会要求当前登录用户拥有对应权限码（或拥有超级管理员角色）。
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true, Inherited = true)]
    public sealed class RequirePermissionAttribute : AuthorizeAttribute
    {
        /// <summary>
        /// 使用指定权限标识初始化 <see cref="RequirePermissionAttribute"/> 实例，并生成对应的授权策略名。
        /// </summary>
        /// <param name="permissionCode">所需权限标识（例如 <c>sys:user:create</c>）</param>
        /// <exception cref="ArgumentException">当 <paramref name="permissionCode"/> 为空或空白字符串时抛出</exception>
        public RequirePermissionAttribute(string permissionCode)
        {
            if (string.IsNullOrWhiteSpace(permissionCode))
            {
                throw new ArgumentException("权限标识不能为空。", nameof(permissionCode));
            }

            // 规范化权限码并拼接固定策略前缀，交由动态授权策略提供器解析校验
            PermissionCode = permissionCode.Trim();
            Policy = PermissionCodes.PolicyPrefix + PermissionCode;
        }

        /// <summary>
        /// 所需权限标识（例如 <c>sys:user:create</c>）。
        /// </summary>
        public string PermissionCode { get; }
    }

    /// <summary>
    /// 声明通用 CRUD 控制器使用的权限前缀（例如 <c>sys:user</c>）。
    /// 配合 <see cref="CrudPermissionActionAttribute"/> 自动映射为 <c>{prefix}:list/create/update/delete</c>。
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = true)]
    public sealed class CrudPermissionPrefixAttribute : Attribute
    {
        /// <summary>
        /// 使用指定权限前缀初始化 <see cref="CrudPermissionPrefixAttribute"/> 实例。
        /// </summary>
        /// <param name="prefix">模块权限前缀（例如 <c>sys:user</c>）</param>
        /// <exception cref="ArgumentException">当 <paramref name="prefix"/> 为空或空白字符串时抛出</exception>
        public CrudPermissionPrefixAttribute(string prefix)
        {
            if (string.IsNullOrWhiteSpace(prefix))
            {
                throw new ArgumentException("权限前缀不能为空。", nameof(prefix));
            }

            // 去除首尾空白及尾部多余冒号，避免与动作后缀拼接时出现双冒号
            Prefix = prefix.Trim().TrimEnd(':');
        }

        /// <summary>
        /// 权限前缀（例如 <c>sys:user</c>）。
        /// </summary>
        public string Prefix { get; }
    }

    /// <summary>
    /// 声明通用 CRUD 基类方法对应的权限动作后缀（如 <c>list</c>、<c>create</c>、<c>update</c>、<c>delete</c>）。
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
    public sealed class CrudPermissionActionAttribute : Attribute
    {
        /// <summary>
        /// 使用指定权限动作后缀初始化 <see cref="CrudPermissionActionAttribute"/> 实例。
        /// </summary>
        /// <param name="action">权限动作后缀（例如 <c>list</c>、<c>create</c>、<c>update</c>、<c>delete</c>）</param>
        /// <exception cref="ArgumentException">当 <paramref name="action"/> 为空或空白字符串时抛出</exception>
        public CrudPermissionActionAttribute(string action)
        {
            if (string.IsNullOrWhiteSpace(action))
            {
                throw new ArgumentException("权限动作不能为空。", nameof(action));
            }

            // 去除首尾空白及头部多余冒号，确保与控制器权限前缀拼接格式统一
            Action = action.Trim().TrimStart(':');
        }

        /// <summary>
        /// 权限动作后缀。
        /// </summary>
        public string Action { get; }
    }
}
