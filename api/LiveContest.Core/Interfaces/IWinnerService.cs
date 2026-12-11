using LiveContest.Core.DTOs.Ranking;

namespace LiveContest.Core.Interfaces;

public record WinnerIdentificationResult(
    RankingEntry GanadorPrincipal,
    IReadOnlyList<RankingEntry> Empatados,
    bool EmpateCompartido,
    IReadOnlyList<RankingEntry> RankingCompleto);

public record ConfirmarGanadorResult(
    int EventoId,
    int GanadorParticipanteId,
    DateTime GanadorConfirmadoAt,
    string? GanadorConfirmadoPor,
    bool YaConfirmado,
    int PremioEntregaId);

public interface IWinnerService
{
    Task<WinnerIdentificationResult> IdentificarGanadorAsync(int eventoId, CancellationToken ct = default);
    Task<ConfirmarGanadorResult> ConfirmarGanadorAsync(int eventoId, string? confirmadoPor, CancellationToken ct = default);
}
