using LiveContest.Core.DTOs.Organizador;
using LiveContest.Core.Exceptions;
using LiveContest.Core.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LiveContest.Api.Controllers;

[ApiController]
[Route("api/organizadores")]
[Authorize]
public class OrganizadoresController : ControllerBase
{
    private readonly IOrganizadorService _service;

    public OrganizadoresController(IOrganizadorService service)
    {
        _service = service;
    }

    // POST /api/organizadores eliminado — el registro publico es via POST /api/auth/registro.
    // Si un cliente intenta POST obtendra 405 Method Not Allowed automaticamente (sin accion).

    [Authorize(Roles = "PlatformAdmin")]
    [HttpGet]
    public async Task<ActionResult<OrganizadorListResponse>> Listar(
        [FromQuery] string? buscar,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        return Ok(await _service.ListarAsync(buscar, page, pageSize, ct));
    }

    [Authorize(Roles = "PlatformAdmin")]
    [HttpGet("{id:int}")]
    public async Task<ActionResult<OrganizadorResponse>> ObtenerPorId(int id, CancellationToken ct)
    {
        var organizador = await _service.ObtenerPorIdAsync(id, ct);
        return organizador is null
            ? NotFound(new ApiError("no_encontrado", "Organizador no encontrado"))
            : Ok(organizador);
    }

    [Authorize(Roles = "PlatformAdmin")]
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

    [Authorize(Roles = "PlatformAdmin")]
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

    [Authorize(Roles = "PlatformAdmin")]
    [HttpPatch("{id:int}/activo")]
    public async Task<ActionResult<OrganizadorResponse>> CambiarActivo(
        int id, [FromBody] CambiarActivoRequest request, CancellationToken ct)
    {
        if (request.Activo is null)
        {
            return BadRequest(new ApiError("datos_invalidos", "El campo 'activo' es requerido", new { activo = "requerido" }));
        }

        var resultado = await _service.CambiarActivoAsync(id, request.Activo.Value, ct);
        return resultado is null
            ? NotFound(new ApiError("no_encontrado", "Organizador no encontrado"))
            : Ok(resultado);
    }
}
