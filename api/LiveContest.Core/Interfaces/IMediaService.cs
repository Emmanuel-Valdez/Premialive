using LiveContest.Core.DTOs.Media;
using Microsoft.AspNetCore.Http;

namespace LiveContest.Core.Interfaces;

public record PaginatedMediaResponse(IReadOnlyList<MediaResponse> Items, int Total, int Page, int PageSize);

public interface IMediaService
{
    Task<MediaResponse> SubirAsync(int organizadorId, string tipo, int? entidadId, IFormFile file, CancellationToken ct = default);
    Task<PaginatedMediaResponse> ListarAsync(int organizadorId, string? tipo, int? entidadId, string? buscar, int page, int pageSize, bool isPlatformAdmin, CancellationToken ct = default);
    Task<MediaResponse?> ObtenerAsync(int organizadorId, int id, bool isPlatformAdmin, CancellationToken ct = default);
    Task<bool> EliminarAsync(int organizadorId, int id, bool isPlatformAdmin, CancellationToken ct = default);
    Task<IReadOnlyList<MediaResponse>> ReordenarAsync(int organizadorId, int elementoId, ReordenImagenesRequest request, bool isPlatformAdmin, CancellationToken ct = default);
    Task<MediaResponse> AsociarAElementoAsync(int organizadorId, int elementoId, int mediaId, bool isPlatformAdmin, CancellationToken ct = default);
    Task<bool> EliminarImagenDeElementoAsync(int organizadorId, int elementoId, int mediaId, bool isPlatformAdmin, CancellationToken ct = default);
    Task<MediaResponse> SubirImagenPreguntaAsync(int organizadorId, int preguntaId, IFormFile file, bool isPlatformAdmin, CancellationToken ct = default);
    Task<bool> EliminarImagenPreguntaAsync(int organizadorId, int preguntaId, bool isPlatformAdmin, CancellationToken ct = default);
    string ResolverPreguntaImagenUrl(PreguntaResolverInput input);
}

public record PreguntaResolverInput(string? ImagenUrl, string? ImagenObjectKey, Dictionary<string, string>? ImagenVariantes);
