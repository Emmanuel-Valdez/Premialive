using LiveContest.Core.Entities;

namespace LiveContest.Core.Interfaces;

public interface IContestStateStore
{
    ContestLiveState GetOrCreate(int eventoId);
    bool TryGet(int eventoId, out ContestLiveState? state);
    void Remove(int eventoId);
    IReadOnlyDictionary<int, ContestLiveState> All { get; }

    void AddConnection(int eventoId, string connectionId, int? participanteId);
    void RemoveConnection(string connectionId);
    int CountConnections(int eventoId);
    bool TryGetConnection(string connectionId, out (int eventoId, ConnectionInfo info) result);
}
