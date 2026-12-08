namespace LiveContest.Core.Entities;

public class Elemento
{
    public int Id { get; set; }
    public int OrganizadorId { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string? Descripcion { get; set; }
    public List<string> Imagenes { get; set; } = new();
    public decimal? Precio { get; set; }
    public string? Moneda { get; set; }
    public string? EnlaceExt { get; set; }
    public string? Categoria { get; set; }
    public int? Posicion { get; set; }
    public string? Estado { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public Organizador Organizador { get; set; } = null!;
    public ICollection<Favorito> Favoritos { get; set; } = new List<Favorito>();
}
