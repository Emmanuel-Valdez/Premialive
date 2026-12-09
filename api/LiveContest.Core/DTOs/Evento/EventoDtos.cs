using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using LiveContest.Core.Entities;

namespace LiveContest.Core.DTOs.Evento;

public record CrearEventoRequest : IValidatableObject
{
    [Range(1, int.MaxValue, ErrorMessage = "El organizador es requerido")]
    public int OrganizadorId { get; init; }

    [Required(ErrorMessage = "El nombre es requerido")]
    public string Nombre { get; init; } = string.Empty;

    [Required(ErrorMessage = "El slug es requerido")]
    [RegularExpression(@"^[a-z0-9]+(?:-[a-z0-9]+)*$", ErrorMessage = "El slug solo puede contener letras minusculas, numeros y guiones")]
    public string Slug { get; init; } = string.Empty;

    public DateTime FechaHora { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = "La duracion debe ser mayor a 0")]
    public int DuracionSegundos { get; init; }

    [Range(15, 20, ErrorMessage = "La cantidad de preguntas debe ser entre 15 y 20")]
    public int CantidadPreguntas { get; init; }

    public string? ConfigVisual { get; init; }
    public string? Reglas { get; init; }
    public string? Premio { get; init; }
    public string? PremioConsuelo { get; init; }
    public bool ConsueloHabilitado { get; init; }

    [Range(0, int.MaxValue, ErrorMessage = "El minimo de respuestas no puede ser negativo")]
    public int ConsueloMinRespuestas { get; init; }

    public bool? CatalogoHabilitado { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (FechaHora != default && FechaHora < DateTime.UtcNow)
        {
            yield return new ValidationResult(
                "La fecha del evento no puede estar en el pasado",
                new[] { nameof(FechaHora) });
        }
    }
}

public record ActualizarEventoRequest
{
    [Required(ErrorMessage = "El nombre es requerido")]
    public string Nombre { get; init; } = string.Empty;

    [Required(ErrorMessage = "El slug es requerido")]
    [RegularExpression(@"^[a-z0-9]+(?:-[a-z0-9]+)*$", ErrorMessage = "El slug solo puede contener letras minusculas, numeros y guiones")]
    public string Slug { get; init; } = string.Empty;

    public DateTime FechaHora { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = "La duracion debe ser mayor a 0")]
    public int DuracionSegundos { get; init; }

    [Range(15, 20, ErrorMessage = "La cantidad de preguntas debe ser entre 15 y 20")]
    public int CantidadPreguntas { get; init; }

    public string? ConfigVisual { get; init; }
    public string? Reglas { get; init; }
    public string? Premio { get; init; }
    public string? PremioConsuelo { get; init; }
    public bool ConsueloHabilitado { get; init; }

    [Range(0, int.MaxValue, ErrorMessage = "El minimo de respuestas no puede ser negativo")]
    public int ConsueloMinRespuestas { get; init; }

    public bool? CatalogoHabilitado { get; init; }
}

public record CambiarEstadoRequest
{
    [Required(ErrorMessage = "El estado es requerido")]
    public EstadoEvento? Estado { get; init; }
}

public record EventoResponse(
    int Id,
    int OrganizadorId,
    string Nombre,
    string Slug,
    EstadoEvento Estado,
    string? ConfigVisual,
    DateTime FechaHora,
    int DuracionSegundos,
    int CantidadPreguntas,
    string? Reglas,
    string? Premio,
    string? PremioConsuelo,
    bool ConsueloHabilitado,
    int ConsueloMinRespuestas,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    bool PreguntasCongeladas = false,
    bool CatalogoHabilitado = false,
    DateTime? CountdownStartedAt = null,
    DateTime? ContestStartedAt = null,
    int? PreguntaActualIndice = null,
    DateTime? PreguntaActualIniciaEn = null,
    DateTime? PreguntaActualExpiraEn = null,
    bool ContestPausado = false,
    int TiempoPorPreguntaSec = 35,
    int TiempoTransicionSec = 4)
{
    [JsonPropertyName("preguntas_congeladas")]
    public bool PreguntasCongeladasSnake => PreguntasCongeladas;

    [JsonPropertyName("catalogo_habilitado")]
    public bool CatalogoHabilitadoSnake => CatalogoHabilitado;

    [JsonPropertyName("countdown_started_at")]
    public DateTime? CountdownStartedAtSnake => CountdownStartedAt;

    [JsonPropertyName("contest_started_at")]
    public DateTime? ContestStartedAtSnake => ContestStartedAt;

    [JsonPropertyName("pregunta_actual_indice")]
    public int? PreguntaActualIndiceSnake => PreguntaActualIndice;

    [JsonPropertyName("pregunta_actual_inicia_en")]
    public DateTime? PreguntaActualIniciaEnSnake => PreguntaActualIniciaEn;

    [JsonPropertyName("pregunta_actual_expira_en")]
    public DateTime? PreguntaActualExpiraEnSnake => PreguntaActualExpiraEn;

    [JsonPropertyName("contest_pausado")]
    public bool ContestPausadoSnake => ContestPausado;

    [JsonPropertyName("tiempo_por_pregunta_sec")]
    public int TiempoPorPreguntaSecSnake => TiempoPorPreguntaSec;

    [JsonPropertyName("tiempo_transicion_sec")]
    public int TiempoTransicionSecSnake => TiempoTransicionSec;
}

public record EventoListResponse(
    IReadOnlyList<EventoResponse> Items,
    int Total,
    int Page,
    int PageSize);
