using System.ComponentModel.DataAnnotations;

namespace LiveContest.Core.DTOs.Auth;

public record RegistroOrganizadorRequest
{
    [Required(ErrorMessage = "El nombre es requerido")]
    public string Nombre { get; init; } = string.Empty;

    [Required(ErrorMessage = "El slug es requerido")]
    [RegularExpression(@"^[a-z0-9]+(?:-[a-z0-9]+)*$", ErrorMessage = "El slug solo puede contener letras minusculas, numeros y guiones")]
    public string Slug { get; init; } = string.Empty;

    [Required(ErrorMessage = "El email es requerido")]
    [EmailAddress(ErrorMessage = "El email no tiene formato valido")]
    public string Email { get; init; } = string.Empty;

    [Required(ErrorMessage = "La password es requerida")]
    [MinLength(8, ErrorMessage = "La password debe tener al menos 8 caracteres")]
    [RegularExpression(@"^(?=.*[A-Za-z])(?=.*\d).{8,}$", ErrorMessage = "La password debe incluir letras y numeros")]
    public string Password { get; init; } = string.Empty;

    public string? ContactoTelefono { get; init; }
    public string? DatosFiscales { get; init; }
    public string? ConfigVisual { get; init; }
}

public record LoginRequest
{
    [Required(ErrorMessage = "El email es requerido")]
    [EmailAddress(ErrorMessage = "El email no tiene formato valido")]
    public string Email { get; init; } = string.Empty;

    [Required(ErrorMessage = "La password es requerida")]
    public string Password { get; init; } = string.Empty;
}

public record AuthResponse(string Token, DateTime ExpiraEn);

public record UsuarioResponse(
    string Id,
    string Email,
    string Role,
    int? OrganizadorId,
    string? OrganizadorNombre);
