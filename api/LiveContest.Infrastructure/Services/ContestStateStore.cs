using System.Collections.Concurrent;
using LiveContest.Core.Entities;
using LiveContest.Core.Interfaces;

namespace LiveContest.Infrastructure.Services;

public class ContestStateStore : IContestStateStore
{
    private readonly ConcurrentDictionary<int, ContestLiveState> _store = new();
    private readonly ConcurrentDictionary<string, int> _connectionToEvento = new();

    public ContestLiveState GetOrCreate(int eventoId)
    {
        return _store.GetOrAdd(eventoId, id => new ContestLiveState { EventoId = id });
    }

    public bool TryGet(int eventoId, out ContestLiveState? state)
    {
        return _store.TryGetValue(eventoId, out state);
    }

    public void Remove(int eventoId)
    {
        if (_store.TryRemove(eventoId, out var state))
        {
            try { state.Cts.Cancel(); } catch { }
            try { state.Cts.Dispose(); } catch { }
            foreach (var connId in state.Connections.Keys)
                _connectionToEvento.TryRemove(connId, out _);
        }
    }

    public IReadOnlyDictionary<int, ContestLiveState> All => _store;

    public void AddConnection(int eventoId, string connectionId, int? participanteId)
    {
        var state = GetOrCreate(eventoId);
        state.Connections[connectionId] = new ConnectionInfo
        {
            ConnectionId = connectionId,
            ParticipanteId = participanteId,
            ConnectedAt = DateTime.UtcNow
        };
        _connectionToEvento[connectionId] = eventoId;
    }

    public void RemoveConnection(string connectionId)
    {
        if (_connectionToEvento.TryRemove(connectionId, out var eventoId))
        {
            if (_store.TryGetValue(eventoId, out var state))
                state.Connections.TryRemove(connectionId, out _);
        }
        else
        {
            // fallback: search all
            foreach (var kv in _store)
                kv.Value.Connections.TryRemove(connectionId, out _);
        }
    }

    public int CountConnections(int eventoId)
    {
        return _store.TryGetValue(eventoId, out var state) ? state.Connections.Count : 0;
    }

    public bool TryGetConnection(string connectionId, out (int eventoId, ConnectionInfo info) result)
    {
        if (_connectionToEvento.TryGetValue(connectionId, out var eventoId) && _store.TryGetValue(eventoId, out var state) && state.Connections.TryGetValue(connectionId, out var info))
        {
            result = (eventoId, info);
            return true;
        }
        result = default;
        return false;
    }
}
