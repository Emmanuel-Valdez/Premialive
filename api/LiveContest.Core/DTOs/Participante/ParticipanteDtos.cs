using System.ComponentModel.DataAnnotations;

namespace LiveContest.Core.DTOs.Participante;

public record RegistroParticipanteRequest
{
    [Required(ErrorMessage = "El nombre es requerido")]
    public string Nombre { get; init; } = string.Empty;

    [Required(ErrorMessage = "El email es requerido")]
    [EmailAddress(ErrorMessage = "El email no tiene formato valido")]
    public string Email { get; init; } = string.Empty;

    public string? Telefono { get; init; }

    [Required(ErrorMessage = "Debes aceptar las bases y condiciones")]
    [Range(typeof(bool), "true", "true", ErrorMessage = "Las bases y condiciones deben ser aceptadas")]
    public bool BasesAceptadas { get; init; }

    public string? BasesVersion { get; init; }

    public bool ConsentimientoComercial { get; init; }

    public string? ConsentimientoVersion { get; init; }
}

public record ActualizarParticipanteRequest
{
    [Required(ErrorMessage = "El nombre es requerido")]
    public string Nombre { get; init; } = string.Empty;

    public string? Telefono { get; init; }

    public bool ConsentimientoComercial { get; init; }

    public string? ConsentimientoVersion { get; init; }
}

public record ParticipanteResponse(
    int Id,
    int EventoId,
    string Nombre,
    string Email,
    string? Telefono,
    bool BasesAceptadas,
    string? BasesVersion,
    bool ConsentimientoComercial,
    string? ConsentimientoVersion,
    DateTime? ConsentimientoFecha,
    string CodigoAcceso,
    DateTime CreatedAt);

public record ParticipanteListItemResponse(
    int Id,
    int EventoId,
    string Nombre,
    string Email,
    string? Telefono,
    bool BasesAceptadas,
    string? BasesVersion,
    bool ConsentimientoComercial,
    string? ConsentimientoVersion,
    DateTime? ConsentimientoFecha,
    DateTime CreatedAt);

public record ParticipanteListResponse(
    IReadOnlyList<ParticipanteListItemResponse> Items,
    int Total,
    int Page,
    int PageSize);
