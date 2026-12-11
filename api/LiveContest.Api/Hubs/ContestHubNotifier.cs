using LiveContest.Core.Interfaces;
using Microsoft.AspNetCore.SignalR;

namespace LiveContest.Api.Hubs;

public class ContestHubNotifier : IContestNotifier
{
    private readonly IHubContext<ContestHub>? _hubContext;
    private readonly ILogger<ContestHubNotifier> _logger;

    public ContestHubNotifier(IHubContext<ContestHub> hubContext, ILogger<ContestHubNotifier> logger)
    {
        _hubContext = hubContext;
        _logger = logger;
    }

    private static string GroupName(int eventoId) => $"evento_{eventoId}";

    public async Task BroadcastToGroupAsync(int eventoId, string method, object payload, CancellationToken ct = default)
    {
        if (_hubContext is null)
        {
            _logger.LogDebug("ContestHubNotifier no-op BroadcastToGroup {Method} evento {EventoId}", method, eventoId);
            return;
        }
        await _hubContext.Clients.Group(GroupName(eventoId)).SendAsync(method, payload, ct);
    }

    public async Task SendToConnectionAsync(string connectionId, string method, object payload, CancellationToken ct = default)
    {
        if (_hubContext is null)
        {
            _logger.LogDebug("ContestHubNotifier no-op SendToConnection {Method} conn {Conn}", method, connectionId);
            return;
        }
        await _hubContext.Clients.Client(connectionId).SendAsync(method, payload, ct);
    }

    public Task BroadcastCountdownStarted(int eventoId, object payload, CancellationToken ct = default)
        => BroadcastToGroupAsync(eventoId, "countdown_started", payload, ct);

    public Task BroadcastQuestionStarted(int eventoId, object payload, CancellationToken ct = default)
        => BroadcastToGroupAsync(eventoId, "question_started", payload, ct);

    public Task BroadcastQuestionEnded(int eventoId, object payload, CancellationToken ct = default)
        => BroadcastToGroupAsync(eventoId, "question_ended", payload, ct);

    public Task BroadcastContestEnded(int eventoId, object payload, CancellationToken ct = default)
        => BroadcastToGroupAsync(eventoId, "contest_ended", payload, ct);

    public Task BroadcastContestPaused(int eventoId, object payload, CancellationToken ct = default)
        => BroadcastToGroupAsync(eventoId, "contest_paused", payload, ct);

    public Task BroadcastContestResumed(int eventoId, object payload, CancellationToken ct = default)
        => BroadcastToGroupAsync(eventoId, "contest_resumed", payload, ct);

    public Task BroadcastRankingUpdated(int eventoId, object payload, CancellationToken ct = default)
        => BroadcastToGroupAsync(eventoId, "ranking_updated", payload, ct);

    public Task BroadcastGanadorConfirmado(int eventoId, object payload, CancellationToken ct = default)
        => BroadcastToGroupAsync(eventoId, "ganador_confirmado", payload, ct);

    public Task BroadcastConsueloSorteado(int eventoId, object payload, CancellationToken ct = default)
        => BroadcastToGroupAsync(eventoId, "consuelo_sorteado", payload, ct);
}

// No-op fallback when SignalR not available (e.g. tests)
public class NoOpContestNotifier : IContestNotifier
{
    public Task BroadcastToGroupAsync(int eventoId, string method, object payload, CancellationToken ct = default) => Task.CompletedTask;
    public Task SendToConnectionAsync(string connectionId, string method, object payload, CancellationToken ct = default) => Task.CompletedTask;
    public Task BroadcastCountdownStarted(int eventoId, object payload, CancellationToken ct = default) => Task.CompletedTask;
    public Task BroadcastQuestionStarted(int eventoId, object payload, CancellationToken ct = default) => Task.CompletedTask;
    public Task BroadcastQuestionEnded(int eventoId, object payload, CancellationToken ct = default) => Task.CompletedTask;
    public Task BroadcastContestEnded(int eventoId, object payload, CancellationToken ct = default) => Task.CompletedTask;
    public Task BroadcastContestPaused(int eventoId, object payload, CancellationToken ct = default) => Task.CompletedTask;
    public Task BroadcastContestResumed(int eventoId, object payload, CancellationToken ct = default) => Task.CompletedTask;
    public Task BroadcastRankingUpdated(int eventoId, object payload, CancellationToken ct = default) => Task.CompletedTask;
    public Task BroadcastGanadorConfirmado(int eventoId, object payload, CancellationToken ct = default) => Task.CompletedTask;
    public Task BroadcastConsueloSorteado(int eventoId, object payload, CancellationToken ct = default) => Task.CompletedTask;
}
