using LiveContest.Api.Auth;
using LiveContest.Core.Entities;
using LiveContest.Core.Exceptions;
using LiveContest.Core.Interfaces;
using LiveContest.Core.Services;
using LiveContest.Infrastructure.Data;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace LiveContest.Api.Hubs;

public class ContestHub : Hub
{
    private readonly ApplicationDbContext _db;
    private readonly IContestStateStore _store;
    private readonly IContestService _contestService;
    private readonly IRankingService _ranking;
    private readonly ILogger<ContestHub> _logger;

    public ContestHub(
        ApplicationDbContext db,
        IContestStateStore store,
        IContestService contestService,
        IRankingService ranking,
        ILogger<ContestHub> logger)
    {
        _db = db;
        _store = store;
        _contestService = contestService;
        _ranking = ranking;
        _logger = logger;
    }

    private static string GroupName(int eventoId) => $"evento_{eventoId}";

    private bool IsPlatformAdmin()
    {
        var user = Context.User;
        if (user == null) return false;
        return user.IsInRole("PlatformAdmin")
            || string.Equals(user.FindFirst("role")?.Value, "PlatformAdmin", StringComparison.OrdinalIgnoreCase);
    }

    private async Task<(bool IsAuthenticated, bool IsAllowed, int? ParticipanteId, int? OrganizadorId)> ResolveAuthAsync(int eventoId)
    {
        var user = Context.User;

        // 1) Intento via Claims (JWT o ParticipantCode handler)
        if (user?.Identity?.IsAuthenticated == true)
        {
            var partIdClaim = user.FindFirst(ParticipantCodeAuthenticationDefaults.ClaimParticipanteId)?.Value
                              ?? user.FindFirst("participante_id")?.Value;
            if (!string.IsNullOrWhiteSpace(partIdClaim) && int.TryParse(partIdClaim, out var pid))
            {
                var eventoClaim = user.FindFirst(ParticipantCodeAuthenticationDefaults.ClaimEventoId)?.Value
                                   ?? user.FindFirst("evento_id")?.Value;
                if (int.TryParse(eventoClaim, out var eventoClaimId) && eventoClaimId != eventoId)
                {
                    throw new HubException("evento_no_pertenece");
                }

                // Validar en DB que participante pertenece al eventoId (confianza + DB)
                var participante = await _db.Participantes.IgnoreQueryFilters()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(p => p.Id == pid);
                if (participante == null)
                    throw new HubException("401: participante no encontrado");
                if (participante.EventoId != eventoId)
                    throw new HubException("evento_no_pertenece");

                var orgFromPart = user.FindFirst(ParticipantCodeAuthenticationDefaults.ClaimOrganizadorId)?.Value
                                  ?? user.FindFirst("organizador_id")?.Value;
                int? orgId = null;
                if (int.TryParse(orgFromPart, out var oid)) orgId = oid;

                return (true, true, pid, orgId);
            }

            var orgIdClaim = user.FindFirst("organizador_id")?.Value
                             ?? user.FindFirst(ParticipantCodeAuthenticationDefaults.ClaimOrganizadorId)?.Value;
            if (!string.IsNullOrWhiteSpace(orgIdClaim) && int.TryParse(orgIdClaim, out var organizadorId))
            {
                // Verificar ownership o PlatformAdmin
                var evento = await _db.Eventos.IgnoreQueryFilters()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(e => e.Id == eventoId);
                if (evento == null)
                    throw new HubException("404: evento no encontrado");

                if (IsPlatformAdmin() || evento.OrganizadorId == organizadorId)
                {
                    return (true, true, null, organizadorId);
                }
                else
                {
                    throw new HubException("evento_no_pertenece");
                }
            }
        }

        // 2) Fallback manual via query/header (access_token = codigo participante)
        var http = Context.GetHttpContext();
        string? raw = null;
        if (http != null)
        {
            raw = http.Request.Query["access_token"].FirstOrDefault();
            if (string.IsNullOrWhiteSpace(raw))
                raw = http.Request.Query["codigo"].FirstOrDefault();
            if (string.IsNullOrWhiteSpace(raw) && http.Request.Headers.TryGetValue(ParticipantCodeAuthenticationDefaults.HeaderName, out var hv))
                raw = hv.FirstOrDefault();
            if (string.IsNullOrWhiteSpace(raw) && http.Request.Headers.TryGetValue("X-Participant-Code", out var hv2))
                raw = hv2.FirstOrDefault();
        }

        if (!string.IsNullOrWhiteSpace(raw))
        {
            raw = raw.Trim();
            var participante = await _db.Participantes.IgnoreQueryFilters()
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.CodigoAcceso == raw);
            if (participante == null)
                throw new HubException("401: codigo_invalido");
            if (participante.EventoId != eventoId)
                throw new HubException("evento_no_pertenece");

            return (true, true, participante.Id, participante.OrganizadorId);
        }

        // Sin autenticacion
        throw new HubException("401: No autenticado");
    }

    private async Task<object> BuildContestStateAsync(int eventoId, int? participanteId)
    {
        var evento = await _db.Eventos.IgnoreQueryFilters()
            .Include(e => e.EventoPreguntas)
            .FirstOrDefaultAsync(e => e.Id == eventoId);

        if (evento == null)
            throw new HubException("404: evento no encontrado");

        var now = DateTime.UtcNow;
        int? countdownRestante = null;
        if (evento.Estado == EstadoEvento.EnPreparacion && evento.CountdownStartedAt != null)
        {
            countdownRestante = (int)Math.Max(0, (evento.CountdownStartedAt.Value.AddSeconds(60) - now).TotalSeconds);
        }

        object? preguntaActual = null;

        if (evento.Estado == EstadoEvento.EnVivo
            && evento.PreguntaActualIndice.HasValue
            && evento.PreguntaActualIniciaEn != null
            && evento.PreguntaActualExpiraEn != null)
        {
            var idx = evento.PreguntaActualIndice.Value;
            var ep = await _db.EventoPreguntas.IgnoreQueryFilters()
                .Where(x => x.EventoId == eventoId)
                .OrderBy(x => x.Orden)
                .Skip(idx)
                .FirstOrDefaultAsync();

            if (ep != null)
            {
                int tiempoRestante = (int)Math.Max(0, Math.Ceiling((evento.PreguntaActualExpiraEn.Value - now).TotalSeconds));
                List<string> opcionesBarajadas;
                bool? yaRespondiste = null;

                if (participanteId.HasValue)
                {
                    var (barajadas, _) = OptionShuffler.Barajar(ep.SnapshotOpciones, participanteId.Value, ep.PreguntaId, eventoId);
                    opcionesBarajadas = barajadas.ToList();
                    yaRespondiste = await _db.Respuestas.IgnoreQueryFilters()
                        .AnyAsync(r => r.ParticipanteId == participanteId.Value && r.PreguntaId == ep.PreguntaId);
                }
                else
                {
                    opcionesBarajadas = ep.SnapshotOpciones.ToList();
                }

                preguntaActual = new
                {
                    indice = idx,
                    pregunta_id = ep.PreguntaId,
                    enunciado = ep.SnapshotEnunciado,
                    opciones_barajadas = opcionesBarajadas,
                    tiempo_restante = tiempoRestante,
                    inicia_en = evento.PreguntaActualIniciaEn,
                    expira_en = evento.PreguntaActualExpiraEn,
                    ya_respondiste = yaRespondiste,
                    imagen_url = (string?)null
                };
            }
        }

        // Ranking (aislado por evento)
        IReadOnlyList<LiveContest.Core.DTOs.Ranking.RankingEntry> ranking;
        try
        {
            ranking = await _ranking.GetRankingAsync(eventoId);
        }
        catch
        {
            ranking = Array.Empty<LiveContest.Core.DTOs.Ranking.RankingEntry>();
        }

        // Convert estado to snake_case string
        string estadoStr = evento.Estado switch
        {
            EstadoEvento.Borrador => "borrador",
            EstadoEvento.Programado => "programado",
            EstadoEvento.EnPreparacion => "en_preparacion",
            EstadoEvento.EnVivo => "en_vivo",
            EstadoEvento.Finalizado => "finalizado",
            EstadoEvento.Archivado => "archivado",
            EstadoEvento.Cancelado => "cancelado",
            _ => evento.Estado.ToString().ToLowerInvariant()
        };

        int? tiempoRestanteGlobal = null;
        if (evento.Estado == EstadoEvento.EnVivo && evento.PreguntaActualExpiraEn != null)
            tiempoRestanteGlobal = (int)Math.Max(0, Math.Ceiling((evento.PreguntaActualExpiraEn.Value - now).TotalSeconds));

        return new
        {
            evento_id = eventoId,
            estado = estadoStr,
            countdown_restante = countdownRestante,
            pregunta_actual = preguntaActual,
            ranking = ranking,
            contest_pausado = evento.ContestPausado,
            tiempo_restante = tiempoRestanteGlobal,
            ganador_confirmado = evento.GanadorParticipanteId.HasValue,
            ganador_participante_id = evento.GanadorParticipanteId,
            ganador_confirmado_at = evento.GanadorConfirmadoAt,
            ganador_confirmado_por = evento.GanadorConfirmadoPor,
            consuelo_habilitado = evento.ConsueloHabilitado,
            premio_consuelo = evento.PremioConsuelo,
            consuelo_ganador_id = evento.ConsueloGanadorId,
            consuelo_sorteado_at = evento.ConsueloSorteadoAt,
            consuelo_sorteo_seed = evento.ConsueloSorteoSeed,
            consuelo_snapshot_json = evento.ConsueloSnapshotJson,
            consuelo_descartado_at = evento.ConsueloDescartadoAt,
            consuelo_sorteado = evento.ConsueloGanadorId.HasValue && evento.ConsueloSorteadoAt.HasValue,
            consuelo_descartado = evento.ConsueloDescartadoAt.HasValue
        };
    }

    public async Task<object> JoinEvent(int eventoId)
    {
        var auth = await ResolveAuthAsync(eventoId);

        await Groups.AddToGroupAsync(Context.ConnectionId, GroupName(eventoId));
        _store.AddConnection(eventoId, Context.ConnectionId, auth.ParticipanteId);

        _logger.LogInformation("JoinEvent evento {EventoId} conn {Conn} part {Part}", eventoId, Context.ConnectionId, auth.ParticipanteId);

        var state = await BuildContestStateAsync(eventoId, auth.ParticipanteId);
        return state;
    }

    public async Task LeaveEvent(int eventoId)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, GroupName(eventoId));
        _store.RemoveConnection(Context.ConnectionId);
        _logger.LogInformation("LeaveEvent evento {EventoId} conn {Conn}", eventoId, Context.ConnectionId);
    }

    public async Task<object> Rejoin(int eventoId, int lastIdx)
    {
        // lastIdx reserved for future delta, currently retorna contest_state completo
        var auth = await ResolveAuthAsync(eventoId);
        await Groups.AddToGroupAsync(Context.ConnectionId, GroupName(eventoId));
        _store.AddConnection(eventoId, Context.ConnectionId, auth.ParticipanteId);
        _logger.LogInformation("Rejoin evento {EventoId} conn {Conn} lastIdx {Idx} part {Part}", eventoId, Context.ConnectionId, lastIdx, auth.ParticipanteId);
        return await BuildContestStateAsync(eventoId, auth.ParticipanteId);
    }

    public async Task<object> SubmitAnswer(int eventoId, int preguntaId, int opcionIdxBarajado)
    {
        var auth = await ResolveAuthAsync(eventoId);

        if (!auth.ParticipanteId.HasValue)
            throw new HubException("403: Solo participantes pueden responder");

        // Validar que participante pertenece al eventoId (ya validado en auth, pero doble check)
        // Delegar a ContestService
        try
        {
            var result = await _contestService.SubmitAnswerAsync(eventoId, preguntaId, opcionIdxBarajado, auth.ParticipanteId.Value);
            return new
            {
                correcta = result.Correcta,
                puntos = result.Puntos,
                tiempo_restante = result.TiempoRestante,
                opcion_real = result.OpcionReal
            };
        }
        catch (YaRespondidoException)
        {
            throw new HubException("409: ya_respondido");
        }
        catch (FueraDeTiempoException)
        {
            throw new HubException("409: fuera_de_tiempo");
        }
        catch (OpcionInvalidaException ex)
        {
            throw new HubException($"400: opcion_invalida {ex.OpcionIdx}");
        }
        catch (EventoNoEncontradoException)
        {
            throw new HubException("404: evento no encontrado");
        }
        catch (PreguntaNoEncontradaException)
        {
            throw new HubException("404: pregunta no encontrada");
        }
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        try
        {
            if (_store.TryGetConnection(Context.ConnectionId, out var res))
            {
                try { await Groups.RemoveFromGroupAsync(Context.ConnectionId, GroupName(res.eventoId)); } catch { }
            }
            _store.RemoveConnection(Context.ConnectionId);
            _logger.LogInformation("OnDisconnected conn {Conn}", Context.ConnectionId);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error en OnDisconnected {Conn}", Context.ConnectionId);
        }

        await base.OnDisconnectedAsync(exception);
    }
}
