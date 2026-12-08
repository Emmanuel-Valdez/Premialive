using LiveContest.Core.DTOs.Favorito;

namespace LiveContest.Core.Interfaces;

public interface IFavoritoService
{
    Task<IReadOnlyList<FavoritoResponse>> SeleccionarAsync(string codigoParticipante, List<int> elementoIds, CancellationToken ct = default);
    Task<IReadOnlyList<FavoritoResponse>> ListarFavoritosAsync(string codigo, CancellationToken ct = default);
    Task<IReadOnlyList<FavoritoResponse>> ListarPorEventoAsync(int eventoId, int? organizadorIdClaim, bool esPlatformAdmin, CancellationToken ct = default);
    Task<bool> EliminarFavoritosAsync(string codigo, CancellationToken ct = default);
}
