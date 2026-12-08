using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace LiveContest.Core.DTOs.Favorito;

public record SeleccionFavoritosRequest : IValidatableObject
{
    [Required(ErrorMessage = "Los elemento_ids son requeridos")]
    public List<int> ElementoIds { get; init; } = new();

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (ElementoIds == null)
        {
            yield return new ValidationResult("Los elemento_ids son requeridos", new[] { nameof(ElementoIds) });
            yield break;
        }
        if (ElementoIds.Count != 3)
        {
            yield return new ValidationResult("Debe seleccionar exactamente 3 favoritos distintos", new[] { nameof(ElementoIds) });
        }
        if (ElementoIds.Distinct().Count() != ElementoIds.Count)
        {
            yield return new ValidationResult("Los favoritos deben ser distintos", new[] { nameof(ElementoIds) });
        }
        if (ElementoIds.Any(id => id <= 0))
        {
            yield return new ValidationResult("Los elemento_ids deben ser positivos", new[] { nameof(ElementoIds) });
        }
    }
}

public record FavoritoElementoSnapshot(
    string Nombre,
    string? Descripcion,
    string? ImagenPrincipal,
    decimal? Precio,
    string? Moneda,
    string? Categoria);

public record FavoritoResponse(
    int ParticipanteId,
    int? ElementoId,
    int Posicion,
    int EventoId,
    FavoritoElementoSnapshot? ElementoSnapshot);
