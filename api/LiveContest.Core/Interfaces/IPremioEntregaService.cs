using LiveContest.Core.Entities;

namespace LiveContest.Core.Interfaces;

public interface IPremioEntregaService
{
    Task<PremioEntrega> AvanzarEstadoAsync(int premioId, EstadoPremio nuevoEstado, CancellationToken ct = default);
    Task<IReadOnlyList<PremioEntrega>> ListarAsync(int eventoId, CancellationToken ct = default);
    Task<PremioEntrega?> ObtenerPorIdAsync(int premioId, CancellationToken ct = default);
}
