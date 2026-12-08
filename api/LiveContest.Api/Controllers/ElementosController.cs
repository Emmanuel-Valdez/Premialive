using LiveContest.Core.DTOs.Elemento;
using LiveContest.Core.Exceptions;
using LiveContest.Core.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LiveContest.Api.Controllers;

[ApiController]
[Route("api/elementos")]
[Authorize]
public class ElementosController : ControllerBase
{
    private readonly IElementoService _service;

    public ElementosController(IElementoService service)
    {
        _service = service;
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
            // precio/moneda invalida etc -> 400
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
}
