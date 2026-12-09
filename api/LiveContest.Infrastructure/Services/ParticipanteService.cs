using System.Security.Cryptography;
using LiveContest.Core.DTOs.Participante;
using LiveContest.Core.Entities;
using LiveContest.Core.Exceptions;
using LiveContest.Core.Interfaces;
using LiveContest.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace LiveContest.Infrastructure.Services;

public class ParticipanteService : IParticipanteService
{
    private readonly ApplicationDbContext _db;

    public ParticipanteService(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<ParticipanteResponse> RegistroAsync(int eventoId, RegistroParticipanteRequest request, string? ipOrigen, string? userAgent, CancellationToken ct = default)
    {
        // Validar evento existe (no tenant filter para registro publico)
        var evento = await _db.Eventos.IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == eventoId, ct);

        if (evento is null)
        {
            throw new EventoNoEncontradoException(eventoId);
        }

        if (evento.Estado is not (EstadoEvento.Borrador or EstadoEvento.Programado or EstadoEvento.EnPreparacion))
        {
            throw new EventoNoDisponibleParaRegistroException(eventoId, evento.Estado);
        }

        // 3.2 bloqueo server-authoritative: entrada cerrada tras countdown_started
        if (evento.CountdownStartedAt != null || evento.Estado is EstadoEvento.EnVivo or EstadoEvento.Finalizado or EstadoEvento.Archivado)
        {
            throw new ContestStartedException(eventoId);
        }

        var emailNormalizado = request.Email.Trim().ToLowerInvariant();
        var nombreNormalizado = request.Nombre.Trim();

        // Anti-duplicacion: verificar si ya existe (IgnoreQueryFilters porque CurrentOrganizadorId es null en request publico)
        var duplicado = await _db.Participantes.IgnoreQueryFilters()
            .AsNoTracking()
            .AnyAsync(p => p.EventoId == eventoId && p.Email.ToLower() == emailNormalizado, ct);

        if (duplicado)
        {
            throw new ParticipanteEmailDuplicadoException(eventoId, emailNormalizado);
        }

        // Generar CodigoAcceso unico
        string codigoAcceso = await GenerarCodigoUnicoAsync(ct);

        var now = DateTime.UtcNow;

        var participante = new Participante
        {
            EventoId = eventoId,
            OrganizadorId = evento.OrganizadorId,
            Nombre = nombreNormalizado,
            Email = emailNormalizado,
            Telefono = request.Telefono?.Trim(),
            AceptoByC = request.BasesAceptadas,
            BasesVersion = request.BasesVersion?.Trim(),
            ConsentimientoComercial = request.ConsentimientoComercial,
            ConsentimientoVersion = request.ConsentimientoVersion?.Trim(),
            ConsentimientoFecha = request.ConsentimientoComercial ? now : null,
            CodigoAcceso = codigoAcceso,
            CreatedAt = now,
            IpOrigen = ipOrigen,
            UserAgent = userAgent
        };

        _db.Participantes.Add(participante);

        // Manejar colision de codigo por indice unico (retry)
        const int maxIntentos = 5;
        for (int intento = 0; intento < maxIntentos; intento++)
        {
            try
            {
                await _db.SaveChangesAsync(ct);
                break;
            }
            catch (DbUpdateException ex) when (EsViolacionUnica(ex, "CodigoAcceso") && intento < maxIntentos - 1)
            {
                // Colision de codigo, generar nuevo y reintentar
                participante.CodigoAcceso = await GenerarCodigoUnicoAsync(ct);
            }
            catch (DbUpdateException ex) when (EsViolacionUnica(ex, "Email") || EsViolacionUnica(ex, "IX_Participantes_EventoId_Email"))
            {
                // Colision por duplicado email+evento detectada a nivel DB (race condition)
                throw new ParticipanteEmailDuplicadoException(eventoId, emailNormalizado);
            }
        }

        return Map(participante);
    }

    public async Task<ParticipanteResponse?> ObtenerPorCodigoAsync(string codigo, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(codigo))
        {
            return null;
        }

        var participante = await _db.Participantes.IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.CodigoAcceso == codigo, ct);

        return participante is null ? null : Map(participante);
    }

    public async Task<ParticipanteResponse?> ActualizarAsync(string codigo, ActualizarParticipanteRequest request, string? ipOrigen, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(codigo))
        {
            return null;
        }

        var participante = await _db.Participantes.IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.CodigoAcceso == codigo, ct);

        if (participante is null)
        {
            return null;
        }

        // Email inmutable: no se actualiza, se ignora.

        participante.Nombre = request.Nombre.Trim();
        participante.Telefono = request.Telefono?.Trim();

        // Actualizar consentimiento comercial
        var now = DateTime.UtcNow;
        participante.ConsentimientoComercial = request.ConsentimientoComercial;
        participante.ConsentimientoVersion = request.ConsentimientoVersion?.Trim();
        participante.ConsentimientoFecha = now;
        participante.IpOrigen = ipOrigen ?? participante.IpOrigen;

        // UserAgent no se actualiza en este metodo (se puede extender)

        await _db.SaveChangesAsync(ct);

        return Map(participante);
    }

    public async Task<ParticipanteListResponse> ListarPorEventoAsync(int eventoId, string? buscar, bool? consentimientoComercial, int page, int pageSize, int? organizadorIdClaim, bool esPlatformAdmin, CancellationToken ct = default)
    {
        // Validar evento existe y ownership
        var evento = await _db.Eventos.IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == eventoId, ct);

        if (evento is null)
        {
            throw new EventoNoEncontradoException(eventoId);
        }

        if (!esPlatformAdmin)
        {
            if (organizadorIdClaim is null || evento.OrganizadorId != organizadorIdClaim.Value)
            {
                throw new EventoNoEncontradoException(eventoId);
            }
        }

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        // Consulta base: IgnoreQueryFilters para asegurar que filtramos explicitamente por evento
        // y no dependemos del query filter (que para admin es null y retornaria nada)
        var query = _db.Participantes.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(p => p.EventoId == eventoId);

        // Si no es PlatformAdmin, filtrar adicionalmente por organizador para defensa en profundidad
        if (!esPlatformAdmin)
        {
            query = query.Where(p => p.OrganizadorId == evento.OrganizadorId);
        }

        if (!string.IsNullOrWhiteSpace(buscar))
        {
            var term = buscar.Trim().ToLower();
            query = query.Where(p => p.Nombre.ToLower().Contains(term) || p.Email.ToLower().Contains(term));
        }

        if (consentimientoComercial.HasValue)
        {
            query = query.Where(p => p.ConsentimientoComercial == consentimientoComercial.Value);
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderBy(p => p.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(p => new ParticipanteListItemResponse(
                p.Id,
                p.EventoId,
                p.Nombre,
                p.Email,
                p.Telefono,
                p.AceptoByC,
                p.BasesVersion,
                p.ConsentimientoComercial,
                p.ConsentimientoVersion,
                p.ConsentimientoFecha,
                p.CreatedAt))
            .ToListAsync(ct);

        return new ParticipanteListResponse(items, total, page, pageSize);
    }

    private async Task<string> GenerarCodigoUnicoAsync(CancellationToken ct)
    {
        // Generar codigo base64url de 24 bytes = 32 chars (192 bits)
        // Reintentar si colisiona por indice unico
        for (int i = 0; i < 5; i++)
        {
            var bytes = RandomNumberGenerator.GetBytes(24);
            var codigo = Convert.ToBase64String(bytes).Replace("+", "-").Replace("/", "_").TrimEnd('=');
            // Verificar no exista
            var existe = await _db.Participantes.IgnoreQueryFilters()
                .AsNoTracking()
                .AnyAsync(p => p.CodigoAcceso == codigo, ct);
            if (!existe)
            {
                return codigo;
            }
        }

        // Fallback GUID
        return Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N")[..8];
    }

    private static bool EsViolacionUnica(DbUpdateException ex, string clave)
    {
        var msg = ex.InnerException?.Message ?? ex.Message;
        return msg.Contains(clave, StringComparison.OrdinalIgnoreCase)
               || msg.Contains("unique", StringComparison.OrdinalIgnoreCase)
               || msg.Contains("duplicate", StringComparison.OrdinalIgnoreCase);
    }

    private static ParticipanteResponse Map(Participante p) => new(
        p.Id,
        p.EventoId,
        p.Nombre,
        p.Email,
        p.Telefono,
        p.AceptoByC,
        p.BasesVersion,
        p.ConsentimientoComercial,
        p.ConsentimientoVersion,
        p.ConsentimientoFecha,
        p.CodigoAcceso,
        p.CreatedAt);
}
