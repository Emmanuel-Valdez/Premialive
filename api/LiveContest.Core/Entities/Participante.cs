namespace LiveContest.Core.Entities;

public class Participante
{
    public int Id { get; set; }
    public int EventoId { get; set; }
    public int OrganizadorId { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? Telefono { get; set; }
    public bool AceptoByC { get; set; }
    public bool ConsentimientoComercial { get; set; }
    public string CodigoAcceso { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public string? BasesVersion { get; set; }
    public string? ConsentimientoVersion { get; set; }
    public DateTime? ConsentimientoFecha { get; set; }
    public string? IpOrigen { get; set; }
    public string? UserAgent { get; set; }

    public Evento Evento { get; set; } = null!;
    public ICollection<Respuesta> Respuestas { get; set; } = new List<Respuesta>();
    public ICollection<Favorito> Favoritos { get; set; } = new List<Favorito>();
}
