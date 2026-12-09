using LiveContest.Core.DTOs.Elemento;
using LiveContest.Core.DTOs.Media;
using LiveContest.Core.Exceptions;
using LiveContest.Core.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace LiveContest.Api.Controllers;

[ApiController]
[Route("api/elementos")]
[Authorize]
public class ElementosController : ControllerBase
{
    private readonly IElementoService _service;
    private readonly IMediaService _mediaService;

    public ElementosController(IElementoService service, IMediaService mediaService)
    {
        _service = service;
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

    [HttpPost]
    public async Task<IActionResult> Crear([FromBody] CrearElementoRequest request, CancellationToken ct)
    {
        try
        {
            var creado = await _service.CrearAsync(request, ct);
            return CreatedAtAction(nameof(ObtenerPorId), new { id = creado.Id }, creado);
        }
        catch (FormatoInvalidoException ex)
        {
            if (ex.Message.Contains("moneda_invalida") || ex.Message.Contains("precio_invalido"))
                return BadRequest(new ApiError("moneda_invalida", ex.Message));
            return BadRequest(new ApiError("datos_invalidos", ex.Message));
        }
    }

    [HttpGet]
    public async Task<IActionResult> Listar(
        [FromQuery] string? buscar,
        [FromQuery] string? categoria,
        [FromQuery] string? estado,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var result = await _service.ListarAsync(buscar, categoria, estado, page, pageSize, ct);
        return Ok(result);
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> ObtenerPorId(int id, CancellationToken ct)
    {
        var el = await _service.ObtenerPorIdAsync(id, ct);
        return el is null ? NotFound(new ApiError("no_encontrado", "Elemento no encontrado")) : Ok(el);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Actualizar(int id, [FromBody] ActualizarElementoRequest request, CancellationToken ct)
    {
        try
        {
            var actualizado = await _service.ActualizarAsync(id, request, ct);
            return actualizado is null
                ? NotFound(new ApiError("no_encontrado", "Elemento no encontrado"))
                : Ok(actualizado);
        }
        catch (FormatoInvalidoException ex)
        {
            if (ex.Message.Contains("moneda_invalida") || ex.Message.Contains("precio_invalido"))
                return BadRequest(new ApiError("moneda_invalida", ex.Message));
            return BadRequest(new ApiError("datos_invalidos", ex.Message));
        }
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Eliminar(int id, CancellationToken ct)
    {
        var ok = await _service.EliminarAsync(id, ct);
        return ok ? NoContent() : NotFound(new ApiError("no_encontrado", "Elemento no encontrado"));
    }

    [HttpPost("import")]
    public async Task<IActionResult> Importar(IFormFile file, CancellationToken ct)
    {
        if (file == null)
            return BadRequest(new ApiError("formato_invalido", "Archivo requerido"));

        try
        {
            using var stream = file.OpenReadStream();
            var result = await _service.ImportarAsync(stream, file.ContentType, file.Length, ct);
            return Ok(result);
        }
        catch (FormatoInvalidoException ex)
        {
            return BadRequest(new ApiError("formato_invalido", ex.Message));
        }
        catch (ArchivoMuyGrandeException ex)
        {
            return BadRequest(new ApiError("archivo_muy_grande", ex.Message));
        }
    }

    // --- Media: imágenes por elemento ---

    [HttpPost("{elementoId:int}/imagenes")]
    [EnableRateLimiting(RateLimitPolicies.MediaUpload)]
    [RequestSizeLimit(11 * 1024 * 1024)]
    public async Task<IActionResult> ManejarImagen(int elementoId, CancellationToken ct)
    {
        var organizadorId = GetOrganizadorIdClaim();
        var isAdmin = EsPlatformAdmin();
        if (organizadorId == null && !isAdmin)
            return Unauthorized(new ApiError("no_autenticado", "Organizador no autenticado"));
        var efectivoId = organizadorId ?? 0;

        // Detect form file vs json media_id
        if (Request.HasFormContentType && Request.Form.Files.Count > 0)
        {
            var file = Request.Form.Files[0];
            if (file == null || file.Length == 0)
                return BadRequest(new ApiError("imagen_no_valida", "Archivo requerido"));
            try
            {
                var media = await _mediaService.SubirAsync(efectivoId, "elemento", elementoId, file, ct);
                return StatusCode(StatusCodes.Status201Created, media);
            }
            catch (ElementoNoEncontradoException)
            {
                return NotFound(new ApiError("no_encontrado", "Elemento no encontrado"));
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
            catch (FormatoInvalidoException ex) when (ex.Message.Contains("imagen_no_valida"))
            {
                return BadRequest(new ApiError("imagen_no_valida", ex.Message));
            }
            catch (FormatoInvalidoException ex)
            {
                return BadRequest(new ApiError("imagen_invalida", ex.Message));
            }
        }
        else
        {
            // Try json body { media_id }
            AsociarMediaRequest? req = null;
            try
            {
                req = await Request.ReadFromJsonAsync<AsociarMediaRequest>(cancellationToken: ct);
            }
            catch { }
            if (req == null || req.MediaId <= 0)
                return BadRequest(new ApiError("datos_invalidos", "media_id requerido o archivo faltante"));
            try
            {
                var media = await _mediaService.AsociarAElementoAsync(efectivoId, elementoId, req.MediaId, isAdmin, ct);
                return StatusCode(StatusCodes.Status201Created, media);
            }
            catch (ElementoNoEncontradoException)
            {
                return NotFound(new ApiError("no_encontrado", "Elemento o media no encontrado"));
            }
            catch (FormatoInvalidoException ex)
            {
                return BadRequest(new ApiError("imagen_invalida", ex.Message));
            }
        }
    }

    [HttpDelete("{elementoId:int}/imagenes/{mediaId:int}")]
    public async Task<IActionResult> EliminarImagen(int elementoId, int mediaId, CancellationToken ct)
    {
        var organizadorId = GetOrganizadorIdClaim();
        var isAdmin = EsPlatformAdmin();
        if (organizadorId == null && !isAdmin)
            return Unauthorized(new ApiError("no_autenticado", "Organizador no autenticado"));
        var efectivoId = organizadorId ?? 0;

        try
        {
            var ok = await _mediaService.EliminarImagenDeElementoAsync(efectivoId, elementoId, mediaId, isAdmin, ct);
            if (!ok) return NotFound(new ApiError("no_encontrado", "Imagen no encontrada"));
            return NoContent();
        }
        catch (ElementoNoEncontradoException)
        {
            return NotFound(new ApiError("no_encontrado", "Elemento no encontrado"));
        }
    }

    [HttpPut("{elementoId:int}/imagenes/orden")]
    public async Task<IActionResult> ReordenarImagenes(int elementoId, [FromBody] ReordenImagenesRequest request, CancellationToken ct)
    {
        var organizadorId = GetOrganizadorIdClaim();
        var isAdmin = EsPlatformAdmin();
        if (organizadorId == null && !isAdmin)
            return Unauthorized(new ApiError("no_autenticado", "Organizador no autenticado"));
        var efectivoId = organizadorId ?? 0;

        if (request == null || request.MediaIds == null || request.MediaIds.Count == 0)
            return BadRequest(new ApiError("datos_invalidos", "media_ids requerido"));

        try
        {
            var reordenadas = await _mediaService.ReordenarAsync(efectivoId, elementoId, request, isAdmin, ct);
            return Ok(reordenadas);
        }
        catch (ElementoNoEncontradoException)
        {
            return NotFound(new ApiError("no_encontrado", "Elemento no encontrado"));
        }
        catch (OrdenInvalidoException ex)
        {
            return BadRequest(new ApiError("orden_invalido", ex.Message));
        }
        catch (FormatoInvalidoException ex)
        {
            return BadRequest(new ApiError("datos_invalidos", ex.Message));
        }
    }
}
