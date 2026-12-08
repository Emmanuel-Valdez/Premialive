using LiveContest.Core.DTOs.Elemento;

namespace LiveContest.Core.Interfaces;

public interface IElementoService
{
    Task<ElementoResponse> CrearAsync(CrearElementoRequest request, CancellationToken ct = default);
    Task<ElementoListResponse> ListarAsync(string? buscar, string? categoria, string? estado, int page, int pageSize, CancellationToken ct = default);
    Task<ElementoResponse?> ObtenerPorIdAsync(int id, CancellationToken ct = default);
    Task<ElementoResponse?> ActualizarAsync(int id, ActualizarElementoRequest request, CancellationToken ct = default);
    Task<bool> EliminarAsync(int id, CancellationToken ct = default);
    Task<ImportarElementosResponse> ImportarAsync(Stream fileStream, string? contentType, long length, CancellationToken ct = default);
}
