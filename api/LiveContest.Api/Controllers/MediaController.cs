using LiveContest.Core.Exceptions;
using LiveContest.Core.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace LiveContest.Api.Controllers;

[ApiController]
[Route("api/media")]
[Authorize]
public class MediaController : ControllerBase
{
    private readonly IMediaService _mediaService;

    public MediaController(IMediaService mediaService)
    {
        _mediaService = mediaService;
    }

    private int? GetOrganizadorIdClaim()
    {
        var raw = User.FindFirst("organizador_id")?.Value;
        return int.TryParse(raw, out var id) ? id : null;
    }

    private bool EsPlatformAdmin()
    {
        return User.IsInRole("PlatformAdmin") ||
               string.Equals(User.FindFirst("role")?.Value, "PlatformAdmin", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value, "PlatformAdmin", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Generic media upload via /api/media/upload. Also covers evento_banner|evento_fondo|organizador_logo without dedicated endpoints (see task 3.4 decision).
    /// </summary>
    [HttpPost("upload")]
    [EnableRateLimiting(RateLimitPolicies.MediaUpload)]
    [RequestSizeLimit(11 * 1024 * 1024)]
    public async Task<IActionResult> Upload(
        [FromForm] IFormFile? file,
        [FromForm] string? tipo,
        [FromForm(Name = "entidad_id")] int? entidadId,
        CancellationToken ct)
    {
        var organizadorId = GetOrganizadorIdClaim();
        // PlatformAdmin without organizador claim cannot upload as organizer; require claim
        if (organizadorId == null)
        {
            if (EsPlatformAdmin())
                return BadRequest(new ApiError("organizador_requerido", "PlatformAdmin debe especificar organizador_id para subir media"));
            return Unauthorized(new ApiError("no_autenticado", "Organizador no autenticado"));
        }

        if (file == null || file.Length == 0)
            return BadRequest(new ApiError("imagen_no_valida", "Archivo requerido"));

        if (string.IsNullOrWhiteSpace(tipo))
            return BadRequest(new ApiError("tipo_invalido", "Tipo es requerido"));

        try
        {
            var result = await _mediaService.SubirAsync(organizadorId.Value, tipo!, entidadId, file, ct);
            return StatusCode(StatusCodes.Status201Created, result);
        }
        catch (ElementoNoEncontradoException)
        {
            return NotFound(new ApiError("no_encontrado", "Entidad no encontrada o no pertenece al organizador"));
        }
        catch (PreguntaNoEncontradaException)
        {
            return NotFound(new ApiError("no_encontrado", "Entidad no encontrada o no pertenece al organizador"));
        }
        catch (EventoNoEncontradoException)
        {
            return NotFound(new ApiError("no_encontrado", "Entidad no encontrada o no pertenece al organizador"));
        }
        catch (OrganizadorNoEncontradoException)
        {
            return NotFound(new ApiError("no_encontrado", "Entidad no encontrada o no pertenece al organizador"));
        }
        catch (ArchivoMuyGrandeException ex)
        {
            return BadRequest(new ApiError("imagen_muy_grande", ex.Message));
        }
        catch (FormatoInvalidoException ex) when (ex.Message.Contains("tipo_no_soportado"))
        {
            return BadRequest(new ApiError("tipo_no_soportado", ex.Message));
        }
        catch (FormatoInvalidoException ex) when (ex.Message.Contains("imagen_muy_grande"))
        {
            return BadRequest(new ApiError("imagen_muy_grande", ex.Message));
        }
        catch (FormatoInvalidoException ex) when (ex.Message.Contains("dimension_excedida"))
        {
            return BadRequest(new ApiError("dimension_excedida", ex.Message));
        }
        catch (FormatoInvalidoException ex) when (ex.Message.Contains("imagen_no_valida") || ex.Message.Contains("imagen_invalida"))
        {
            return BadRequest(new ApiError("imagen_no_valida", ex.Message));
        }
        catch (FormatoInvalidoException ex)
        {
            return BadRequest(new ApiError("imagen_invalida", ex.Message));
        }
    }

    [HttpGet]
    public async Task<IActionResult> Listar(
        [FromQuery] string? tipo,
        [FromQuery(Name = "entidad_id")] int? entidadId,
        [FromQuery] string? buscar,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var organizadorId = GetOrganizadorIdClaim();
        var isAdmin = EsPlatformAdmin();

        // If not admin and no organizadorId => 401 (should not happen due to [Authorize] but token without claim)
        if (organizadorId == null && !isAdmin)
            return Unauthorized(new ApiError("no_autenticado", "Organizador no autenticado"));

        var efectivoId = organizadorId ?? 0;
        var result = await _mediaService.ListarAsync(efectivoId, tipo, entidadId, buscar, page, pageSize, isAdmin, ct);
        return Ok(result);
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> ObtenerPorId(int id, CancellationToken ct)
    {
        var organizadorId = GetOrganizadorIdClaim();
        var isAdmin = EsPlatformAdmin();
        if (organizadorId == null && !isAdmin)
            return Unauthorized(new ApiError("no_autenticado", "Organizador no autenticado"));

        var efectivoId = organizadorId ?? 0;
        var asset = await _mediaService.ObtenerAsync(efectivoId, id, isAdmin, ct);
        if (asset == null)
            return NotFound(new ApiError("no_encontrado", "Media no encontrada"));
        return Ok(asset);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Eliminar(int id, CancellationToken ct)
    {
        var organizadorId = GetOrganizadorIdClaim();
        var isAdmin = EsPlatformAdmin();
        if (organizadorId == null && !isAdmin)
            return Unauthorized(new ApiError("no_autenticado", "Organizador no autenticado"));

        var efectivoId = organizadorId ?? 0;
        var ok = await _mediaService.EliminarAsync(efectivoId, id, isAdmin, ct);
        if (!ok)
            return NotFound(new ApiError("no_encontrado", "Media no encontrada"));
        return NoContent();
    }
}
