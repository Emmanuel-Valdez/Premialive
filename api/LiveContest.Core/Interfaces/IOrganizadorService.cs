using LiveContest.Core.DTOs.Organizador;

namespace LiveContest.Core.Interfaces;

public interface IOrganizadorService
{
    Task<OrganizadorResponse> CrearAsync(CrearOrganizadorRequest request, CancellationToken ct = default);
    Task<OrganizadorResponse?> ObtenerPorIdAsync(int id, CancellationToken ct = default);
    Task<OrganizadorListResponse> ListarAsync(string? buscar, int page, int pageSize, CancellationToken ct = default);
    Task<OrganizadorResponse?> ActualizarAsync(int id, ActualizarOrganizadorRequest request, CancellationToken ct = default);
    Task<bool> EliminarAsync(int id, CancellationToken ct = default);
    Task<OrganizadorResponse?> CambiarActivoAsync(int id, bool activo, CancellationToken ct = default);
}
