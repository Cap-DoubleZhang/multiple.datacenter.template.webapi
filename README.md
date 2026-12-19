# .NET 10 Multi-Tenant & RBAC Web API Template

基于 **.NET 10 + SqlSugar + Autofac + Mapster + Serilog** 构建的企业级多账套（数据中心 + 租户库）Web API 项目模板。

## 核心特性

- **分层架构清晰**：`multiple.datacenter.template`（Web API）/ `multiple.datacenter.template.Service` / `multiple.datacenter.template.IService` / `multiple.datacenter.template.Repository` / `multiple.datacenter.template.Domain` / `multiple.datacenter.template.Dto` / `multiple.datacenter.template.Core` / `multiple.datacenter.template.Common` / `multiple.datacenter.template.ServiceExtensions` / `multiple.datacenter.template.Tests`。
- **数据中心 + 多账套路由**：`Domain/SystemEntities` 固定路由到数据中心库，业务实体自动路由到当前请求的租户账套库。
- **开箱即用的 RBAC 权限体系**：
  - 用户、角色、菜单（目录/菜单/按钮）、用户-角色、角色-菜单、用户-直连菜单。
  - `[RequirePermission("xxx")]` 与 `[CrudPermissionPrefix("sys:user")]` 自动细粒度鉴权，配合 `IUserSecurityService` 内存缓存与实时失效。
- **完整认证生命周期**：
  - JWT AccessToken + 刷新令牌单次轮换（RefreshToken 仅存 SHA-256 哈希，支持复用检测）。
  - 基于 `TokenVersion` 的即时失效机制（退出登录、禁用用户、修改/重置密码后旧 AccessToken 立即失效）。
  - 登录与刷新令牌接口内置固定窗口限流（`LoginPolicy`）。
- **工程化与可观测性**：
  - 统一 `ApiResponse` 响应包装（包含 `success`、`code`、`message`、`data`、`traceId`）与 Swagger 文档同步。
  - 全局 `long` / `long?` 序列化为字符串，避免前端 JS 雪花 ID 精度丢失。
  - 自动审计字段填充（`CreateBy` / `CreateTime` / `UpdateBy` / `UpdateTime`）与支持安全嵌套的 `IUnitOfWork` 工作单元。
  - 全局操作审计日志（`Sys_Audit_Log`）：自动记录操作模块/动作、请求参数（路由/查询/请求体）、接口返回值、业务状态、异常堆栈、操作人、租户、客户端 IP 与执行耗时，内置敏感字段脱敏与超长截断，支持 `[AuditLog]` / `[IgnoreAuditLog]` 注解以及 `/api/SysAuditLog` 分页查询与清理接口。
  - Serilog 结构化日志（控制台 + 常规日志/错误日志按天滚动文件）与 `/health` 健康检查端点。
  - 中央包版本管理（`Directory.Packages.props`）、Docker 支持及集成测试套件。

## 快速开始

### 1. 本地运行

```bash
dotnet restore multiple.datacenter.template.sln
dotnet run --project multiple.datacenter.template/multiple.datacenter.template.csproj
```

启动后访问 Swagger：`https://localhost:7xxx/swagger`（或控制台输出地址）。

### 2. 初始化数据中心表与默认管理员

开发环境可直接调用：

```http
POST /api/DataCenter/init
```

生产环境请通过以下任一方式鉴权：
- 在请求头携带与 `DataCenter:InitKey` 匹配的 `X-Init-Key`；
- 或使用具备 `super_admin` 角色 / `sys:datacenter:init` 权限的 Bearer Token。

默认初始化会创建全部系统表、基础菜单与按钮权限、`super_admin` 角色及管理员账号（默认 `admin` / `Admin@123`）。

### 3. 运行自动化测试

```bash
dotnet test multiple.datacenter.template.sln
```

## 作为 `dotnet new` 模板使用

仓库已内置 `.multiple.datacenter.template.config/multiple.datacenter.template.json`，可一键安装并生成新项目（自动替换命名空间与工程名）：

```bash
# 安装本地模板
dotnet new install .

# 使用模板创建新项目
dotnet new mt-webapi -n MyCompany.Erp -o ../MyCompany.Erp

# 卸载模板
dotnet new uninstall .
```

## 扩展业务模块指南

1. 在 `Domain` 下新建实体继承 `EntityExtend`（非 `SystemEntities` 命名空间会自动路由至当前账套库）。
2. 在 `multiple.datacenter.template.Dto` 中创建 `SearchDto`、`ResultDto`、`SaveDto`。
3. 依次创建 `IRepository` / `Repository`（继承 `BaseRepository<T>`）、`IService` / `Service`（继承 `BaseService<...>`），Autofac 会自动扫描注册。
4. 创建控制器继承 `BaseCrudController<...>`，只需在类上添加 `[CrudPermissionPrefix("biz:order")]` 即可自动获得受 `biz:order:list/create/update/delete` 保护的标准 CRUD 接口。
