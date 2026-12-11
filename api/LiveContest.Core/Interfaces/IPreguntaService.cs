using LiveContest.Core.DTOs.Pregunta;

namespace LiveContest.Core.Interfaces;

public interface IPreguntaService
{
    Task<PreguntaResponse> CrearAsync(CrearPreguntaRequest request, CancellationToken ct = default);
    Task<PreguntaListResponse> ListarAsync(string? buscar, string? categoria, string? dificultad, string? estado, int page, int pageSize, CancellationToken ct = default);
    Task<PreguntaResponse?> ObtenerPorIdAsync(int id, CancellationToken ct = default);
    Task<PreguntaResponse?> ActualizarAsync(int id, ActualizarPreguntaRequest request, CancellationToken ct = default);
    Task<bool> EliminarAsync(int id, CancellationToken ct = default);

    Task<ImportarPreguntasResponse> ImportarAsync(Stream fileStream, string? contentType, long length, CancellationToken ct = default);

    Task<IReadOnlyList<EventoPreguntaResponse>> SeleccionarAsync(int eventoId, SeleccionPreguntasRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<EventoPreguntaResponse>> ListarPorEventoAsync(int eventoId, CancellationToken ct = default);
    Task<bool> QuitarAsync(int eventoId, int preguntaId, CancellationToken ct = default);
    Task<IReadOnlyList<EventoPreguntaResponse>> ReordenarAsync(int eventoId, ReordenarPreguntasRequest request, CancellationToken ct = default);
    Task<EventoPreguntaResponse> AgregarAsync(int eventoId, int preguntaId, CancellationToken ct = default);
    Task ConfirmarAsync(int eventoId, CancellationToken ct = default);
}
