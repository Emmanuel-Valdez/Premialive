using System.Security.Claims;
using LiveContest.Core.DTOs.Evento;
using LiveContest.Core.Entities;
using LiveContest.Core.Exceptions;
using LiveContest.Core.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LiveContest.Api.Controllers;

[ApiController]
[Route("api/eventos")]
[Authorize]
public class EventosController : ControllerBase
{
    private readonly IEventoService _service;

    public EventosController(IEventoService service)
    {
        _service = service;
    }

    private int? GetOrganizadorIdClaim()
    {
        var raw = User.FindFirstValue("organizador_id") ?? User.FindFirst("organizador_id")?.Value;
        return int.TryParse(raw, out var id) ? id : null;
    }

    [HttpPost]
    public async Task<ActionResult<EventoResponse>> Crear(
        [FromBody] CrearEventoRequest request, CancellationToken ct)
    {
        var claimId = GetOrganizadorIdClaim();
        // H4: validar que el organizador_id del cuerpo coincida con el token
        if (claimId.HasValue && claimId.Value != request.OrganizadorId)
        {
            return BadRequest(new ApiError("organizador_invalido", "El organizador del token no coincide con el del cuerpo de la solicitud", new { organizador_id = request.OrganizadorId }));
        }

        try
        {
            var creado = await _service.CrearAsync(request, ct);
            return CreatedAtAction(nameof(ObtenerPorId), new { id = creado.Id }, creado);
        }
        catch (OrganizadorNoEncontradoException ex)
        {
            return BadRequest(new ApiError("organizador_invalido", ex.Message));
        }
        catch (SlugEventoDuplicadoException)
        {
            return Conflict(new ApiError(
                "slug_duplicado",
                "Ya existe un evento con ese slug para el organizador",
                new { slug = request.Slug }));
        }
    }

    [HttpGet]
    public async Task<ActionResult<EventoListResponse>> Listar(
        [FromQuery(Name = "organizador_id")] int? organizadorId,
        [FromQuery] string? estado,
        [FromQuery] string? buscar,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var claimId = GetOrganizadorIdClaim();
        // H4: Listar debe pasar organizadorId del claim al service, ignorando query param organizador_id si viene del cliente.
        // No se retorna 403 para no filtrar informacion; simplemente se ignora el parametro y se fuerza el tenant del token.
        // Esto asegura que organizador A no vea datos de B aunque intente filtrar por idB (test expects 0 total, no 403).
        var organizadorIdEfectivo = claimId;

        EstadoEvento? estadoFiltro = null;
        if (!string.IsNullOrWhiteSpace(estado))
        {
            if (!Enum.TryParse<EstadoEvento>(estado.Replace("_", ""), true, out var parsed))
            {
                return BadRequest(new ApiError("estado_invalido", "Estado invalido", new { estado }));
            }

            estadoFiltro = parsed;
        }

        return Ok(await _service.ListarAsync(organizadorIdEfectivo, estadoFiltro, buscar, page, pageSize, ct));
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<EventoResponse>> ObtenerPorId(int id, CancellationToken ct)
    {
        var evento = await _service.ObtenerPorIdAsync(id, ct);
        return evento is null
            ? NotFound(new ApiError("no_encontrado", "Evento no encontrado"))
            : Ok(evento);
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<EventoResponse>> Actualizar(
        int id, [FromBody] ActualizarEventoRequest request, CancellationToken ct)
    {
        try
        {
            var evento = await _service.ActualizarAsync(id, request, ct);
            return evento is null
                ? NotFound(new ApiError("no_encontrado", "Evento no encontrado"))
                : Ok(evento);
        }
        catch (SlugEventoDuplicadoException)
        {
            return Conflict(new ApiError(
                "slug_duplicado",
                "Ya existe un evento con ese slug para el organizador",
                new { slug = request.Slug }));
        }
        catch (EventoNoEditableException ex)
        {
            return Conflict(new ApiError("evento_no_editable", ex.Message));
        }
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Eliminar(int id, CancellationToken ct)
    {
        try
        {
            return await _service.EliminarAsync(id, ct)
                ? NoContent()
                : NotFound(new ApiError("no_encontrado", "Evento no encontrado"));
        }
        catch (EventoNoEliminableException ex)
        {
            return Conflict(new ApiError("evento_no_eliminable", ex.Message));
        }
    }

    [HttpPatch("{id:int}/estado")]
    public async Task<ActionResult<EventoResponse>> CambiarEstado(
        int id, [FromBody] CambiarEstadoRequest request, CancellationToken ct)
    {
        try
        {
            var evento = await _service.CambiarEstadoAsync(id, request, ct);
            return evento is null
                ? NotFound(new ApiError("no_encontrado", "Evento no encontrado"))
                : Ok(evento);
        }
        catch (TransicionInvalidaException ex)
        {
            return BadRequest(new ApiError("transicion_invalida", ex.Message));
        }
    }
}
