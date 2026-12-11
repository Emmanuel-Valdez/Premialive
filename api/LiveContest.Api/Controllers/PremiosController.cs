using System.Text;
using System.Text.Json;
using LiveContest.Core.Entities;
using LiveContest.Core.Exceptions;
using LiveContest.Core.Interfaces;
using LiveContest.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LiveContest.Api.Controllers;

[ApiController]
[Route("api/eventos/{eventoId:int}/premios")]
[Authorize]
public class PremiosController : ControllerBase
{
    private readonly ApplicationDbContext _db;
    private readonly IWinnerService _winnerService;
    private readonly IConsueloService _consueloService;
    private readonly IPremioEntregaService _premioService;
    private readonly IRankingService _rankingService;
    private readonly IContestNotifier? _notifier;
    private readonly ILogger<PremiosController> _logger;

    public PremiosController(
        ApplicationDbContext db,
        IWinnerService winnerService,
        IConsueloService consueloService,
        IPremioEntregaService premioService,
        IRankingService rankingService,
        ILogger<PremiosController> logger,
        IServiceProvider serviceProvider)
    {
        _db = db;
        _winnerService = winnerService;
        _consueloService = consueloService;
        _premioService = premioService;
        _rankingService = rankingService;
        _logger = logger;
        _notifier = serviceProvider.GetService(typeof(IContestNotifier)) as IContestNotifier;
    }

    private int? GetOrganizadorIdClaim()
    {
        var raw = User.FindFirst("organizador_id")?.Value;
        return int.TryParse(raw, out var id) ? id : null;
    }

    private bool EsPlatformAdmin()
    {
        return User.IsInRole("PlatformAdmin")
               || string.Equals(User.FindFirst("role")?.Value, "PlatformAdmin", StringComparison.OrdinalIgnoreCase)
               || string.Equals(User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value, "PlatformAdmin", StringComparison.OrdinalIgnoreCase);
    }

    private async Task<Evento?> CargarEventoConOwnerCheckAsync(int eventoId)
    {
        var evento = await _db.Eventos.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(e => e.Id == eventoId);
        if (evento == null) return null;
        if (EsPlatformAdmin()) return evento;
        var claimOrg = GetOrganizadorIdClaim();
        if (claimOrg == null || evento.OrganizadorId != claimOrg.Value) return null;
        return evento;
    }

    private static string EstadoPremioToSnake(EstadoPremio estado) => estado switch
    {
        EstadoPremio.Pendiente => "pendiente",
        EstadoPremio.Contactado => "contactado",
        EstadoPremio.Reservado => "reservado",
        EstadoPremio.EnPreparacion => "en_preparacion",
        EstadoPremio.Entregado => "entregado",
        _ => estado.ToString().ToLowerInvariant()
    };

    private static EstadoPremio? ParseEstadoPremio(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var normalized = value.Trim().ToLowerInvariant();
        return normalized switch
        {
            "pendiente" => EstadoPremio.Pendiente,
            "contactado" => EstadoPremio.Contactado,
            "reservado" => EstadoPremio.Reservado,
            "en_preparacion" or "en-preparacion" or "enPreparacion" => EstadoPremio.EnPreparacion,
            "entregado" => EstadoPremio.Entregado,
            _ => null
        };
    }

    // POST /api/eventos/{id}/premios/ganador/confirmar
    [HttpPost("ganador/confirmar")]
    public async Task<IActionResult> ConfirmarGanador(int eventoId, CancellationToken ct)
    {
        var evento = await CargarEventoConOwnerCheckAsync(eventoId);
        if (evento == null) return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));

        try
        {
            var por = User.FindFirst("sub")?.Value ?? User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? User.Identity?.Name;
            var result = await _winnerService.ConfirmarGanadorAsync(eventoId, por, ct);

            // Broadcast (optional, stage 5)
            if (_notifier != null)
            {
                try
                {
                    // Load ganador info for broadcast
                    var ganador = await _db.Participantes.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(p => p.Id == result.GanadorParticipanteId, ct);
                    var eventoFresh = await _db.Eventos.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(e => e.Id == eventoId, ct);
                    var payload = new
                    {
                        evento_id = eventoId,
                        ganador = new
                        {
                            participante_id = result.GanadorParticipanteId,
                            nombre = ganador?.Nombre,
                            puntaje_total = (int?)null // ranking not needed for broadcast minimal
                        },
                        premio_descripcion = eventoFresh?.Premio,
                        confirmado_at = result.GanadorConfirmadoAt,
                        ganador_confirmado = true
                    };
                    await _notifier.BroadcastGanadorConfirmado(eventoId, payload, ct);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Broadcast ganador_confirmado fallo evento {EventoId}", eventoId);
                }
            }

            return Ok(new
            {
                evento_id = eventoId,
                ganador_participante_id = result.GanadorParticipanteId,
                ganador_confirmado_at = result.GanadorConfirmadoAt,
                ganador_confirmado_por = result.GanadorConfirmadoPor,
                ya_confirmado = result.YaConfirmado,
                premio_entrega_id = result.PremioEntregaId,
                ganador_confirmado = true
            });
        }
        catch (EventoNoEncontradoException) { return NotFound(new ApiError("no_encontrado", "Evento no encontrado")); }
        catch (ConcursoNoFinalizadoException ex) { return Conflict(new ApiError("concurso_no_finalizado", ex.Message, new { estado = ex.Estado.ToString().ToLowerInvariant() })); }
        catch (GanadorNoEncontradoException ex) { return Conflict(new ApiError("sin_ganador", ex.Message)); }
        catch (EventoArchivadoException ex) { return Conflict(new ApiError("evento_archivado", ex.Message)); }
    }

    // POST /api/eventos/{id}/premios/consuelo/sortear?forzar=true
    [HttpPost("consuelo/sortear")]
    public async Task<IActionResult> SortearConsuelo(int eventoId, [FromQuery] bool? forzar, CancellationToken ct)
    {
        var evento = await CargarEventoConOwnerCheckAsync(eventoId);
        if (evento == null) return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));

        try
        {
            var result = await _consueloService.SortearAsync(eventoId, forzar == true, ct);

            if (_notifier != null)
            {
                try
                {
                    var ganador = await _db.Participantes.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(p => p.Id == result.GanadorId, ct);
                    var payload = new
                    {
                        evento_id = eventoId,
                        ganador = new { participante_id = result.GanadorId, nombre = result.GanadorNombre ?? ganador?.Nombre },
                        premio_consuelo = evento.PremioConsuelo,
                        sorteado_at = result.SorteadoAt,
                        elegibles_count = result.ElegiblesCount,
                        consuelo_sorteado = true
                    };
                    await _notifier.BroadcastConsueloSorteado(eventoId, payload, ct);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Broadcast consuelo_sorteado fallo evento {EventoId}", eventoId);
                }
            }

            return Ok(new
            {
                evento_id = eventoId,
                consuelo_ganador_id = result.GanadorId,
                consuelo_ganador_nombre = result.GanadorNombre,
                consuelo_sorteado_at = result.SorteadoAt,
                consuelo_sorteo_seed = result.Seed,
                elegibles_count = result.ElegiblesCount,
                es_resorteo = result.EsResorteo,
                premio_entrega_id = result.PremioEntregaId,
                elegibles = result.ElegiblesIds,
                sorteos_previos = result.SorteosPreviosIds?.Count ?? 0,
                consuelo_snapshot_json = result.ElegiblesIds // alias for audit
            });
        }
        catch (EventoNoEncontradoException) { return NotFound(new ApiError("no_encontrado", "Evento no encontrado")); }
        catch (EventoArchivadoException ex) { return Conflict(new ApiError("evento_archivado", ex.Message)); }
        catch (GanadorNoConfirmadoException ex) { return Conflict(new ApiError("ganador_no_confirmado", ex.Message, new { evento_id = ex.EventoId })); }
        catch (ConsueloNoHabilitadoException ex) { return Conflict(new ApiError("consuelo_no_habilitado", ex.Message)); }
        catch (YaSorteadoException ex) { return Conflict(new ApiError("ya_sorteado", ex.Message)); }
        catch (SinElegiblesException ex) { return Conflict(new ApiError("sin_elegibles", ex.Message)); }
    }

    // POST /api/eventos/{id}/premios/consuelo/descartar
    [HttpPost("consuelo/descartar")]
    public async Task<IActionResult> DescartarConsuelo(int eventoId, CancellationToken ct)
    {
        var evento = await CargarEventoConOwnerCheckAsync(eventoId);
        if (evento == null) return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));

        try
        {
            var result = await _consueloService.DescartarAsync(eventoId, ct);
            return Ok(new
            {
                evento_id = eventoId,
                consuelo_descartado_at = result.DescartadoAt,
                descartado = true
            });
        }
        catch (EventoNoEncontradoException) { return NotFound(new ApiError("no_encontrado", "Evento no encontrado")); }
        catch (EventoArchivadoException ex) { return Conflict(new ApiError("evento_archivado", ex.Message)); }
        catch (GanadorNoConfirmadoException ex) { return Conflict(new ApiError("ganador_no_confirmado", ex.Message)); }
        catch (ConsueloNoHabilitadoException ex) { return Conflict(new ApiError("consuelo_no_habilitado", ex.Message)); }
        catch (YaSorteadoException ex) { return Conflict(new ApiError("ya_sorteado", ex.Message)); }
    }

    // GET /api/eventos/{id}/premios
    [HttpGet]
    public async Task<IActionResult> Listar(int eventoId, CancellationToken ct)
    {
        var evento = await CargarEventoConOwnerCheckAsync(eventoId);
        if (evento == null) return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));

        try
        {
            var premios = await _premioService.ListarAsync(eventoId, ct);

            // Load evento fresh for flags
            var eventoFresh = await _db.Eventos.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(e => e.Id == eventoId, ct);

            // Parse consuelo snapshot for elegibles count and sorteos previos
            int? elegiblesCount = null;
            int sorteosPrevios = 0;
            List<int> snapshotIds = new();
            if (!string.IsNullOrWhiteSpace(eventoFresh?.ConsueloSnapshotJson))
            {
                try
                {
                    var doc = JsonDocument.Parse(eventoFresh.ConsueloSnapshotJson!);
                    if (doc.RootElement.ValueKind == JsonValueKind.Array)
                    {
                        elegiblesCount = doc.RootElement.GetArrayLength();
                        foreach (var el in doc.RootElement.EnumerateArray())
                        {
                            if (el.TryGetInt32(out var id)) snapshotIds.Add(id);
                        }
                    }
                }
                catch { }
            }

            // Count sorteos previos from consuelo premio notas
            var premioConsuelo = premios.FirstOrDefault(p => p.Tipo == TipoPremio.Consuelo);
            if (premioConsuelo != null && !string.IsNullOrWhiteSpace(premioConsuelo.Notas))
            {
                // Count "Re-sorteo"
                var cnt = CountOccurrences(premioConsuelo.Notas, "Re-sorteo");
                sorteosPrevios = cnt;
            }

            var payload = new
            {
                evento_id = eventoId,
                ganador_confirmado = eventoFresh?.GanadorParticipanteId.HasValue ?? false,
                ganador_participante_id = eventoFresh?.GanadorParticipanteId,
                ganador_confirmado_at = eventoFresh?.GanadorConfirmadoAt,
                ganador_confirmado_por = eventoFresh?.GanadorConfirmadoPor,
                consuelo_habilitado = eventoFresh?.ConsueloHabilitado ?? false,
                consuelo_sorteado = eventoFresh?.ConsueloGanadorId.HasValue ?? false,
                consuelo_ganador_id = eventoFresh?.ConsueloGanadorId,
                consuelo_sorteado_at = eventoFresh?.ConsueloSorteadoAt,
                consuelo_sorteo_seed = eventoFresh?.ConsueloSorteoSeed,
                consuelo_descartado_at = eventoFresh?.ConsueloDescartadoAt,
                elegibles_count = elegiblesCount,
                consuelo_snapshot_json = eventoFresh?.ConsueloSnapshotJson,
                sorteos_previos = sorteosPrevios,
                premios = premios.Select(p => new
                {
                    id = p.Id,
                    evento_id = p.EventoId,
                    participante_id = p.ParticipanteId,
                    organizador_id = p.OrganizadorId,
                    tipo = p.Tipo.ToString().ToLowerInvariant(),
                    estado = EstadoPremioToSnake(p.Estado),
                    descripcion_premio = p.DescripcionPremio,
                    favorito_snapshot_json = p.FavoritoSnapshotJson,
                    notas = p.Notas,
                    created_at = p.CreatedAt,
                    updated_at = p.UpdatedAt,
                    participante = p.Participante == null ? null : new { id = p.Participante.Id, nombre = p.Participante.Nombre, email = p.Participante.Email }
                }).ToList()
            };

            return Ok(payload);
        }
        catch (EventoNoEncontradoException) { return NotFound(new ApiError("no_encontrado", "Evento no encontrado")); }
    }

    // PATCH /api/eventos/{id}/premios/{premioId}/estado
    [HttpPatch("{premioId:int}/estado")]
    public async Task<IActionResult> AvanzarEstado(int eventoId, int premioId, [FromBody] AvanzarEstadoRequest body, CancellationToken ct)
    {
        var evento = await CargarEventoConOwnerCheckAsync(eventoId);
        if (evento == null) return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));

        if (body == null || string.IsNullOrWhiteSpace(body.Estado))
            return BadRequest(new ApiError("datos_invalidos", "estado requerido"));

        var nuevo = ParseEstadoPremio(body.Estado);
        if (nuevo == null)
            return BadRequest(new ApiError("estado_invalido", $"Estado '{body.Estado}' invalido"));

        // Verify premio belongs to evento
        var premioCheck = await _db.PremioEntregas.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(p => p.Id == premioId, ct);
        if (premioCheck == null) return NotFound(new ApiError("no_encontrado", "Premio no encontrado"));
        if (premioCheck.EventoId != eventoId) return NotFound(new ApiError("no_encontrado", "Premio no encontrado"));

        try
        {
            var actualizado = await _premioService.AvanzarEstadoAsync(premioId, nuevo.Value, ct);
            return Ok(new
            {
                id = actualizado.Id,
                evento_id = actualizado.EventoId,
                participante_id = actualizado.ParticipanteId,
                tipo = actualizado.Tipo.ToString().ToLowerInvariant(),
                estado = EstadoPremioToSnake(actualizado.Estado),
                descripcion_premio = actualizado.DescripcionPremio,
                notas = actualizado.Notas,
                created_at = actualizado.CreatedAt,
                updated_at = actualizado.UpdatedAt
            });
        }
        catch (PremioNoEncontradoException) { return NotFound(new ApiError("no_encontrado", "Premio no encontrado")); }
        catch (EventoNoEncontradoException) { return NotFound(new ApiError("no_encontrado", "Evento no encontrado")); }
        catch (EventoArchivadoException ex) { return Conflict(new ApiError("evento_archivado", ex.Message)); }
        catch (TransicionInvalidaPremioException ex) { return Conflict(new ApiError("transicion_invalida", ex.Message, new { desde = EstadoPremioToSnake(ex.Desde), hacia = EstadoPremioToSnake(ex.Hacia) })); }
    }

    // GET /api/eventos/{id}/premios/export?format=csv
    [HttpGet("export")]
    public async Task<IActionResult> ExportPremios(int eventoId, [FromQuery] string? format, CancellationToken ct)
    {
        if (format != null && !string.Equals(format, "csv", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new ApiError("formato_invalido", "Formato no soportado, use format=csv"));

        var evento = await CargarEventoConOwnerCheckAsync(eventoId);
        if (evento == null) return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));

        var premios = await _db.PremioEntregas.IgnoreQueryFilters()
            .AsNoTracking()
            .Include(p => p.Participante)
            .Where(p => p.EventoId == eventoId)
            .OrderBy(p => p.Tipo)
            .ThenBy(p => p.Id)
            .ToListAsync(ct);

        var ranking = await _rankingService.GetRankingAsync(eventoId, ct);
        var rankingLookup = ranking.ToDictionary(r => r.ParticipanteId);

        var sb = new StringBuilder();
        sb.AppendLine("posicion,participante_id,nombre,email,puntaje_total,bonus_total,perfectas,premio,estado_premio");
        foreach (var p in premios)
        {
            var r = rankingLookup.TryGetValue(p.ParticipanteId, out var entry) ? entry : null;
            var posicion = r != null ? r.Posicion.ToString() : "";
            var nombre = EscapeCsv(p.Participante?.Nombre ?? r?.Nombre ?? "");
            var email = EscapeCsv(p.Participante?.Email ?? "");
            var puntaje = r != null ? r.PuntajeTotal.ToString() : "0";
            var bonus = r != null ? r.BonusTotal.ToString() : "0";
            var perfectas = r != null ? r.Perfectas.ToString() : "0";
            var premio = EscapeCsv(p.DescripcionPremio);
            var estado = EstadoPremioToSnake(p.Estado);
            // nombre already escaped, but need to handle escapestring quoting correctly: if nombre contains comma we already escaped, but we used EscapeCsv which adds quotes if needed.
            // For csv line, we need to escape each field if needed. We'll build unescaped then escape.
            // Simpler: escape each string field via EscapeCsv
            sb.AppendLine($"{posicion},{p.ParticipanteId},{nombre},{email},{puntaje},{bonus},{perfectas},{premio},{estado}");
        }

        var csv = "\uFEFF" + sb.ToString();
        var bytes = Encoding.UTF8.GetBytes(csv);
        return File(bytes, "text/csv; charset=utf-8", $"evento_{eventoId}_premios.csv");
    }

    // GET /api/eventos/{id}/ranking/export?format=csv
    [HttpGet("/api/eventos/{eventoId:int}/ranking/export")]
    public async Task<IActionResult> ExportRanking(int eventoId, [FromQuery] string? format, CancellationToken ct)
    {
        if (format != null && !string.Equals(format, "csv", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new ApiError("formato_invalido", "Formato no soportado, use format=csv"));

        var evento = await CargarEventoConOwnerCheckAsync(eventoId);
        if (evento == null) return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));

        var eventoFresh = await _db.Eventos.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(e => e.Id == eventoId, ct);
        if (eventoFresh == null) return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));

        if (eventoFresh.Estado != EstadoEvento.Finalizado && eventoFresh.Estado != EstadoEvento.Archivado)
            return Conflict(new ApiError("concurso_no_finalizado", "El concurso aun no finalizo", new { estado = eventoFresh.Estado.ToString().ToLowerInvariant() }));

        var ranking = await _rankingService.GetRankingAsync(eventoId, ct);

        // Load participantes for email lookup
        var participantes = await _db.Participantes.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(p => p.EventoId == eventoId)
            .ToDictionaryAsync(p => p.Id, p => new { p.Nombre, p.Email }, ct);

        var premios = await _db.PremioEntregas.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(p => p.EventoId == eventoId)
            .ToListAsync(ct);
        var premioByParticipante = premios.ToDictionary(p => p.ParticipanteId, p => p);

        var sb = new StringBuilder();
        sb.AppendLine("posicion,participante_id,nombre,email,puntaje_total,bonus_total,perfectas,premio,estado_premio");
        foreach (var r in ranking)
        {
            participantes.TryGetValue(r.ParticipanteId, out var partInfo);
            var email = EscapeCsv(partInfo?.Email ?? "");
            var nombre = EscapeCsv(r.Nombre ?? partInfo?.Nombre ?? "");
            premioByParticipante.TryGetValue(r.ParticipanteId, out var premio);
            var premioDesc = EscapeCsv(premio?.DescripcionPremio);
            var estadoPremio = premio != null ? EstadoPremioToSnake(premio.Estado) : "";
            sb.AppendLine($"{r.Posicion},{r.ParticipanteId},{nombre},{email},{r.PuntajeTotal},{r.BonusTotal},{r.Perfectas},{premioDesc},{estadoPremio}");
        }

        var csv = "\uFEFF" + sb.ToString();
        var bytes = Encoding.UTF8.GetBytes(csv);
        return File(bytes, "text/csv; charset=utf-8", $"evento_{eventoId}_ranking.csv");
    }

    // GET /api/eventos/{id}/resultado/export?format=csv
    [HttpGet("/api/eventos/{eventoId:int}/resultado/export")]
    public async Task<IActionResult> ExportResultado(int eventoId, [FromQuery] string? format, CancellationToken ct)
    {
        if (format != null && !string.Equals(format, "csv", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new ApiError("formato_invalido", "Formato no soportado, use format=csv"));

        var evento = await CargarEventoConOwnerCheckAsync(eventoId);
        if (evento == null) return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));

        var eventoFresh = await _db.Eventos.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(e => e.Id == eventoId, ct);
        if (eventoFresh == null) return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));

        if (eventoFresh.Estado != EstadoEvento.Finalizado && eventoFresh.Estado != EstadoEvento.Archivado)
            return Conflict(new ApiError("concurso_no_finalizado", "El concurso aun no finalizo", new { estado = eventoFresh.Estado.ToString().ToLowerInvariant() }));

        // Resultado export is same as ranking but includes ganador at top; reuse ranking logic
        var ranking = await _rankingService.GetRankingAsync(eventoId, ct);
        var participantes = await _db.Participantes.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(p => p.EventoId == eventoId)
            .ToDictionaryAsync(p => p.Id, p => new { p.Nombre, p.Email }, ct);
        var premios = await _db.PremioEntregas.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(p => p.EventoId == eventoId)
            .ToListAsync(ct);
        var premioByParticipante = premios.ToDictionary(p => p.ParticipanteId, p => p);

        var sb = new StringBuilder();
        sb.AppendLine("posicion,participante_id,nombre,email,puntaje_total,bonus_total,perfectas,premio,estado_premio");
        foreach (var r in ranking)
        {
            participantes.TryGetValue(r.ParticipanteId, out var partInfo);
            var email = EscapeCsv(partInfo?.Email ?? "");
            var nombre = EscapeCsv(r.Nombre ?? partInfo?.Nombre ?? "");
            premioByParticipante.TryGetValue(r.ParticipanteId, out var premio);
            var premioDesc = EscapeCsv(premio?.DescripcionPremio);
            var estadoPremio = premio != null ? EstadoPremioToSnake(premio.Estado) : "";
            sb.AppendLine($"{r.Posicion},{r.ParticipanteId},{nombre},{email},{r.PuntajeTotal},{r.BonusTotal},{r.Perfectas},{premioDesc},{estadoPremio}");
        }

        var csv = "\uFEFF" + sb.ToString();
        var bytes = Encoding.UTF8.GetBytes(csv);
        return File(bytes, "text/csv; charset=utf-8", $"evento_{eventoId}_resultado.csv");
    }

    private static string EscapeCsv(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
            return $"\"{value.Replace("\"", "\"\"")}\"";
        return value;
    }

    private static int CountOccurrences(string text, string substring)
    {
        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(substring)) return 0;
        int count = 0;
        int idx = 0;
        while ((idx = text.IndexOf(substring, idx, StringComparison.OrdinalIgnoreCase)) != -1)
        {
            count++;
            idx += substring.Length;
        }
        return count;
    }

    public class AvanzarEstadoRequest
    {
        public string? Estado { get; set; }
    }
}
