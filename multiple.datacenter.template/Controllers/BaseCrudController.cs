using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using multiple.datacenter.template.Common.Auth;
using multiple.datacenter.template.Domain;
using multiple.datacenter.template.Dto;
using multiple.datacenter.template.IService;

namespace multiple.datacenter.template.Controllers
{
    /// <summary>
    /// 通用增删改查（CRUD）API 控制器基类。
    /// 统一提供分页查询、全量列表、主键详情、新增、修改、单条删除与批量软删除接口；
    /// 默认要求 JWT Bearer 认证，子类标记 <see cref="CrudPermissionPrefixAttribute"/> 后自动启用细粒度权限码鉴权。
    /// </summary>
    /// <typeparam name="TEntity">领域实体类型</typeparam>
    /// <typeparam name="TSearchDto">分页查询条件 DTO</typeparam>
    /// <typeparam name="TResultDto">返回结果 DTO</typeparam>
    /// <typeparam name="TSaveDto">新增/修改入参 DTO</typeparam>
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public abstract class BaseCrudController<TEntity, TSearchDto, TResultDto, TSaveDto> : ControllerBase
        where TEntity : EntityExtend, new()
        where TSearchDto : PageSearchDto
        where TResultDto : EntityExtendDto, new()
    {
        /// <summary>
        /// 当前控制器对应的通用 CRUD 服务
        /// </summary>
        protected readonly IBaseService<TEntity, TSearchDto, TResultDto, TSaveDto> _service;

        /// <summary>
        /// 初始化通用 CRUD 控制器基类。
        /// </summary>
        /// <param name="service">当前实体对应的通用 CRUD 业务服务</param>
        protected BaseCrudController(IBaseService<TEntity, TSearchDto, TResultDto, TSaveDto> service)
        {
            _service = service;
        }

        /// <summary>
        /// 分页条件查询。
        /// </summary>
        /// <param name="search">分页与筛选条件</param>
        /// <returns>包含总记录数与当前页数据的分页结果</returns>
        [HttpGet]
        [CrudPermissionAction("list")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        public virtual async Task<ActionResult<PagedResultDto<TResultDto>>> QueryPage([FromQuery] TSearchDto search)
        {
            var result = await _service.QueryPageAsync(search, HttpContext.RequestAborted);
            return Ok(result);
        }

        /// <summary>
        /// 获取全部未删除记录（不分页）。
        /// </summary>
        /// <returns>全部未删除记录的结果列表</returns>
        [HttpGet("list")]
        [CrudPermissionAction("list")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        public virtual async Task<ActionResult<List<TResultDto>>> QueryList()
        {
            var list = await _service.QueryListAsync(HttpContext.RequestAborted);
            return Ok(list);
        }

        /// <summary>
        /// 根据主键获取单条记录详情。
        /// </summary>
        /// <param name="id">主键 ID</param>
        /// <returns>查询成功时返回记录详情；记录不存在时返回 404 状态</returns>
        [HttpGet("{id:long}")]
        [CrudPermissionAction("list")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public virtual async Task<ActionResult<TResultDto>> GetById(long id)
        {
            var item = await _service.GetByIdAsync(id, HttpContext.RequestAborted);
            // 记录不存在或已被软删除时返回 404
            if (item is null)
            {
                return NotFound(new { message = $"未找到 ID 为 {id} 的记录。" });
            }

            return Ok(item);
        }

        /// <summary>
        /// 新增一条记录。
        /// </summary>
        /// <param name="input">新增入参</param>
        /// <returns>创建成功后的记录详情（含 201 Created 定位头）</returns>
        [HttpPost]
        [CrudPermissionAction("create")]
        [ProducesResponseType(StatusCodes.Status201Created)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status409Conflict)]
        public virtual async Task<ActionResult<TResultDto>> Create([FromBody] TSaveDto input)
        {
            var created = await _service.CreateAsync(input, HttpContext.RequestAborted);
            return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
        }

        /// <summary>
        /// 根据主键修改记录。
        /// </summary>
        /// <param name="id">主键 ID</param>
        /// <param name="input">修改入参</param>
        /// <returns>修改成功后的记录详情；记录不存在时返回 404 状态</returns>
        [HttpPost("update/{id:long}")]
        [CrudPermissionAction("update")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status409Conflict)]
        public virtual async Task<ActionResult<TResultDto>> Update(long id, [FromBody] TSaveDto input)
        {
            var updated = await _service.UpdateAsync(id, input, HttpContext.RequestAborted);
            // 未命中有效记录时返回 404
            if (updated is null)
            {
                return NotFound(new { message = $"未找到 ID 为 {id} 的记录。" });
            }

            return Ok(updated);
        }

        /// <summary>
        /// 根据主键软删除单条记录。
        /// </summary>
        /// <param name="id">主键 ID</param>
        /// <returns>删除成功返回 200 状态；记录不存在时返回 404 状态</returns>
        [HttpPost("delete/{id:long}")]
        [CrudPermissionAction("delete")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public virtual async Task<IActionResult> Delete(long id)
        {
            var deleted = await _service.DeleteAsync(id, HttpContext.RequestAborted);
            // 记录不存在或此前已删除时返回 404
            if (!deleted)
            {
                return NotFound(new { message = $"未找到 ID 为 {id} 的记录。" });
            }

            return Ok();
        }

        /// <summary>
        /// 根据主键集合批量软删除记录。
        /// </summary>
        /// <param name="ids">主键 ID 列表</param>
        /// <returns>包含实际软删除条数（<c>deletedCount</c>）的结果对象；入参为空时返回 400 状态</returns>
        [HttpPost("delete/batch")]
        [CrudPermissionAction("delete")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public virtual async Task<ActionResult<object>> DeleteBatch([FromBody] List<long> ids)
        {
            // 防御性校验：批量删除至少需要提供一个有效主键 ID
            if (ids is null || ids.Count == 0)
            {
                return BadRequest(new { message = "请提供至少一个待删除的主键 ID。" });
            }

            var deletedCount = await _service.DeleteBatchAsync(ids, HttpContext.RequestAborted);
            return Ok(new { deletedCount });
        }
    }
}
