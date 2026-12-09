using LiveContest.Core.DTOs.Media;
using LiveContest.Core.Entities;
using LiveContest.Core.Exceptions;
using LiveContest.Core.Interfaces;
using LiveContest.Infrastructure.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LiveContest.Infrastructure.Services;

public class MediaService : IMediaService
{
    private readonly ApplicationDbContext _db;
    private readonly IImageProcessingService _processing;
    private readonly IImageStorageService _storage;
    private readonly ILogger<MediaService> _logger;

    private static readonly HashSet<string> AllowedTipos = new(StringComparer.OrdinalIgnoreCase)
    {
        "elemento", "pregunta", "evento_banner", "evento_fondo", "organizador_logo"
    };

    public MediaService(ApplicationDbContext db, IImageProcessingService processing, IImageStorageService storage, ILogger<MediaService> logger)
    {
        _db = db;
        _processing = processing;
        _storage = storage;
        _logger = logger;
    }

    private IQueryable<MediaAsset> BaseQuery(bool isPlatformAdmin)
        => isPlatformAdmin ? _db.MediaAssets.IgnoreQueryFilters() : _db.MediaAssets;

    private MediaResponse Map(MediaAsset a)
    {
        Dictionary<string, string>? variantesUrls = null;
        if (a.Variantes != null)
        {
            variantesUrls = a.Variantes.ToDictionary(kv => kv.Key, kv => _storage.GetPublicUrl(kv.Value));
        }

        string? urlPublica = null;
        if (a.Variantes != null)
        {
            if (a.Variantes.TryGetValue("webp", out var webpKey))
                urlPublica = _storage.GetPublicUrl(webpKey);
            else if (a.Variantes.TryGetValue("original", out var origKey))
                urlPublica = _storage.GetPublicUrl(origKey);
            else if (a.Variantes.Count > 0)
                urlPublica = _storage.GetPublicUrl(a.Variantes.Values.First());
        }
        else if (!string.IsNullOrWhiteSpace(a.ObjectKey))
        {
            urlPublica = _storage.GetPublicUrl(a.ObjectKey);
        }
        else if (!string.IsNullOrWhiteSpace(a.UrlExterna))
        {
            urlPublica = a.UrlExterna;
        }

        return new MediaResponse(
            a.Id,
            a.OrganizadorId,
            a.Tipo,
            a.EntidadId,
            a.Fuente,
            a.ObjectKey,
            a.UrlExterna,
            variantesUrls,
            a.MimeType,
            a.TamanoBytes,
            a.Ancho,
            a.Alto,
            urlPublica,
            a.CreatedAt);
    }

    public async Task<MediaResponse> SubirAsync(int organizadorId, string tipo, int? entidadId, IFormFile file, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(tipo) || !AllowedTipos.Contains(tipo.Trim()))
            throw new FormatoInvalidoException("tipo_invalido");

        tipo = tipo.Trim().ToLowerInvariant();

        if (file == null || file.Length == 0)
            throw new FormatoInvalidoException("imagen_no_valida");

        // Validar ownership de entidadId
        if (entidadId.HasValue)
        {
            await ValidarOwnershipAsync(tipo, organizadorId, entidadId.Value, ct);
        }

        // Procesar imagen
        ProcessedImageResult processed;
        try
        {
            using var stream = file.OpenReadStream();
            processed = await _processing.ProcessAsync(stream, file.FileName, file.ContentType ?? "", ct);
        }
        catch (ArchivoMuyGrandeException)
        {
            throw;
        }
        catch (FormatoInvalidoException)
        {
            throw;
        }

        var uuid = Guid.NewGuid().ToString("N");
        var entidadPart = entidadId?.ToString() ?? "0";
        var baseKey = $"organizadores/{organizadorId}/{tipo}/{entidadPart}/{uuid}";

        var variantesObjectKeys = new Dictionary<string, string>();
        foreach (var kv in processed.Variantes)
        {
            var objectKey = $"{baseKey}_{kv.Key}.webp";
            variantesObjectKeys[kv.Key] = objectKey;
            using var ms = new MemoryStream(kv.Value);
            await _storage.UploadAsync(ms, objectKey, "image/webp", ct);
        }

        // Determinar posición si es elemento con entidad
        int? posicion = null;
        if (tipo == "elemento" && entidadId.HasValue)
        {
            var maxPos = await BaseQuery(false)
                .IgnoreQueryFilters()
                .Where(m => m.OrganizadorId == organizadorId && m.Tipo == "elemento" && m.EntidadId == entidadId.Value)
                .MaxAsync(m => (int?)m.Posicion, ct);
            posicion = (maxPos ?? -1) + 1;
        }

        var objectKeyPrincipal = variantesObjectKeys.TryGetValue("original", out var ok) ? ok : variantesObjectKeys.Values.FirstOrDefault();

        var asset = new MediaAsset
        {
            OrganizadorId = organizadorId,
            Tipo = tipo,
            EntidadId = entidadId,
            Posicion = posicion,
            Fuente = "minio",
            ObjectKey = objectKeyPrincipal,
            Variantes = variantesObjectKeys,
            MimeType = processed.MimeType,
            TamanoBytes = processed.TamanoBytes,
            Ancho = processed.Ancho,
            Alto = processed.Alto,
            CreatedAt = DateTime.UtcNow
        };

        // Transaccional
        if (_db.Database.IsRelational())
        {
            await using var tx = await _db.Database.BeginTransactionAsync(ct);
            _db.MediaAssets.Add(asset);
            await _db.SaveChangesAsync(ct);

            // Si es pregunta, actualizar Pregunta.ImagenObjectKey
            if (tipo == "pregunta" && entidadId.HasValue)
            {
                var pregunta = await _db.Preguntas.IgnoreQueryFilters()
                    .FirstOrDefaultAsync(p => p.Id == entidadId.Value && p.OrganizadorId == organizadorId, ct);
                if (pregunta != null)
                {
                    // Si tenía imagen previa en minio (variantes), intentar borrar viejo? El spec dice reemplaza anterior borrando viejo asset
                    // Buscar viejo asset de tipo pregunta con mismo entidadId pero distinto Id y fuente minio? Por ahora solo actualizar campo
                    // Si había ImageObjectKey previo, buscar MediaAsset viejo y borrar? Mejor buscar y eliminar best-effort
                    var viejoAsset = await _db.MediaAssets.IgnoreQueryFilters()
                        .Where(m => m.OrganizadorId == organizadorId && m.Tipo == "pregunta" && m.EntidadId == entidadId.Value && m.Id != asset.Id)
                        .ToListAsync(ct);
                    foreach (var va in viejoAsset)
                    {
                        // Borrar variantes del viejo
                        if (va.Variantes != null)
                        {
                            foreach (var vk in va.Variantes.Values)
                            {
                                try { await _storage.DeleteAsync(vk, ct); } catch (Exception ex) { _logger.LogWarning(ex, "Fallo borrar variante vieja {Key}", vk); }
                            }
                        }
                        if (!string.IsNullOrWhiteSpace(va.ObjectKey))
                        {
                            try { await _storage.DeleteAsync(va.ObjectKey, ct); } catch { }
                        }
                        _db.MediaAssets.Remove(va);
                    }

                    pregunta.ImagenObjectKey = objectKeyPrincipal;
                    pregunta.ImagenVariantes = variantesObjectKeys;
                    pregunta.UpdatedAt = DateTime.UtcNow;
                    await _db.SaveChangesAsync(ct);
                }
            }

            await tx.CommitAsync(ct);
        }
        else
        {
            _db.MediaAssets.Add(asset);
            await _db.SaveChangesAsync(ct);

            if (tipo == "pregunta" && entidadId.HasValue)
            {
                var pregunta = await _db.Preguntas.IgnoreQueryFilters()
                    .FirstOrDefaultAsync(p => p.Id == entidadId.Value && p.OrganizadorId == organizadorId, ct);
                if (pregunta != null)
                {
                    var viejoAsset = await _db.MediaAssets.IgnoreQueryFilters()
                        .Where(m => m.OrganizadorId == organizadorId && m.Tipo == "pregunta" && m.EntidadId == entidadId.Value && m.Id != asset.Id)
                        .ToListAsync(ct);
                    foreach (var va in viejoAsset)
                    {
                        if (va.Variantes != null)
                        {
                            foreach (var vk in va.Variantes.Values)
                            {
                                try { await _storage.DeleteAsync(vk, ct); } catch (Exception ex) { _logger.LogWarning(ex, "Fallo borrar variante vieja {Key}", vk); }
                            }
                        }
                        _db.MediaAssets.Remove(va);
                    }
                    pregunta.ImagenObjectKey = objectKeyPrincipal;
                    pregunta.ImagenVariantes = variantesObjectKeys;
                    pregunta.UpdatedAt = DateTime.UtcNow;
                    await _db.SaveChangesAsync(ct);
                }
            }
        }

        return Map(asset);
    }

    private async Task ValidarOwnershipAsync(string tipo, int organizadorId, int entidadId, CancellationToken ct)
    {
        switch (tipo)
        {
            case "elemento":
                {
                    var el = await _db.Elementos.IgnoreQueryFilters()
                        .AsNoTracking()
                        .FirstOrDefaultAsync(e => e.Id == entidadId, ct);
                    if (el == null || el.OrganizadorId != organizadorId)
                        throw new ElementoNoEncontradoException(entidadId);
                    break;
                }
            case "pregunta":
                {
                    var p = await _db.Preguntas.IgnoreQueryFilters()
                        .AsNoTracking()
                        .FirstOrDefaultAsync(x => x.Id == entidadId, ct);
                    if (p == null || p.OrganizadorId != organizadorId)
                        throw new PreguntaNoEncontradaException(entidadId);
                    break;
                }
            case "evento_banner":
            case "evento_fondo":
                {
                    var ev = await _db.Eventos.IgnoreQueryFilters()
                        .AsNoTracking()
                        .FirstOrDefaultAsync(e => e.Id == entidadId, ct);
                    if (ev == null || ev.OrganizadorId != organizadorId)
                        throw new EventoNoEncontradoException(entidadId);
                    break;
                }
            case "organizador_logo":
                {
                    // entidadId opcional: si viene, debe ser el mismo organizador
                    if (entidadId != organizadorId)
                    {
                        var org = await _db.Organizadores.IgnoreQueryFilters()
                            .AsNoTracking()
                            .FirstOrDefaultAsync(o => o.Id == entidadId, ct);
                        if (org == null || org.Id != organizadorId)
                            throw new OrganizadorNoEncontradoException(entidadId);
                    }
                    break;
                }
        }
    }

    public async Task<PaginatedMediaResponse> ListarAsync(int organizadorId, string? tipo, int? entidadId, string? buscar, int page, int pageSize, bool isPlatformAdmin, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        if (pageSize == 0) pageSize = 20;

        IQueryable<MediaAsset> query = BaseQuery(isPlatformAdmin).AsNoTracking();

        if (!isPlatformAdmin)
        {
            query = query.Where(m => m.OrganizadorId == organizadorId);
        }

        if (!string.IsNullOrWhiteSpace(tipo))
        {
            var t = tipo.Trim().ToLowerInvariant();
            query = query.Where(m => m.Tipo.ToLower() == t);
        }

        if (entidadId.HasValue)
        {
            query = query.Where(m => m.EntidadId == entidadId.Value);
        }

        if (!string.IsNullOrWhiteSpace(buscar))
        {
            var term = buscar.Trim().ToLowerInvariant();
            query = query.Where(m =>
                (m.ObjectKey != null && m.ObjectKey.ToLower().Contains(term)) ||
                (m.UrlExterna != null && m.UrlExterna.ToLower().Contains(term)));
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(m => m.CreatedAt)
            .ThenByDescending(m => m.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var mapped = items.Select(Map).ToList();
        return new PaginatedMediaResponse(mapped, total, page, pageSize);
    }

    public async Task<MediaResponse?> ObtenerAsync(int organizadorId, int id, bool isPlatformAdmin, CancellationToken ct = default)
    {
        IQueryable<MediaAsset> query = BaseQuery(isPlatformAdmin).AsNoTracking();
        MediaAsset? asset;
        if (isPlatformAdmin)
        {
            asset = await query.FirstOrDefaultAsync(m => m.Id == id, ct);
        }
        else
        {
            asset = await query.FirstOrDefaultAsync(m => m.Id == id && m.OrganizadorId == organizadorId, ct);
        }

        return asset == null ? null : Map(asset);
    }

    public async Task<bool> EliminarAsync(int organizadorId, int id, bool isPlatformAdmin, CancellationToken ct = default)
    {
        IQueryable<MediaAsset> query = BaseQuery(isPlatformAdmin);
        MediaAsset? asset;
        if (isPlatformAdmin)
        {
            asset = await query.FirstOrDefaultAsync(m => m.Id == id, ct);
        }
        else
        {
            asset = await query.FirstOrDefaultAsync(m => m.Id == id && m.OrganizadorId == organizadorId, ct);
        }

        if (asset == null) return false;

        // Borrar variantes de storage best-effort
        if (asset.Variantes != null)
        {
            foreach (var vk in asset.Variantes.Values)
            {
                try { await _storage.DeleteAsync(vk, ct); } catch (Exception ex) { _logger.LogWarning(ex, "Fallo borrar variante {Key} al eliminar media {Id}", vk, id); }
            }
        }
        if (!string.IsNullOrWhiteSpace(asset.ObjectKey) && (asset.Variantes == null || !asset.Variantes.Values.Contains(asset.ObjectKey)))
        {
            try { await _storage.DeleteAsync(asset.ObjectKey, ct); } catch (Exception ex) { _logger.LogWarning(ex, "Fallo borrar objectKey {Key}", asset.ObjectKey); }
        }

        // Limpiar referencia en Pregunta si corresponde
        if (asset.Tipo == "pregunta" && asset.EntidadId.HasValue)
        {
            var pregunta = await _db.Preguntas.IgnoreQueryFilters()
                .FirstOrDefaultAsync(p => p.Id == asset.EntidadId.Value, ct);
            if (pregunta != null && pregunta.ImagenObjectKey == asset.ObjectKey)
            {
                pregunta.ImagenObjectKey = null;
                pregunta.ImagenVariantes = null;
                pregunta.UpdatedAt = DateTime.UtcNow;
            }
        }

        _db.MediaAssets.Remove(asset);
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<IReadOnlyList<MediaResponse>> ReordenarAsync(int organizadorId, int elementoId, ReordenImagenesRequest request, bool isPlatformAdmin, CancellationToken ct = default)
    {
        // Validar ownership elemento
        var elemento = await _db.Elementos.IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == elementoId, ct);
        if (elemento == null || (!isPlatformAdmin && elemento.OrganizadorId != organizadorId))
            throw new ElementoNoEncontradoException(elementoId);

        IQueryable<MediaAsset> query = BaseQuery(isPlatformAdmin);
        List<MediaAsset> assets;
        if (isPlatformAdmin)
        {
            assets = await query.Where(m => m.Tipo == "elemento" && m.EntidadId == elementoId).ToListAsync(ct);
        }
        else
        {
            assets = await query.Where(m => m.Tipo == "elemento" && m.EntidadId == elementoId && m.OrganizadorId == organizadorId).ToListAsync(ct);
        }

        if (assets.Count == 0)
            throw new OrdenInvalidoException("orden_invalido");

        if (request.MediaIds.Count != assets.Count)
            throw new OrdenInvalidoException("orden_invalido");

        var setExistentes = new HashSet<int>(assets.Select(a => a.Id));
        var setRequest = new HashSet<int>(request.MediaIds);
        if (!setExistentes.SetEquals(setRequest))
            throw new OrdenInvalidoException("orden_invalido");

        if (request.MediaIds.Distinct().Count() != request.MediaIds.Count)
            throw new OrdenInvalidoException("orden_invalido");

        var dict = assets.ToDictionary(a => a.Id);
        for (int i = 0; i < request.MediaIds.Count; i++)
        {
            var mid = request.MediaIds[i];
            dict[mid].Posicion = i;
        }

        await _db.SaveChangesAsync(ct);

        var ordered = assets.OrderBy(a => a.Posicion).ToList();
        return ordered.Select(Map).ToList();
    }

    public async Task<MediaResponse> AsociarAElementoAsync(int organizadorId, int elementoId, int mediaId, bool isPlatformAdmin, CancellationToken ct = default)
    {
        var elemento = await _db.Elementos.IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == elementoId, ct);
        if (elemento == null || (!isPlatformAdmin && elemento.OrganizadorId != organizadorId))
            throw new ElementoNoEncontradoException(elementoId);

        IQueryable<MediaAsset> query = BaseQuery(isPlatformAdmin);
        MediaAsset? asset;
        if (isPlatformAdmin)
            asset = await query.FirstOrDefaultAsync(m => m.Id == mediaId, ct);
        else
            asset = await query.FirstOrDefaultAsync(m => m.Id == mediaId && m.OrganizadorId == organizadorId, ct);

        if (asset == null)
            throw new ElementoNoEncontradoException(mediaId);

        // Validar que el asset sea huérfano o ya asociado al mismo elemento? Si ya asociado a otro elemento, no permitir sin reasociar
        // Permitir solo si EntidadId == null o == elementoId (idempotente)
        // Si tiene otro EntidadId distinto, retornar error?
        if (asset.EntidadId.HasValue && asset.EntidadId.Value != elementoId)
            throw new FormatoInvalidoException("media_ya_asociada");

        // Calcular posición
        var maxPos = await BaseQuery(isPlatformAdmin)
            .Where(m => m.Tipo == "elemento" && m.EntidadId == elementoId)
            .MaxAsync(m => (int?)m.Posicion, ct);
        var nuevaPos = (maxPos ?? -1) + 1;

        asset.Tipo = "elemento";
        asset.EntidadId = elementoId;
        asset.Posicion = nuevaPos;

        await _db.SaveChangesAsync(ct);
        return Map(asset);
    }

    public async Task<bool> EliminarImagenDeElementoAsync(int organizadorId, int elementoId, int mediaId, bool isPlatformAdmin, CancellationToken ct = default)
    {
        var elemento = await _db.Elementos.IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == elementoId, ct);
        if (elemento == null || (!isPlatformAdmin && elemento.OrganizadorId != organizadorId))
            throw new ElementoNoEncontradoException(elementoId);

        IQueryable<MediaAsset> query = BaseQuery(isPlatformAdmin);
        MediaAsset? asset;
        if (isPlatformAdmin)
            asset = await query.FirstOrDefaultAsync(m => m.Id == mediaId && m.Tipo == "elemento" && m.EntidadId == elementoId, ct);
        else
            asset = await query.FirstOrDefaultAsync(m => m.Id == mediaId && m.Tipo == "elemento" && m.EntidadId == elementoId && m.OrganizadorId == organizadorId, ct);

        if (asset == null) return false;

        if (asset.Variantes != null)
        {
            foreach (var vk in asset.Variantes.Values)
            {
                try { await _storage.DeleteAsync(vk, ct); } catch (Exception ex) { _logger.LogWarning(ex, "Fallo borrar variante {Key}", vk); }
            }
        }
        if (!string.IsNullOrWhiteSpace(asset.ObjectKey) && (asset.Variantes == null || !asset.Variantes.Values.Contains(asset.ObjectKey)))
        {
            try { await _storage.DeleteAsync(asset.ObjectKey, ct); } catch { }
        }

        _db.MediaAssets.Remove(asset);
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<MediaResponse> SubirImagenPreguntaAsync(int organizadorId, int preguntaId, IFormFile file, bool isPlatformAdmin, CancellationToken ct = default)
    {
        // Ownership check via SubirAsync handles it, but we need to ensure pregunta exists even for PlatformAdmin
        var preguntaQuery = _db.Preguntas.IgnoreQueryFilters().AsNoTracking();
        var pregunta = await preguntaQuery.FirstOrDefaultAsync(p => p.Id == preguntaId, ct);
        if (pregunta == null || (!isPlatformAdmin && pregunta.OrganizadorId != organizadorId))
            throw new PreguntaNoEncontradaException(preguntaId);

        // Use generic SubirAsync which handles processing, storage, creation and old asset cleanup
        return await SubirAsync(organizadorId, "pregunta", preguntaId, file, ct);
    }

    public async Task<bool> EliminarImagenPreguntaAsync(int organizadorId, int preguntaId, bool isPlatformAdmin, CancellationToken ct = default)
    {
        var pregunta = await _db.Preguntas.IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.Id == preguntaId, ct);
        if (pregunta == null || (!isPlatformAdmin && pregunta.OrganizadorId != organizadorId))
            throw new PreguntaNoEncontradaException(preguntaId);

        var assets = await BaseQuery(isPlatformAdmin)
            .Where(m => m.Tipo == "pregunta" && m.EntidadId == preguntaId)
            .ToListAsync(ct);

        bool any = false;
        foreach (var asset in assets)
        {
            if (isPlatformAdmin || asset.OrganizadorId == organizadorId)
            {
                if (asset.Variantes != null)
                {
                    foreach (var vk in asset.Variantes.Values)
                    {
                        try { await _storage.DeleteAsync(vk, ct); } catch (Exception ex) { _logger.LogWarning(ex, "Fallo borrar variante {Key}", vk); }
                    }
                }
                if (!string.IsNullOrWhiteSpace(asset.ObjectKey) && (asset.Variantes == null || !asset.Variantes.Values.Contains(asset.ObjectKey)))
                {
                    try { await _storage.DeleteAsync(asset.ObjectKey, ct); } catch { }
                }
                _db.MediaAssets.Remove(asset);
                any = true;
            }
        }

        // Limpiar campos en pregunta
        if (!string.IsNullOrWhiteSpace(pregunta.ImagenObjectKey) || pregunta.ImagenVariantes != null)
        {
            pregunta.ImagenObjectKey = null;
            pregunta.ImagenVariantes = null;
            // Keep ImagenUrl fallback? Clear if it was derived from minio? We clear only minio fields; ImagenUrl remains for external fallback
            pregunta.UpdatedAt = DateTime.UtcNow;
            any = true;
        }

        await _db.SaveChangesAsync(ct);
        return any;
    }

    public string ResolverPreguntaImagenUrl(PreguntaResolverInput input)
    {
        // Prioridad: minio variantes webp/original, luego objectKey, luego url externa
        if (input.ImagenVariantes != null && input.ImagenVariantes.Count > 0)
        {
            if (input.ImagenVariantes.TryGetValue("webp", out var webpKey))
                return _storage.GetPublicUrl(webpKey);
            if (input.ImagenVariantes.TryGetValue("thumb", out var thumbKey))
                return _storage.GetPublicUrl(thumbKey);
            if (input.ImagenVariantes.TryGetValue("original", out var origKey))
                return _storage.GetPublicUrl(origKey);
            return _storage.GetPublicUrl(input.ImagenVariantes.Values.First());
        }
        if (!string.IsNullOrWhiteSpace(input.ImagenObjectKey))
            return _storage.GetPublicUrl(input.ImagenObjectKey);
        return input.ImagenUrl ?? string.Empty;
    }
}
