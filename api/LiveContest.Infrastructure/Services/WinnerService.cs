using System.Text.Json;
using LiveContest.Core.Entities;
using LiveContest.Core.Exceptions;
using LiveContest.Core.Interfaces;
using LiveContest.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LiveContest.Infrastructure.Services;

public class WinnerService : IWinnerService
{
    private readonly ApplicationDbContext _db;
    private readonly IRankingService _ranking;
    private readonly ILogger<WinnerService> _logger;

    public WinnerService(ApplicationDbContext db, IRankingService ranking, ILogger<WinnerService> logger)
    {
        _db = db;
        _ranking = ranking;
        _logger = logger;
    }

    public async Task<WinnerIdentificationResult> IdentificarGanadorAsync(int eventoId, CancellationToken ct = default)
    {
        var evento = await _db.Eventos.IgnoreQueryFilters().FirstOrDefaultAsync(e => e.Id == eventoId, ct);
        if (evento == null)
            throw new EventoNoEncontradoException(eventoId);

        if (evento.Estado != EstadoEvento.Finalizado)
            throw new ConcursoNoFinalizadoException(eventoId, evento.Estado);

        var ranking = await _ranking.GetRankingAsync(eventoId, ct);
        if (ranking.Count == 0)
            throw new GanadorNoEncontradoException(eventoId);

        var ganador = ranking[0];
        var empatados = ranking.Where(r => r.Posicion == ganador.Posicion).ToList();
        var empateCompartido = empatados.Count > 1;

        return new WinnerIdentificationResult(ganador, empatados, empateCompartido, ranking);
    }

    public async Task<ConfirmarGanadorResult> ConfirmarGanadorAsync(int eventoId, string? confirmadoPor, CancellationToken ct = default)
    {
        var evento = await _db.Eventos.IgnoreQueryFilters().FirstOrDefaultAsync(e => e.Id == eventoId, ct);
        if (evento == null)
            throw new EventoNoEncontradoException(eventoId);

        if (evento.Estado != EstadoEvento.Finalizado)
            throw new ConcursoNoFinalizadoException(eventoId, evento.Estado);

        // Idempotente: si ya confirmado, retornar existente
        if (evento.GanadorParticipanteId.HasValue)
        {
            var existente = await _db.PremioEntregas.IgnoreQueryFilters()
                .FirstOrDefaultAsync(p => p.EventoId == eventoId && p.Tipo == TipoPremio.Principal, ct);

            if (existente != null)
            {
                _logger.LogInformation("ConfirmarGanador idempotente evento {EventoId} ganador {GanadorId}", eventoId, evento.GanadorParticipanteId.Value);
                return new ConfirmarGanadorResult(
                    eventoId,
                    evento.GanadorParticipanteId.Value,
                    evento.GanadorConfirmadoAt ?? existente.CreatedAt,
                    evento.GanadorConfirmadoPor,
                    true,
                    existente.Id);
            }

            // Si hay ganador_confirmado pero no premio (datos legacy), continuar creando premio
            // Pero retornar el mismo ganador sin recalcular
            var ganadorIdLegacy = evento.GanadorParticipanteId.Value;
            var premioLegacy = await CrearPremioPrincipalAsync(evento, ganadorIdLegacy, confirmadoPor, ct);
            // Si evento ya tenia confirmado_at, no sobrescribir
            if (evento.GanadorConfirmadoAt == null)
            {
                evento.GanadorConfirmadoAt = DateTime.UtcNow;
                evento.GanadorConfirmadoPor = confirmadoPor;
            }
            try
            {
                await _db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex) when (IsUniqueViolation(ex))
            {
                // Carrera: otro proceso creo premio, recuperar
                var recuperado = await _db.PremioEntregas.IgnoreQueryFilters()
                    .FirstOrDefaultAsync(p => p.EventoId == eventoId && p.Tipo == TipoPremio.Principal, ct);
                if (recuperado != null)
                    return new ConfirmarGanadorResult(eventoId, ganadorIdLegacy, evento.GanadorConfirmadoAt ?? DateTime.UtcNow, confirmadoPor, true, recuperado.Id);
                throw;
            }

            return new ConfirmarGanadorResult(eventoId, ganadorIdLegacy, evento.GanadorConfirmadoAt ?? DateTime.UtcNow, evento.GanadorConfirmadoPor, false, premioLegacy.Id);
        }

        // Identificar ganador deterministico
        var identificacion = await IdentificarGanadorAsync(eventoId, ct);
        var ganadorPrincipal = identificacion.GanadorPrincipal;

        // Preparar snapshot favorito 1ra preferencia
        var favorito1 = await _db.Favoritos.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(f => f.EventoId == eventoId && f.ParticipanteId == ganadorPrincipal.ParticipanteId && f.Posicion == 1)
            .FirstOrDefaultAsync(ct);

        string? descripcionPremio = null;
        string? snapshotJson = favorito1?.ElementoSnapshot;

        if (!string.IsNullOrWhiteSpace(snapshotJson))
        {
            try
            {
                var doc = JsonDocument.Parse(snapshotJson);
                if (doc.RootElement.TryGetProperty("nombre", out var nombreEl))
                    descripcionPremio = nombreEl.GetString();
                else if (doc.RootElement.TryGetProperty("Nombre", out var nombreEl2))
                    descripcionPremio = nombreEl2.GetString();
            }
            catch { }
            if (string.IsNullOrWhiteSpace(descripcionPremio))
                descripcionPremio = snapshotJson.Length > 500 ? snapshotJson[..500] : snapshotJson;
        }

        if (string.IsNullOrWhiteSpace(descripcionPremio))
        {
            // fallback a Premio del evento o nombre del ganador
            descripcionPremio = !string.IsNullOrWhiteSpace(evento.Premio) ? evento.Premio : ganadorPrincipal.Nombre ?? $"Premio ganador {ganadorPrincipal.ParticipanteId}";
        }

        // Verificar si premio ya existe (carrera)
        var existenteCheck = await _db.PremioEntregas.IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.EventoId == eventoId && p.Tipo == TipoPremio.Principal, ct);
        if (existenteCheck != null)
        {
            // Otro proceso ya confirmo mientras identificabamos
            evento.GanadorParticipanteId = existenteCheck.ParticipanteId;
            // Si no estaba seteado, setear
            if (evento.GanadorConfirmadoAt == null)
            {
                evento.GanadorConfirmadoAt = existenteCheck.CreatedAt;
                evento.GanadorConfirmadoPor = confirmadoPor;
                await _db.SaveChangesAsync(ct);
            }
            return new ConfirmarGanadorResult(eventoId, existenteCheck.ParticipanteId, existenteCheck.CreatedAt, evento.GanadorConfirmadoPor, true, existenteCheck.Id);
        }

        var now = DateTime.UtcNow;
        evento.GanadorParticipanteId = ganadorPrincipal.ParticipanteId;
        evento.GanadorConfirmadoAt = now;
        evento.GanadorConfirmadoPor = confirmadoPor;
        evento.UpdatedAt = now;

        var premio = new PremioEntrega
        {
            EventoId = eventoId,
            ParticipanteId = ganadorPrincipal.ParticipanteId,
            OrganizadorId = evento.OrganizadorId,
            Tipo = TipoPremio.Principal,
            Estado = EstadoPremio.Pendiente,
            DescripcionPremio = descripcionPremio,
            FavoritoSnapshotJson = snapshotJson,
            Notas = identificacion.EmpateCompartido ? $"empate_compartido con {identificacion.Empatados.Count} participantes posicion 1" : null,
            CreatedAt = now,
            UpdatedAt = now
        };

        _db.PremioEntregas.Add(premio);

        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            // Idempotencia por unique constraint
            var recuperado2 = await _db.PremioEntregas.IgnoreQueryFilters()
                .FirstOrDefaultAsync(p => p.EventoId == eventoId && p.Tipo == TipoPremio.Principal, ct);
            if (recuperado2 != null)
            {
                _logger.LogWarning(ex, "ConfirmarGanador colision unique evento {EventoId}, retornando existente", eventoId);
                return new ConfirmarGanadorResult(eventoId, recuperado2.ParticipanteId, recuperado2.CreatedAt, evento.GanadorConfirmadoPor, true, recuperado2.Id);
            }
            throw;
        }

        _logger.LogInformation("Ganador confirmado evento {EventoId} participante {ParticipanteId} por {Por}", eventoId, ganadorPrincipal.ParticipanteId, confirmadoPor);

        return new ConfirmarGanadorResult(eventoId, ganadorPrincipal.ParticipanteId, now, confirmadoPor, false, premio.Id);
    }

    private async Task<PremioEntrega> CrearPremioPrincipalAsync(Evento evento, int ganadorId, string? confirmadoPor, CancellationToken ct)
    {
        var favorito1 = await _db.Favoritos.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(f => f.EventoId == evento.Id && f.ParticipanteId == ganadorId && f.Posicion == 1)
            .FirstOrDefaultAsync(ct);

        string? snapshotJson = favorito1?.ElementoSnapshot;
        string? descripcion = null;
        if (!string.IsNullOrWhiteSpace(snapshotJson))
        {
            try
            {
                var doc = JsonDocument.Parse(snapshotJson);
                if (doc.RootElement.TryGetProperty("nombre", out var n)) descripcion = n.GetString();
                else if (doc.RootElement.TryGetProperty("Nombre", out var n2)) descripcion = n2.GetString();
            }
            catch { }
            if (string.IsNullOrWhiteSpace(descripcion)) descripcion = snapshotJson.Length > 500 ? snapshotJson[..500] : snapshotJson;
        }
        if (string.IsNullOrWhiteSpace(descripcion))
            descripcion = !string.IsNullOrWhiteSpace(evento.Premio) ? evento.Premio : $"Premio ganador {ganadorId}";

        var now = DateTime.UtcNow;
        var premio = new PremioEntrega
        {
            EventoId = evento.Id,
            ParticipanteId = ganadorId,
            OrganizadorId = evento.OrganizadorId,
            Tipo = TipoPremio.Principal,
            Estado = EstadoPremio.Pendiente,
            DescripcionPremio = descripcion,
            FavoritoSnapshotJson = snapshotJson,
            CreatedAt = now,
            UpdatedAt = now
        };
        _db.PremioEntregas.Add(premio);
        return premio;
    }

    private static bool IsUniqueViolation(DbUpdateException ex)
    {
        var msg = ex.InnerException?.Message ?? ex.Message;
        return msg.Contains("unique", StringComparison.OrdinalIgnoreCase)
            || msg.Contains("duplicate", StringComparison.OrdinalIgnoreCase)
            || msg.Contains("ux_premio", StringComparison.OrdinalIgnoreCase);
    }
}
