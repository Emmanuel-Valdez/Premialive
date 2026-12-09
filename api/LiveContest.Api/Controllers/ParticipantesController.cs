using LiveContest.Api.Auth;
using LiveContest.Core.DTOs.Participante;
using LiveContest.Core.Exceptions;
using LiveContest.Core.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace LiveContest.Api.Controllers;

[ApiController]
[Route("api")]
public class ParticipantesController : ControllerBase
{
    private readonly IParticipanteService _service;

    public ParticipantesController(IParticipanteService service)
    {
        _service = service;
    }

    private static string? ObtenerIp(HttpContext httpContext)
    {
        // Con UseForwardedHeaders, RemoteIpAddress ya es la IP real
        var ip = httpContext.Connection.RemoteIpAddress?.ToString();
        if (!string.IsNullOrWhiteSpace(ip) && ip != "::1" && ip != "127.0.0.1")
        {
            return ip;
        }

        // Fallback: X-Forwarded-For manual si no se configuró ForwardedHeaders (tests)
        var forwarded = httpContext.Request.Headers["X-Forwarded-For"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(forwarded))
        {
            return forwarded.Split(',')[0].Trim();
        }

        return ip;
    }

    private int? GetOrganizadorIdClaim()
    {
        var raw = User.FindFirst("organizador_id")?.Value ?? User.FindFirst(ParticipantCodeAuthenticationDefaults.ClaimOrganizadorId)?.Value;
        return int.TryParse(raw, out var id) ? id : null;
    }

    private bool EsPlatformAdmin()
    {
        return User.IsInRole("PlatformAdmin") ||
               string.Equals(User.FindFirst("role")?.Value, "PlatformAdmin", StringComparison.OrdinalIgnoreCase);
    }

    private string? ObtenerCodigoDesdePrincipal()
    {
        // Prioridad: claim seteado por el handler, luego header/query directo
        var fromClaim = User.FindFirst(ParticipantCodeAuthenticationDefaults.ClaimCodigo)?.Value;
        if (!string.IsNullOrWhiteSpace(fromClaim))
        {
            return fromClaim;
        }

        if (Request.Headers.TryGetValue(ParticipantCodeAuthenticationDefaults.HeaderName, out var header))
        {
            var v = header.FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(v))
            {
                return v.Trim();
            }
        }

        if (Request.Query.TryGetValue(ParticipantCodeAuthenticationDefaults.QueryParam, out var query))
        {
            var v = query.FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(v))
            {
                return v.Trim();
            }
        }

        return null;
    }

    /// <summary>
    /// Registro público de participante por evento. Rate limited por IP (20/min).
    /// </summary>
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.ParticipanteRegistro)]
    [HttpPost("eventos/{eventoId:int}/participantes/registro")]
    public async Task<IActionResult> Registro(int eventoId, [FromBody] RegistroParticipanteRequest request, CancellationToken ct)
    {
        var ip = ObtenerIp(HttpContext);
        var userAgent = Request.Headers.UserAgent.FirstOrDefault();

        try
        {
            var participante = await _service.RegistroAsync(eventoId, request, ip, userAgent, ct);
            return StatusCode(StatusCodes.Status201Created, participante);
        }
        catch (EventoNoEncontradoException)
        {
            return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));
        }
        catch (EventoNoDisponibleParaRegistroException ex)
        {
            return Conflict(new ApiError(
                "evento_no_disponible_para_registro",
                ex.Message,
                new { evento_id = ex.EventoId, estado = ex.Estado.ToString().ToLowerInvariant() }));
        }
        catch (ContestStartedException ex)
        {
            return Conflict(new ApiError("contest_started", "El concurso ya inicio, registro cerrado", new { evento_id = ex.EventoId }));
        }
        catch (ParticipanteEmailDuplicadoException ex)
        {
            // No exponer CodigoAcceso ajeno. Devolver conflicto con identificadores no sensibles.
            return Conflict(new ApiError(
                "email_duplicado",
                ex.Message,
                new { evento_id = ex.EventoId, email = ex.Email }));
        }
    }

    /// <summary>
    /// Obtiene datos propios del participante autenticado via código opaco.
    /// Acepta X-Participant-Code o ?codigo=.
    /// </summary>
    [Authorize(AuthenticationSchemes = ParticipantCodeAuthenticationDefaults.AuthenticationScheme)]
    [HttpGet("participantes/me")]
    public async Task<IActionResult> ObtenerMe(CancellationToken ct)
    {
        var codigo = ObtenerCodigoDesdePrincipal();
        if (string.IsNullOrWhiteSpace(codigo))
        {
            return Unauthorized(new ApiError("codigo_requerido", "Codigo de participante requerido"));
        }

        var participante = await _service.ObtenerPorCodigoAsync(codigo, ct);
        if (participante is null)
        {
            return Unauthorized(new ApiError("codigo_invalido", "Codigo de participante invalido"));
        }

        return Ok(participante);
    }

    /// <summary>
    /// Actualiza datos propios del participante autenticado via código opaco.
    /// Permite modificar nombre, telefono y consentimiento_comercial.
    /// </summary>
    [Authorize(AuthenticationSchemes = ParticipantCodeAuthenticationDefaults.AuthenticationScheme)]
    [HttpPut("participantes/me")]
    public async Task<IActionResult> ActualizarMe([FromBody] ActualizarParticipanteRequest request, CancellationToken ct)
    {
        var codigo = ObtenerCodigoDesdePrincipal();
        if (string.IsNullOrWhiteSpace(codigo))
        {
            return Unauthorized(new ApiError("codigo_requerido", "Codigo de participante requerido"));
        }

        var ip = ObtenerIp(HttpContext);

        var actualizado = await _service.ActualizarAsync(codigo, request, ip, ct);
        if (actualizado is null)
        {
            return Unauthorized(new ApiError("codigo_invalido", "Codigo de participante invalido"));
        }

        return Ok(actualizado);
    }

    /// <summary>
    /// Lista participantes de un evento. Solo organizador propietario o PlatformAdmin.
    /// Requiere JWT de organizador.
    /// </summary>
    [Authorize]
    [HttpGet("eventos/{eventoId:int}/participantes")]
    public async Task<IActionResult> ListarPorEvento(
        int eventoId,
        [FromQuery] string? buscar,
        [FromQuery(Name = "consentimiento_comercial")] bool? consentimientoComercial,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var organizadorIdClaim = GetOrganizadorIdClaim();
        var esPlatformAdmin = EsPlatformAdmin();

        try
        {
            var resultado = await _service.ListarPorEventoAsync(
                eventoId, buscar, consentimientoComercial, page, pageSize,
                organizadorIdClaim, esPlatformAdmin, ct);
            return Ok(resultado);
        }
        catch (EventoNoEncontradoException)
        {
            // No revelar existencia si no es propietario (404 en lugar de 403)
            return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));
        }
    }
}
