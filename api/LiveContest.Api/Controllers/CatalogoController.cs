using System.Text;
using LiveContest.Api.Auth;
using LiveContest.Core.Entities;
using LiveContest.Core.Exceptions;
using LiveContest.Core.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using LiveContest.Infrastructure.Data;

namespace LiveContest.Api.Controllers;

[ApiController]
[Route("api")]
public class CatalogoController : ControllerBase
{
    private readonly ApplicationDbContext _db;
    private readonly IMetricaCatalogoService _metricaService;
    private readonly IImageStorageService _storage;

    public CatalogoController(ApplicationDbContext db, IMetricaCatalogoService metricaService, IImageStorageService storage)
    {
        _db = db;
        _metricaService = metricaService;
        _storage = storage;
    }

    private int? GetOrganizadorIdClaim()
    {
        var raw = User.FindFirst("organizador_id")?.Value ?? User.FindFirst(ParticipantCodeAuthenticationDefaults.ClaimOrganizadorId)?.Value;
        return int.TryParse(raw, out var id) ? id : null;
    }

    private bool EsPlatformAdmin()
    {
        return User.IsInRole("PlatformAdmin") ||
               string.Equals(User.FindFirst("role")?.Value, "PlatformAdmin", StringComparison.OrdinalIgnoreCase);
    }

    private string? ObtenerCodigoParticipante()
    {
        var fromClaim = User.FindFirst(ParticipantCodeAuthenticationDefaults.ClaimCodigo)?.Value;
        if (!string.IsNullOrWhiteSpace(fromClaim)) return fromClaim.Trim();
        if (Request.Headers.TryGetValue(ParticipantCodeAuthenticationDefaults.HeaderName, out var header))
        {
            var v = header.FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(v)) return v.Trim();
        }
        if (Request.Query.TryGetValue(ParticipantCodeAuthenticationDefaults.QueryParam, out var query))
        {
            var v = query.FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(v)) return v.Trim();
        }
        return null;
    }

    [Authorize(AuthenticationSchemes = ParticipantCodeAuthenticationDefaults.AuthenticationScheme)]
    [HttpGet("eventos/{eventoId:int}/catalogo")]
    public async Task<IActionResult> ListarCatalogoPublico(
        int eventoId,
        [FromQuery] string? buscar,
        [FromQuery] string? categoria,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        // validar participante y evento
        var codigo = ObtenerCodigoParticipante();
        if (string.IsNullOrWhiteSpace(codigo))
            return Unauthorized(new ApiError("codigo_requerido", "Codigo de participante requerido"));

        var participante = await _db.Participantes.IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.CodigoAcceso == codigo, ct);
        if (participante == null)
            return Unauthorized(new ApiError("codigo_invalido", "Codigo de participante invalido"));

        var evento = await _db.Eventos.IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == eventoId, ct);
        if (evento == null)
            return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));

        // participante solo puede ver catalogo de su evento
        if (participante.EventoId != eventoId)
            return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));

        if (!evento.CatalogoHabilitado)
            return Conflict(new ApiError("catalogo_no_habilitado", "El catalogo del evento no esta habilitado"));

        // listar elementos activos del organizador del evento, con filtros
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.Elementos.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(e => e.OrganizadorId == evento.OrganizadorId && e.Estado == "activo");

        if (!string.IsNullOrWhiteSpace(buscar))
        {
            var term = buscar.Trim().ToLowerInvariant();
            query = query.Where(e => e.Nombre.ToLower().Contains(term)
                                     || (e.Descripcion != null && e.Descripcion.ToLower().Contains(term))
                                     || (e.Categoria != null && e.Categoria.ToLower().Contains(term)));
        }
        if (!string.IsNullOrWhiteSpace(categoria))
        {
            var cat = categoria.Trim().ToLowerInvariant();
            query = query.Where(e => e.Categoria != null && e.Categoria.ToLower() == cat);
        }

        var total = await query.CountAsync(ct);
        var elementosPage = await query
            .OrderBy(e => e.Posicion ?? int.MaxValue)
            .ThenByDescending(e => e.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var elementoIds = elementosPage.Select(e => e.Id).ToList();
        var mediaList = elementoIds.Count > 0
            ? await _db.MediaAssets.IgnoreQueryFilters().AsNoTracking()
                .Where(m => m.Tipo == "elemento" && m.EntidadId.HasValue && elementoIds.Contains(m.EntidadId.Value))
                .ToListAsync(ct)
            : new List<MediaAsset>();
        var mediaLookup = mediaList.GroupBy(m => m.EntidadId!.Value).ToDictionary(g => g.Key, g => g.OrderBy(a => a.Posicion ?? int.MaxValue).ThenBy(a => a.CreatedAt).ToList());

        var items = elementosPage.Select(e =>
        {
            IReadOnlyList<MediaAsset> assets = mediaLookup.TryGetValue(e.Id, out var lst) ? lst : Array.Empty<MediaAsset>();
            var resolvedImagenes = new List<string>();
            // Media assets: prefer thumb/webp for catalog (mobile optimization)
            foreach (var a in assets)
            {
                string? url = null;
                if (a.Fuente == "minio" && a.Variantes != null && a.Variantes.Count > 0)
                {
                    if (a.Variantes.TryGetValue("thumb", out var tk)) url = _storage.GetPublicUrl(tk);
                    else if (a.Variantes.TryGetValue("webp", out var wk)) url = _storage.GetPublicUrl(wk);
                    else if (a.Variantes.TryGetValue("original", out var ok)) url = _storage.GetPublicUrl(ok);
                    else url = _storage.GetPublicUrl(a.Variantes.Values.First());
                }
                else if (!string.IsNullOrWhiteSpace(a.UrlExterna)) url = a.UrlExterna;
                else if (!string.IsNullOrWhiteSpace(a.ObjectKey)) url = _storage.GetPublicUrl(a.ObjectKey!);
                if (!string.IsNullOrWhiteSpace(url)) resolvedImagenes.Add(url!);
            }
            // Fallback to legacy jsonb if no media, or combine deduped legacy
            var legacy = e.Imagenes ?? new List<string>();
            if (resolvedImagenes.Count == 0)
            {
                resolvedImagenes.AddRange(legacy);
            }
            else
            {
                var set = new HashSet<string>(resolvedImagenes);
                foreach (var l in legacy)
                    if (!set.Contains(l)) resolvedImagenes.Add(l);
            }

            return new
            {
                e.Id,
                organizador_id = e.OrganizadorId,
                e.Nombre,
                e.Descripcion,
                Imagenes = resolvedImagenes,
                e.Precio,
                e.Moneda,
                enlace_ext = e.EnlaceExt,
                e.Categoria,
                e.Posicion,
                e.Estado,
                created_at = e.CreatedAt
            };
        }).ToList();

        return Ok(new { items, total, page, pageSize });
    }

    [Authorize]
    [HttpGet("eventos/{eventoId:int}/metricas/catalogo")]
    public async Task<IActionResult> Metricas(int eventoId, CancellationToken ct)
    {
        var organizadorId = GetOrganizadorIdClaim();
        var esAdmin = EsPlatformAdmin();
        try
        {
            var metricas = await _metricaService.ObtenerMetricasAsync(eventoId, organizadorId, esAdmin, ct);
            return Ok(metricas);
        }
        catch (EventoNoEncontradoException)
        {
            return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));
        }
    }

    [Authorize]
    [HttpGet("eventos/{eventoId:int}/metricas/catalogo/export")]
    public async Task<IActionResult> Exportar(int eventoId, [FromQuery] string? format, CancellationToken ct)
    {
        var organizadorId = GetOrganizadorIdClaim();
        var esAdmin = EsPlatformAdmin();
        try
        {
            var csv = await _metricaService.ExportarCsvAsync(eventoId, organizadorId, esAdmin, ct);
            return File(Encoding.UTF8.GetBytes(csv), "text/csv", $"metricas-catalogo-{eventoId}.csv");
        }
        catch (EventoNoEncontradoException)
        {
            return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));
        }
    }

    // Listado de favoritos por evento para organizador
    [Authorize]
    [HttpGet("eventos/{eventoId:int}/favoritos")]
    public async Task<IActionResult> ListarFavoritosPorEvento(int eventoId, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        var organizadorId = GetOrganizadorIdClaim();
        var esAdmin = EsPlatformAdmin();
        try
        {
            var lista = await _db.Favoritos.IgnoreQueryFilters()
                .AsNoTracking()
                .Where(f => f.EventoId == eventoId)
                .ToListAsync(ct);

            // validar ownership
            var evento = await _db.Eventos.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(e => e.Id == eventoId, ct);
            if (evento == null) return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));
            if (!esAdmin && (organizadorId == null || evento.OrganizadorId != organizadorId.Value))
                return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));

            // paginado
            page = Math.Max(1, page);
            pageSize = Math.Clamp(pageSize, 1, 100);
            var total = lista.Count;
            var paged = lista.OrderBy(f => f.ParticipanteId).ThenBy(f => f.Posicion)
                .Skip((page - 1) * pageSize).Take(pageSize).ToList();

            // mapear con snapshot
            var favor = paged.Select(f =>
            {
                System.Text.Json.JsonDocument? doc = null;
                object? snapshot = null;
                if (!string.IsNullOrWhiteSpace(f.ElementoSnapshot))
                {
                    try
                    {
                        doc = System.Text.Json.JsonDocument.Parse(f.ElementoSnapshot!);
                        snapshot = doc.RootElement.Clone();
                    }
                    catch { }
                }
                return new
                {
                    f.ParticipanteId,
                    participante_id = f.ParticipanteId,
                    f.ElementoId,
                    elemento_id = f.ElementoId,
                    f.Posicion,
                    f.EventoId,
                    evento_id = f.EventoId,
                    elemento_snapshot = snapshot
                };
            }).ToList();

            return Ok(new { items = favor, total, page, pageSize });
        }
        catch (EventoNoEncontradoException)
        {
            return NotFound(new ApiError("no_encontrado", "Evento no encontrado"));
        }
    }
}
