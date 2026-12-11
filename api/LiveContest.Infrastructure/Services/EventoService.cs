using LiveContest.Core.DTOs.Evento;
using LiveContest.Core.Entities;
using LiveContest.Core.Exceptions;
using LiveContest.Core.Interfaces;
using LiveContest.Infrastructure.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using EventoEntity = LiveContest.Core.Entities.Evento;

namespace LiveContest.Infrastructure.Services;

public class EventoService : IEventoService
{
    private readonly ApplicationDbContext _db;
    private readonly ICurrentOrganizadorAccessor _currentOrganizador;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public EventoService(ApplicationDbContext db, ICurrentOrganizadorAccessor currentOrganizador, IHttpContextAccessor httpContextAccessor)
    {
        _db = db;
        _currentOrganizador = currentOrganizador;
        _httpContextAccessor = httpContextAccessor;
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

    public async Task<EventoResponse> CrearAsync(CrearEventoRequest request, CancellationToken ct = default)
    {
        if (_currentOrganizador.OrganizadorId is int actual && actual != request.OrganizadorId)
        {
            throw new OrganizadorNoEncontradoException(request.OrganizadorId);
        }

        if (!await _db.Organizadores.AnyAsync(o => o.Id == request.OrganizadorId, ct))
        {
            throw new OrganizadorNoEncontradoException(request.OrganizadorId);
        }

        var slug = request.Slug.Trim();
        // H4: IgnoreQueryFilters necesario para chequeo de slug unico por organizador.
        // El query filter es por CurrentOrganizadorId; sin IgnoreQueryFilters, PlatformAdmin (claim null) no veria duplicados.
        // Se filtra explicitamente por OrganizadorId por lo que no hay fuga de tenant.
        if (await _db.Eventos.IgnoreQueryFilters()
                .AnyAsync(e => e.OrganizadorId == request.OrganizadorId && e.Slug == slug, ct))
        {
            throw new SlugEventoDuplicadoException(slug);
        }

        var now = DateTime.UtcNow;
        var evento = new EventoEntity
        {
            OrganizadorId = request.OrganizadorId,
            Nombre = request.Nombre.Trim(),
            Slug = slug,
            Estado = EstadoEvento.Borrador,
            ConfigVisual = request.ConfigVisual,
            FechaHora = request.FechaHora,
            DuracionSegundos = request.DuracionSegundos,
            CantidadPreguntas = request.CantidadPreguntas,
            Reglas = request.Reglas,
            Premio = request.Premio,
            PremioConsuelo = request.PremioConsuelo,
            ConsueloHabilitado = request.ConsueloHabilitado,
            ConsueloMinRespuestas = request.ConsueloMinRespuestas,
            CatalogoHabilitado = request.CatalogoHabilitado ?? false,
            CreatedAt = now,
            UpdatedAt = now
        };

        _db.Eventos.Add(evento);
        await _db.SaveChangesAsync(ct);
        return Map(evento);
    }

    public async Task<EventoResponse?> ObtenerPorIdAsync(int id, CancellationToken ct = default)
    {
        var evento = await _db.Eventos
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == id, ct);
        return evento is null ? null : Map(evento);
    }

    public async Task<EventoListResponse> ListarAsync(
        int? organizadorId, EstadoEvento? estado, string? buscar, int page, int pageSize,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.Eventos.AsNoTracking();

        if (organizadorId is int organizador)
        {
            query = query.Where(e => e.OrganizadorId == organizador);
        }

        if (estado is EstadoEvento estadoFiltro)
        {
            query = query.Where(e => e.Estado == estadoFiltro);
        }

        if (!string.IsNullOrWhiteSpace(buscar))
        {
            var term = buscar.Trim().ToLower();
            query = query.Where(e => e.Nombre.ToLower().Contains(term));
        }

        var total = await query.CountAsync(ct);
        var entities = await query
            .OrderBy(e => e.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new EventoListResponse(entities.Select(Map).ToList(), total, page, pageSize);
    }

    public async Task<EventoResponse?> ActualizarAsync(
        int id, ActualizarEventoRequest request, CancellationToken ct = default)
    {
        var evento = await _db.Eventos.FirstOrDefaultAsync(e => e.Id == id, ct);
        if (evento is null)
        {
            return null;
        }

        // validacion especifica de catalogo_habilitado: solo en borrador/programado
        if (request.CatalogoHabilitado.HasValue && request.CatalogoHabilitado.Value != evento.CatalogoHabilitado)
        {
            if (evento.Estado is not (EstadoEvento.Borrador or EstadoEvento.Programado))
                throw new EventoNoDisponibleException(evento.Id, evento.Estado);
        }

        if (evento.Estado is not (EstadoEvento.Borrador or EstadoEvento.Programado))
        {
            throw new EventoNoEditableException(evento.Estado);
        }

        var slug = request.Slug.Trim();
        // H4: mismo caso que en Crear — chequeo de unicidad debe ignorar el tenant filter y filtrar explicitamente por OrganizadorId.
        if (await _db.Eventos.IgnoreQueryFilters()
                .AnyAsync(e => e.OrganizadorId == evento.OrganizadorId && e.Slug == slug && e.Id != id, ct))
        {
            throw new SlugEventoDuplicadoException(slug);
        }

        evento.Nombre = request.Nombre.Trim();
        evento.Slug = slug;
        evento.FechaHora = request.FechaHora;
        evento.DuracionSegundos = request.DuracionSegundos;
        evento.CantidadPreguntas = request.CantidadPreguntas;
        evento.ConfigVisual = request.ConfigVisual;
        evento.Reglas = request.Reglas;
        evento.Premio = request.Premio;
        evento.PremioConsuelo = request.PremioConsuelo;
        evento.ConsueloHabilitado = request.ConsueloHabilitado;
        evento.ConsueloMinRespuestas = request.ConsueloMinRespuestas;
        if (request.CatalogoHabilitado.HasValue)
            evento.CatalogoHabilitado = request.CatalogoHabilitado.Value;
        evento.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);
        return Map(evento);
    }

    public async Task<bool> EliminarAsync(int id, CancellationToken ct = default)
    {
        var evento = await _db.Eventos.FirstOrDefaultAsync(e => e.Id == id, ct);
        if (evento is null)
        {
            return false;
        }

        if (evento.Estado is not (EstadoEvento.Borrador or EstadoEvento.Cancelado))
        {
            throw new EventoNoEliminableException(evento.Estado);
        }

        _db.Eventos.Remove(evento);
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<EventoResponse?> CambiarEstadoAsync(
        int id, CambiarEstadoRequest request, CancellationToken ct = default)
    {
        EventoEntity? evento;
        bool hasCtx = _httpContextAccessor.HttpContext != null;
        if (!hasCtx || EsPlatformAdmin())
        {
            evento = await _db.Eventos.IgnoreQueryFilters().FirstOrDefaultAsync(e => e.Id == id, ct);
        }
        else
        {
            evento = await _db.Eventos.FirstOrDefaultAsync(e => e.Id == id, ct);
        }

        if (evento is null)
        {
            return null;
        }

        var nuevoEstado = request.Estado!.Value;

        // Reglas especiales para archivado: exigir premios
        if (nuevoEstado == EstadoEvento.Archivado)
        {
            if (evento.Estado != EstadoEvento.Finalizado)
                throw new TransicionInvalidaException(evento.Estado, nuevoEstado);

            if (!evento.GanadorParticipanteId.HasValue)
                throw new PremiosNoConfirmadosException(evento.Id);

            if (evento.ConsueloHabilitado)
            {
                bool sorteado = evento.ConsueloGanadorId.HasValue && evento.ConsueloSorteadoAt.HasValue;
                bool descartado = evento.ConsueloDescartadoAt.HasValue;
                if (!sorteado && !descartado)
                    throw new ConsueloPendienteException(evento.Id);
            }

            // Si pasa validación, transición válida
        }
        else
        {
            if (!EsTransicionValida(evento, nuevoEstado))
            {
                throw new TransicionInvalidaException(evento.Estado, nuevoEstado);
            }
        }

        evento.Estado = nuevoEstado;
        if (nuevoEstado is EstadoEvento.EnPreparacion or EstadoEvento.EnVivo)
        {
            evento.PreguntasCongeladas = true;
        }
        else if (nuevoEstado is EstadoEvento.Borrador or EstadoEvento.Programado)
        {
            evento.PreguntasCongeladas = false;
        }

        evento.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);
        return Map(evento);
    }

    private static bool EsTransicionValida(EventoEntity evento, EstadoEvento nuevoEstado)
    {
        return (evento.Estado, nuevoEstado) switch
        {
            (EstadoEvento.Borrador, EstadoEvento.Programado)
                => !string.IsNullOrWhiteSpace(evento.Nombre) && evento.FechaHora != default,
            (EstadoEvento.Programado, EstadoEvento.Borrador) => true,
            (EstadoEvento.Programado, EstadoEvento.EnPreparacion)
                => evento.FechaHora - DateTime.UtcNow < TimeSpan.FromMinutes(30),
            (EstadoEvento.Programado, EstadoEvento.Cancelado) => true,
            (EstadoEvento.EnPreparacion, EstadoEvento.EnVivo) => true,
            (EstadoEvento.EnPreparacion, EstadoEvento.Cancelado) => true,
            (EstadoEvento.EnVivo, EstadoEvento.Finalizado) => true,
            (EstadoEvento.EnVivo, EstadoEvento.Cancelado) => true,
            (EstadoEvento.Finalizado, EstadoEvento.Archivado) => true,
            _ => false
        };
    }

    private static EventoResponse Map(EventoEntity e) => new(
        e.Id,
        e.OrganizadorId,
        e.Nombre,
        e.Slug,
        e.Estado,
        e.ConfigVisual,
        e.FechaHora,
        e.DuracionSegundos,
        e.CantidadPreguntas,
        e.Reglas,
        e.Premio,
        e.PremioConsuelo,
        e.ConsueloHabilitado,
        e.ConsueloMinRespuestas,
        e.CreatedAt,
        e.UpdatedAt,
        e.PreguntasCongeladas,
        e.CatalogoHabilitado,
        e.CountdownStartedAt,
        e.ContestStartedAt,
        e.PreguntaActualIndice,
        e.PreguntaActualIniciaEn,
        e.PreguntaActualExpiraEn,
        e.ContestPausado,
        e.TiempoPorPreguntaSec,
        e.TiempoTransicionSec,
        e.GanadorParticipanteId,
        e.GanadorConfirmadoAt,
        e.GanadorConfirmadoPor,
        e.ConsueloGanadorId,
        e.ConsueloSorteadoAt,
        e.ConsueloSorteoSeed,
        e.ConsueloSnapshotJson,
        e.ConsueloDescartadoAt);
}
