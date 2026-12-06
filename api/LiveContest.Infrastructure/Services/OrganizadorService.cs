using LiveContest.Core.DTOs.Organizador;
using LiveContest.Core.Exceptions;
using LiveContest.Core.Interfaces;
using LiveContest.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using OrganizadorEntity = LiveContest.Core.Entities.Organizador;

namespace LiveContest.Infrastructure.Services;

public class OrganizadorService : IOrganizadorService
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<IdentityUser> _userManager;

    public OrganizadorService(ApplicationDbContext db, UserManager<IdentityUser> userManager)
    {
        _db = db;
        _userManager = userManager;
    }

    public async Task<OrganizadorResponse> CrearAsync(CrearOrganizadorRequest request, CancellationToken ct = default)
    {
        var slug = request.Slug.Trim();
        if (await _db.Organizadores.AnyAsync(o => o.Slug == slug, ct))
        {
            throw new SlugDuplicadoException(slug);
        }

        var now = DateTime.UtcNow;
        var organizador = new OrganizadorEntity
        {
            Nombre = request.Nombre.Trim(),
            Slug = slug,
            ContactoEmail = request.ContactoEmail.Trim(),
            ContactoTelefono = request.ContactoTelefono,
            DatosFiscales = request.DatosFiscales,
            ConfigVisual = request.ConfigVisual,
            CreatedAt = now,
            UpdatedAt = now
        };

        _db.Organizadores.Add(organizador);
        await _db.SaveChangesAsync(ct);
        return Map(organizador);
    }

    public async Task<OrganizadorResponse?> ObtenerPorIdAsync(int id, CancellationToken ct = default)
    {
        var organizador = await _db.Organizadores
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == id, ct);
        return organizador is null ? null : Map(organizador);
    }

    public async Task<OrganizadorListResponse> ListarAsync(
        string? buscar, int page, int pageSize, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.Organizadores.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(buscar))
        {
            var term = buscar.Trim().ToLower();
            query = query.Where(o => o.Nombre.ToLower().Contains(term) || o.Slug.Contains(term));
        }

        var total = await query.CountAsync(ct);
        var entities = await query
            .OrderBy(o => o.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new OrganizadorListResponse(entities.Select(Map).ToList(), total, page, pageSize);
    }

    public async Task<OrganizadorResponse?> ActualizarAsync(
        int id, ActualizarOrganizadorRequest request, CancellationToken ct = default)
    {
        var organizador = await _db.Organizadores.FirstOrDefaultAsync(o => o.Id == id, ct);
        if (organizador is null)
        {
            return null;
        }

        var slug = request.Slug.Trim();
        if (await _db.Organizadores.AnyAsync(o => o.Slug == slug && o.Id != id, ct))
        {
            throw new SlugDuplicadoException(slug);
        }

        organizador.Nombre = request.Nombre.Trim();
        organizador.Slug = slug;
        organizador.ContactoEmail = request.ContactoEmail.Trim();
        organizador.ContactoTelefono = request.ContactoTelefono;
        organizador.DatosFiscales = request.DatosFiscales;
        organizador.ConfigVisual = request.ConfigVisual;
        organizador.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);
        return Map(organizador);
    }

    public async Task<bool> EliminarAsync(int id, CancellationToken ct = default)
    {
        var organizador = await _db.Organizadores.FirstOrDefaultAsync(o => o.Id == id, ct);
        if (organizador is null)
        {
            return false;
        }

        // H4: Este IgnoreQueryFilters es necesario: Eventos tiene query filter por tenant (OrganizadorId == CurrentOrganizadorId).
        // PlatformAdmin no tiene claim organizador_id (null) por lo que sin IgnoreQueryFilters nunca veria eventos ajenos y el chequeo fallaria.
        // Documento como uso permitido para validacion de integridad antes de borrar.
        if (await _db.Eventos.IgnoreQueryFilters().AnyAsync(v => v.OrganizadorId == id, ct))
        {
            throw new OrganizadorConEventosException(id);
        }

        await using var transaction = _db.Database.IsRelational()
            ? await _db.Database.BeginTransactionAsync(ct)
            : null;

        try
        {
            if (!string.IsNullOrEmpty(organizador.UserId))
            {
                var user = await _userManager.FindByIdAsync(organizador.UserId);
                if (user is not null)
                {
                    var result = await _userManager.DeleteAsync(user);
                    if (!result.Succeeded)
                    {
                        var errores = string.Join("; ", result.Errors.Select(e => e.Description));
                        throw new InvalidOperationException($"No se pudo eliminar la cuenta de Identity para organizador {id}: {errores}");
                    }
                }
            }

            _db.Organizadores.Remove(organizador);
            await _db.SaveChangesAsync(ct);

            if (transaction is not null)
            {
                await transaction.CommitAsync(ct);
            }
        }
        catch
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(ct);
            }

            throw;
        }

        return true;
    }

    public async Task<OrganizadorResponse?> CambiarActivoAsync(int id, bool activo, CancellationToken ct = default)
    {
        // H4/H6: Allowed IgnoreQueryFilters — PlatformAdmin necesita localizar al organizador
        // sin importar el tenant (Organizador no tiene filter hoy pero se usa por consistencia y futuro-proof).
        // OnTokenValidated es el otro uso permitido documentado.
        var organizador = await _db.Organizadores.IgnoreQueryFilters().FirstOrDefaultAsync(o => o.Id == id, ct);
        if (organizador is null)
        {
            return null;
        }

        organizador.Activo = activo;
        organizador.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return Map(organizador);
    }

    private static OrganizadorResponse Map(OrganizadorEntity o) => new(
        o.Id,
        o.Nombre,
        o.Slug,
        o.ContactoEmail,
        o.ContactoTelefono,
        o.DatosFiscales,
        o.ConfigVisual,
        o.CreatedAt,
        o.UpdatedAt);
}
