using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;

namespace LiveContest.Core.DTOs.Media;

public record MediaResponse(
    int Id,
    [property: JsonPropertyName("organizador_id")] int OrganizadorId,
    string Tipo,
    [property: JsonPropertyName("entidad_id")] int? EntidadId,
    string Fuente,
    [property: JsonPropertyName("object_key")] string? ObjectKey,
    [property: JsonPropertyName("url_externa")] string? UrlExterna,
    Dictionary<string, string>? Variantes,
    [property: JsonPropertyName("mime_type")] string? MimeType,
    [property: JsonPropertyName("tamano_bytes")] long? TamanoBytes,
    int? Ancho,
    int? Alto,
    [property: JsonPropertyName("url_publica")] string? UrlPublica,
    [property: JsonPropertyName("created_at")] DateTime CreatedAt);

public record MediaUploadRequest : IValidatableObject
{
    [Required(ErrorMessage = "El archivo es requerido")]
    public IFormFile File { get; init; } = null!;

    [Required(ErrorMessage = "El tipo es requerido")]
    public string Tipo { get; init; } = string.Empty;

    [JsonPropertyName("entidad_id")]
    public int? EntidadId { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var allowed = new[] { "elemento", "pregunta", "evento_banner", "evento_fondo", "organizador_logo" };
        if (!string.IsNullOrWhiteSpace(Tipo) && !allowed.Contains(Tipo.Trim().ToLowerInvariant()))
        {
            yield return new ValidationResult(
                $"El tipo debe ser uno de: {string.Join(", ", allowed)}",
                new[] { nameof(Tipo) });
        }

        if (EntidadId.HasValue && EntidadId.Value <= 0)
        {
            yield return new ValidationResult("El entidad_id debe ser positivo", new[] { nameof(EntidadId) });
        }

        if (File != null && File.Length == 0)
        {
            yield return new ValidationResult("El archivo no puede estar vacio", new[] { nameof(File) });
        }
    }
}

public record ReordenImagenesRequest : IValidatableObject
{
    [Required(ErrorMessage = "Los media_ids son requeridos")]
    [JsonPropertyName("media_ids")]
    public List<int> MediaIds { get; init; } = new();

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (MediaIds == null || MediaIds.Count == 0)
        {
            yield return new ValidationResult("Debe proporcionar al menos un media_id", new[] { nameof(MediaIds) });
            yield break;
        }

        if (MediaIds.Any(id => id <= 0))
        {
            yield return new ValidationResult("Cada media_id debe ser positivo", new[] { nameof(MediaIds) });
        }

        if (MediaIds.Distinct().Count() != MediaIds.Count)
        {
            yield return new ValidationResult("Los media_ids deben ser distintos", new[] { nameof(MediaIds) });
        }
    }
}
