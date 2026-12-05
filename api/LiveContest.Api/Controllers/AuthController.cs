using LiveContest.Core.DTOs.Auth;
using LiveContest.Core.Exceptions;
using LiveContest.Core.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace LiveContest.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly IAuthService _service;

    public AuthController(IAuthService service)
    {
        _service = service;
    }

    [EnableRateLimiting(RateLimitPolicies.Registro)]
    [HttpPost("registro")]
    public async Task<ActionResult<UsuarioResponse>> Registro(
        [FromBody] RegistroOrganizadorRequest request, CancellationToken ct)
    {
        try
        {
            var creado = await _service.RegistroAsync(request, ct);
            return StatusCode(StatusCodes.Status201Created, creado);
        }
        catch (EmailDuplicadoException)
        {
            return Conflict(new ApiError(
                "email_duplicado",
                "Ya existe una cuenta con ese email"));
        }
        catch (SlugDuplicadoException)
        {
            return Conflict(new ApiError(
                "slug_duplicado",
                "Ya existe un organizador con ese slug",
                new { slug = request.Slug }));
        }
        catch (RegistroFallidoException ex)
        {
            return BadRequest(new ApiError(
                "registro_invalido",
                ex.Message,
                ex.Errores));
        }
    }

    [EnableRateLimiting(RateLimitPolicies.Login)]
    [HttpPost("login")]
    public async Task<ActionResult<AuthResponse>> Login(
        [FromBody] LoginRequest request, CancellationToken ct)
    {
        var auth = await _service.LoginAsync(request, ct);
        return auth is null
            ? Unauthorized(new ApiError("credenciales_invalidas", "Email o password incorrectos"))
            : Ok(auth);
    }

    [Authorize]
    [HttpGet("me")]
    public async Task<ActionResult<UsuarioResponse>> Me(CancellationToken ct)
    {
        var usuario = await _service.ObtenerActualAsync(User, ct);
        return usuario is null
            ? Unauthorized(new ApiError("no_autenticado", "Usuario no autenticado"))
            : Ok(usuario);
    }
}
