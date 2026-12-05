namespace LiveContest.Core.Entities;

public class Organizador
{
    public int Id { get; set; }
    public string? UserId { get; set; }
    public bool Activo { get; set; } = true;
    public string Nombre { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public string ContactoEmail { get; set; } = string.Empty;
    public string? ContactoTelefono { get; set; }
    public string? DatosFiscales { get; set; }
    public string? ConfigVisual { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public ICollection<Evento> Eventos { get; set; } = new List<Evento>();
    public ICollection<Elemento> Elementos { get; set; } = new List<Elemento>();
}
