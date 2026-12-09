using LiveContest.Api.Auth;
using LiveContest.Core.DTOs.Favorito;
using LiveContest.Core.Exceptions;
using LiveContest.Core.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LiveContest.Api.Controllers;

[ApiController]
[Route("api/participantes/me")]
public class FavoritosController : ControllerBase
{
    private readonly IFavoritoService _favoritoService;
    private readonly IMetricaCatalogoService _metricaService;

    public FavoritosController(IFavoritoService favoritoService, IMetricaCatalogoService metricaService)
    {
        _favoritoService = favoritoService;
        _metricaService = metricaService;
    }

    private string? ObtenerCodigo()
    {
        var fromClaim = User.FindFirst(ParticipantCodeAuthenticationDefaults.ClaimCodigo)?.Value;
        if (!string.IsNullOrWhiteSpace(fromClaim)) return fromClaim.Trim();
        if (Request.Headers.TryGetValue(ParticipantCodeAuthenticationDefaults.HeaderName, out var header))
        {
            var v = header.FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(v)) return v.Trim();
        }
        if (Request.Query.TryGetValue(ParticipantCodeAuthenticationDefaults.QueryParam, out var query))
        {
            var v = query.FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(v)) return v.Trim();
        }
        return null;
    }

    [Authorize(AuthenticationSchemes = ParticipantCodeAuthenticationDefaults.AuthenticationScheme)]
    [HttpPost("favoritos")]
    public async Task<IActionResult> Seleccionar([FromBody] SeleccionFavoritosRequest request, CancellationToken ct)
    {
        var codigo = ObtenerCodigo();
        if (string.IsNullOrWhiteSpace(codigo))
            return Unauthorized(new ApiError("codigo_requerido", "Codigo de participante requerido"));

        try
        {
            var result = await _favoritoService.SeleccionarAsync(codigo, request.ElementoIds, ct);
            return StatusCode(StatusCodes.Status201Created, result);
        }
        catch (FormatoInvalidoException ex) when (ex.Message.Contains("favoritos_invalidos"))
        {
            return BadRequest(new ApiError("favoritos_invalidos", "Debe seleccionar exactamente 3 favoritos distintos"));
        }
        catch (ParticipanteNoEncontradoException)
        {
            return Unauthorized(new ApiError("codigo_invalido", "Codigo de participante invalido"));
        }
        catch (EventoNoEncontradoException)
        {
            return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));
        }
        catch (ElementoNoEncontradoException ex)
        {
            return NotFound(new ApiError("no_encontrado", $"Elemento {ex.ElementoId} no encontrado"));
        }
        catch (ElementoNoDisponibleException ex)
        {
            return BadRequest(new ApiError("elemento_no_disponible", ex.Message));
        }
        catch (ContestStartedException ex)
        {
            return Conflict(new ApiError("contest_started", "El concurso ya inicio, favoritos bloqueados", new { evento_id = ex.EventoId }));
        }
        catch (CatalogoNoHabilitadoException)
        {
            return Conflict(new ApiError("catalogo_no_habilitado", "El catalogo del evento no esta habilitado"));
        }
        catch (FavoritosBloqueadosException)
        {
            return Conflict(new ApiError("favoritos_bloqueados", "Los favoritos estan bloqueados para este evento"));
        }
    }

    [Authorize(AuthenticationSchemes = ParticipantCodeAuthenticationDefaults.AuthenticationScheme)]
    [HttpGet("favoritos")]
    public async Task<IActionResult> Listar(CancellationToken ct)
    {
        var codigo = ObtenerCodigo();
        if (string.IsNullOrWhiteSpace(codigo))
            return Unauthorized(new ApiError("codigo_requerido", "Codigo de participante requerido"));

        try
        {
            var lista = await _favoritoService.ListarFavoritosAsync(codigo, ct);
            return Ok(lista);
        }
        catch (ParticipanteNoEncontradoException)
        {
            return Unauthorized(new ApiError("codigo_invalido", "Codigo de participante invalido"));
        }
    }

    [Authorize(AuthenticationSchemes = ParticipantCodeAuthenticationDefaults.AuthenticationScheme)]
    [HttpDelete("favoritos")]
    public async Task<IActionResult> Eliminar(CancellationToken ct)
    {
        var codigo = ObtenerCodigo();
        if (string.IsNullOrWhiteSpace(codigo))
            return Unauthorized(new ApiError("codigo_requerido", "Codigo de participante requerido"));

        try
        {
            var ok = await _favoritoService.EliminarFavoritosAsync(codigo, ct);
            // siempre 204 aunque no habia, segun spec
            return NoContent();
        }
        catch (ContestStartedException ex)
        {
            return Conflict(new ApiError("contest_started", "El concurso ya inicio, favoritos bloqueados", new { evento_id = ex.EventoId }));
        }
        catch (CatalogoNoHabilitadoException)
        {
            return Conflict(new ApiError("catalogo_no_habilitado", "El catalogo del evento no esta habilitado"));
        }
        catch (FavoritosBloqueadosException)
        {
            return Conflict(new ApiError("favoritos_bloqueados", "Los favoritos estan bloqueados para este evento"));
        }
        catch (ParticipanteNoEncontradoException)
        {
            return Unauthorized(new ApiError("codigo_invalido", "Codigo de participante invalido"));
        }
    }

    [Authorize(AuthenticationSchemes = ParticipantCodeAuthenticationDefaults.AuthenticationScheme)]
    [HttpPost("elementos/{elementoId:int}/impresion")]
    public async Task<IActionResult> Impresion(int elementoId, CancellationToken ct)
    {
        var codigo = ObtenerCodigo();
        if (string.IsNullOrWhiteSpace(codigo))
            return Unauthorized(new ApiError("codigo_requerido", "Codigo de participante requerido"));

        try
        {
            await _metricaService.RegistrarImpresionAsync(codigo, elementoId, ct);
            return NoContent();
        }
        catch (ParticipanteNoEncontradoException)
        {
            return Unauthorized(new ApiError("codigo_invalido", "Codigo de participante invalido"));
        }
        catch (ElementoNoEncontradoException)
        {
            return NotFound(new ApiError("no_encontrado", "Elemento no encontrado"));
        }
        catch (CatalogoNoHabilitadoException)
        {
            return Conflict(new ApiError("catalogo_no_habilitado", "El catalogo del evento no esta habilitado"));
        }
    }

    [Authorize(AuthenticationSchemes = ParticipantCodeAuthenticationDefaults.AuthenticationScheme)]
    [HttpPost("elementos/{elementoId:int}/click")]
    public async Task<IActionResult> Click(int elementoId, CancellationToken ct)
    {
        var codigo = ObtenerCodigo();
        if (string.IsNullOrWhiteSpace(codigo))
            return Unauthorized(new ApiError("codigo_requerido", "Codigo de participante requerido"));

        try
        {
            await _metricaService.RegistrarClickAsync(codigo, elementoId, ct);
            return NoContent();
        }
        catch (ParticipanteNoEncontradoException)
        {
            return Unauthorized(new ApiError("codigo_invalido", "Codigo de participante invalido"));
        }
        catch (ElementoNoEncontradoException)
        {
            return NotFound(new ApiError("no_encontrado", "Elemento no encontrado"));
        }
        catch (CatalogoNoHabilitadoException)
        {
            return Conflict(new ApiError("catalogo_no_habilitado", "El catalogo del evento no esta habilitado"));
        }
    }
}
