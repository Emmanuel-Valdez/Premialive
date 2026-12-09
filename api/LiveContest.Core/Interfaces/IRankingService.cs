using LiveContest.Core.DTOs.Ranking;

namespace LiveContest.Core.Interfaces;

public interface IRankingService
{
    void Acumular(int eventoId, int participanteId, int puntosObtenidos);
    void LimpiarEvento(int eventoId);
    void LimpiarTodo();
    IReadOnlyList<RankingEntry> GetRankingInMemory(int eventoId);
    Task<IReadOnlyList<RankingEntry>> GetRankingAsync(int eventoId, CancellationToken ct = default);
}
