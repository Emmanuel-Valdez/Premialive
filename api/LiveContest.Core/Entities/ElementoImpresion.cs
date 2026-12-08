namespace LiveContest.Core.Entities;

public class ElementoImpresion
{
    public int Id { get; set; }
    public int ElementoId { get; set; }
    public int EventoId { get; set; }
    public int ParticipanteId { get; set; }
    public DateTime CreatedAt { get; set; }

    public Elemento Elemento { get; set; } = null!;
    public Evento Evento { get; set; } = null!;
    public Participante Participante { get; set; } = null!;
}
