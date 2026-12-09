using System.Text;
using LiveContest.Core.DTOs.Elemento;
using LiveContest.Core.Entities;
using LiveContest.Core.Exceptions;
using LiveContest.Core.Interfaces;
using LiveContest.Infrastructure.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace LiveContest.Infrastructure.Services;

public class ElementoService : IElementoService
{
    private readonly ApplicationDbContext _db;
    private readonly ICurrentOrganizadorAccessor _currentOrganizador;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IImageStorageService _storage;

    public ElementoService(ApplicationDbContext db, ICurrentOrganizadorAccessor currentOrganizador, IHttpContextAccessor httpContextAccessor, IImageStorageService storage)
    {
        _db = db;
        _currentOrganizador = currentOrganizador;
        _httpContextAccessor = httpContextAccessor;
        _storage = storage;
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

    private int? CurrentOrganizadorId => _currentOrganizador.OrganizadorId;

    private static string? NormalizarCategoria(string? categoria)
    {
        if (categoria is null) return null;
        var t = categoria.Trim();
        return string.IsNullOrWhiteSpace(t) ? null : t;
    }

    private static string NormalizarEstado(string? estado)
    {
        if (string.IsNullOrWhiteSpace(estado)) return "activo";
        var e = estado.Trim().ToLowerInvariant();
        return e == "inactivo" ? "inactivo" : "activo";
    }

    private static void ValidarEstado(string? estado)
    {
        if (!string.IsNullOrWhiteSpace(estado))
        {
            var e = estado.Trim().ToLowerInvariant();
            if (e != "activo" && e != "inactivo")
                throw new FormatoInvalidoException("estado_invalido");
        }
    }

    private static void ValidarPrecioMoneda(decimal? precio, string? moneda)
    {
        var monedaNorm = moneda?.Trim();
        if (precio.HasValue && string.IsNullOrWhiteSpace(monedaNorm))
            throw new FormatoInvalidoException("moneda_invalida");
        if (!precio.HasValue && !string.IsNullOrWhiteSpace(monedaNorm))
            throw new FormatoInvalidoException("precio_invalido");
        if (!string.IsNullOrWhiteSpace(monedaNorm))
        {
            if (monedaNorm!.Length != 3 || !System.Text.RegularExpressions.Regex.IsMatch(monedaNorm, @"^[A-Z]{3}$"))
                throw new FormatoInvalidoException("moneda_invalida");
        }
        if (precio.HasValue && precio.Value < 0)
            throw new FormatoInvalidoException("precio_invalido");
    }

    private static void ValidarUrl(string? url, string campo)
    {
        if (!string.IsNullOrWhiteSpace(url))
        {
            if (url.Length > 2048) throw new FormatoInvalidoException($"{campo}_muy_larga");
            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
                throw new FormatoInvalidoException($"{campo}_invalida");
        }
    }

    private static void ValidarImagenes(List<string>? imagenes)
    {
        if (imagenes == null) return;
        if (imagenes.Count > 5) throw new FormatoInvalidoException("imagenes_muy_muchas");
        foreach (var u in imagenes)
        {
            if (string.IsNullOrWhiteSpace(u) || u.Length > 2048)
                throw new FormatoInvalidoException("imagen_url_invalida");
            if (!Uri.TryCreate(u.Trim(), UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
                throw new FormatoInvalidoException("imagen_url_invalida");
        }
    }

    private static ElementoResponse MapBasic(Elemento e) => new(
        e.Id,
        e.OrganizadorId,
        e.Nombre,
        e.Descripcion,
        e.Imagenes.ToList().AsReadOnly(),
        e.Precio,
        e.Moneda,
        e.EnlaceExt,
        e.Categoria,
        e.Posicion,
        e.Estado ?? "activo",
        e.CreatedAt);

    private ElementoResponse Map(Elemento e) => MapWithMedia(e, Array.Empty<MediaAsset>());

    private ElementoResponse MapWithMedia(Elemento e, IReadOnlyList<MediaAsset> assets)
    {
        var ordered = assets.OrderBy(a => a.Posicion ?? int.MaxValue).ThenBy(a => a.CreatedAt).ToList();
        var resolvedUrls = new List<string>();
        var detalle = new List<LiveContest.Core.DTOs.Media.MediaResponse>();

        foreach (var a in ordered)
        {
            string? url = null;
            Dictionary<string, string>? variantesUrls = null;
            if (a.Variantes != null)
                variantesUrls = a.Variantes.ToDictionary(kv => kv.Key, kv => _storage.GetPublicUrl(kv.Value));

            if (a.Fuente == "minio" && a.Variantes != null && a.Variantes.Count > 0)
            {
                if (a.Variantes.TryGetValue("webp", out var wk)) url = _storage.GetPublicUrl(wk);
                else if (a.Variantes.TryGetValue("thumb", out var tk)) url = _storage.GetPublicUrl(tk);
                else if (a.Variantes.TryGetValue("original", out var ok)) url = _storage.GetPublicUrl(ok);
                else url = _storage.GetPublicUrl(a.Variantes.Values.First());
            }
            else if (!string.IsNullOrWhiteSpace(a.UrlExterna))
            {
                url = a.UrlExterna;
            }
            else if (!string.IsNullOrWhiteSpace(a.ObjectKey))
            {
                url = _storage.GetPublicUrl(a.ObjectKey);
            }

            if (!string.IsNullOrWhiteSpace(url))
                resolvedUrls.Add(url!);

            // detalle
            string? urlPublica = url;
            // if variante urls exist, variantesUrls already; else urlPublica is same
            detalle.Add(new LiveContest.Core.DTOs.Media.MediaResponse(
                a.Id, a.OrganizadorId, a.Tipo, a.EntidadId, a.Fuente, a.ObjectKey, a.UrlExterna,
                variantesUrls, a.MimeType, a.TamanoBytes, a.Ancho, a.Alto, urlPublica, a.CreatedAt));
        }

        // Combine legacy Imagenes if not already present (dedupe)
        var set = new HashSet<string>(resolvedUrls);
        foreach (var legacy in e.Imagenes)
        {
            if (!set.Contains(legacy))
                resolvedUrls.Add(legacy);
        }

        IReadOnlyList<LiveContest.Core.DTOs.Media.MediaResponse>? detalleRo = detalle.Count > 0 ? detalle : null;
        return new ElementoResponse(
            e.Id,
            e.OrganizadorId,
            e.Nombre,
            e.Descripcion,
            resolvedUrls.AsReadOnly(),
            e.Precio,
            e.Moneda,
            e.EnlaceExt,
            e.Categoria,
            e.Posicion,
            e.Estado ?? "activo",
            e.CreatedAt,
            detalleRo);
    }

    public async Task<ElementoResponse> CrearAsync(CrearElementoRequest request, CancellationToken ct = default)
    {
        var organizadorId = CurrentOrganizadorId;
        if (organizadorId is null)
        {
            // si es admin sin organizador, intentar tomar del claim? fallback a 0
            if (EsPlatformAdmin())
                throw new OrganizadorNoEncontradoException(0);
            throw new OrganizadorNoEncontradoException(0);
        }

        // validaciones cruzadas (también cubiertas por DataAnnotations pero reforzamos)
        ValidarPrecioMoneda(request.Precio, request.Moneda);
        ValidarUrl(request.EnlaceExterno, "enlace_externo");
        ValidarImagenes(request.Imagenes);
        if (!string.IsNullOrWhiteSpace(request.Estado))
            ValidarEstado(request.Estado);
        if (!string.IsNullOrWhiteSpace(request.Nombre) && request.Nombre.Trim().Length > 200)
            throw new FormatoInvalidoException("nombre_muy_largo");
        if (request.Descripcion != null && request.Descripcion.Length > 2000)
            throw new FormatoInvalidoException("descripcion_muy_larga");
        if (!string.IsNullOrWhiteSpace(request.Categoria) && request.Categoria.Trim().Length > 100)
            throw new FormatoInvalidoException("categoria_muy_larga");

        var categoria = NormalizarCategoria(request.Categoria);
        var estado = NormalizarEstado(request.Estado);
        var now = DateTime.UtcNow;

        var elemento = new Elemento
        {
            OrganizadorId = organizadorId.Value,
            Nombre = request.Nombre.Trim(),
            Descripcion = string.IsNullOrWhiteSpace(request.Descripcion) ? null : request.Descripcion.Trim(),
            Imagenes = request.Imagenes?.Select(i => i.Trim()).Where(i => !string.IsNullOrWhiteSpace(i)).ToList() ?? new List<string>(),
            Precio = request.Precio,
            Moneda = string.IsNullOrWhiteSpace(request.Moneda) ? null : request.Moneda.Trim().ToUpperInvariant(),
            EnlaceExt = string.IsNullOrWhiteSpace(request.EnlaceExterno) ? null : request.EnlaceExterno.Trim(),
            Categoria = categoria,
            Posicion = request.Posicion,
            Estado = estado,
            CreatedAt = now,
            UpdatedAt = now
        };

        _db.Elementos.Add(elemento);
        await _db.SaveChangesAsync(ct);
        return Map(elemento);
    }

    public async Task<ElementoListResponse> ListarAsync(string? buscar, string? categoria, string? estado, int page, int pageSize, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        if (pageSize == 0) pageSize = 20;

        IQueryable<Elemento> query;
        if (EsPlatformAdmin())
            query = _db.Elementos.IgnoreQueryFilters().AsNoTracking();
        else
            query = _db.Elementos.AsNoTracking();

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

        if (!string.IsNullOrWhiteSpace(estado))
        {
            var est = estado.Trim().ToLowerInvariant();
            query = query.Where(e => e.Estado != null && e.Estado.ToLower() == est);
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderBy(e => e.Posicion ?? int.MaxValue)
            .ThenByDescending(e => e.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        // Batch fetch MediaAssets for these elementos
        var ids = items.Select(i => i.Id).ToList();
        IQueryable<MediaAsset> mediaQuery = EsPlatformAdmin()
            ? _db.MediaAssets.IgnoreQueryFilters().AsNoTracking()
            : _db.MediaAssets.AsNoTracking();
        var medias = ids.Count > 0
            ? await mediaQuery.Where(m => m.Tipo == "elemento" && m.EntidadId.HasValue && ids.Contains(m.EntidadId.Value)).ToListAsync(ct)
            : new List<MediaAsset>();
        var lookup = medias.GroupBy(m => m.EntidadId!.Value).ToDictionary(g => g.Key, g => (IReadOnlyList<MediaAsset>)g.ToList());

        var mapped = items.Select(e => lookup.TryGetValue(e.Id, out var lst) ? MapWithMedia(e, lst) : Map(e)).ToList();
        return new ElementoListResponse(mapped, total, page, pageSize);
    }

    public async Task<ElementoResponse?> ObtenerPorIdAsync(int id, CancellationToken ct = default)
    {
        IQueryable<Elemento> query = EsPlatformAdmin()
            ? _db.Elementos.IgnoreQueryFilters().AsNoTracking()
            : _db.Elementos.AsNoTracking();

        var elemento = await query.FirstOrDefaultAsync(e => e.Id == id, ct);
        if (elemento is null) return null;

        IQueryable<MediaAsset> mediaQuery = EsPlatformAdmin()
            ? _db.MediaAssets.IgnoreQueryFilters().AsNoTracking()
            : _db.MediaAssets.AsNoTracking();
        var medias = await mediaQuery.Where(m => m.Tipo == "elemento" && m.EntidadId == id).ToListAsync(ct);
        return MapWithMedia(elemento, medias);
    }

    public async Task<ElementoResponse?> ActualizarAsync(int id, ActualizarElementoRequest request, CancellationToken ct = default)
    {
        IQueryable<Elemento> baseQuery = EsPlatformAdmin()
            ? _db.Elementos.IgnoreQueryFilters()
            : _db.Elementos;

        var elemento = await baseQuery.FirstOrDefaultAsync(e => e.Id == id, ct);
        if (elemento is null) return null;

        // validaciones si vienen
        if (request.Nombre != null)
        {
            if (string.IsNullOrWhiteSpace(request.Nombre) || request.Nombre.Trim().Length > 200)
                throw new FormatoInvalidoException("nombre_invalido");
            elemento.Nombre = request.Nombre.Trim();
        }

        if (request.Descripcion != null)
        {
            if (request.Descripcion.Length > 2000)
                throw new FormatoInvalidoException("descripcion_muy_larga");
            elemento.Descripcion = string.IsNullOrWhiteSpace(request.Descripcion) ? null : request.Descripcion.Trim();
        }

        // precio/moneda acoplados: si viene alguno, validar ambos
        if (request.Precio.HasValue || request.Moneda != null)
        {
            // determinar valores efectivos post-update
            var precioEff = request.Precio.HasValue ? request.Precio : elemento.Precio;
            var monedaEff = request.Moneda != null ? request.Moneda : elemento.Moneda;

            // si request trae Precio nulo explícitamente? Actualizar DTO usa nullable, null significa no cambiar.
            // Para permitir borrar precio, cliente debe enviar null? Pero DTO no distingue. Asumimos que si Moneda null y Precio null, no cambia coupling.
            // Sin embargo, si request.Precio tiene valor y request.Moneda es null, y elemento.Moneda es null, debe fallar.
            // Si request.Moneda tiene valor y request.Precio null, y elemento.Precio null, debe fallar.
            // Para simplificar: si either is non-null in request, validate that both effective are either both null or both set.
            // Pero efectivo ya considera elemento previo, así que si elemento ya tenía precio/moneda y request solo trae precio nuevo, sigue válido.
            if (request.Precio.HasValue && request.Moneda == null && string.IsNullOrWhiteSpace(elemento.Moneda) && string.IsNullOrWhiteSpace(request.Moneda))
            {
                // nuevo precio sin moneda y sin moneda previa
                throw new FormatoInvalidoException("moneda_invalida");
            }
            if (request.Moneda != null && !request.Precio.HasValue && !elemento.Precio.HasValue && !string.IsNullOrWhiteSpace(request.Moneda))
            {
                throw new FormatoInvalidoException("precio_invalido");
            }

            if (request.Precio.HasValue)
            {
                if (request.Precio.Value < 0) throw new FormatoInvalidoException("precio_invalido");
                elemento.Precio = request.Precio;
            }
            if (request.Moneda != null)
            {
                var m = request.Moneda.Trim();
                if (!string.IsNullOrWhiteSpace(m))
                {
                    if (m.Length != 3 || !System.Text.RegularExpressions.Regex.IsMatch(m.ToUpperInvariant(), @"^[A-Z]{3}$"))
                        throw new FormatoInvalidoException("moneda_invalida");
                    elemento.Moneda = m.ToUpperInvariant();
                }
                else
                {
                    elemento.Moneda = null;
                }
            }

            // validar coupling final
            var finalPrecio = elemento.Precio;
            var finalMoneda = elemento.Moneda;
            if (finalPrecio.HasValue && string.IsNullOrWhiteSpace(finalMoneda))
                throw new FormatoInvalidoException("moneda_invalida");
            if (!finalPrecio.HasValue && !string.IsNullOrWhiteSpace(finalMoneda))
                throw new FormatoInvalidoException("precio_invalido");
        }

        if (request.EnlaceExterno != null)
        {
            var url = request.EnlaceExterno.Trim();
            if (!string.IsNullOrWhiteSpace(url))
            {
                if (url.Length > 2048) throw new FormatoInvalidoException("enlace_externo_muy_larga");
                if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
                    throw new FormatoInvalidoException("enlace_externo_invalida");
                elemento.EnlaceExt = url;
            }
            else
            {
                elemento.EnlaceExt = null;
            }
        }

        if (request.Categoria != null)
        {
            var cat = request.Categoria.Trim();
            if (cat.Length > 100) throw new FormatoInvalidoException("categoria_muy_larga");
            elemento.Categoria = string.IsNullOrWhiteSpace(cat) ? null : cat;
        }

        if (request.Posicion.HasValue)
        {
            if (request.Posicion.Value < 0) throw new FormatoInvalidoException("posicion_invalida");
            elemento.Posicion = request.Posicion;
        }

        if (request.Estado != null)
        {
            var est = request.Estado.Trim().ToLowerInvariant();
            if (!string.IsNullOrWhiteSpace(est))
            {
                if (est != "activo" && est != "inactivo")
                    throw new FormatoInvalidoException("estado_invalido");
                elemento.Estado = est;
            }
            else
            {
                elemento.Estado = "activo";
            }
        }

        if (request.Imagenes != null)
        {
            ValidarImagenes(request.Imagenes);
            elemento.Imagenes = request.Imagenes.Select(i => i.Trim()).Where(i => !string.IsNullOrWhiteSpace(i)).ToList();
        }

        elemento.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        // Reload medias for response
        IQueryable<MediaAsset> mediaRelQuery = EsPlatformAdmin()
            ? _db.MediaAssets.IgnoreQueryFilters().AsNoTracking()
            : _db.MediaAssets.AsNoTracking();
        var relMedias = await mediaRelQuery.Where(m => m.Tipo == "elemento" && m.EntidadId == id).ToListAsync(ct);
        return MapWithMedia(elemento, relMedias);
    }

    public async Task<bool> EliminarAsync(int id, CancellationToken ct = default)
    {
        IQueryable<Elemento> baseQuery = EsPlatformAdmin()
            ? _db.Elementos.IgnoreQueryFilters()
            : _db.Elementos;

        var elemento = await baseQuery.FirstOrDefaultAsync(e => e.Id == id, ct);
        if (elemento is null) return false;

        _db.Elementos.Remove(elemento);
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<ImportarElementosResponse> ImportarAsync(Stream fileStream, string? contentType, long length, CancellationToken ct = default)
    {
        var organizadorId = CurrentOrganizadorId;
        if (organizadorId is null)
            throw new OrganizadorNoEncontradoException(0);

        if (string.IsNullOrWhiteSpace(contentType) || !contentType.Trim().ToLowerInvariant().StartsWith("text/csv"))
            throw new FormatoInvalidoException("formato_invalido");

        if (length > 2 * 1024 * 1024)
            throw new ArchivoMuyGrandeException("archivo_muy_grande");

        using var reader = new StreamReader(fileStream, Encoding.UTF8, leaveOpen: true);
        var content = await reader.ReadToEndAsync(ct);

        if (string.IsNullOrWhiteSpace(content))
            return new ImportarElementosResponse(0, 0, Array.Empty<ImportarElementoError>());

        var rawLines = content.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
        var lines = rawLines.Where(l => !string.IsNullOrWhiteSpace(l) || l == rawLines[0]).ToList();
        if (lines.Count > 0 && string.IsNullOrWhiteSpace(lines[^1]))
            lines.RemoveAt(lines.Count - 1);

        if (lines.Count == 0)
            return new ImportarElementosResponse(0, 0, Array.Empty<ImportarElementoError>());

        var headerLine = lines[0];
        var headerFields = ParseCsvLine(headerLine).Select(h => h.Trim().ToLowerInvariant()).ToList();

        // columnas esperadas: nombre,descripcion,precio,moneda,enlace_externo,categoria,posicion,estado,imagenes
        // verificar al menos nombre
        if (!headerFields.Contains("nombre"))
            throw new FormatoInvalidoException("cabecera_invalida: falta nombre");

        int idxNombre = headerFields.IndexOf("nombre");
        int idxDescripcion = headerFields.IndexOf("descripcion");
        int idxPrecio = headerFields.IndexOf("precio");
        int idxMoneda = headerFields.IndexOf("moneda");
        int idxEnlace = headerFields.IndexOf("enlace_externo");
        int idxCategoria = headerFields.IndexOf("categoria");
        int idxPosicion = headerFields.IndexOf("posicion");
        int idxEstado = headerFields.IndexOf("estado");
        int idxImagenes = headerFields.IndexOf("imagenes");

        int total = lines.Count - 1;
        if (total > 1000)
            throw new ArchivoMuyGrandeException("archivo_muy_grande");
        if (total == 0)
            return new ImportarElementosResponse(0, 0, Array.Empty<ImportarElementoError>());

        var errores = new List<ImportarElementoError>();
        var validas = new List<Elemento>();
        var now = DateTime.UtcNow;

        for (int i = 1; i < lines.Count; i++)
        {
            var line = lines[i];
            if (string.IsNullOrWhiteSpace(line))
                continue;

            var fields = ParseCsvLine(line);
            if (fields.Count != headerFields.Count)
            {
                errores.Add(new ImportarElementoError(i + 1, "columnas_no_coinciden"));
                continue;
            }

            string nombre = idxNombre >= 0 ? fields[idxNombre].Trim() : "";
            string descripcion = idxDescripcion >= 0 ? fields[idxDescripcion].Trim() : "";
            string precioRaw = idxPrecio >= 0 ? fields[idxPrecio].Trim() : "";
            string monedaRaw = idxMoneda >= 0 ? fields[idxMoneda].Trim() : "";
            string enlaceRaw = idxEnlace >= 0 ? fields[idxEnlace].Trim() : "";
            string categoriaRaw = idxCategoria >= 0 ? fields[idxCategoria].Trim() : "";
            string posicionRaw = idxPosicion >= 0 ? fields[idxPosicion].Trim() : "";
            string estadoRaw = idxEstado >= 0 ? fields[idxEstado].Trim() : "";
            string imagenesRaw = idxImagenes >= 0 ? fields[idxImagenes].Trim() : "";

            // validar nombre requerido
            if (string.IsNullOrWhiteSpace(nombre) || nombre.Length > 200)
            {
                errores.Add(new ImportarElementoError(i + 1, "nombre_requerido"));
                continue;
            }
            if (descripcion.Length > 2000)
            {
                errores.Add(new ImportarElementoError(i + 1, "descripcion_muy_larga"));
                continue;
            }

            decimal? precio = null;
            if (!string.IsNullOrWhiteSpace(precioRaw))
            {
                if (!decimal.TryParse(precioRaw, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var p))
                {
                    errores.Add(new ImportarElementoError(i + 1, "precio_invalido"));
                    continue;
                }
                if (p < 0)
                {
                    errores.Add(new ImportarElementoError(i + 1, "precio_invalido"));
                    continue;
                }
                precio = p;
            }

            string? moneda = null;
            if (!string.IsNullOrWhiteSpace(monedaRaw))
            {
                moneda = monedaRaw.ToUpperInvariant();
                if (moneda.Length != 3 || !System.Text.RegularExpressions.Regex.IsMatch(moneda, @"^[A-Z]{3}$"))
                {
                    errores.Add(new ImportarElementoError(i + 1, "moneda_invalida"));
                    continue;
                }
            }

            // coupling
            if (precio.HasValue && string.IsNullOrWhiteSpace(moneda))
            {
                errores.Add(new ImportarElementoError(i + 1, "moneda_invalida"));
                continue;
            }
            if (!precio.HasValue && !string.IsNullOrWhiteSpace(moneda))
            {
                errores.Add(new ImportarElementoError(i + 1, "precio_invalido"));
                continue;
            }

            if (!string.IsNullOrWhiteSpace(enlaceRaw))
            {
                if (enlaceRaw.Length > 2048)
                {
                    errores.Add(new ImportarElementoError(i + 1, "enlace_externo_muy_larga"));
                    continue;
                }
                if (!Uri.TryCreate(enlaceRaw, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
                {
                    errores.Add(new ImportarElementoError(i + 1, "enlace_externo_invalida"));
                    continue;
                }
            }

            string? categoria = null;
            if (!string.IsNullOrWhiteSpace(categoriaRaw))
            {
                if (categoriaRaw.Length > 100)
                {
                    errores.Add(new ImportarElementoError(i + 1, "categoria_muy_larga"));
                    continue;
                }
                categoria = categoriaRaw;
            }

            int? posicion = null;
            if (!string.IsNullOrWhiteSpace(posicionRaw))
            {
                if (!int.TryParse(posicionRaw, out var pos) || pos < 0)
                {
                    errores.Add(new ImportarElementoError(i + 1, "posicion_invalida"));
                    continue;
                }
                posicion = pos;
            }

            string estado = "activo";
            if (!string.IsNullOrWhiteSpace(estadoRaw))
            {
                var e = estadoRaw.ToLowerInvariant();
                if (e != "activo" && e != "inactivo")
                {
                    errores.Add(new ImportarElementoError(i + 1, "estado_invalido"));
                    continue;
                }
                estado = e;
            }

            List<string> imagenes = new();
            if (!string.IsNullOrWhiteSpace(imagenesRaw))
            {
                var urls = imagenesRaw.Split('|', StringSplitOptions.RemoveEmptyEntries).Select(u => u.Trim()).Where(u => !string.IsNullOrWhiteSpace(u)).ToList();
                if (urls.Count > 5)
                {
                    errores.Add(new ImportarElementoError(i + 1, "imagenes_muy_muchas"));
                    continue;
                }
                bool imgError = false;
                foreach (var u in urls)
                {
                    if (u.Length > 2048)
                    {
                        errores.Add(new ImportarElementoError(i + 1, "imagen_url_muy_larga"));
                        imgError = true; break;
                    }
                    if (!Uri.TryCreate(u, UriKind.Absolute, out var uri2) || (uri2.Scheme != "http" && uri2.Scheme != "https"))
                    {
                        errores.Add(new ImportarElementoError(i + 1, "imagen_url_invalida"));
                        imgError = true; break;
                    }
                }
                if (imgError) continue;
                imagenes = urls;
            }

            var elemento = new Elemento
            {
                OrganizadorId = organizadorId.Value,
                Nombre = nombre,
                Descripcion = string.IsNullOrWhiteSpace(descripcion) ? null : descripcion,
                Precio = precio,
                Moneda = moneda,
                EnlaceExt = string.IsNullOrWhiteSpace(enlaceRaw) ? null : enlaceRaw,
                Categoria = categoria,
                Posicion = posicion,
                Estado = estado,
                Imagenes = imagenes,
                CreatedAt = now,
                UpdatedAt = now
            };
            validas.Add(elemento);
        }

        if (validas.Count > 0)
        {
            if (_db.Database.IsRelational())
            {
                await using var tx = await _db.Database.BeginTransactionAsync(ct);
                _db.Elementos.AddRange(validas);
                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
            }
            else
            {
                _db.Elementos.AddRange(validas);
                await _db.SaveChangesAsync(ct);
            }
        }

        return new ImportarElementosResponse(total, validas.Count, errores);
    }

    private static List<string> ParseCsvLine(string line)
    {
        var fields = new List<string>();
        var current = new StringBuilder();
        bool inQuotes = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                {
                    current.Append('"');
                    i++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }
            }
            else if (c == ',' && !inQuotes)
            {
                fields.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }
        fields.Add(current.ToString());
        for (int i = 0; i < fields.Count; i++)
        {
            var f = fields[i].Trim();
            if (f.Length >= 2 && f.StartsWith('"') && f.EndsWith('"'))
            {
                f = f[1..^1].Replace("\"\"", "\"");
            }
            fields[i] = f;
        }
        return fields;
    }
}
