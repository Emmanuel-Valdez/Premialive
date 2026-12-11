namespace LiveContest.Core.Entities;

public class Evento
{
    public int Id { get; set; }
    public int OrganizadorId { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public EstadoEvento Estado { get; set; } = EstadoEvento.Borrador;
    public string? ConfigVisual { get; set; }
    public DateTime FechaHora { get; set; }
    public int DuracionSegundos { get; set; }
    public int CantidadPreguntas { get; set; }
    public string? Reglas { get; set; }
    public string? Premio { get; set; }
    public string? PremioConsuelo { get; set; }
    public bool ConsueloHabilitado { get; set; }
    public int ConsueloMinRespuestas { get; set; }
    public int? GaleriaId { get; set; }
    public string? BancoPreguntas { get; set; }
    public bool PreguntasCongeladas { get; set; }
    public bool CatalogoHabilitado { get; set; }
    public DateTime? CountdownStartedAt { get; set; }
    public DateTime? ContestStartedAt { get; set; }
    public int? PreguntaActualIndice { get; set; }
    public DateTime? PreguntaActualIniciaEn { get; set; }
    public DateTime? PreguntaActualExpiraEn { get; set; }
    public bool ContestPausado { get; set; }
    public int TiempoPorPreguntaSec { get; set; } = 35;
    public int TiempoTransicionSec { get; set; } = 4;
    public int? GanadorParticipanteId { get; set; }
    public DateTime? GanadorConfirmadoAt { get; set; }
    public string? GanadorConfirmadoPor { get; set; }
    public int? ConsueloGanadorId { get; set; }
    public DateTime? ConsueloSorteadoAt { get; set; }
    public string? ConsueloSorteoSeed { get; set; }
    public string? ConsueloSnapshotJson { get; set; }
    public DateTime? ConsueloDescartadoAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public Organizador Organizador { get; set; } = null!;
    public Participante? GanadorParticipante { get; set; }
    public Participante? ConsueloGanador { get; set; }
    public ICollection<Participante> Participantes { get; set; } = new List<Participante>();
    public ICollection<Pregunta> Preguntas { get; set; } = new List<Pregunta>();
    public ICollection<EventoPregunta> EventoPreguntas { get; set; } = new List<EventoPregunta>();
    public ICollection<PremioEntrega> PremioEntregas { get; set; } = new List<PremioEntrega>();
}
