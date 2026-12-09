using System.Collections.Concurrent;

namespace LiveContest.Core.Entities;

public class ConnectionInfo
{
    public string ConnectionId { get; set; } = string.Empty;
    public int? ParticipanteId { get; set; }
    public DateTime ConnectedAt { get; set; } = DateTime.UtcNow;
}

public class ContestLiveState
{
    public int EventoId { get; set; }
    public CancellationTokenSource Cts { get; set; } = new CancellationTokenSource();
    public DateTime? CountdownStartedAt { get; set; }
    public DateTime? ContestStartedAt { get; set; }
    public int? PreguntaActualIndice { get; set; }
    public DateTime? PreguntaActualIniciaEn { get; set; }
    public DateTime? PreguntaActualExpiraEn { get; set; }
    public bool ContestPausado { get; set; }
    public Task? LoopTask { get; set; }
    public DateTime? PausedAt { get; set; }
    public TimeSpan? RemainingOnPause { get; set; }

    public ConcurrentDictionary<string, ConnectionInfo> Connections { get; } = new();

    public int Conectados => Connections.Count;
}
