namespace LiveContest.Core.Entities;

public class MediaAsset
{
    public int Id { get; set; }
    public int OrganizadorId { get; set; }
    public string Tipo { get; set; } = string.Empty;
    public int? EntidadId { get; set; }
    public int? Posicion { get; set; }
    public string Fuente { get; set; } = string.Empty;
    public string? UrlExterna { get; set; }
    public string? ObjectKey { get; set; }
    public Dictionary<string, string>? Variantes { get; set; }
    public string? MimeType { get; set; }
    public long? TamanoBytes { get; set; }
    public int? Ancho { get; set; }
    public int? Alto { get; set; }
    public DateTime CreatedAt { get; set; }

    public Organizador Organizador { get; set; } = null!;
}
