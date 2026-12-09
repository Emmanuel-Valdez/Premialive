using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using LiveContest.Core.DTOs.Media;

namespace LiveContest.Core.DTOs.Elemento;

public record CrearElementoRequest : IValidatableObject
{
    [Required(ErrorMessage = "El nombre es requerido")]
    [StringLength(200, MinimumLength = 1, ErrorMessage = "El nombre debe tener entre 1 y 200 caracteres")]
    public string Nombre { get; init; } = string.Empty;

    [StringLength(2000, ErrorMessage = "La descripcion no puede superar 2000 caracteres")]
    public string? Descripcion { get; init; }

    [Range(0, double.MaxValue, ErrorMessage = "El precio no puede ser negativo")]
    public decimal? Precio { get; init; }

    [StringLength(3, MinimumLength = 3, ErrorMessage = "La moneda debe tener 3 caracteres")]
    [RegularExpression(@"^[A-Z]{3}$", ErrorMessage = "La moneda debe ser codigo ISO 4217 de 3 letras mayusculas")]
    public string? Moneda { get; init; }

    [StringLength(2048, ErrorMessage = "El enlace externo no puede superar 2048 caracteres")]
    public string? EnlaceExterno { get; init; }

    [StringLength(100, ErrorMessage = "La categoria no puede superar 100 caracteres")]
    public string? Categoria { get; init; }

    [Range(0, int.MaxValue, ErrorMessage = "La posicion no puede ser negativa")]
    public int? Posicion { get; init; }

    public string? Estado { get; init; }

    public List<string>? Imagenes { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var monedaNorm = Moneda?.Trim();
        var enlaceNorm = EnlaceExterno?.Trim();
        var categoriaNorm = Categoria?.Trim();
        var estadoNorm = Estado?.Trim().ToLowerInvariant();

        // precio/moneda acoplados
        if (Precio.HasValue && string.IsNullOrWhiteSpace(monedaNorm))
        {
            yield return new ValidationResult("La moneda es requerida cuando hay precio", new[] { nameof(Moneda), "moneda_invalida", "precio_invalido" });
        }
        if (!Precio.HasValue && !string.IsNullOrWhiteSpace(monedaNorm))
        {
            yield return new ValidationResult("El precio es requerido cuando hay moneda", new[] { nameof(Precio), "precio_invalido", "moneda_invalida" });
        }
        if (!string.IsNullOrWhiteSpace(monedaNorm))
        {
            if (monedaNorm!.Length != 3 || !System.Text.RegularExpressions.Regex.IsMatch(monedaNorm, @"^[A-Z]{3}$"))
            {
                yield return new ValidationResult("La moneda debe ser codigo ISO 4217 de 3 letras mayusculas", new[] { nameof(Moneda) });
            }
        }
        if (Precio.HasValue && Precio.Value < 0)
        {
            yield return new ValidationResult("El precio no puede ser negativo", new[] { nameof(Precio) });
        }

        if (!string.IsNullOrWhiteSpace(enlaceNorm))
        {
            if (enlaceNorm!.Length > 2048)
                yield return new ValidationResult("El enlace externo no puede superar 2048 caracteres", new[] { nameof(EnlaceExterno) });
            else if (!Uri.TryCreate(enlaceNorm, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
                yield return new ValidationResult("El enlace externo debe ser URL http/https valida", new[] { nameof(EnlaceExterno) });
        }

        if (!string.IsNullOrWhiteSpace(Categoria) && Categoria!.Trim().Length > 100)
            yield return new ValidationResult("La categoria no puede superar 100 caracteres", new[] { nameof(Categoria) });

        if (!string.IsNullOrWhiteSpace(estadoNorm))
        {
            if (estadoNorm != "activo" && estadoNorm != "inactivo")
                yield return new ValidationResult("El estado debe ser activo o inactivo", new[] { nameof(Estado) });
        }

        if (Imagenes != null)
        {
            if (Imagenes.Count > 5)
                yield return new ValidationResult("No se pueden tener mas de 5 imagenes", new[] { nameof(Imagenes) });
            for (int i = 0; i < Imagenes.Count; i++)
            {
                var url = Imagenes[i]?.Trim() ?? "";
                if (string.IsNullOrWhiteSpace(url) || url.Length > 2048)
                {
                    yield return new ValidationResult($"La imagen {i + 1} debe tener entre 1 y 2048 caracteres", new[] { nameof(Imagenes) });
                    continue;
                }
                if (!Uri.TryCreate(url, UriKind.Absolute, out var uri2) || (uri2.Scheme != "http" && uri2.Scheme != "https"))
                {
                    yield return new ValidationResult($"La imagen {i + 1} debe ser URL http/https valida", new[] { nameof(Imagenes) });
                }
            }
        }

        if (Descripcion != null && Descripcion.Length > 2000)
            yield return new ValidationResult("La descripcion no puede superar 2000 caracteres", new[] { nameof(Descripcion) });

        // nombre ya validado por StringLength, pero asegurar trim
        if (string.IsNullOrWhiteSpace(Nombre))
            yield return new ValidationResult("El nombre es requerido", new[] { nameof(Nombre) });
    }
}

public record ActualizarElementoRequest : IValidatableObject
{
    [StringLength(200, MinimumLength = 1, ErrorMessage = "El nombre debe tener entre 1 y 200 caracteres")]
    public string? Nombre { get; init; }

    [StringLength(2000, ErrorMessage = "La descripcion no puede superar 2000 caracteres")]
    public string? Descripcion { get; init; }

    [Range(0, double.MaxValue, ErrorMessage = "El precio no puede ser negativo")]
    public decimal? Precio { get; init; }

    [StringLength(3, MinimumLength = 3, ErrorMessage = "La moneda debe tener 3 caracteres")]
    [RegularExpression(@"^[A-Z]{3}$", ErrorMessage = "La moneda debe ser codigo ISO 4217 de 3 letras mayusculas")]
    public string? Moneda { get; init; }

    [StringLength(2048, ErrorMessage = "El enlace externo no puede superar 2048 caracteres")]
    public string? EnlaceExterno { get; init; }

    [StringLength(100, ErrorMessage = "La categoria no puede superar 100 caracteres")]
    public string? Categoria { get; init; }

    [Range(0, int.MaxValue, ErrorMessage = "La posicion no puede ser negativa")]
    public int? Posicion { get; init; }

    public string? Estado { get; init; }

    public List<string>? Imagenes { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var monedaNorm = Moneda?.Trim();
        var enlaceNorm = EnlaceExterno?.Trim();
        var estadoNorm = Estado?.Trim().ToLowerInvariant();

        if (!string.IsNullOrWhiteSpace(Nombre) && Nombre!.Trim().Length == 0)
            yield return new ValidationResult("El nombre no puede ser vacio", new[] { nameof(Nombre) });
        if (Nombre != null && Nombre.Length > 200)
            yield return new ValidationResult("El nombre no puede superar 200 caracteres", new[] { nameof(Nombre) });
        if (Nombre != null && string.IsNullOrWhiteSpace(Nombre))
            yield return new ValidationResult("El nombre no puede ser vacio", new[] { nameof(Nombre) });

        // precio/moneda acoplados: si uno viene, el otro debe venir o ser consistente
        // Para actualización, si se envía Precio o Moneda, validar acoplamiento solo si alguno no es null
        // Si Moneda != null sin Precio, debe ser error similar
        if (Precio.HasValue && string.IsNullOrWhiteSpace(monedaNorm))
        {
            // Si Moneda es null pero Precio tiene valor, error
            yield return new ValidationResult("La moneda es requerida cuando hay precio", new[] { nameof(Moneda) });
        }
        if (!Precio.HasValue && !string.IsNullOrWhiteSpace(monedaNorm))
        {
            yield return new ValidationResult("El precio es requerido cuando hay moneda", new[] { nameof(Precio) });
        }
        if (!string.IsNullOrWhiteSpace(monedaNorm))
        {
            if (monedaNorm!.Length != 3 || !System.Text.RegularExpressions.Regex.IsMatch(monedaNorm, @"^[A-Z]{3}$"))
                yield return new ValidationResult("La moneda debe ser codigo ISO 4217 de 3 letras mayusculas", new[] { nameof(Moneda) });
        }
        if (Precio.HasValue && Precio.Value < 0)
            yield return new ValidationResult("El precio no puede ser negativo", new[] { nameof(Precio) });

        if (!string.IsNullOrWhiteSpace(enlaceNorm))
        {
            if (enlaceNorm!.Length > 2048)
                yield return new ValidationResult("El enlace externo no puede superar 2048 caracteres", new[] { nameof(EnlaceExterno) });
            else if (!Uri.TryCreate(enlaceNorm, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
                yield return new ValidationResult("El enlace externo debe ser URL http/https valida", new[] { nameof(EnlaceExterno) });
        }

        if (!string.IsNullOrWhiteSpace(Estado) && estadoNorm != "activo" && estadoNorm != "inactivo")
            yield return new ValidationResult("El estado debe ser activo o inactivo", new[] { nameof(Estado) });

        if (Imagenes != null)
        {
            if (Imagenes.Count > 5)
                yield return new ValidationResult("No se pueden tener mas de 5 imagenes", new[] { nameof(Imagenes) });
            for (int i = 0; i < Imagenes.Count; i++)
            {
                var url = Imagenes[i]?.Trim() ?? "";
                if (string.IsNullOrWhiteSpace(url) || url.Length > 2048)
                {
                    yield return new ValidationResult($"La imagen {i + 1} debe tener entre 1 y 2048 caracteres", new[] { nameof(Imagenes) });
                    continue;
                }
                if (!Uri.TryCreate(url, UriKind.Absolute, out var uri2) || (uri2.Scheme != "http" && uri2.Scheme != "https"))
                    yield return new ValidationResult($"La imagen {i + 1} debe ser URL http/https valida", new[] { nameof(Imagenes) });
            }
        }
    }
}

public record ElementoResponse(
    int Id,
    int OrganizadorId,
    string Nombre,
    string? Descripcion,
    IReadOnlyList<string> Imagenes,
    decimal? Precio,
    string? Moneda,
    string? EnlaceExt,
    string? Categoria,
    int? Posicion,
    string Estado,
    DateTime CreatedAt,
    [property: JsonPropertyName("imagenes_detalle")] IReadOnlyList<MediaResponse>? ImagenesDetalle = null);

public record ElementoListResponse(
    IReadOnlyList<ElementoResponse> Items,
    int Total,
    int Page,
    int PageSize);

public record ImportarElementoError(
    int Fila,
    string Motivo);

public record ImportarElementosResponse(
    int Total,
    int Creados,
    IReadOnlyList<ImportarElementoError> Errores);

public record AsociarMediaRequest
{
    [JsonPropertyName("media_id")]
    public int MediaId { get; init; }
}
