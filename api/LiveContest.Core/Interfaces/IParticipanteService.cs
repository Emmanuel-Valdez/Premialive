using LiveContest.Core.DTOs.Participante;

namespace LiveContest.Core.Interfaces;

public interface IParticipanteService
{
    Task<ParticipanteResponse> RegistroAsync(int eventoId, RegistroParticipanteRequest request, string? ipOrigen, string? userAgent, CancellationToken ct = default);
    Task<ParticipanteResponse?> ObtenerPorCodigoAsync(string codigo, CancellationToken ct = default);
    Task<ParticipanteResponse?> ActualizarAsync(string codigo, ActualizarParticipanteRequest request, string? ipOrigen, CancellationToken ct = default);
    Task<ParticipanteListResponse> ListarPorEventoAsync(int eventoId, string? buscar, bool? consentimientoComercial, int page, int pageSize, int? organizadorIdClaim, bool esPlatformAdmin, CancellationToken ct = default);
}
