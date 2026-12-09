using LiveContest.Core.Entities;
using LiveContest.Core.Exceptions;
using LiveContest.Core.Interfaces;
using LiveContest.Core.Services;
using LiveContest.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LiveContest.Infrastructure.Services;

public class ContestService : IContestService
{
    private readonly ApplicationDbContext _db;
    private readonly IContestStateStore _store;
    private readonly IContestNotifier _notifier;
    private readonly IScoringService _scoring;
    private readonly IRankingService _ranking;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ContestService> _logger;

    public ContestService(
        ApplicationDbContext db,
        IContestStateStore store,
        IContestNotifier notifier,
        IScoringService scoring,
        IRankingService ranking,
        IServiceScopeFactory scopeFactory,
        ILogger<ContestService> logger)
    {
        _db = db;
        _store = store;
        _notifier = notifier;
        _scoring = scoring;
        _ranking = ranking;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task IniciarAsync(int eventoId, CancellationToken ct = default)
    {
        var evento = await _db.Eventos.IgnoreQueryFilters()
            .Include(e => e.EventoPreguntas)
            .FirstOrDefaultAsync(e => e.Id == eventoId, ct);

        if (evento is null)
            throw new EventoNoEncontradoException(eventoId);

        if (evento.Estado != EstadoEvento.EnPreparacion)
            throw new EventoNoEnPreparacionException(eventoId, evento.Estado);

        if (!evento.PreguntasCongeladas)
            throw new PreguntasNoCongeladasException(eventoId);

        if (evento.EventoPreguntas.Count == 0)
            throw new SinPreguntasException(eventoId);

        if (evento.CountdownStartedAt != null)
            throw new ContestStartedException(eventoId);

        var now = DateTime.UtcNow;
        evento.CountdownStartedAt = now;
        evento.ContestPausado = false;
        await _db.SaveChangesAsync(ct);

        var state = _store.GetOrCreate(eventoId);
        try { state.Cts.Cancel(); } catch { }
        try { state.Cts.Dispose(); } catch { }
        state.Cts = new CancellationTokenSource();
        state.CountdownStartedAt = now;
        state.ContestStartedAt = null;
        state.PreguntaActualIndice = null;
        state.PreguntaActualIniciaEn = null;
        state.PreguntaActualExpiraEn = null;
        state.ContestPausado = false;
        state.PausedAt = null;
        state.RemainingOnPause = null;

        var payload = new
        {
            evento_id = eventoId,
            countdown_sec = 60,
            inicia_en = now,
            expira_en = now.AddSeconds(60)
        };
        await _notifier.BroadcastCountdownStarted(eventoId, payload, ct);

        var token = state.Cts.Token;
        state.LoopTask = Task.Run(() => RunContestLoopAsync(eventoId, token), token);
        _logger.LogInformation("Contest iniciado evento {EventoId} countdown {Now}", eventoId, now);
    }

    public async Task PausarAsync(int eventoId, CancellationToken ct = default)
    {
        var evento = await _db.Eventos.IgnoreQueryFilters().FirstOrDefaultAsync(e => e.Id == eventoId, ct);
        if (evento is null) throw new EventoNoEncontradoException(eventoId);
        if (evento.ContestPausado) throw new ContestNotRunningException(eventoId, "Ya pausado");
        if (!_store.TryGet(eventoId, out var state) || state is null)
            throw new ContestNotRunningException(eventoId, "Sin estado vivo");

        // Solo se puede pausar si está en EnVivo o en countdown EnPreparacion
        if (evento.Estado != EstadoEvento.EnVivo && evento.CountdownStartedAt == null)
            throw new ContestNotRunningException(eventoId, "Concurso no en curso");

        TimeSpan? remaining = null;
        if (evento.Estado == EstadoEvento.EnPreparacion && evento.CountdownStartedAt != null)
        {
            var end = evento.CountdownStartedAt.Value.AddSeconds(60);
            remaining = end - DateTime.UtcNow;
            if (remaining <= TimeSpan.Zero) throw new ContestNotRunningException(eventoId, "Countdown ya expiro");
        }
        else if (evento.PreguntaActualExpiraEn != null)
        {
            remaining = evento.PreguntaActualExpiraEn.Value - DateTime.UtcNow;
            if (remaining < TimeSpan.Zero) remaining = TimeSpan.Zero;
        }
        else
        {
            remaining = TimeSpan.FromSeconds(evento.TiempoPorPreguntaSec);
        }

        state.RemainingOnPause = remaining;
        state.PausedAt = DateTime.UtcNow;
        state.ContestPausado = true;
        evento.ContestPausado = true;
        await _db.SaveChangesAsync(ct);

        try { state.Cts.Cancel(); } catch { }
        await _notifier.BroadcastContestPaused(eventoId, new { evento_id = eventoId, pausado_en = DateTime.UtcNow, remaining_sec = (int?)remaining?.TotalSeconds }, ct);
        _logger.LogInformation("Contest pausado evento {EventoId} remaining {Remaining}", eventoId, remaining);
    }

    public async Task ReanudarAsync(int eventoId, CancellationToken ct = default)
    {
        var evento = await _db.Eventos.IgnoreQueryFilters().FirstOrDefaultAsync(e => e.Id == eventoId, ct);
        if (evento is null) throw new EventoNoEncontradoException(eventoId);
        if (!evento.ContestPausado) throw new ContestNotRunningException(eventoId, "No pausado");
        if (!_store.TryGet(eventoId, out var state) || state is null)
            throw new ContestNotRunningException(eventoId, "Sin estado");

        var remaining = state.RemainingOnPause ?? TimeSpan.FromSeconds(evento.TiempoPorPreguntaSec);
        try { state.Cts.Dispose(); } catch { }
        state.Cts = new CancellationTokenSource();
        state.ContestPausado = false;
        evento.ContestPausado = false;
        var now = DateTime.UtcNow;

        if (evento.Estado == EstadoEvento.EnVivo && evento.PreguntaActualIndice.HasValue && evento.PreguntaActualIniciaEn != null)
        {
            evento.PreguntaActualExpiraEn = now.Add(remaining);
            state.PreguntaActualExpiraEn = evento.PreguntaActualExpiraEn;
        }
        else if (evento.CountdownStartedAt != null)
        {
            // Reprogramar countdown: new CountdownStartedAt = now - (60 - remaining)
            var newCountdownStart = now.Add(remaining).AddSeconds(-60);
            evento.CountdownStartedAt = newCountdownStart;
            state.CountdownStartedAt = newCountdownStart;
        }

        state.RemainingOnPause = null;
        state.PausedAt = null;
        await _db.SaveChangesAsync(ct);

        await _notifier.BroadcastContestResumed(eventoId, new { evento_id = eventoId, reanudado_en = now, expira_en = evento.PreguntaActualExpiraEn, countdown_restante = evento.Estado == EstadoEvento.EnPreparacion ? (int?)remaining.TotalSeconds : null }, ct);

        var token = state.Cts.Token;
        state.LoopTask = Task.Run(() => RunContestLoopAsync(eventoId, token), token);
        _logger.LogInformation("Contest reanudado evento {EventoId} remaining {Remaining}", eventoId, remaining);
    }

    public async Task SiguienteAsync(int eventoId, CancellationToken ct = default)
    {
        var evento = await _db.Eventos.IgnoreQueryFilters().Include(e => e.EventoPreguntas).FirstOrDefaultAsync(e => e.Id == eventoId, ct);
        if (evento is null) throw new EventoNoEncontradoException(eventoId);
        if (evento.Estado != EstadoEvento.EnVivo) throw new ContestNotRunningException(eventoId, "Solo en vivo");
        if (!_store.TryGet(eventoId, out var state) || state is null) throw new ContestNotRunningException(eventoId, "Sin estado");
        if (state.ContestPausado) throw new ContestNotRunningException(eventoId, "Pausado");

        // Fuerza question_ended anticipado para pregunta actual
        var currentIdx = evento.PreguntaActualIndice ?? 0;
        var currentEp = await GetEventoPreguntaByIndice(eventoId, currentIdx, ct);
        try { state.Cts.Cancel(); } catch { }

        await _notifier.BroadcastQuestionEnded(eventoId, new { evento_id = eventoId, pregunta_id = currentEp?.PreguntaId, indice = currentIdx, forzado = true }, ct);
        await BroadcastRankingUpdatedAsync(eventoId, ct);

        // Avanzar a siguiente pregunta inmediatamente
        try { state.Cts.Dispose(); } catch { }
        state.Cts = new CancellationTokenSource();

        // Actualizar DB para siguiente indice
        var nextIdx = currentIdx + 1;
        var preguntas = await GetPreguntasOrdered(eventoId, ct);
        if (nextIdx >= preguntas.Count)
        {
            // Finalizar concurso
            evento.Estado = EstadoEvento.Finalizado;
            await _db.SaveChangesAsync(ct);
            IReadOnlyList<Core.DTOs.Ranking.RankingEntry> ranking = Array.Empty<Core.DTOs.Ranking.RankingEntry>();
            try
            {
                using var sc = _scopeFactory.CreateScope();
                var rs = sc.ServiceProvider.GetRequiredService<IRankingService>();
                ranking = await rs.GetRankingAsync(eventoId, ct);
            }
            catch { }
            await _notifier.BroadcastContestEnded(eventoId, new { evento_id = eventoId, ranking_final = ranking }, ct);
            return;
        }

        var now = DateTime.UtcNow;
        evento.PreguntaActualIndice = nextIdx;
        evento.PreguntaActualIniciaEn = now;
        evento.PreguntaActualExpiraEn = now.AddSeconds(evento.TiempoPorPreguntaSec);
        await _db.SaveChangesAsync(ct);
        state.PreguntaActualIndice = nextIdx;
        state.PreguntaActualIniciaEn = now;
        state.PreguntaActualExpiraEn = evento.PreguntaActualExpiraEn;

        // Broadcast siguiente pregunta
        var nextEp = preguntas[nextIdx];
        await BroadcastQuestionStartedPersonalized(eventoId, nextEp, nextIdx, now, evento.PreguntaActualExpiraEn.Value, evento.TiempoPorPreguntaSec, ct);

        var token = state.Cts.Token;
        state.LoopTask = Task.Run(() => RunLoopFromIndiceAsync(eventoId, nextIdx, token), token);
    }

    public async Task CancelarAsync(int eventoId, CancellationToken ct = default)
    {
        var evento = await _db.Eventos.IgnoreQueryFilters().FirstOrDefaultAsync(e => e.Id == eventoId, ct);
        if (evento is null) throw new EventoNoEncontradoException(eventoId);

        if (_store.TryGet(eventoId, out var state) && state != null)
        {
            try { state.Cts.Cancel(); } catch { }
        }

        evento.Estado = EstadoEvento.Cancelado;
        evento.ContestPausado = false;
        await _db.SaveChangesAsync(ct);

        if (_store.TryGet(eventoId, out var s2) && s2 != null)
        {
            s2.ContestPausado = false;
            s2.RemainingOnPause = null;
            s2.PausedAt = null;
        }

        await _notifier.BroadcastToGroupAsync(eventoId, "contest_cancelled", new { evento_id = eventoId, cancelado_en = DateTime.UtcNow }, ct);
        _logger.LogInformation("Contest cancelado evento {EventoId}", eventoId);
    }

    public async Task<SubmitAnswerResult> SubmitAnswerAsync(int eventoId, int preguntaId, int opcionIdxBarajado, int participanteId, CancellationToken ct = default)
    {
        var evento = await _db.Eventos.IgnoreQueryFilters().Include(e => e.EventoPreguntas).FirstOrDefaultAsync(e => e.Id == eventoId, ct);
        if (evento is null) throw new EventoNoEncontradoException(eventoId);

        var now = DateTime.UtcNow;

        if (evento.Estado != EstadoEvento.EnVivo || evento.PreguntaActualIniciaEn == null || evento.PreguntaActualExpiraEn == null)
            throw new FueraDeTiempoException(preguntaId);

        if (now < evento.PreguntaActualIniciaEn.Value || now > evento.PreguntaActualExpiraEn.Value)
            throw new FueraDeTiempoException(preguntaId);

        if (evento.ContestPausado)
            throw new FueraDeTiempoException(preguntaId);

        var participante = await _db.Participantes.IgnoreQueryFilters().FirstOrDefaultAsync(p => p.Id == participanteId && p.EventoId == eventoId, ct);
        if (participante is null) throw new EventoNoEncontradoException(eventoId);

        var ep = evento.EventoPreguntas.FirstOrDefault(x => x.PreguntaId == preguntaId);
        if (ep == null)
        {
            ep = await _db.EventoPreguntas.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.EventoId == eventoId && x.PreguntaId == preguntaId, ct);
            if (ep == null) throw new PreguntaNoEncontradaException(preguntaId);
        }

        // Validar que la pregunta actual corresponde al preguntaId enviado (opcional pero recomendable)
        // Si se envía pregunta distinta a la actual, se considera fuera de tiempo
        var preguntasOrdenadas = evento.EventoPreguntas.OrderBy(x => x.Orden).ToList();
        var idxActual = evento.PreguntaActualIndice ?? -1;
        if (idxActual >= 0 && idxActual < preguntasOrdenadas.Count)
        {
            var preguntaActualId = preguntasOrdenadas[idxActual].PreguntaId;
            if (preguntaActualId != preguntaId)
                throw new FueraDeTiempoException(preguntaId);
        }

        var nOpciones = ep.SnapshotOpciones.Count;
        if (opcionIdxBarajado < 0 || opcionIdxBarajado >= nOpciones)
            throw new OpcionInvalidaException(opcionIdxBarajado, "opcion_invalida");

        var existe = await _db.Respuestas.IgnoreQueryFilters().AnyAsync(r => r.ParticipanteId == participanteId && r.PreguntaId == preguntaId, ct);
        if (existe) throw new YaRespondidoException(participanteId, preguntaId);

        var (barajadas, mapeo) = OptionShuffler.Barajar(ep.SnapshotOpciones, participanteId, preguntaId, eventoId);
        if (!mapeo.TryGetValue(opcionIdxBarajado, out var opcionReal))
            throw new OpcionInvalidaException(opcionIdxBarajado, "opcion_invalida");

        var correcta = opcionReal == ep.SnapshotCorrectaIdx;
        var tiempoRestanteSec = (int)Math.Ceiling((evento.PreguntaActualExpiraEn.Value - now).TotalSeconds);
        if (tiempoRestanteSec < 0) tiempoRestanteSec = 0;
        if (tiempoRestanteSec > evento.TiempoPorPreguntaSec) tiempoRestanteSec = evento.TiempoPorPreguntaSec;

        var puntos = _scoring.Calcular(correcta, tiempoRestanteSec, evento.TiempoPorPreguntaSec);

        var respuesta = new Respuesta
        {
            ParticipanteId = participanteId,
            PreguntaId = preguntaId,
            OpcionElegida = opcionReal,
            Correcta = correcta,
            PuntosObtenidos = puntos,
            TiempoRestante = tiempoRestanteSec,
            TimestampRespuesta = now
        };

        _db.Respuestas.Add(respuesta);
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            throw new YaRespondidoException(participanteId, preguntaId);
        }

        _ranking.Acumular(eventoId, participanteId, puntos);

        return new SubmitAnswerResult(correcta, puntos, tiempoRestanteSec, opcionReal);
    }

    public async Task RecuperarConcursosActivosAsync(CancellationToken ct = default)
    {
        List<Evento> activos;
        using (var scope = _scopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            activos = await db.Eventos.IgnoreQueryFilters()
                .Where(e => (e.Estado == EstadoEvento.EnPreparacion && e.CountdownStartedAt != null) || e.Estado == EstadoEvento.EnVivo)
                .Include(e => e.EventoPreguntas)
                .ToListAsync(ct);
        }

        foreach (var ev in activos)
        {
            try
            {
                var now = DateTime.UtcNow;
                var state = _store.GetOrCreate(ev.Id);
                try { state.Cts.Cancel(); } catch { }
                try { state.Cts.Dispose(); } catch { }
                state.Cts = new CancellationTokenSource();
                state.EventoId = ev.Id;
                state.CountdownStartedAt = ev.CountdownStartedAt;
                state.ContestStartedAt = ev.ContestStartedAt;
                state.PreguntaActualIndice = ev.PreguntaActualIndice;
                state.PreguntaActualIniciaEn = ev.PreguntaActualIniciaEn;
                state.PreguntaActualExpiraEn = ev.PreguntaActualExpiraEn;
                state.ContestPausado = ev.ContestPausado;

                if (ev.ContestPausado)
                {
                    // No reprogramar hasta reanudar manual
                    _logger.LogInformation("Recuperacion evento {EventoId} pausado, no reprograma", ev.Id);
                    continue;
                }

                if (ev.Estado == EstadoEvento.EnPreparacion && ev.CountdownStartedAt != null)
                {
                    var countdownEnd = ev.CountdownStartedAt.Value.AddSeconds(60);
                    if (now >= countdownEnd)
                    {
                        // Countdown ya expiro, pasar a EnVivo inmediatamente
                        _logger.LogInformation("Recuperacion evento {EventoId} countdown expirado, transicion inmediata", ev.Id);
                        // Disparar loop que hará transición
                    }
                    else
                    {
                        _logger.LogInformation("Recuperacion evento {EventoId} reprograma countdown restante {Remaining}s", ev.Id, (countdownEnd - now).TotalSeconds);
                    }
                }
                else if (ev.Estado == EstadoEvento.EnVivo)
                {
                    if (ev.PreguntaActualExpiraEn != null && now < ev.PreguntaActualExpiraEn.Value)
                    {
                        _logger.LogInformation("Recuperacion evento {EventoId} pregunta {Idx} restante {Remaining}s", ev.Id, ev.PreguntaActualIndice, (ev.PreguntaActualExpiraEn.Value - now).TotalSeconds);
                    }
                    else if (ev.PreguntaActualExpiraEn != null && now >= ev.PreguntaActualExpiraEn.Value)
                    {
                        _logger.LogInformation("Recuperacion evento {EventoId} pregunta {Idx} ya expiro, avanza", ev.Id, ev.PreguntaActualIndice);
                        // El loop avanzará
                    }
                }

                var token = state.Cts.Token;
                state.LoopTask = Task.Run(() => RunContestLoopAsync(ev.Id, token), token);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error recuperando concurso evento {EventoId}", ev.Id);
            }
        }
    }

    // ---------- Helpers ----------

    private async Task RunContestLoopAsync(int eventoId, CancellationToken ct)
    {
        try
        {
            // Load evento fresh
            Evento evento;
            using (var scope = _scopeFactory.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                evento = await db.Eventos.IgnoreQueryFilters().FirstAsync(e => e.Id == eventoId, ct);
            }

            // If still in EnPreparacion with countdown
            if (evento.Estado == EstadoEvento.EnPreparacion && evento.CountdownStartedAt != null)
            {
                var countdownEnd = evento.CountdownStartedAt.Value.AddSeconds(60);
                var delay = countdownEnd - DateTime.UtcNow;
                if (delay > TimeSpan.Zero)
                {
                    try { await Task.Delay(delay, ct); } catch (OperationCanceledException) { return; }
                }

                ct.ThrowIfCancellationRequested();

                // Check if was paused during countdown
                using (var scope = _scopeFactory.CreateScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                    var ev = await db.Eventos.IgnoreQueryFilters().FirstAsync(e => e.Id == eventoId, ct);
                    if (ev.ContestPausado) return;
                    if (ev.Estado != EstadoEvento.EnPreparacion) return; // already transitioned
                    ev.Estado = EstadoEvento.EnVivo;
                    ev.ContestStartedAt = DateTime.UtcNow;
                    ev.PreguntaActualIndice = 0;
                    ev.PreguntaActualIniciaEn = ev.ContestStartedAt;
                    ev.PreguntaActualExpiraEn = ev.ContestStartedAt.Value.AddSeconds(ev.TiempoPorPreguntaSec);
                    await db.SaveChangesAsync(ct);
                    if (_store.TryGet(eventoId, out var st))
                    {
                        st.ContestStartedAt = ev.ContestStartedAt;
                        st.PreguntaActualIndice = 0;
                        st.PreguntaActualIniciaEn = ev.PreguntaActualIniciaEn;
                        st.PreguntaActualExpiraEn = ev.PreguntaActualExpiraEn;
                    }
                    evento = ev;
                }
            }

            if (evento.Estado != EstadoEvento.EnVivo)
            {
                // No debe continuar si no es EnVivo
                if (evento.Estado == EstadoEvento.Finalizado || evento.Estado == EstadoEvento.Cancelado)
                    return;
                // Si sigue en EnPreparacion sin countdown, salir
                return;
            }

            // Load preguntas ordered
            List<EventoPregunta> preguntas;
            using (var scope = _scopeFactory.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                preguntas = await db.EventoPreguntas.IgnoreQueryFilters()
                    .Where(ep => ep.EventoId == eventoId)
                    .OrderBy(ep => ep.Orden)
                    .ToListAsync(ct);
            }

            if (preguntas.Count == 0) return;

            int startIdx = evento.PreguntaActualIndice ?? 0;
            // Clamp
            if (startIdx < 0) startIdx = 0;
            if (startIdx >= preguntas.Count) startIdx = preguntas.Count - 1;

            for (int idx = startIdx; idx < preguntas.Count; idx++)
            {
                ct.ThrowIfCancellationRequested();
                if (_store.TryGet(eventoId, out var s) && s.ContestPausado) return;

                EventoPregunta ep = preguntas[idx];
                DateTime iniciaEn, expiraEn;
                int tiempoTotal;

                // For startIdx, usa tiempos ya en DB (puede ser resume con restante extendido)
                if (idx == startIdx)
                {
                    // Recargar tiempos actuales por si fueron ajustados en resume
                    using (var scope = _scopeFactory.CreateScope())
                    {
                        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                        var ev = await db.Eventos.IgnoreQueryFilters().AsNoTracking().FirstAsync(e => e.Id == eventoId, ct);
                        iniciaEn = ev.PreguntaActualIniciaEn!.Value;
                        expiraEn = ev.PreguntaActualExpiraEn!.Value;
                        tiempoTotal = ev.TiempoPorPreguntaSec;
                    }
                    // Solo broadcast si es la primera vez (no resume de pausa a mitad)
                    // Determinar si ya se broadcasteó: si now - iniciaEn es pequeño (< tiempoTotal) y es primer loop después de Iniciar, ya broadcasteamos? En Iniciar no broadcasteamos Q1, lo hará aquí.
                    // Para diferenciar, vemos si state indica que es primer Q y aún no broadcast: en Iniciar, Q1 aún no broadcast, entonces sí broadcast.
                    // Si es resume tras pausa, también no re-broadcast (cliente ya tiene). Pero para recovery tras reinicio, sí debemos rebroadcast question_started para que clientes que reconecten reciban estado.
                    // Heurística: si tiempo transcurrido desde iniciaEn > 2s, asumimos que ya fue broadcasteada y no rebroadcast; si es muy reciente (<2s) rebroadcast.
                    // Simplificamos: siempre broadcast para startIdx si no es pausa (paused no rebroadcast)
                    bool isPauseResume = false; // No tenemos flag; comprobar si pausa estaba activa recién
                    // Para MVP: si idx==startIdx y expiraEn - now ≈ tiempoTotal o muy cercano a original, broadcast
                    // Si es recovery y expiraEn futuro pero iniciaEn ya paso hace mucho, aun así rebroadcast para asegurar clientes reconectados vean tiempo_restante correcto
                    // Así que hacemos broadcast siempre para startIdx excepto si venimos de pausa (pausa no debe duplicar)
                    // Detectamos pausa: si _store.PausedAt null y remaining null -> no pausa
                    var shouldBroadcast = true;
                    if (_store.TryGet(eventoId, out var stPause) && stPause.PausedAt != null)
                    {
                        // Viene de pausa recién reanudada, ya se broadcasteó antes de pausar, no rebroadcast
                        // Pero en Reanudar ya broadcasteamos contest_resumed, no question_started
                        shouldBroadcast = false;
                    }
                    if (shouldBroadcast)
                    {
                        await BroadcastQuestionStartedPersonalized(eventoId, ep, idx, iniciaEn, expiraEn, tiempoTotal, ct);
                    }
                }
                else
                {
                    var now = DateTime.UtcNow;
                    using (var scope = _scopeFactory.CreateScope())
                    {
                        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                        var ev = await db.Eventos.IgnoreQueryFilters().FirstAsync(e => e.Id == eventoId, ct);
                        ev.PreguntaActualIndice = idx;
                        ev.PreguntaActualIniciaEn = now;
                        ev.PreguntaActualExpiraEn = now.AddSeconds(ev.TiempoPorPreguntaSec);
                        await db.SaveChangesAsync(ct);
                        iniciaEn = now;
                        expiraEn = ev.PreguntaActualExpiraEn.Value;
                        tiempoTotal = ev.TiempoPorPreguntaSec;
                        if (_store.TryGet(eventoId, out var st))
                        {
                            st.PreguntaActualIndice = idx;
                            st.PreguntaActualIniciaEn = iniciaEn;
                            st.PreguntaActualExpiraEn = expiraEn;
                        }
                    }
                    await BroadcastQuestionStartedPersonalized(eventoId, ep, idx, iniciaEn, expiraEn, tiempoTotal, ct);
                }

                // Wait until expiraEn — con soporte opcional ranking interval (Contest__RankingIntervalSec 2-5s)
                var rankingIntervalSec = GetRankingIntervalSec();
                if (rankingIntervalSec.HasValue && rankingIntervalSec.Value >= 2 && rankingIntervalSec.Value <= 10)
                {
                    var interval = TimeSpan.FromSeconds(rankingIntervalSec.Value);
                    while (true)
                    {
                        var remaining = expiraEn - DateTime.UtcNow;
                        if (remaining <= TimeSpan.Zero) break;
                        var chunk = remaining < interval ? remaining : interval;
                        try { await Task.Delay(chunk, ct); } catch (OperationCanceledException) { return; }
                        ct.ThrowIfCancellationRequested();
                        if (_store.TryGet(eventoId, out var sPause) && sPause.ContestPausado) return;
                        remaining = expiraEn - DateTime.UtcNow;
                        if (remaining > TimeSpan.Zero && chunk == interval)
                        {
                            await BroadcastRankingUpdatedAsync(eventoId, ct);
                        }
                        else if (remaining <= TimeSpan.Zero)
                        {
                            break;
                        }
                    }
                }
                else
                {
                    var delay = expiraEn - DateTime.UtcNow;
                    if (delay > TimeSpan.Zero)
                    {
                        try { await Task.Delay(delay, ct); } catch (OperationCanceledException) { return; }
                    }
                }

                ct.ThrowIfCancellationRequested();
                if (_store.TryGet(eventoId, out var s2) && s2.ContestPausado) return;

                await _notifier.BroadcastQuestionEnded(eventoId, new { evento_id = eventoId, pregunta_id = ep.PreguntaId, indice = idx }, ct);
                await BroadcastRankingUpdatedAsync(eventoId, ct);

                if (idx < preguntas.Count - 1)
                {
                    int transSec;
                    using (var scope = _scopeFactory.CreateScope())
                    {
                        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                        var ev = await db.Eventos.IgnoreQueryFilters().AsNoTracking().FirstAsync(e => e.Id == eventoId, ct);
                        transSec = ev.TiempoTransicionSec;
                    }
                    try { await Task.Delay(TimeSpan.FromSeconds(transSec), ct); } catch (OperationCanceledException) { return; }
                }
            }

            // Finalizado
            using (var scope = _scopeFactory.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var ev = await db.Eventos.IgnoreQueryFilters().FirstAsync(e => e.Id == eventoId, ct);
                ev.Estado = EstadoEvento.Finalizado;
                await db.SaveChangesAsync(ct);
            }

            IReadOnlyList<Core.DTOs.Ranking.RankingEntry> ranking = Array.Empty<Core.DTOs.Ranking.RankingEntry>();
            try
            {
                using var sc = _scopeFactory.CreateScope();
                var rs = sc.ServiceProvider.GetRequiredService<IRankingService>();
                ranking = await rs.GetRankingAsync(eventoId, ct);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "No se pudo obtener ranking final evento {EventoId}", eventoId);
            }
            await _notifier.BroadcastContestEnded(eventoId, new { evento_id = eventoId, ranking_final = ranking }, ct);
            _logger.LogInformation("Contest finalizado evento {EventoId}", eventoId);
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("Contest loop cancelado evento {EventoId}", eventoId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error en run contest loop evento {EventoId}", eventoId);
        }
    }

    private async Task RunLoopFromIndiceAsync(int eventoId, int startIdx, CancellationToken ct)
    {
        // Reusa RunContestLoopAsync con startIdx ya seteado en DB; solo necesita continuar desde allí sin re-hacer countdown
        await RunContestLoopAsync(eventoId, ct);
    }

    private async Task BroadcastQuestionStartedPersonalized(int eventoId, EventoPregunta ep, int indice, DateTime iniciaEn, DateTime expiraEn, int tiempoTotal, CancellationToken ct)
    {
        List<Participante> participantes;
        List<(string connId, int? participanteId)> connections;
        using (var sc = _scopeFactory.CreateScope())
        {
            var db = sc.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            participantes = await db.Participantes.IgnoreQueryFilters().Where(p => p.EventoId == eventoId).ToListAsync(ct);
        }

        if (_store.TryGet(eventoId, out var state))
            connections = state.Connections.Select(kv => (kv.Key, kv.Value.ParticipanteId)).ToList();
        else
            connections = new();

        if (connections.Count == 0)
        {
            var genericPayload = new
            {
                evento_id = eventoId,
                pregunta_id = ep.PreguntaId,
                indice,
                enunciado = ep.SnapshotEnunciado,
                opciones_barajadas = ep.SnapshotOpciones,
                tiempo_total_sec = tiempoTotal,
                inicia_en = iniciaEn,
                expira_en = expiraEn,
                imagen_url = (string?)null
            };
            await _notifier.BroadcastQuestionStarted(eventoId, genericPayload, ct);
            return;
        }

        var partDict = participantes.ToDictionary(p => p.Id);
        var tasks = new List<Task>();
        foreach (var (connId, partId) in connections)
        {
            IReadOnlyList<string> opciones = ep.SnapshotOpciones;
            if (partId.HasValue && partDict.ContainsKey(partId.Value))
            {
                var (barajadas, _) = OptionShuffler.Barajar(opciones, partId.Value, ep.PreguntaId, eventoId);
                var payload = new
                {
                    evento_id = eventoId,
                    pregunta_id = ep.PreguntaId,
                    indice,
                    enunciado = ep.SnapshotEnunciado,
                    opciones_barajadas = barajadas,
                    tiempo_total_sec = tiempoTotal,
                    inicia_en = iniciaEn,
                    expira_en = expiraEn,
                    imagen_url = (string?)null
                };
                tasks.Add(_notifier.SendToConnectionAsync(connId, "question_started", payload, ct));
            }
            else
            {
                var payload = new
                {
                    evento_id = eventoId,
                    pregunta_id = ep.PreguntaId,
                    indice,
                    enunciado = ep.SnapshotEnunciado,
                    opciones_barajadas = opciones,
                    tiempo_total_sec = tiempoTotal,
                    inicia_en = iniciaEn,
                    expira_en = expiraEn,
                    imagen_url = (string?)null
                };
                tasks.Add(_notifier.SendToConnectionAsync(connId, "question_started", payload, ct));
            }
        }
        await Task.WhenAll(tasks);
    }

    private async Task BroadcastRankingUpdatedAsync(int eventoId, CancellationToken ct)
    {
        try
        {
            IReadOnlyList<Core.DTOs.Ranking.RankingEntry> ranking;
            using (var sc = _scopeFactory.CreateScope())
            {
                var rs = sc.ServiceProvider.GetRequiredService<IRankingService>();
                ranking = await rs.GetRankingAsync(eventoId, ct);
            }

            var top10 = ranking.Take(10).ToList();

            // Si hay conexiones, enviar payload personalizado con tu_posicion/tu_puntaje por participante
            if (_store.TryGet(eventoId, out var state) && state.Connections.Count > 0)
            {
                var tasks = new List<Task>();
                foreach (var kv in state.Connections)
                {
                    var connId = kv.Key;
                    var partId = kv.Value.ParticipanteId;
                    var entry = partId.HasValue ? ranking.FirstOrDefault(r => r.ParticipanteId == partId.Value) : null;
                    var payload = new
                    {
                        evento_id = eventoId,
                        top10,
                        ranking = top10,
                        tu_posicion = entry?.Posicion,
                        tu_puntaje = entry?.PuntajeTotal
                    };
                    tasks.Add(_notifier.SendToConnectionAsync(connId, "ranking_updated", payload, ct));
                }
                await Task.WhenAll(tasks);
                _logger.LogInformation("Ranking broadcast personalizado evento {EventoId} top10 {Count}", eventoId, top10.Count);
                return;
            }

            var groupPayload = new
            {
                evento_id = eventoId,
                top10,
                ranking = top10
            };
            await _notifier.BroadcastRankingUpdated(eventoId, groupPayload, ct);
            _logger.LogInformation("Ranking broadcast grupal evento {EventoId} top10 {Count}", eventoId, top10.Count);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error broadcast ranking evento {EventoId}", eventoId);
        }
    }

    private int? GetRankingIntervalSec()
    {
        try
        {
            using var sc = _scopeFactory.CreateScope();
            var cfg = sc.ServiceProvider.GetService(typeof(IConfiguration)) as IConfiguration;
            if (cfg == null) return null;
            var val = cfg.GetValue<int?>("Contest:RankingIntervalSec");
            if (val.HasValue && val.Value > 0) return val.Value;
            val = cfg.GetValue<int?>("Contest__RankingIntervalSec");
            if (val.HasValue && val.Value > 0) return val.Value;
            // también intentar leer variable de entorno directa
            var env = Environment.GetEnvironmentVariable("Contest__RankingIntervalSec");
            if (int.TryParse(env, out var envVal) && envVal > 0) return envVal;
            return null;
        }
        catch
        {
            return null;
        }
    }

    private async Task<EventoPregunta?> GetEventoPreguntaByIndice(int eventoId, int indice, CancellationToken ct)
    {
        using var sc = _scopeFactory.CreateScope();
        var db = sc.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.EventoPreguntas.IgnoreQueryFilters()
            .Where(ep => ep.EventoId == eventoId)
            .OrderBy(ep => ep.Orden)
            .Skip(indice).FirstOrDefaultAsync(ct);
    }

    private async Task<List<EventoPregunta>> GetPreguntasOrdered(int eventoId, CancellationToken ct)
    {
        using var sc = _scopeFactory.CreateScope();
        var db = sc.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.EventoPreguntas.IgnoreQueryFilters()
            .Where(ep => ep.EventoId == eventoId)
            .OrderBy(ep => ep.Orden)
            .ToListAsync(ct);
    }

    private static bool IsUniqueViolation(DbUpdateException ex)
    {
        var msg = ex.InnerException?.Message ?? ex.Message;
        return msg.Contains("unique", StringComparison.OrdinalIgnoreCase) || msg.Contains("duplicate", StringComparison.OrdinalIgnoreCase) || msg.Contains("ux_respuesta", StringComparison.OrdinalIgnoreCase);
    }
}
