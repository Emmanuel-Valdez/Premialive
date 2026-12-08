namespace LiveContest.Core.Entities;

public class EventoPregunta
{
    public int EventoId { get; set; }
    public int PreguntaId { get; set; }
    public int Orden { get; set; }
    public string SnapshotEnunciado { get; set; } = string.Empty;
    public List<string> SnapshotOpciones { get; set; } = new();
    public int SnapshotCorrectaIdx { get; set; }
    public string? SnapshotCategoria { get; set; }
    public string? SnapshotDificultad { get; set; }
    public DateTime CreatedAt { get; set; }

    public Evento Evento { get; set; } = null!;
    public Pregunta Pregunta { get; set; } = null!;
}
