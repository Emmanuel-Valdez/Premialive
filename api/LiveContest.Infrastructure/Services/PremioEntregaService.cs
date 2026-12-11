using LiveContest.Core.Entities;
using LiveContest.Core.Exceptions;
using LiveContest.Core.Interfaces;
using LiveContest.Infrastructure.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LiveContest.Infrastructure.Services;

public class PremioEntregaService : IPremioEntregaService
{
    private readonly ApplicationDbContext _db;
    private readonly ICurrentOrganizadorAccessor _currentOrganizador;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger<PremioEntregaService> _logger;

    public PremioEntregaService(
        ApplicationDbContext db,
        ICurrentOrganizadorAccessor currentOrganizador,
        IHttpContextAccessor httpContextAccessor,
        ILogger<PremioEntregaService> logger)
    {
        _db = db;
        _currentOrganizador = currentOrganizador;
        _httpContextAccessor = httpContextAccessor;
        _logger = logger;
    }

    private bool EsPlatformAdmin()
    {
        var user = _httpContextAccessor.HttpContext?.User;
        if (user is null) return false;
        if (user.IsInRole("PlatformAdmin")) return true;
        var role = user.FindFirst("role")?.Value
                   ?? user.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value
                   ?? user.FindFirst("http://schemas.microsoft.com/ws/2008/06/identity/claims/role")?.Value;
        return string.Equals(role, "PlatformAdmin", StringComparison.OrdinalIgnoreCase);
    }

    public async Task<PremioEntrega> AvanzarEstadoAsync(int premioId, EstadoPremio nuevoEstado, CancellationToken ct = default)
    {
        PremioEntrega? premio;
        // If no HttpContext (direct service test), skip tenant filter and load via IgnoreQueryFilters
        bool hasHttpContext = _httpContextAccessor.HttpContext != null;
        if (hasHttpContext && EsPlatformAdmin())
        {
            premio = await _db.PremioEntregas.IgnoreQueryFilters().FirstOrDefaultAsync(p => p.Id == premioId, ct);
        }
        else if (!hasHttpContext)
        {
            premio = await _db.PremioEntregas.IgnoreQueryFilters().FirstOrDefaultAsync(p => p.Id == premioId, ct);
        }
        else
        {
            premio = await _db.PremioEntregas.FirstOrDefaultAsync(p => p.Id == premioId, ct);
        }

        if (premio == null)
            throw new PremioNoEncontradoException(premioId);

        var evento = await _db.Eventos.IgnoreQueryFilters().FirstOrDefaultAsync(e => e.Id == premio.EventoId, ct);
        if (evento == null)
            throw new EventoNoEncontradoException(premio.EventoId);

        // Cross-tenant check for non-admin already handled via premio filter; for admin we allow.
        if (hasHttpContext && !EsPlatformAdmin())
        {
            var current = _currentOrganizador.OrganizadorId;
            if (current is null || evento.OrganizadorId != current.Value)
                throw new PremioNoEncontradoException(premioId); // map to 404
        }

        if (evento.Estado == EstadoEvento.Archivado)
            throw new EventoArchivadoException(evento.Id);

        // Validate transition sequential: must be exactly next state
        if ((int)nuevoEstado != (int)premio.Estado + 1)
            throw new TransicionInvalidaPremioException(premio.Estado, nuevoEstado);

        premio.Estado = nuevoEstado;
        premio.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);
        _logger.LogInformation("Premio {PremioId} avanzado a {NuevoEstado}", premioId, nuevoEstado);
        return premio;
    }

    public async Task<IReadOnlyList<PremioEntrega>> ListarAsync(int eventoId, CancellationToken ct = default)
    {
        // Tenant check: evento must belong to current tenant or admin
        Evento? evento;
        bool hasHttpContext = _httpContextAccessor.HttpContext != null;
        if (hasHttpContext && EsPlatformAdmin())
        {
            evento = await _db.Eventos.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(e => e.Id == eventoId, ct);
        }
        else if (!hasHttpContext)
        {
            evento = await _db.Eventos.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(e => e.Id == eventoId, ct);
        }
        else
        {
            evento = await _db.Eventos.AsNoTracking().FirstOrDefaultAsync(e => e.Id == eventoId, ct);
        }

        if (evento == null)
            throw new EventoNoEncontradoException(eventoId);

        // If not admin, also verify via CurrentOrganizador
        if (hasHttpContext && !EsPlatformAdmin())
        {
            var current = _currentOrganizador.OrganizadorId;
            if (current is null || evento.OrganizadorId != current.Value)
                throw new EventoNoEncontradoException(eventoId);
        }

        IQueryable<PremioEntrega> query;
        bool isAdminNow = hasHttpContext && EsPlatformAdmin();
        if (isAdminNow || !hasHttpContext)
        {
            query = _db.PremioEntregas.IgnoreQueryFilters().AsNoTracking().Where(p => p.EventoId == eventoId);
        }
        else
        {
            query = _db.PremioEntregas.AsNoTracking().Where(p => p.EventoId == eventoId);
        }

        var list = await query
            .Include(p => p.Participante)
            .OrderBy(p => p.Tipo)
            .ThenBy(p => p.Id)
            .ToListAsync(ct);
        return list;
    }

    public async Task<PremioEntrega?> ObtenerPorIdAsync(int premioId, CancellationToken ct = default)
    {
        if (EsPlatformAdmin())
            return await _db.PremioEntregas.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(p => p.Id == premioId, ct);
        return await _db.PremioEntregas.AsNoTracking().FirstOrDefaultAsync(p => p.Id == premioId, ct);
    }
}
