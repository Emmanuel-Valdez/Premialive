using LiveContest.Core.DTOs.Catalogo;

namespace LiveContest.Core.Interfaces;

public interface IMetricaCatalogoService
{
    Task RegistrarImpresionAsync(string codigo, int elementoId, CancellationToken ct = default);
    Task RegistrarClickAsync(string codigo, int elementoId, CancellationToken ct = default);
    Task<MetricaCatalogoResponse> ObtenerMetricasAsync(int eventoId, int? organizadorIdClaim, bool esPlatformAdmin, CancellationToken ct = default);
    Task<string> ExportarCsvAsync(int eventoId, int? organizadorIdClaim, bool esPlatformAdmin, CancellationToken ct = default);
}
