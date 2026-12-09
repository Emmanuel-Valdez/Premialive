namespace LiveContest.Core.DTOs.Ranking;

public class Acumulado
{
    public int PuntajeTotal { get; set; }
    public int BonusTotal { get; set; }
    public int Perfectas { get; set; }
}

public record RankingEntry(
    int ParticipanteId,
    string? Nombre,
    int PuntajeTotal,
    int BonusTotal,
    int Perfectas,
    int Posicion);

public record RankingResponse(
    IReadOnlyList<RankingEntry> Items,
    int Total);
