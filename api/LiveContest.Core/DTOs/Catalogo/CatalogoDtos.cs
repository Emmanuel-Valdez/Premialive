namespace LiveContest.Core.DTOs.Catalogo;

public record MetricaElementoResponse(
    int ElementoId,
    string Nombre,
    int Impresiones,
    int ClicsExternos,
    int Votos1ra,
    int Votos2da,
    int Votos3ra,
    int Popularidad);

public record MetricaCatalogoResponse(
    int EventoId,
    int TotalParticipantes,
    int ParticipantesConFavoritos,
    double TasaCompletitud,
    IReadOnlyList<MetricaElementoResponse> Ranking);
