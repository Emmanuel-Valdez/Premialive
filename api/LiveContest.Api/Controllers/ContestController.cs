using System.Text.Json.Serialization;
using LiveContest.Api.Auth;
using LiveContest.Core.Entities;
using LiveContest.Core.Exceptions;
using LiveContest.Core.Interfaces;
using LiveContest.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace LiveContest.Api.Controllers;

[ApiController]
public class ContestController : ControllerBase
{
    private readonly ApplicationDbContext _db;
    private readonly IContestService _contestService;
    private readonly IRankingService _rankingService;
    private readonly IContestStateStore _stateStore;

    public ContestController(
        ApplicationDbContext db,
        IContestService contestService,
        IRankingService rankingService,
        IContestStateStore stateStore)
    {
        _db = db;
        _contestService = contestService;
        _rankingService = rankingService;
        _stateStore = stateStore;
    }

    private int? GetOrganizadorIdClaim()
    {
        var raw = User.FindFirst("organizador_id")?.Value
                  ?? User.FindFirst(ParticipantCodeAuthenticationDefaults.ClaimOrganizadorId)?.Value;
        return int.TryParse(raw, out var id) ? id : null;
    }

    private bool EsPlatformAdmin()
    {
        return User.IsInRole("PlatformAdmin")
               || string.Equals(User.FindFirst("role")?.Value, "PlatformAdmin", StringComparison.OrdinalIgnoreCase)
               || string.Equals(User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value, "PlatformAdmin", StringComparison.OrdinalIgnoreCase);
    }

    private bool TryGetParticipanteClaims(out int participanteId, out int eventoIdClaim)
    {
        participanteId = 0;
        eventoIdClaim = 0;
        var pidRaw = User.FindFirst(ParticipantCodeAuthenticationDefaults.ClaimParticipanteId)?.Value
                     ?? User.FindFirst("participante_id")?.Value;
        var eidRaw = User.FindFirst(ParticipantCodeAuthenticationDefaults.ClaimEventoId)?.Value
                     ?? User.FindFirst("evento_id")?.Value;
        return int.TryParse(pidRaw, out participanteId) && int.TryParse(eidRaw, out eventoIdClaim);
    }

    private async Task<Evento?> CargarEventoConOwnerCheckAsync(int eventoId)
    {
        var evento = await _db.Eventos.IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == eventoId);
        if (evento == null) return null;
        if (EsPlatformAdmin()) return evento;
        var claimOrg = GetOrganizadorIdClaim();
        if (claimOrg == null || evento.OrganizadorId != claimOrg.Value) return null;
        return evento;
    }

    private string EstadoToSnake(EstadoEvento estado) => estado switch
    {
        EstadoEvento.Borrador => "borrador",
        EstadoEvento.Programado => "programado",
        EstadoEvento.EnPreparacion => "en_preparacion",
        EstadoEvento.EnVivo => "en_vivo",
        EstadoEvento.Finalizado => "finalizado",
        EstadoEvento.Archivado => "archivado",
        EstadoEvento.Cancelado => "cancelado",
        _ => estado.ToString().ToLowerInvariant()
    };

    // --- Contest operador: JWT owner ---

    [Authorize]
    [HttpPost("api/eventos/{id:int}/concurso/iniciar")]
    public async Task<IActionResult> Iniciar(int id, CancellationToken ct)
    {
        var evento = await CargarEventoConOwnerCheckAsync(id);
        if (evento == null) return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));

        try
        {
            await _contestService.IniciarAsync(id, ct);
            return Ok(new { evento_id = id, iniciado = true });
        }
        catch (EventoNoEncontradoException) { return NotFound(new ApiError("no_encontrado", "Evento no encontrado")); }
        catch (EventoNoEnPreparacionException ex) { return Conflict(new ApiError("evento_no_en_preparacion", ex.Message, new { estado = EstadoToSnake(ex.Estado) })); }
        catch (PreguntasNoCongeladasException) { return Conflict(new ApiError("preguntas_no_congeladas", "Las preguntas del evento no estan congeladas")); }
        catch (SinPreguntasException) { return Conflict(new ApiError("sin_preguntas", "El evento no tiene preguntas congeladas")); }
        catch (ContestStartedException) { return Conflict(new ApiError("contest_started", "El concurso ya inicio")); }
    }

    [Authorize]
    [HttpPost("api/eventos/{id:int}/concurso/pausar")]
    public async Task<IActionResult> Pausar(int id, CancellationToken ct)
    {
        var evento = await CargarEventoConOwnerCheckAsync(id);
        if (evento == null) return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));

        try
        {
            await _contestService.PausarAsync(id, ct);
            return Ok(new { evento_id = id, pausado = true });
        }
        catch (EventoNoEncontradoException) { return NotFound(new ApiError("no_encontrado", "Evento no encontrado")); }
        catch (ContestNotRunningException ex) { return Conflict(new ApiError("contest_no_ejecutandose", ex.Message)); }
        catch (ContestStartedException) { return Conflict(new ApiError("contest_started", "El concurso ya inicio")); }
    }

    [Authorize]
    [HttpPost("api/eventos/{id:int}/concurso/reanudar")]
    public async Task<IActionResult> Reanudar(int id, CancellationToken ct)
    {
        var evento = await CargarEventoConOwnerCheckAsync(id);
        if (evento == null) return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));

        try
        {
            await _contestService.ReanudarAsync(id, ct);
            return Ok(new { evento_id = id, reanudado = true });
        }
        catch (EventoNoEncontradoException) { return NotFound(new ApiError("no_encontrado", "Evento no encontrado")); }
        catch (ContestNotRunningException ex) { return Conflict(new ApiError("contest_no_ejecutandose", ex.Message)); }
    }

    [Authorize]
    [HttpPost("api/eventos/{id:int}/concurso/siguiente")]
    [HttpPost("api/eventos/{id:int}/concurso/next")]
    public async Task<IActionResult> Siguiente(int id, CancellationToken ct)
    {
        var evento = await CargarEventoConOwnerCheckAsync(id);
        if (evento == null) return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));

        try
        {
            await _contestService.SiguienteAsync(id, ct);
            return Ok(new { evento_id = id, siguiente = true });
        }
        catch (EventoNoEncontradoException) { return NotFound(new ApiError("no_encontrado", "Evento no encontrado")); }
        catch (ContestNotRunningException ex) { return Conflict(new ApiError("contest_no_ejecutandose", ex.Message)); }
    }

    [Authorize]
    [HttpPost("api/eventos/{id:int}/concurso/cancelar")]
    public async Task<IActionResult> Cancelar(int id, CancellationToken ct)
    {
        var evento = await CargarEventoConOwnerCheckAsync(id);
        if (evento == null) return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));

        try
        {
            await _contestService.CancelarAsync(id, ct);
            return Ok(new { evento_id = id, cancelado = true });
        }
        catch (EventoNoEncontradoException) { return NotFound(new ApiError("no_encontrado", "Evento no encontrado")); }
    }

    [Authorize]
    [HttpGet("api/eventos/{id:int}/concurso/estado")]
    public async Task<IActionResult> GetEstado(int id, CancellationToken ct)
    {
        var evento = await CargarEventoConOwnerCheckAsync(id);
        if (evento == null) return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));

        var eventoFresh = await _db.Eventos.IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == id, ct);
        if (eventoFresh == null) return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));

        var now = DateTime.UtcNow;
        int? countdownRestante = null;
        if (eventoFresh.Estado == EstadoEvento.EnPreparacion && eventoFresh.CountdownStartedAt != null)
        {
            countdownRestante = (int)Math.Max(0, Math.Ceiling((eventoFresh.CountdownStartedAt.Value.AddSeconds(60) - now).TotalSeconds));
        }

        object? preguntaActual = null;
        if (eventoFresh.PreguntaActualIndice.HasValue && eventoFresh.PreguntaActualIniciaEn != null && eventoFresh.PreguntaActualExpiraEn != null)
        {
            var ep = await _db.EventoPreguntas.IgnoreQueryFilters()
                .Where(x => x.EventoId == id)
                .OrderBy(x => x.Orden)
                .Skip(eventoFresh.PreguntaActualIndice.Value)
                .FirstOrDefaultAsync(ct);
            if (ep != null)
            {
                var tiempoRestante = (int)Math.Max(0, Math.Ceiling((eventoFresh.PreguntaActualExpiraEn.Value - now).TotalSeconds));
                preguntaActual = new
                {
                    indice = eventoFresh.PreguntaActualIndice.Value,
                    pregunta_id = ep.PreguntaId,
                    inicia_en = eventoFresh.PreguntaActualIniciaEn,
                    expira_en = eventoFresh.PreguntaActualExpiraEn,
                    tiempo_restante = tiempoRestante
                };
            }
        }

        int conectados = _stateStore.CountConnections(id);
        int respondieron = 0;
        if (eventoFresh.PreguntaActualIndice.HasValue && eventoFresh.PreguntaActualIniciaEn != null)
        {
            var ep = await _db.EventoPreguntas.IgnoreQueryFilters()
                .Where(x => x.EventoId == id)
                .OrderBy(x => x.Orden)
                .Skip(eventoFresh.PreguntaActualIndice.Value)
                .FirstOrDefaultAsync(ct);
            if (ep != null)
            {
                respondieron = await _db.Respuestas.IgnoreQueryFilters()
                    .AsNoTracking()
                    .CountAsync(r => r.PreguntaId == ep.PreguntaId, ct);
            }
        }

        var result = new
        {
            estado = EstadoToSnake(eventoFresh.Estado),
            countdown_restante = countdownRestante,
            pregunta_actual = preguntaActual,
            contest_pausado = eventoFresh.ContestPausado,
            conectados,
            respondieron,
            tiempo_por_pregunta_sec = eventoFresh.TiempoPorPreguntaSec,
            tiempo_transicion_sec = eventoFresh.TiempoTransicionSec,
            ganador_confirmado = eventoFresh.GanadorParticipanteId.HasValue,
            ganador_participante_id = eventoFresh.GanadorParticipanteId,
            ganador_confirmado_at = eventoFresh.GanadorConfirmadoAt,
            ganador_confirmado_por = eventoFresh.GanadorConfirmadoPor,
            consuelo_habilitado = eventoFresh.ConsueloHabilitado,
            premio_consuelo = eventoFresh.PremioConsuelo,
            consuelo_min_respuestas = eventoFresh.ConsueloMinRespuestas,
            consuelo_ganador_id = eventoFresh.ConsueloGanadorId,
            consuelo_sorteado_at = eventoFresh.ConsueloSorteadoAt,
            consuelo_sorteo_seed = eventoFresh.ConsueloSorteoSeed,
            consuelo_snapshot_json = eventoFresh.ConsueloSnapshotJson,
            consuelo_descartado_at = eventoFresh.ConsueloDescartadoAt,
            consuelo_sorteado = eventoFresh.ConsueloGanadorId.HasValue && eventoFresh.ConsueloSorteadoAt.HasValue,
            consuelo_descartado = eventoFresh.ConsueloDescartadoAt.HasValue
        };
        return Ok(result);
    }

    // --- Respuestas por participante (ParticipantCode) ---

    public class SubmitAnswerRequest
    {
        [JsonPropertyName("pregunta_id")]
        public int PreguntaId { get; set; }
        [JsonPropertyName("opcion_idx")]
        public int OpcionIdx { get; set; }
    }

    [Authorize(AuthenticationSchemes = ParticipantCodeAuthenticationDefaults.AuthenticationScheme)]
    [EnableRateLimiting("contest_answer")]
    [HttpPost("api/eventos/{id:int}/respuestas")]
    public async Task<IActionResult> Responder(int id, [FromBody] SubmitAnswerRequest body, CancellationToken ct)
    {
        if (body == null) return BadRequest(new ApiError("datos_invalidos", "Datos invalidos"));

        if (!TryGetParticipanteClaims(out var participanteId, out var eventoClaim))
            return Unauthorized(new ApiError("codigo_invalido", "Codigo de participante invalido"));

        if (eventoClaim != id)
            return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));

        // body validation
        if (body.PreguntaId <= 0)
            return BadRequest(new ApiError("datos_invalidos", "pregunta_id requerido"));
        if (body.OpcionIdx < 0)
            return BadRequest(new ApiError("opcion_invalida", "opcion_idx fuera de rango"));

        try
        {
            var result = await _contestService.SubmitAnswerAsync(id, body.PreguntaId, body.OpcionIdx, participanteId, ct);
            return StatusCode(StatusCodes.Status201Created, new
            {
                correcta = result.Correcta,
                puntos = result.Puntos,
                tiempo_restante = result.TiempoRestante,
                opcion_real = result.OpcionReal
            });
        }
        catch (EventoNoEncontradoException) { return NotFound(new ApiError("no_encontrado", "Evento no encontrado")); }
        catch (PreguntaNoEncontradaException) { return NotFound(new ApiError("no_encontrado", "Pregunta no encontrada")); }
        catch (OpcionInvalidaException) { return BadRequest(new ApiError("opcion_invalida", "opcion_idx fuera de rango")); }
        catch (YaRespondidoException) { return Conflict(new ApiError("ya_respondido", "Ya respondiste esta pregunta")); }
        catch (FueraDeTiempoException) { return Conflict(new ApiError("fuera_de_tiempo", "Respuesta fuera de ventana")); }
    }

    // --- Ranking: JWT owner o ParticipantCode ---

    [Authorize(AuthenticationSchemes = $"{ParticipantCodeAuthenticationDefaults.AuthenticationScheme},Bearer")]
    [HttpGet("api/eventos/{id:int}/ranking")]
    public async Task<IActionResult> GetRanking(int id, CancellationToken ct)
    {
        // Determinar auth: participante vs organizador
        bool isParticipant = User.FindFirst(ParticipantCodeAuthenticationDefaults.ClaimParticipanteId) != null
                             || User.FindFirst("participante_id") != null;

        if (isParticipant)
        {
            if (!TryGetParticipanteClaims(out _, out var eventoClaim))
                return Unauthorized(new ApiError("codigo_invalido", "Codigo de participante invalido"));
            if (eventoClaim != id)
                return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));
            // verificar que evento existe
            var existe = await _db.Eventos.IgnoreQueryFilters().AsNoTracking().AnyAsync(e => e.Id == id, ct);
            if (!existe) return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));
        }
        else
        {
            var evento = await CargarEventoConOwnerCheckAsync(id);
            if (evento == null) return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));
        }

        var ranking = await _rankingService.GetRankingAsync(id, ct);
        // Top 100
        var top = ranking.Take(100).ToList();
        return Ok(new { evento_id = id, ranking = top, total = ranking.Count });
    }

    // --- Resultado: solo finalizado ---

    [Authorize(AuthenticationSchemes = $"{ParticipantCodeAuthenticationDefaults.AuthenticationScheme},Bearer")]
    [HttpGet("api/eventos/{id:int}/resultado")]
    public async Task<IActionResult> GetResultado(int id, CancellationToken ct)
    {
        bool isParticipant = User.FindFirst(ParticipantCodeAuthenticationDefaults.ClaimParticipanteId) != null
                             || User.FindFirst("participante_id") != null;

        Evento? evento = null;
        if (isParticipant)
        {
            if (!TryGetParticipanteClaims(out _, out var eventoClaim))
                return Unauthorized(new ApiError("codigo_invalido", "Codigo de participante invalido"));
            if (eventoClaim != id)
                return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));
            evento = await _db.Eventos.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, ct);
            if (evento == null) return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));
        }
        else
        {
            evento = await CargarEventoConOwnerCheckAsync(id);
            if (evento == null) return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));
            // recargar no-tracking fresh
            evento = await _db.Eventos.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, ct);
        }

        if (evento!.Estado != EstadoEvento.Finalizado)
            return Conflict(new ApiError("concurso_no_finalizado", "El concurso aun no finalizo", new { estado = EstadoToSnake(evento.Estado) }));

        var ranking = await _rankingService.GetRankingAsync(id, ct);
        if (ranking.Count == 0)
        {
            var emptyGanadorConfirmado = evento.GanadorParticipanteId.HasValue;
            return Ok(new
            {
                evento_id = id,
                ganador = (object?)null,
                ganador_principal = (object?)null,
                ranking,
                favoritos = Array.Empty<object>(),
                ganador_confirmado = emptyGanadorConfirmado,
                ganador_participante_id = evento.GanadorParticipanteId,
                ganador_confirmado_at = evento.GanadorConfirmadoAt,
                ganador_confirmado_por = evento.GanadorConfirmadoPor,
                empate_compartido = false,
                consuelo_habilitado = evento.ConsueloHabilitado,
                premio_consuelo = evento.PremioConsuelo,
                consuelo_min_respuestas = evento.ConsueloMinRespuestas,
                consuelo_ganador_id = evento.ConsueloGanadorId,
                consuelo_sorteado_at = evento.ConsueloSorteadoAt,
                consuelo_sorteo_seed = evento.ConsueloSorteoSeed,
                consuelo_snapshot_json = evento.ConsueloSnapshotJson,
                consuelo_descartado_at = evento.ConsueloDescartadoAt,
                consuelo_sorteado = evento.ConsueloGanadorId.HasValue && evento.ConsueloSorteadoAt.HasValue,
                consuelo_descartado = evento.ConsueloDescartadoAt.HasValue
            });
        }

        // Determinar ganador sugerido vs confirmado
        var ganadorSugerido = ranking[0];
        var ganadorIdEfectivo = evento.GanadorParticipanteId ?? ganadorSugerido.ParticipanteId;
        var ganador = ranking.FirstOrDefault(r => r.ParticipanteId == ganadorIdEfectivo) ?? ganadorSugerido;
        var empateCount = ranking.Count(r => r.Posicion == ganador.Posicion);
        var empateCompartido = empateCount > 1;

        var favoritos = await _db.Favoritos.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(f => f.EventoId == id && f.ParticipanteId == ganador.ParticipanteId)
            .OrderBy(f => f.Posicion)
            .Include(f => f.Elemento)
            .ToListAsync(ct);

        var favoritosPayload = favoritos.Select(f =>
        {
            object? snapshotObj = null;
            if (!string.IsNullOrWhiteSpace(f.ElementoSnapshot))
            {
                try
                {
                    var doc = System.Text.Json.JsonDocument.Parse(f.ElementoSnapshot!);
                    snapshotObj = doc.RootElement.Clone();
                }
                catch { snapshotObj = f.ElementoSnapshot; }
            }
            else if (f.Elemento != null)
            {
                snapshotObj = new { nombre = f.Elemento.Nombre };
            }
            return new
            {
                posicion = f.Posicion,
                elemento_id = f.ElementoId,
                elemento_snapshot = snapshotObj,
                elemento = f.Elemento == null ? null : new { id = f.Elemento.Id, nombre = f.Elemento.Nombre }
            };
        }).ToList();

        var ganadorPayload = new
        {
            participante_id = ganador.ParticipanteId,
            nombre = ganador.Nombre,
            puntaje_total = ganador.PuntajeTotal,
            bonus_total = ganador.BonusTotal,
            perfectas = ganador.Perfectas,
            posicion = ganador.Posicion,
            favoritos = favoritosPayload
        };

        return Ok(new
        {
            evento_id = id,
            ganador = ganadorPayload,
            ganador_principal = ganadorPayload,
            ranking = ranking.Take(100),
            favoritos = favoritosPayload,
            ganador_confirmado = evento.GanadorParticipanteId.HasValue,
            ganador_participante_id = evento.GanadorParticipanteId,
            ganador_confirmado_at = evento.GanadorConfirmadoAt,
            ganador_confirmado_por = evento.GanadorConfirmadoPor,
            empate_compartido = empateCompartido,
            consuelo_habilitado = evento.ConsueloHabilitado,
            premio_consuelo = evento.PremioConsuelo,
            consuelo_min_respuestas = evento.ConsueloMinRespuestas,
            consuelo_ganador_id = evento.ConsueloGanadorId,
            consuelo_sorteado_at = evento.ConsueloSorteadoAt,
            consuelo_sorteo_seed = evento.ConsueloSorteoSeed,
            consuelo_snapshot_json = evento.ConsueloSnapshotJson,
            consuelo_descartado_at = evento.ConsueloDescartadoAt,
            consuelo_sorteado = evento.ConsueloGanadorId.HasValue && evento.ConsueloSorteadoAt.HasValue,
            consuelo_descartado = evento.ConsueloDescartadoAt.HasValue
        });
    }
}
