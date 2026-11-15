using LiveContest.Core.DTOs.Evento;
using LiveContest.Core.Entities;

namespace LiveContest.Core.Interfaces;

public interface IEventoService
{
    Task<EventoResponse> CrearAsync(CrearEventoRequest request, CancellationToken ct = default);
    Task<EventoResponse?> ObtenerPorIdAsync(int id, CancellationToken ct = default);
    Task<EventoListResponse> ListarAsync(
        int? organizadorId, EstadoEvento? estado, string? buscar, int page, int pageSize,
        CancellationToken ct = default);
    Task<EventoResponse?> ActualizarAsync(int id, ActualizarEventoRequest request, CancellationToken ct = default);
    Task<bool> EliminarAsync(int id, CancellationToken ct = default);
    Task<EventoResponse?> CambiarEstadoAsync(int id, CambiarEstadoRequest request, CancellationToken ct = default);
}
