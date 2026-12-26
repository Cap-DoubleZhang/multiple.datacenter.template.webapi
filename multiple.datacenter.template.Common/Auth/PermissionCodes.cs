namespace multiple.datacenter.template.Common.Auth
{
    /// <summary>
    /// 系统内置角色编码与权限标识常量。
    /// </summary>
    public static class PermissionCodes
    {
        /// <summary>
        /// 默认超级管理员角色编码（默认拥有全部接口权限）。
        /// </summary>
        public const string SuperAdminRoleCode = "super_admin";

        /// <summary>
        /// 权限策略前缀，与自定义 <see cref="RequirePermissionAttribute"/> 及策略提供器配合使用。
        /// </summary>
        public const string PolicyPrefix = "Permission:";

        /// <summary>
        /// 系统用户模块权限前缀。
        /// </summary>
        public const string SysUserPrefix = "sys:user";

        /// <summary>
        /// 系统用户查询权限标识。
        /// </summary>
        public const string SysUserList = "sys:user:list";

        /// <summary>
        /// 系统用户新增权限标识。
        /// </summary>
        public const string SysUserCreate = "sys:user:create";

        /// <summary>
        /// 系统用户修改权限标识。
        /// </summary>
        public const string SysUserUpdate = "sys:user:update";

        /// <summary>
        /// 系统用户删除权限标识。
        /// </summary>
        public const string SysUserDelete = "sys:user:delete";

        /// <summary>
        /// 系统用户分配角色权限标识。
        /// </summary>
        public const string SysUserAssignRole = "sys:user:assign-role";

        /// <summary>
        /// 系统用户分配直授菜单/按钮权限标识。
        /// </summary>
        public const string SysUserAssignMenu = "sys:user:assign-menu";

        /// <summary>
        /// 系统用户重置密码权限标识。
        /// </summary>
        public const string SysUserResetPassword = "sys:user:reset-password";

        /// <summary>
        /// 系统角色模块权限前缀。
        /// </summary>
        public const string SysRolePrefix = "sys:role";

        /// <summary>
        /// 系统角色查询权限标识。
        /// </summary>
        public const string SysRoleList = "sys:role:list";

        /// <summary>
        /// 系统角色新增权限标识。
        /// </summary>
        public const string SysRoleCreate = "sys:role:create";

        /// <summary>
        /// 系统角色修改权限标识。
        /// </summary>
        public const string SysRoleUpdate = "sys:role:update";

        /// <summary>
        /// 系统角色删除权限标识。
        /// </summary>
        public const string SysRoleDelete = "sys:role:delete";

        /// <summary>
        /// 系统角色分配菜单/按钮权限标识。
        /// </summary>
        public const string SysRoleAssignMenu = "sys:role:assign-menu";

        /// <summary>
        /// 系统菜单模块权限前缀。
        /// </summary>
        public const string SysMenuPrefix = "sys:menu";

        /// <summary>
        /// 系统菜单查询权限标识。
        /// </summary>
        public const string SysMenuList = "sys:menu:list";

        /// <summary>
        /// 系统菜单新增权限标识。
        /// </summary>
        public const string SysMenuCreate = "sys:menu:create";

        /// <summary>
        /// 系统菜单修改权限标识。
        /// </summary>
        public const string SysMenuUpdate = "sys:menu:update";

        /// <summary>
        /// 系统菜单删除权限标识。
        /// </summary>
        public const string SysMenuDelete = "sys:menu:delete";

        /// <summary>
        /// 数据中心数据库状态查看权限标识。
        /// </summary>
        public const string SysDataCenterStatus = "sys:datacenter:status";

        /// <summary>
        /// 数据中心数据库初始化/同步表结构权限标识。
        /// </summary>
        public const string SysDataCenterInit = "sys:datacenter:init";

        /// <summary>
        /// 业务用户模块权限前缀。
        /// </summary>
        public const string SysBusinessUserPrefix = "sys:business-user";

        /// <summary>
        /// 业务用户查询权限标识。
        /// </summary>
        public const string SysBusinessUserList = "sys:business-user:list";

        /// <summary>
        /// 业务用户新增权限标识。
        /// </summary>
        public const string SysBusinessUserCreate = "sys:business-user:create";

        /// <summary>
        /// 业务用户修改权限标识。
        /// </summary>
        public const string SysBusinessUserUpdate = "sys:business-user:update";

        /// <summary>
        /// 业务用户删除权限标识。
        /// </summary>
        public const string SysBusinessUserDelete = "sys:business-user:delete";

        /// <summary>
        /// 业务用户禁用/启用权限标识。
        /// </summary>
        public const string SysBusinessUserDisable = "sys:business-user:disable";

        /// <summary>
        /// 审计日志模块权限前缀。
        /// </summary>
        public const string SysAuditLogPrefix = "sys:audit-log";

        /// <summary>
        /// 审计日志查询权限标识。
        /// </summary>
        public const string SysAuditLogList = "sys:audit-log:list";

        /// <summary>
        /// 审计日志删除/清理权限标识。
        /// </summary>
        public const string SysAuditLogDelete = "sys:audit-log:delete";

        /// <summary>
        /// 系统账套模块权限前缀。
        /// </summary>
        public const string SysTenantPrefix = "sys:tenant";

        /// <summary>
        /// 系统账套查询权限标识。
        /// </summary>
        public const string SysTenantList = "sys:tenant:list";

        /// <summary>
        /// 系统账套新增权限标识。
        /// </summary>
        public const string SysTenantCreate = "sys:tenant:create";

        /// <summary>
        /// 系统账套修改权限标识。
        /// </summary>
        public const string SysTenantUpdate = "sys:tenant:update";

        /// <summary>
        /// 系统账套删除权限标识。
        /// </summary>
        public const string SysTenantDelete = "sys:tenant:delete";

        /// <summary>
        /// 系统账套启用/禁用权限标识。
        /// </summary>
        public const string SysTenantDisable = "sys:tenant:disable";

        /// <summary>
        /// 系统账套数据库初始化/同步表与连接测试权限标识。
        /// </summary>
        public const string SysTenantInit = "sys:tenant:init";

        /// <summary>
        /// 业务账套默认管理员角色编码（拥有当前账套默认初始化的全部业务菜单权限）。
        /// </summary>
        public const string BusinessAdminRoleCode = "business_admin";

        /// <summary>
        /// 业务菜单模块权限前缀。
        /// </summary>
        public const string BusinessMenuPrefix = "business:menu";

        /// <summary>
        /// 业务菜单查询权限标识。
        /// </summary>
        public const string BusinessMenuList = "business:menu:list";

        /// <summary>
        /// 业务菜单新增权限标识。
        /// </summary>
        public const string BusinessMenuCreate = "business:menu:create";

        /// <summary>
        /// 业务菜单修改权限标识。
        /// </summary>
        public const string BusinessMenuUpdate = "business:menu:update";

        /// <summary>
        /// 业务菜单删除权限标识。
        /// </summary>
        public const string BusinessMenuDelete = "business:menu:delete";

        /// <summary>
        /// 业务角色模块权限前缀。
        /// </summary>
        public const string BusinessRolePrefix = "business:role";

        /// <summary>
        /// 业务角色查询权限标识。
        /// </summary>
        public const string BusinessRoleList = "business:role:list";

        /// <summary>
        /// 业务角色新增权限标识。
        /// </summary>
        public const string BusinessRoleCreate = "business:role:create";

        /// <summary>
        /// 业务角色修改权限标识。
        /// </summary>
        public const string BusinessRoleUpdate = "business:role:update";

        /// <summary>
        /// 业务角色删除权限标识。
        /// </summary>
        public const string BusinessRoleDelete = "business:role:delete";

        /// <summary>
        /// 业务角色分配菜单权限标识。
        /// </summary>
        public const string BusinessRoleAssignMenu = "business:role:assign-menu";

        /// <summary>
        /// 业务权限管理模块权限前缀。
        /// </summary>
        public const string BusinessPermissionPrefix = "business:permission";

        /// <summary>
        /// 业务权限查询权限标识。
        /// </summary>
        public const string BusinessPermissionList = "business:permission:list";

        /// <summary>
        /// 业务用户分配业务角色权限标识。
        /// </summary>
        public const string BusinessPermissionAssignRole = "business:permission:assign-role";

        /// <summary>
        /// 业务用户直授业务菜单权限标识。
        /// </summary>
        public const string BusinessPermissionAssignMenu = "business:permission:assign-menu";

        /// <summary>
        /// 物料管理模块权限前缀。
        /// </summary>
        public const string BusinessMaterialPrefix = "business:material";

        /// <summary>
        /// 物料管理查询权限标识。
        /// </summary>
        public const string BusinessMaterialList = "business:material:list";

        /// <summary>
        /// 物料管理详情权限标识。
        /// </summary>
        public const string BusinessMaterialDetail = "business:material:detail";

        /// <summary>
        /// 物料管理新增权限标识。
        /// </summary>
        public const string BusinessMaterialCreate = "business:material:create";

        /// <summary>
        /// 物料管理修改权限标识。
        /// </summary>
        public const string BusinessMaterialUpdate = "business:material:update";

        /// <summary>
        /// 物料管理删除权限标识。
        /// </summary>
        public const string BusinessMaterialDelete = "business:material:delete";

        /// <summary>
        /// 物料管理启用/禁用权限标识。
        /// </summary>
        public const string BusinessMaterialDisable = "business:material:disable";
    }
}
