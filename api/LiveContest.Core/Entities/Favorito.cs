namespace LiveContest.Core.Entities;

public class Favorito
{
    public int Id { get; set; }
    public int ParticipanteId { get; set; }
    public int? ElementoId { get; set; }
    public int Posicion { get; set; }
    public int EventoId { get; set; }
    public string? ElementoSnapshot { get; set; }

    public Participante Participante { get; set; } = null!;
    public Elemento? Elemento { get; set; }
    public Evento Evento { get; set; } = null!;
}
