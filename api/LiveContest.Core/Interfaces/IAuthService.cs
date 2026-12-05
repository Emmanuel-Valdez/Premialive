using System.Security.Claims;
using LiveContest.Core.DTOs.Auth;

namespace LiveContest.Core.Interfaces;

public interface IAuthService
{
    Task<UsuarioResponse> RegistroAsync(RegistroOrganizadorRequest request, CancellationToken ct = default);
    Task<AuthResponse?> LoginAsync(LoginRequest request, CancellationToken ct = default);
    Task<UsuarioResponse?> ObtenerActualAsync(ClaimsPrincipal principal, CancellationToken ct = default);
}
