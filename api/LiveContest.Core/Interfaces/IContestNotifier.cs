namespace LiveContest.Core.Interfaces;

public interface IContestNotifier
{
    Task BroadcastToGroupAsync(int eventoId, string method, object payload, CancellationToken ct = default);
    Task SendToConnectionAsync(string connectionId, string method, object payload, CancellationToken ct = default);
    Task BroadcastCountdownStarted(int eventoId, object payload, CancellationToken ct = default);
    Task BroadcastQuestionStarted(int eventoId, object payload, CancellationToken ct = default);
    Task BroadcastQuestionEnded(int eventoId, object payload, CancellationToken ct = default);
    Task BroadcastContestEnded(int eventoId, object payload, CancellationToken ct = default);
    Task BroadcastContestPaused(int eventoId, object payload, CancellationToken ct = default);
    Task BroadcastContestResumed(int eventoId, object payload, CancellationToken ct = default);
    Task BroadcastRankingUpdated(int eventoId, object payload, CancellationToken ct = default);
    Task BroadcastGanadorConfirmado(int eventoId, object payload, CancellationToken ct = default);
    Task BroadcastConsueloSorteado(int eventoId, object payload, CancellationToken ct = default);
}
