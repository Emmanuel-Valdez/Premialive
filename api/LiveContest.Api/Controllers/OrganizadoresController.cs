using LiveContest.Core.DTOs.Organizador;
using LiveContest.Core.Exceptions;
using LiveContest.Core.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace LiveContest.Api.Controllers;

[ApiController]
[Route("api/organizadores")]
public class OrganizadoresController : ControllerBase
{
    private readonly IOrganizadorService _service;

    public OrganizadoresController(IOrganizadorService service)
    {
        _service = service;
    }

    [HttpPost]
    public async Task<ActionResult<OrganizadorResponse>> Crear(
        [FromBody] CrearOrganizadorRequest request, CancellationToken ct)
    {
        try
        {
            var creado = await _service.CrearAsync(request, ct);
            return CreatedAtAction(nameof(ObtenerPorId), new { id = creado.Id }, creado);
        }
        catch (SlugDuplicadoException)
        {
            return Conflict(new ApiError(
                "slug_duplicado",
                "Ya existe un organizador con ese slug",
                new { slug = request.Slug }));
        }
    }

    [HttpGet]
    public async Task<ActionResult<OrganizadorListResponse>> Listar(
        [FromQuery] string? buscar,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        return Ok(await _service.ListarAsync(buscar, page, pageSize, ct));
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<OrganizadorResponse>> ObtenerPorId(int id, CancellationToken ct)
    {
        var organizador = await _service.ObtenerPorIdAsync(id, ct);
        return organizador is null
            ? NotFound(new ApiError("no_encontrado", "Organizador no encontrado"))
            : Ok(organizador);
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<OrganizadorResponse>> Actualizar(
        int id, [FromBody] ActualizarOrganizadorRequest request, CancellationToken ct)
    {
        try
        {
            var organizador = await _service.ActualizarAsync(id, request, ct);
            return organizador is null
                ? NotFound(new ApiError("no_encontrado", "Organizador no encontrado"))
                : Ok(organizador);
        }
        catch (SlugDuplicadoException)
        {
            return Conflict(new ApiError(
                "slug_duplicado",
                "Ya existe un organizador con ese slug",
                new { slug = request.Slug }));
        }
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Eliminar(int id, CancellationToken ct)
    {
        try
        {
            return await _service.EliminarAsync(id, ct)
                ? NoContent()
                : NotFound(new ApiError("no_encontrado", "Organizador no encontrado"));
        }
        catch (OrganizadorConEventosException)
        {
            return Conflict(new ApiError(
                "organizador_con_eventos",
                "El organizador tiene eventos asociados y no puede eliminarse"));
        }
    }
}
