namespace LiveContest.Core.Entities;

public class Pregunta
{
    public int Id { get; set; }
    public int? EventoId { get; set; }
    public int OrganizadorId { get; set; }
    public string Enunciado { get; set; } = string.Empty;
    public List<string> Opciones { get; set; } = new();
    public int CorrectaIdx { get; set; }
    public string? Categoria { get; set; }
    public string? Dificultad { get; set; }
    public string? Estado { get; set; }
    public string? Explicacion { get; set; }
    public string? ImagenUrl { get; set; }
    public string? ImagenObjectKey { get; set; }
    public Dictionary<string, string>? ImagenVariantes { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public Evento? Evento { get; set; }
    public Organizador Organizador { get; set; } = null!;
    public ICollection<Respuesta> Respuestas { get; set; } = new List<Respuesta>();
    public ICollection<EventoPregunta> EventoPreguntas { get; set; } = new List<EventoPregunta>();
}
