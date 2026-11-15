using LiveContest.Core.DTOs.Organizador;
using LiveContest.Core.Exceptions;
using LiveContest.Core.Interfaces;
using LiveContest.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using OrganizadorEntity = LiveContest.Core.Entities.Organizador;

namespace LiveContest.Infrastructure.Services;

public class OrganizadorService : IOrganizadorService
{
    private readonly ApplicationDbContext _db;

    public OrganizadorService(ApplicationDbContext db)
    {
        _db = db;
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

        // Ponteamos el filtro de tenant: este chequeo es de plataforma (todos los organizadores).
        if (await _db.Eventos.IgnoreQueryFilters().AnyAsync(v => v.OrganizadorId == id, ct))
        {
            throw new OrganizadorConEventosException(id);
        }

        _db.Organizadores.Remove(organizador);
        await _db.SaveChangesAsync(ct);
        return true;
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
