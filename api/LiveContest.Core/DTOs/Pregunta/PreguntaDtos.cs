using System.ComponentModel.DataAnnotations;

namespace LiveContest.Core.DTOs.Pregunta;

public record CrearPreguntaRequest : IValidatableObject
{
    [Required(ErrorMessage = "El enunciado es requerido")]
    [StringLength(2000, MinimumLength = 1, ErrorMessage = "El enunciado debe tener entre 1 y 2000 caracteres")]
    public string Enunciado { get; init; } = string.Empty;

    [Required(ErrorMessage = "Las opciones son requeridas")]
    public List<string> Opciones { get; init; } = new();

    [Required(ErrorMessage = "El indice de la opcion correcta es requerido")]
    public int? CorrectaIdx { get; init; }

    [StringLength(100, ErrorMessage = "La categoria no puede superar 100 caracteres")]
    public string? Categoria { get; init; }

    public string? Dificultad { get; init; }

    public string? Estado { get; init; }

    [StringLength(2000, ErrorMessage = "La explicacion no puede superar 2000 caracteres")]
    public string? Explicacion { get; init; }

    [Url(ErrorMessage = "La imagen_url debe ser una URL valida")]
    [StringLength(2048, ErrorMessage = "La imagen_url no puede superar 2048 caracteres")]
    public string? ImagenUrl { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Opciones is null)
        {
            yield return new ValidationResult("Las opciones son requeridas", new[] { nameof(Opciones) });
            yield break;
        }

        if (Opciones.Count < 2 || Opciones.Count > 5)
        {
            yield return new ValidationResult("Debe haber entre 2 y 5 opciones", new[] { nameof(Opciones) });
        }

        for (var i = 0; i < Opciones.Count; i++)
        {
            var op = Opciones[i];
            if (string.IsNullOrWhiteSpace(op) || op.Length > 500)
            {
                yield return new ValidationResult($"La opcion {i + 1} debe tener entre 1 y 500 caracteres", new[] { nameof(Opciones) });
            }
        }

        if (CorrectaIdx is null)
        {
            yield return new ValidationResult("El indice de la opcion correcta es requerido", new[] { nameof(CorrectaIdx) });
        }
        else if (Opciones.Count >= 2 && (CorrectaIdx < 0 || CorrectaIdx >= Opciones.Count))
        {
            yield return new ValidationResult("El indice de la opcion correcta esta fuera de rango", new[] { nameof(CorrectaIdx) });
        }
        else if (CorrectaIdx < 0 || CorrectaIdx > 4)
        {
            yield return new ValidationResult("El indice de la opcion correcta esta fuera de rango", new[] { nameof(CorrectaIdx) });
        }

        if (!string.IsNullOrWhiteSpace(Dificultad))
        {
            var d = Dificultad.Trim().ToLowerInvariant();
            if (d != "facil" && d != "medio" && d != "dificil")
            {
                yield return new ValidationResult("La dificultad debe ser facil, medio o dificil", new[] { nameof(Dificultad) });
            }
        }

        if (!string.IsNullOrWhiteSpace(Estado))
        {
            var e = Estado.Trim().ToLowerInvariant();
            if (e != "borrador" && e != "publicada" && e != "archivada")
            {
                yield return new ValidationResult("El estado debe ser borrador, publicada o archivada", new[] { nameof(Estado) });
            }
        }

        if (!string.IsNullOrWhiteSpace(Categoria) && Categoria.Trim().Length > 100)
        {
            yield return new ValidationResult("La categoria no puede superar 100 caracteres", new[] { nameof(Categoria) });
        }
    }
}

public record ActualizarPreguntaRequest : IValidatableObject
{
    [StringLength(2000, MinimumLength = 1, ErrorMessage = "El enunciado debe tener entre 1 y 2000 caracteres")]
    public string? Enunciado { get; init; }

    public List<string>? Opciones { get; init; }

    public int? CorrectaIdx { get; init; }

    [StringLength(100, ErrorMessage = "La categoria no puede superar 100 caracteres")]
    public string? Categoria { get; init; }

    public string? Dificultad { get; init; }

    public string? Estado { get; init; }

    [StringLength(2000, ErrorMessage = "La explicacion no puede superar 2000 caracteres")]
    public string? Explicacion { get; init; }

    [Url(ErrorMessage = "La imagen_url debe ser una URL valida")]
    [StringLength(2048, ErrorMessage = "La imagen_url no puede superar 2048 caracteres")]
    public string? ImagenUrl { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Enunciado is not null && (string.IsNullOrWhiteSpace(Enunciado) || Enunciado.Length > 2000))
        {
            yield return new ValidationResult("El enunciado debe tener entre 1 y 2000 caracteres", new[] { nameof(Enunciado) });
        }

        if (Opciones is not null)
        {
            if (Opciones.Count < 2 || Opciones.Count > 5)
            {
                yield return new ValidationResult("Debe haber entre 2 y 5 opciones", new[] { nameof(Opciones) });
            }

            for (var i = 0; i < Opciones.Count; i++)
            {
                var op = Opciones[i];
                if (string.IsNullOrWhiteSpace(op) || op.Length > 500)
                {
                    yield return new ValidationResult($"La opcion {i + 1} debe tener entre 1 y 500 caracteres", new[] { nameof(Opciones) });
                }
            }

            if (CorrectaIdx is not null && (CorrectaIdx < 0 || CorrectaIdx >= Opciones.Count))
            {
                yield return new ValidationResult("El indice de la opcion correcta esta fuera de rango", new[] { nameof(CorrectaIdx) });
            }
        }
        else if (CorrectaIdx is not null && (CorrectaIdx < 0 || CorrectaIdx > 4))
        {
            yield return new ValidationResult("El indice de la opcion correcta esta fuera de rango", new[] { nameof(CorrectaIdx) });
        }

        if (!string.IsNullOrWhiteSpace(Dificultad))
        {
            var d = Dificultad.Trim().ToLowerInvariant();
            if (d != "facil" && d != "medio" && d != "dificil")
            {
                yield return new ValidationResult("La dificultad debe ser facil, medio o dificil", new[] { nameof(Dificultad) });
            }
        }

        if (!string.IsNullOrWhiteSpace(Estado))
        {
            var e = Estado.Trim().ToLowerInvariant();
            if (e != "borrador" && e != "publicada" && e != "archivada")
            {
                yield return new ValidationResult("El estado debe ser borrador, publicada o archivada", new[] { nameof(Estado) });
            }
        }
    }
}

public record PreguntaResponse(
    int Id,
    int OrganizadorId,
    string Enunciado,
    IReadOnlyList<string> Opciones,
    int CorrectaIdx,
    string? Categoria,
    string? Dificultad,
    string? Estado,
    string? Explicacion,
    string? ImagenUrl,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public record PreguntaListResponse(
    IReadOnlyList<PreguntaResponse> Items,
    int Total,
    int Page,
    int PageSize);

public record SeleccionPreguntasRequest : IValidatableObject
{
    [Required(ErrorMessage = "La cantidad es requerida")]
    [Range(15, 20, ErrorMessage = "La cantidad debe ser entre 15 y 20")]
    public int Cantidad { get; init; }

    [StringLength(100, ErrorMessage = "La categoria no puede superar 100 caracteres")]
    public string? Categoria { get; init; }

    public string? Dificultad { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!string.IsNullOrWhiteSpace(Dificultad))
        {
            var d = Dificultad.Trim().ToLowerInvariant();
            if (d != "facil" && d != "medio" && d != "dificil")
            {
                yield return new ValidationResult("La dificultad debe ser facil, medio o dificil", new[] { nameof(Dificultad) });
            }
        }
    }
}

public record ImportarPreguntaError(int Fila, string Motivo);

public record ImportarPreguntasResponse(
    int Total,
    int Creadas,
    IReadOnlyList<ImportarPreguntaError> Errores);

public record EventoPreguntaResponse(
    int PreguntaId,
    int Orden,
    string SnapshotEnunciado,
    IReadOnlyList<string> SnapshotOpciones,
    int SnapshotCorrectaIdx,
    string? SnapshotCategoria,
    string? SnapshotDificultad,
    DateTime CreatedAt);

public record ReordenarPreguntasRequest
{
    [Required(ErrorMessage = "La lista de preguntas es requerida")]
    [MinLength(1, ErrorMessage = "Debe haber al menos 1 pregunta")]
    public List<int> PreguntaIds { get; init; } = new();
}
