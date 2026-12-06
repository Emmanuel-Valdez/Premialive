using System.ComponentModel.DataAnnotations;

namespace LiveContest.Core.DTOs.Organizador;

public record CrearOrganizadorRequest
{
    [Required(ErrorMessage = "El nombre es requerido")]
    public string Nombre { get; init; } = string.Empty;

    [Required(ErrorMessage = "El slug es requerido")]
    [RegularExpression(@"^[a-z0-9]+(?:-[a-z0-9]+)*$", ErrorMessage = "El slug solo puede contener letras minusculas, numeros y guiones")]
    public string Slug { get; init; } = string.Empty;

    [Required(ErrorMessage = "El email es requerido")]
    [EmailAddress(ErrorMessage = "El email no tiene formato valido")]
    public string ContactoEmail { get; init; } = string.Empty;

    public string? ContactoTelefono { get; init; }
    public string? DatosFiscales { get; init; }
    public string? ConfigVisual { get; init; }
}

public record ActualizarOrganizadorRequest
{
    [Required(ErrorMessage = "El nombre es requerido")]
    public string Nombre { get; init; } = string.Empty;

    [Required(ErrorMessage = "El slug es requerido")]
    [RegularExpression(@"^[a-z0-9]+(?:-[a-z0-9]+)*$", ErrorMessage = "El slug solo puede contener letras minusculas, numeros y guiones")]
    public string Slug { get; init; } = string.Empty;

    [Required(ErrorMessage = "El email es requerido")]
    [EmailAddress(ErrorMessage = "El email no tiene formato valido")]
    public string ContactoEmail { get; init; } = string.Empty;

    public string? ContactoTelefono { get; init; }
    public string? DatosFiscales { get; init; }
    public string? ConfigVisual { get; init; }
}

public record OrganizadorResponse(
    int Id,
    string Nombre,
    string Slug,
    string ContactoEmail,
    string? ContactoTelefono,
    string? DatosFiscales,
    string? ConfigVisual,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public record OrganizadorListResponse(
    IReadOnlyList<OrganizadorResponse> Items,
    int Total,
    int Page,
    int PageSize);

public record CambiarActivoRequest
{
    [Required(ErrorMessage = "El campo activo es requerido")]
    public bool? Activo { get; init; }
}
