namespace LiveContest.Core.Entities;

public class Respuesta
{
    public int Id { get; set; }
    public int ParticipanteId { get; set; }
    public int PreguntaId { get; set; }
    public int OpcionElegida { get; set; }
    public bool Correcta { get; set; }
    public int PuntosObtenidos { get; set; }
    public DateTime TimestampRespuesta { get; set; }
    public int TiempoRestante { get; set; }

    public Participante Participante { get; set; } = null!;
    public Pregunta Pregunta { get; set; } = null!;
}
