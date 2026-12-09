using LiveContest.Core.DTOs.Ranking;

namespace LiveContest.Core.Interfaces;

public record SubmitAnswerResult(bool Correcta, int Puntos, int TiempoRestante, int OpcionReal);

public interface IContestService
{
    Task IniciarAsync(int eventoId, CancellationToken ct = default);
    Task PausarAsync(int eventoId, CancellationToken ct = default);
    Task ReanudarAsync(int eventoId, CancellationToken ct = default);
    Task SiguienteAsync(int eventoId, CancellationToken ct = default);
    Task CancelarAsync(int eventoId, CancellationToken ct = default);
    Task<SubmitAnswerResult> SubmitAnswerAsync(int eventoId, int preguntaId, int opcionIdxBarajado, int participanteId, CancellationToken ct = default);
    Task RecuperarConcursosActivosAsync(CancellationToken ct = default);
}
