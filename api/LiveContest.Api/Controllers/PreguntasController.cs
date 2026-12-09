using LiveContest.Core.DTOs.Pregunta;
using LiveContest.Core.Exceptions;
using LiveContest.Core.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace LiveContest.Api.Controllers;

[ApiController]
[Route("api/preguntas")]
[Authorize]
public class PreguntasController : ControllerBase
{
    private readonly IPreguntaService _service;
    private readonly IMediaService _mediaService;

    public PreguntasController(IPreguntaService service, IMediaService mediaService)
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
    public async Task<ActionResult<PreguntaResponse>> Crear(
        [FromBody] CrearPreguntaRequest request, CancellationToken ct)
    {
        try
        {
            var creada = await _service.CrearAsync(request, ct);
            return CreatedAtAction(nameof(ObtenerPorId), new { id = creada.Id }, creada);
        }
        catch (OrganizadorNoEncontradoException)
        {
            return Unauthorized(new ApiError("no_autenticado", "Organizador no autenticado"));
        }
        catch (FormatoInvalidoException ex)
        {
            return BadRequest(new ApiError(ex.Message, ex.Message));
        }
    }

    [HttpGet]
    public async Task<ActionResult<PreguntaListResponse>> Listar(
        [FromQuery] string? buscar,
        [FromQuery] string? categoria,
        [FromQuery] string? dificultad,
        [FromQuery] string? estado,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var resultado = await _service.ListarAsync(buscar, categoria, dificultad, estado, page, pageSize, ct);
        return Ok(resultado);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<PreguntaResponse>> ObtenerPorId(int id, CancellationToken ct)
    {
        var pregunta = await _service.ObtenerPorIdAsync(id, ct);
        return pregunta is null
            ? NotFound(new ApiError("no_encontrado", "Pregunta no encontrada"))
            : Ok(pregunta);
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<PreguntaResponse>> Actualizar(
        int id, [FromBody] ActualizarPreguntaRequest request, CancellationToken ct)
    {
        try
        {
            var actualizada = await _service.ActualizarAsync(id, request, ct);
            return actualizada is null
                ? NotFound(new ApiError("no_encontrado", "Pregunta no encontrada"))
                : Ok(actualizada);
        }
        catch (FormatoInvalidoException ex)
        {
            return BadRequest(new ApiError(ex.Message, ex.Message));
        }
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Eliminar(int id, CancellationToken ct)
    {
        var eliminado = await _service.EliminarAsync(id, ct);
        return eliminado
            ? NoContent()
            : NotFound(new ApiError("no_encontrado", "Pregunta no encontrada"));
    }

    [HttpPost("import")]
    [RequestSizeLimit(2 * 1024 * 1024 + 1024)]
    public async Task<IActionResult> Importar(IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
        {
            return BadRequest(new ApiError("formato_invalido", "Archivo requerido"));
        }

        try
        {
            await using var stream = file.OpenReadStream();
            var resultado = await _service.ImportarAsync(stream, file.ContentType, file.Length, ct);
            return Ok(resultado);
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

    // --- Imagen de pregunta (MinIO) ---

    [HttpPost("{preguntaId:int}/imagen")]
    [EnableRateLimiting(RateLimitPolicies.MediaUpload)]
    [RequestSizeLimit(11 * 1024 * 1024)]
    public async Task<IActionResult> SubirImagen(int preguntaId, IFormFile? file, CancellationToken ct)
    {
        var organizadorId = GetOrganizadorIdClaim();
        var isAdmin = EsPlatformAdmin();
        if (organizadorId == null && !isAdmin)
            return Unauthorized(new ApiError("no_autenticado", "Organizador no autenticado"));
        var efectivoId = organizadorId ?? 0;

        // file can be via Form.Files as well
        if (file == null && Request.HasFormContentType && Request.Form.Files.Count > 0)
            file = Request.Form.Files[0];

        if (file == null || file.Length == 0)
            return BadRequest(new ApiError("imagen_no_valida", "Archivo requerido"));

        try
        {
            await _mediaService.SubirImagenPreguntaAsync(efectivoId, preguntaId, file, isAdmin, ct);
            var pregunta = await _service.ObtenerPorIdAsync(preguntaId, ct);
            if (pregunta == null) return NotFound(new ApiError("no_encontrado", "Pregunta no encontrada"));
            return Ok(pregunta);
        }
        catch (PreguntaNoEncontradaException)
        {
            return NotFound(new ApiError("no_encontrado", "Pregunta no encontrada"));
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

    [HttpDelete("{preguntaId:int}/imagen")]
    public async Task<IActionResult> EliminarImagen(int preguntaId, CancellationToken ct)
    {
        var organizadorId = GetOrganizadorIdClaim();
        var isAdmin = EsPlatformAdmin();
        if (organizadorId == null && !isAdmin)
            return Unauthorized(new ApiError("no_autenticado", "Organizador no autenticado"));
        var efectivoId = organizadorId ?? 0;

        try
        {
            await _mediaService.EliminarImagenPreguntaAsync(efectivoId, preguntaId, isAdmin, ct);
            return NoContent();
        }
        catch (PreguntaNoEncontradaException)
        {
            return NotFound(new ApiError("no_encontrado", "Pregunta no encontrada"));
        }
    }
}
