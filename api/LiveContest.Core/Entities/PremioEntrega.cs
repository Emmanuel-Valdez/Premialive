namespace LiveContest.Core.Entities;

public class PremioEntrega
{
    public int Id { get; set; }
    public int EventoId { get; set; }
    public int ParticipanteId { get; set; }
    public int OrganizadorId { get; set; }
    public TipoPremio Tipo { get; set; }
    public EstadoPremio Estado { get; set; } = EstadoPremio.Pendiente;
    public string? DescripcionPremio { get; set; }
    public string? FavoritoSnapshotJson { get; set; }
    public string? Notas { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public Evento Evento { get; set; } = null!;
    public Participante Participante { get; set; } = null!;
}
