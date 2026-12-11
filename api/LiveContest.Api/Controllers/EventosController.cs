using System.Security.Claims;
using LiveContest.Core.DTOs.Evento;
using LiveContest.Core.DTOs.Pregunta;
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
    private readonly IPreguntaService _preguntaService;

    public EventosController(IEventoService service, IPreguntaService preguntaService)
    {
        _service = service;
        _preguntaService = preguntaService;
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
        catch (EventoNoDisponibleException ex)
        {
            return Conflict(new ApiError("evento_no_disponible", ex.Message, new { estado = ex.Estado.ToString() }));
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
        catch (PremiosNoConfirmadosException ex)
        {
            return Conflict(new ApiError("premios_no_confirmados", ex.Message, new { evento_id = ex.EventoId }));
        }
        catch (ConsueloPendienteException ex)
        {
            return Conflict(new ApiError("consuelo_pendiente", ex.Message, new { evento_id = ex.EventoId }));
        }
        catch (TransicionInvalidaException ex)
        {
            return BadRequest(new ApiError("transicion_invalida", ex.Message));
        }
    }

    // --- Banco de preguntas por evento ---

    [HttpPost("{eventoId:int}/preguntas/seleccion")]
    public async Task<IActionResult> SeleccionarPreguntas(
        int eventoId, [FromBody] SeleccionPreguntasRequest request, CancellationToken ct)
    {
        try
        {
            var seleccionadas = await _preguntaService.SeleccionarAsync(eventoId, request, ct);
            return StatusCode(StatusCodes.Status201Created, seleccionadas);
        }
        catch (EventoNoEncontradoException)
        {
            return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));
        }
        catch (FormatoInvalidoException ex)
        {
            return BadRequest(new ApiError(ex.Message, ex.Message));
        }
        catch (PreguntasCongeladasException)
        {
            return Conflict(new ApiError("preguntas_congeladas", "Las preguntas del evento estan congeladas"));
        }
        catch (SeleccionInsuficienteException ex)
        {
            return Conflict(new ApiError("seleccion_insuficiente", ex.Message, new { disponibles = ex.Disponibles, solicitadas = ex.Solicitadas }));
        }
        catch (EventoNoDisponibleException ex)
        {
            return Conflict(new ApiError("evento_no_disponible", ex.Message, new { estado = ex.Estado.ToString() }));
        }
    }

    [HttpGet("{eventoId:int}/preguntas")]
    public async Task<IActionResult> ListarPreguntasPorEvento(int eventoId, CancellationToken ct)
    {
        try
        {
            var lista = await _preguntaService.ListarPorEventoAsync(eventoId, ct);
            return Ok(lista);
        }
        catch (EventoNoEncontradoException)
        {
            return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));
        }
    }

    [HttpDelete("{eventoId:int}/preguntas/{preguntaId:int}")]
    public async Task<IActionResult> QuitarPreguntaDeEvento(int eventoId, int preguntaId, CancellationToken ct)
    {
        try
        {
            var quitado = await _preguntaService.QuitarAsync(eventoId, preguntaId, ct);
            return quitado
                ? NoContent()
                : NotFound(new ApiError("no_encontrado", "Pregunta no encontrada en el evento"));
        }
        catch (EventoNoEncontradoException)
        {
            return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));
        }
        catch (PreguntasCongeladasException)
        {
            return Conflict(new ApiError("preguntas_congeladas", "Las preguntas del evento estan congeladas"));
        }
        catch (EventoNoDisponibleException ex)
        {
            return Conflict(new ApiError("evento_no_disponible", ex.Message, new { estado = ex.Estado.ToString() }));
        }
    }

    [HttpPut("{eventoId:int}/preguntas/orden")]
    public async Task<IActionResult> ReordenarPreguntas(
        int eventoId, [FromBody] ReordenarPreguntasRequest request, CancellationToken ct)
    {
        try
        {
            var reordenadas = await _preguntaService.ReordenarAsync(eventoId, request, ct);
            return Ok(reordenadas);
        }
        catch (EventoNoEncontradoException)
        {
            return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));
        }
        catch (OrdenInvalidoException ex)
        {
            return BadRequest(new ApiError("orden_invalido", ex.Message));
        }
        catch (FormatoInvalidoException ex)
        {
            return BadRequest(new ApiError(ex.Message, ex.Message));
        }
        catch (PreguntasCongeladasException)
        {
            return Conflict(new ApiError("preguntas_congeladas", "Las preguntas del evento estan congeladas"));
        }
        catch (EventoNoDisponibleException ex)
        {
            return Conflict(new ApiError("evento_no_disponible", ex.Message, new { estado = ex.Estado.ToString() }));
        }
    }

    [HttpPost("{eventoId:int}/preguntas/{preguntaId:int}")]
    public async Task<IActionResult> AgregarPreguntaAEvento(int eventoId, int preguntaId, CancellationToken ct)
    {
        try
        {
            var agregada = await _preguntaService.AgregarAsync(eventoId, preguntaId, ct);
            return StatusCode(StatusCodes.Status201Created, agregada);
        }
        catch (EventoNoEncontradoException)
        {
            return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));
        }
        catch (PreguntaNoEncontradaException)
        {
            return NotFound(new ApiError("no_encontrado", "Pregunta no encontrada"));
        }
        catch (FormatoInvalidoException ex) when (ex.Message.Contains("ya_seleccionada"))
        {
            return Conflict(new ApiError("pregunta_ya_seleccionada", ex.Message));
        }
        catch (FormatoInvalidoException ex) when (ex.Message.Contains("completa"))
        {
            return Conflict(new ApiError("seleccion_completa", ex.Message));
        }
        catch (FormatoInvalidoException ex)
        {
            return BadRequest(new ApiError(ex.Message, ex.Message));
        }
        catch (PreguntasCongeladasException)
        {
            return Conflict(new ApiError("preguntas_congeladas", "Las preguntas del evento estan congeladas"));
        }
        catch (EventoNoDisponibleException ex)
        {
            return Conflict(new ApiError("evento_no_disponible", ex.Message, new { estado = ex.Estado.ToString() }));
        }
    }

    [HttpPost("{eventoId:int}/preguntas/seleccion-aleatoria")]
    public async Task<IActionResult> SeleccionarPreguntasAleatoria(
        int eventoId, [FromBody] SeleccionPreguntasRequest request, CancellationToken ct)
    {
        try
        {
            var seleccionadas = await _preguntaService.SeleccionarAsync(eventoId, request, ct);
            return StatusCode(StatusCodes.Status201Created, seleccionadas);
        }
        catch (EventoNoEncontradoException)
        {
            return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));
        }
        catch (FormatoInvalidoException ex)
        {
            return BadRequest(new ApiError(ex.Message, ex.Message));
        }
        catch (PreguntasCongeladasException)
        {
            return Conflict(new ApiError("preguntas_congeladas", "Las preguntas del evento estan congeladas"));
        }
        catch (SeleccionInsuficienteException ex)
        {
            return Conflict(new ApiError("seleccion_insuficiente", ex.Message, new { disponibles = ex.Disponibles, solicitadas = ex.Solicitadas }));
        }
        catch (EventoNoDisponibleException ex)
        {
            return Conflict(new ApiError("evento_no_disponible", ex.Message, new { estado = ex.Estado.ToString() }));
        }
    }

    [HttpPost("{eventoId:int}/preguntas/confirmar")]
    public async Task<IActionResult> ConfirmarPreguntas(int eventoId, CancellationToken ct)
    {
        try
        {
            await _preguntaService.ConfirmarAsync(eventoId, ct);
            var lista = await _preguntaService.ListarPorEventoAsync(eventoId, ct);
            return Ok(new { mensaje = "Preguntas congeladas", preguntas_congeladas = true, total = lista.Count });
        }
        catch (EventoNoEncontradoException)
        {
            return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));
        }
        catch (PreguntasCongeladasException)
        {
            return Conflict(new ApiError("preguntas_congeladas", "Las preguntas del evento estan congeladas"));
        }
        catch (EventoNoDisponibleException ex)
        {
            return Conflict(new ApiError("evento_no_disponible", ex.Message, new { estado = ex.Estado.ToString() }));
        }
        catch (FormatoInvalidoException ex)
        {
            return BadRequest(new ApiError(ex.Message, ex.Message));
        }
    }
}
