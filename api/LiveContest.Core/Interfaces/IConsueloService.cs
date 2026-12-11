using LiveContest.Core.Entities;

namespace LiveContest.Core.Interfaces;

public record ConsueloSorteoResult(
    int EventoId,
    int GanadorId,
    string? GanadorNombre,
    int ElegiblesCount,
    DateTime SorteadoAt,
    string Seed,
    bool EsResorteo,
    int PremioEntregaId,
    IReadOnlyList<int> ElegiblesIds,
    IReadOnlyList<int> SorteosPreviosIds);

public record ConsueloDescarteResult(
    int EventoId,
    DateTime DescartadoAt);

public interface IConsueloService
{
    Task<ConsueloSorteoResult> SortearAsync(int eventoId, bool forzar, CancellationToken ct = default);
    Task<ConsueloDescarteResult> DescartarAsync(int eventoId, CancellationToken ct = default);
}
