using LiveContest.Core.DTOs.Pregunta;
using LiveContest.Core.Entities;
using LiveContest.Core.Exceptions;
using LiveContest.Core.Interfaces;
using LiveContest.Infrastructure.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace LiveContest.Infrastructure.Services;

public class PreguntaService : IPreguntaService
{
    private readonly ApplicationDbContext _db;
    private readonly ICurrentOrganizadorAccessor _currentOrganizador;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IImageStorageService _storage;

    public PreguntaService(
        ApplicationDbContext db,
        ICurrentOrganizadorAccessor currentOrganizador,
        IHttpContextAccessor httpContextAccessor,
        IImageStorageService storage)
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

    private static string? NormalizarDificultad(string? dificultad)
    {
        if (string.IsNullOrWhiteSpace(dificultad)) return null;
        return dificultad.Trim().ToLowerInvariant();
    }

    private static string? NormalizarEstado(string? estado)
    {
        if (string.IsNullOrWhiteSpace(estado)) return null;
        return estado.Trim().ToLowerInvariant();
    }

    private string ResolverImagenUrl(Pregunta p)
    {
        if (p.ImagenVariantes != null && p.ImagenVariantes.Count > 0)
        {
            if (p.ImagenVariantes.TryGetValue("webp", out var wk)) return _storage.GetPublicUrl(wk);
            if (p.ImagenVariantes.TryGetValue("thumb", out var tk)) return _storage.GetPublicUrl(tk);
            if (p.ImagenVariantes.TryGetValue("original", out var ok)) return _storage.GetPublicUrl(ok);
            return _storage.GetPublicUrl(p.ImagenVariantes.Values.First());
        }
        if (!string.IsNullOrWhiteSpace(p.ImagenObjectKey))
            return _storage.GetPublicUrl(p.ImagenObjectKey!);
        return p.ImagenUrl ?? string.Empty;
    }

    private PreguntaResponse Map(Pregunta p)
    {
        var imagenUrlResuelta = ResolverImagenUrl(p);
        // If neither minio nor externa, return null to keep DTO nullable
        string? imagenUrlFinal = string.IsNullOrWhiteSpace(imagenUrlResuelta) ? null : imagenUrlResuelta;
        // Preserve null if no image at all
        if (p.ImagenUrl == null && p.ImagenObjectKey == null && (p.ImagenVariantes == null || p.ImagenVariantes.Count == 0))
            imagenUrlFinal = null;

        return new(
            p.Id,
            p.OrganizadorId,
            p.Enunciado,
            p.Opciones.ToList().AsReadOnly(),
            p.CorrectaIdx,
            p.Categoria,
            p.Dificultad,
            p.Estado,
            p.Explicacion,
            imagenUrlFinal,
            p.CreatedAt,
            p.UpdatedAt);
    }

    private static EventoPreguntaResponse MapEventoPregunta(EventoPregunta ep) => new(
        ep.PreguntaId,
        ep.Orden,
        ep.SnapshotEnunciado,
        ep.SnapshotOpciones.ToList().AsReadOnly(),
        ep.SnapshotCorrectaIdx,
        ep.SnapshotCategoria,
        ep.SnapshotDificultad,
        ep.CreatedAt);

    public async Task<PreguntaResponse> CrearAsync(CrearPreguntaRequest request, CancellationToken ct = default)
    {
        var organizadorId = CurrentOrganizadorId;
        if (organizadorId is null)
        {
            throw new OrganizadorNoEncontradoException(0);
        }

        var categoria = NormalizarCategoria(request.Categoria);
        var dificultad = NormalizarDificultad(request.Dificultad);
        var estado = NormalizarEstado(request.Estado) ?? "publicada";

        // validar opciones/correctaIdx ya cubierto por DataAnnotations pero reforzamos
        var opciones = request.Opciones.Select(o => o.Trim()).ToList();
        var correctaIdx = request.CorrectaIdx!.Value;

        var now = DateTime.UtcNow;
        var pregunta = new Pregunta
        {
            OrganizadorId = organizadorId.Value,
            Enunciado = request.Enunciado.Trim(),
            Opciones = opciones,
            CorrectaIdx = correctaIdx,
            Categoria = categoria,
            Dificultad = dificultad ?? "medio",
            Estado = estado,
            Explicacion = string.IsNullOrWhiteSpace(request.Explicacion) ? null : request.Explicacion.Trim(),
            ImagenUrl = string.IsNullOrWhiteSpace(request.ImagenUrl) ? null : request.ImagenUrl.Trim(),
            CreatedAt = now,
            UpdatedAt = now,
            EventoId = null
        };

        _db.Preguntas.Add(pregunta);
        await _db.SaveChangesAsync(ct);
        return Map(pregunta);
    }

    public async Task<PreguntaListResponse> ListarAsync(string? buscar, string? categoria, string? dificultad, string? estado, int page, int pageSize, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        if (pageSize == 0) pageSize = 20;

        IQueryable<Pregunta> query;
        if (EsPlatformAdmin())
        {
            query = _db.Preguntas.IgnoreQueryFilters().AsNoTracking();
        }
        else
        {
            query = _db.Preguntas.AsNoTracking();
        }

        if (!string.IsNullOrWhiteSpace(buscar))
        {
            var term = buscar.Trim().ToLowerInvariant();
            query = query.Where(p => p.Enunciado.ToLower().Contains(term)
                                     || (p.Categoria != null && p.Categoria.ToLower().Contains(term)));
        }

        if (!string.IsNullOrWhiteSpace(categoria))
        {
            var cat = categoria.Trim().ToLowerInvariant();
            query = query.Where(p => p.Categoria != null && p.Categoria.ToLower() == cat);
        }

        if (!string.IsNullOrWhiteSpace(dificultad))
        {
            var dif = dificultad.Trim().ToLowerInvariant();
            query = query.Where(p => p.Dificultad != null && p.Dificultad.ToLower() == dif);
        }

        if (!string.IsNullOrWhiteSpace(estado))
        {
            var est = estado.Trim().ToLowerInvariant();
            query = query.Where(p => p.Estado != null && p.Estado.ToLower() == est);
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderBy(p => p.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new PreguntaListResponse(items.Select(Map).ToList(), total, page, pageSize);
    }

    public async Task<PreguntaResponse?> ObtenerPorIdAsync(int id, CancellationToken ct = default)
    {
        IQueryable<Pregunta> query = EsPlatformAdmin()
            ? _db.Preguntas.IgnoreQueryFilters().AsNoTracking()
            : _db.Preguntas.AsNoTracking();

        var pregunta = await query.FirstOrDefaultAsync(p => p.Id == id, ct);
        return pregunta is null ? null : Map(pregunta);
    }

    public async Task<PreguntaResponse?> ActualizarAsync(int id, ActualizarPreguntaRequest request, CancellationToken ct = default)
    {
        IQueryable<Pregunta> baseQuery = EsPlatformAdmin()
            ? _db.Preguntas.IgnoreQueryFilters()
            : _db.Preguntas;

        var pregunta = await baseQuery.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (pregunta is null) return null;

        if (request.Enunciado is not null)
        {
            if (string.IsNullOrWhiteSpace(request.Enunciado) || request.Enunciado.Length > 2000)
                throw new FormatoInvalidoException("enunciado_invalido");
            pregunta.Enunciado = request.Enunciado.Trim();
        }

        if (request.Opciones is not null)
        {
            var opts = request.Opciones;
            if (opts.Count < 2 || opts.Count > 5)
                throw new FormatoInvalidoException("opciones_invalidas");
            for (var i = 0; i < opts.Count; i++)
            {
                var op = opts[i];
                if (string.IsNullOrWhiteSpace(op) || op.Length > 500)
                    throw new FormatoInvalidoException($"opcion_{i + 1}_invalida");
            }

            // validar correcta_idx si viene en el mismo request
            if (request.CorrectaIdx.HasValue)
            {
                if (request.CorrectaIdx.Value < 0 || request.CorrectaIdx.Value >= opts.Count)
                    throw new FormatoInvalidoException("correcta_idx_fuera_de_rango");
                pregunta.CorrectaIdx = request.CorrectaIdx.Value;
            }
            else
            {
                // si no viene correcta_idx, validar que el existente siga en rango
                if (pregunta.CorrectaIdx < 0 || pregunta.CorrectaIdx >= opts.Count)
                    throw new FormatoInvalidoException("correcta_idx_fuera_de_rango");
            }

            pregunta.Opciones = opts.Select(o => o.Trim()).ToList();
        }
        else if (request.CorrectaIdx.HasValue)
        {
            // solo correcta_idx sin nuevas opciones: validar contra opciones existentes
            if (request.CorrectaIdx.Value < 0 || request.CorrectaIdx.Value >= pregunta.Opciones.Count)
                throw new FormatoInvalidoException("correcta_idx_fuera_de_rango");
            pregunta.CorrectaIdx = request.CorrectaIdx.Value;
        }

        if (request.Categoria is not null)
        {
            var cat = request.Categoria.Trim();
            if (cat.Length > 100) throw new FormatoInvalidoException("categoria_muy_larga");
            pregunta.Categoria = string.IsNullOrWhiteSpace(cat) ? null : cat;
        }

        if (request.Dificultad is not null)
        {
            if (!string.IsNullOrWhiteSpace(request.Dificultad))
            {
                var d = request.Dificultad.Trim().ToLowerInvariant();
                if (d != "facil" && d != "medio" && d != "dificil")
                    throw new FormatoInvalidoException("dificultad_invalida");
                pregunta.Dificultad = d;
            }
            else
            {
                pregunta.Dificultad = null;
            }
        }

        if (request.Estado is not null)
        {
            if (!string.IsNullOrWhiteSpace(request.Estado))
            {
                var e = request.Estado.Trim().ToLowerInvariant();
                if (e != "borrador" && e != "publicada" && e != "archivada")
                    throw new FormatoInvalidoException("estado_invalido");
                pregunta.Estado = e;
            }
            else
            {
                pregunta.Estado = null;
            }
        }

        if (request.Explicacion is not null)
        {
            var exp = request.Explicacion.Trim();
            if (exp.Length > 2000) throw new FormatoInvalidoException("explicacion_muy_larga");
            pregunta.Explicacion = string.IsNullOrWhiteSpace(exp) ? null : exp;
        }

        if (request.ImagenUrl is not null)
        {
            var url = request.ImagenUrl.Trim();
            if (!string.IsNullOrWhiteSpace(url))
            {
                if (url.Length > 2048) throw new FormatoInvalidoException("imagen_url_muy_larga");
                if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
                    throw new FormatoInvalidoException("imagen_url_invalida");
                pregunta.ImagenUrl = url;
            }
            else
            {
                pregunta.ImagenUrl = null;
            }
        }

        pregunta.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return Map(pregunta);
    }

    public async Task<bool> EliminarAsync(int id, CancellationToken ct = default)
    {
        IQueryable<Pregunta> baseQuery = EsPlatformAdmin()
            ? _db.Preguntas.IgnoreQueryFilters()
            : _db.Preguntas;

        var pregunta = await baseQuery.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (pregunta is null) return false;

        _db.Preguntas.Remove(pregunta);
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<ImportarPreguntasResponse> ImportarAsync(Stream fileStream, string? contentType, long length, CancellationToken ct = default)
    {
        var organizadorId = CurrentOrganizadorId;
        if (organizadorId is null)
            throw new OrganizadorNoEncontradoException(0);

        // validar MIME
        if (string.IsNullOrWhiteSpace(contentType) || !contentType.Trim().ToLowerInvariant().StartsWith("text/csv"))
            throw new FormatoInvalidoException("formato_invalido");

        if (length > 2 * 1024 * 1024)
            throw new ArchivoMuyGrandeException("archivo_muy_grande");

        // leer contenido
        using var reader = new StreamReader(fileStream, System.Text.Encoding.UTF8, leaveOpen: true);
        var content = await reader.ReadToEndAsync(ct);

        if (string.IsNullOrWhiteSpace(content))
            return new ImportarPreguntasResponse(0, 0, Array.Empty<ImportarPreguntaError>());

        // normalizar line endings y split
        var rawLines = content.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
        // filtrar lineas vacias al final pero mantener conteo? si ultimas lineas vacias no cuentan como filas
        var lines = rawLines.Where(l => !string.IsNullOrWhiteSpace(l) || l == rawLines[0]).ToList();
        // si el archivo termina con newline, rawLines tendra ultimo elemento vacio; lo ignoramos
        if (lines.Count > 0 && string.IsNullOrWhiteSpace(lines[^1]))
            lines.RemoveAt(lines.Count - 1);

        if (lines.Count == 0)
            return new ImportarPreguntasResponse(0, 0, Array.Empty<ImportarPreguntaError>());

        var headerLine = lines[0];
        var headerFields = ParseCsvLine(headerLine).Select(h => h.Trim().ToLowerInvariant()).ToList();

        var required = new[] { "enunciado", "opciones", "correcta_idx" };
        foreach (var req in required)
        {
            if (!headerFields.Contains(req))
                throw new FormatoInvalidoException($"cabecera_invalida: falta {req}");
        }

        int idxEnunciado = headerFields.IndexOf("enunciado");
        int idxOpciones = headerFields.IndexOf("opciones");
        int idxCorrecta = headerFields.IndexOf("correcta_idx");
        int idxCategoria = headerFields.IndexOf("categoria");
        int idxDificultad = headerFields.IndexOf("dificultad");
        int idxExplicacion = headerFields.IndexOf("explicacion");
        int idxEstado = headerFields.IndexOf("estado");
        int idxImagen = headerFields.IndexOf("imagen_url");

        int total = lines.Count - 1;
        if (total > 1000)
            throw new ArchivoMuyGrandeException("archivo_muy_grande");
        if (total == 0)
            return new ImportarPreguntasResponse(0, 0, Array.Empty<ImportarPreguntaError>());

        var errores = new List<ImportarPreguntaError>();
        var validas = new List<Pregunta>();
        var now = DateTime.UtcNow;

        for (int i = 1; i < lines.Count; i++)
        {
            var line = lines[i];
            if (string.IsNullOrWhiteSpace(line))
                continue;

            var fields = ParseCsvLine(line);
            // si la linea tiene menos campos que header, reportar error
            if (fields.Count != headerFields.Count)
            {
                errores.Add(new ImportarPreguntaError(i + 1, "columnas_no_coinciden"));
                continue;
            }

            string enunciado = idxEnunciado >= 0 ? fields[idxEnunciado].Trim() : "";
            string opcionesRaw = idxOpciones >= 0 ? fields[idxOpciones].Trim() : "";
            string correctaRaw = idxCorrecta >= 0 ? fields[idxCorrecta].Trim() : "";
            string categoriaRaw = idxCategoria >= 0 ? fields[idxCategoria].Trim() : "";
            string dificultadRaw = idxDificultad >= 0 ? fields[idxDificultad].Trim() : "";
            string explicacionRaw = idxExplicacion >= 0 ? fields[idxExplicacion].Trim() : "";
            string estadoRaw = idxEstado >= 0 ? fields[idxEstado].Trim() : "";
            string imagenRaw = idxImagen >= 0 ? fields[idxImagen].Trim() : "";

            // validar enunciado
            if (string.IsNullOrWhiteSpace(enunciado) || enunciado.Length > 2000)
            {
                errores.Add(new ImportarPreguntaError(i + 1, "enunciado_invalido"));
                continue;
            }

            // opciones pipe-separated
            if (string.IsNullOrWhiteSpace(opcionesRaw))
            {
                errores.Add(new ImportarPreguntaError(i + 1, "opciones_invalidas"));
                continue;
            }
            var opciones = opcionesRaw.Split('|').Select(o => o.Trim()).Where(o => !string.IsNullOrWhiteSpace(o)).ToList();
            if (opciones.Count < 2 || opciones.Count > 5)
            {
                errores.Add(new ImportarPreguntaError(i + 1, "opciones_invalidas"));
                continue;
            }
            bool opcionesMal = false;
            foreach (var op in opciones)
            {
                if (op.Length > 500)
                {
                    errores.Add(new ImportarPreguntaError(i + 1, "opcion_muy_larga"));
                    opcionesMal = true;
                    break;
                }
            }
            if (opcionesMal) continue;

            if (!int.TryParse(correctaRaw, out var correctaIdx))
            {
                errores.Add(new ImportarPreguntaError(i + 1, "correcta_idx_invalida"));
                continue;
            }
            if (correctaIdx < 0 || correctaIdx >= opciones.Count)
            {
                errores.Add(new ImportarPreguntaError(i + 1, "correcta_idx_fuera_de_rango"));
                continue;
            }

            string? categoria = null;
            if (!string.IsNullOrWhiteSpace(categoriaRaw))
            {
                if (categoriaRaw.Length > 100)
                {
                    errores.Add(new ImportarPreguntaError(i + 1, "categoria_muy_larga"));
                    continue;
                }
                categoria = categoriaRaw;
            }

            string? dificultad = null;
            if (!string.IsNullOrWhiteSpace(dificultadRaw))
            {
                var d = dificultadRaw.ToLowerInvariant();
                if (d != "facil" && d != "medio" && d != "dificil")
                {
                    errores.Add(new ImportarPreguntaError(i + 1, "dificultad_invalida"));
                    continue;
                }
                dificultad = d;
            }

            if (!string.IsNullOrWhiteSpace(explicacionRaw) && explicacionRaw.Length > 2000)
            {
                errores.Add(new ImportarPreguntaError(i + 1, "explicacion_muy_larga"));
                continue;
            }

            string? estado = null;
            if (!string.IsNullOrWhiteSpace(estadoRaw))
            {
                var e = estadoRaw.ToLowerInvariant();
                if (e != "borrador" && e != "publicada" && e != "archivada")
                {
                    errores.Add(new ImportarPreguntaError(i + 1, "estado_invalido"));
                    continue;
                }
                estado = e;
            }

            string? imagenUrl = null;
            if (!string.IsNullOrWhiteSpace(imagenRaw))
            {
                if (imagenRaw.Length > 2048)
                {
                    errores.Add(new ImportarPreguntaError(i + 1, "imagen_url_muy_larga"));
                    continue;
                }
                if (!Uri.TryCreate(imagenRaw, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
                {
                    errores.Add(new ImportarPreguntaError(i + 1, "imagen_url_invalida"));
                    continue;
                }
                imagenUrl = imagenRaw;
            }

            var pregunta = new Pregunta
            {
                OrganizadorId = organizadorId.Value,
                Enunciado = enunciado,
                Opciones = opciones,
                CorrectaIdx = correctaIdx,
                Categoria = categoria,
                Dificultad = dificultad ?? "medio",
                Estado = estado ?? "publicada",
                Explicacion = string.IsNullOrWhiteSpace(explicacionRaw) ? null : explicacionRaw,
                ImagenUrl = imagenUrl,
                CreatedAt = now,
                UpdatedAt = now,
                EventoId = null
            };
            validas.Add(pregunta);
        }

        if (validas.Count > 0)
        {
            // transaccion si relational
            if (_db.Database.IsRelational())
            {
                await using var tx = await _db.Database.BeginTransactionAsync(ct);
                _db.Preguntas.AddRange(validas);
                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
            }
            else
            {
                _db.Preguntas.AddRange(validas);
                await _db.SaveChangesAsync(ct);
            }
        }

        return new ImportarPreguntasResponse(total, validas.Count, errores);
    }

    private static List<string> ParseCsvLine(string line)
    {
        var fields = new List<string>();
        var current = new System.Text.StringBuilder();
        bool inQuotes = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                {
                    // escaped quote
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
        // trim surrounding quotes and whitespace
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

    public async Task<IReadOnlyList<EventoPreguntaResponse>> SeleccionarAsync(int eventoId, SeleccionPreguntasRequest request, CancellationToken ct = default)
    {
        if (request.Cantidad < 15 || request.Cantidad > 20)
            throw new FormatoInvalidoException("cantidad_fuera_de_rango");

        if (!string.IsNullOrWhiteSpace(request.Dificultad))
        {
            var d = request.Dificultad.Trim().ToLowerInvariant();
            if (d != "facil" && d != "medio" && d != "dificil")
                throw new FormatoInvalidoException("dificultad_invalida");
        }

        var evento = await _db.Eventos.IgnoreQueryFilters()
            .FirstOrDefaultAsync(e => e.Id == eventoId, ct);
        if (evento is null)
            throw new EventoNoEncontradoException(eventoId);

        if (!EsPlatformAdmin())
        {
            if (CurrentOrganizadorId is null || evento.OrganizadorId != CurrentOrganizadorId.Value)
                throw new EventoNoEncontradoException(eventoId);
        }

        if (evento.PreguntasCongeladas)
            throw new PreguntasCongeladasException(eventoId);

        // validar estado no en_vivo/finalizado/archivado/cancelado (task wording)
        if (evento.Estado is EstadoEvento.EnVivo or EstadoEvento.Finalizado or EstadoEvento.Archivado or EstadoEvento.Cancelado)
            throw new EventoNoDisponibleException(eventoId, evento.Estado);

        // obtener banco filtrado
        IQueryable<Pregunta> bancoQuery;
        if (EsPlatformAdmin())
        {
            bancoQuery = _db.Preguntas.IgnoreQueryFilters().AsNoTracking()
                .Where(p => p.OrganizadorId == evento.OrganizadorId);
        }
        else
        {
            bancoQuery = _db.Preguntas.AsNoTracking();
        }

        if (!string.IsNullOrWhiteSpace(request.Categoria))
        {
            var cat = request.Categoria.Trim().ToLowerInvariant();
            bancoQuery = bancoQuery.Where(p => p.Categoria != null && p.Categoria.ToLower() == cat);
        }

        if (!string.IsNullOrWhiteSpace(request.Dificultad))
        {
            var dif = request.Dificultad.Trim().ToLowerInvariant();
            bancoQuery = bancoQuery.Where(p => p.Dificultad != null && p.Dificultad.ToLower() == dif);
        }

        var banco = await bancoQuery.ToListAsync(ct);

        if (banco.Count < request.Cantidad)
            throw new SeleccionInsuficienteException(eventoId, banco.Count, request.Cantidad);

        // shuffle equilibrado por grupos
        var grupos = banco
            .GroupBy(p => $"{p.Categoria?.ToLowerInvariant() ?? "__null"}|{p.Dificultad?.ToLowerInvariant() ?? "__null"}")
            .Select(g => g.OrderBy(_ => Random.Shared.Next()).ToList())
            .ToList();

        // round-robin
        var queues = grupos.Select(g => new Queue<Pregunta>(g)).ToList();
        var seleccionadas = new List<Pregunta>();
        int gi = 0;
        int emptyStreak = 0;
        while (seleccionadas.Count < request.Cantidad)
        {
            if (queues.Count == 0) break;
            var q = queues[gi % queues.Count];
            if (q.Count > 0)
            {
                seleccionadas.Add(q.Dequeue());
                emptyStreak = 0;
            }
            else
            {
                emptyStreak++;
                if (emptyStreak >= queues.Count) break; // todas vacias
            }
            gi++;
            if (gi > 10000) break;
        }

        // fallback: si por redondeo no llenamos (pocos grupos), completar con shuffle restante
        if (seleccionadas.Count < request.Cantidad)
        {
            var restantes = banco.Except(seleccionadas).OrderBy(_ => Random.Shared.Next()).Take(request.Cantidad - seleccionadas.Count);
            seleccionadas.AddRange(restantes);
        }

        // asegurar sin repetir y cantidad exacta
        seleccionadas = seleccionadas.DistinctBy(p => p.Id).Take(request.Cantidad).ToList();
        if (seleccionadas.Count < request.Cantidad)
            throw new SeleccionInsuficienteException(eventoId, banco.Count, request.Cantidad);

        var now = DateTime.UtcNow;

        // transaccion: borrar previas y crear nuevas
        if (_db.Database.IsRelational())
        {
            await using var tx = await _db.Database.BeginTransactionAsync(ct);
            var previas = await _db.EventoPreguntas.Where(ep => ep.EventoId == eventoId).ToListAsync(ct);
            if (previas.Count > 0)
            {
                _db.EventoPreguntas.RemoveRange(previas);
                await _db.SaveChangesAsync(ct);
            }

            var nuevas = seleccionadas.Select((p, idx) => new EventoPregunta
            {
                EventoId = eventoId,
                PreguntaId = p.Id,
                Orden = idx,
                SnapshotEnunciado = p.Enunciado,
                SnapshotOpciones = new List<string>(p.Opciones),
                SnapshotCorrectaIdx = p.CorrectaIdx,
                SnapshotCategoria = p.Categoria,
                SnapshotDificultad = p.Dificultad,
                CreatedAt = now
            }).ToList();

            _db.EventoPreguntas.AddRange(nuevas);
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            return nuevas.OrderBy(n => n.Orden).Select(MapEventoPregunta).ToList();
        }
        else
        {
            var previas = await _db.EventoPreguntas.Where(ep => ep.EventoId == eventoId).ToListAsync(ct);
            if (previas.Count > 0)
            {
                _db.EventoPreguntas.RemoveRange(previas);
                await _db.SaveChangesAsync(ct);
            }

            var nuevas = seleccionadas.Select((p, idx) => new EventoPregunta
            {
                EventoId = eventoId,
                PreguntaId = p.Id,
                Orden = idx,
                SnapshotEnunciado = p.Enunciado,
                SnapshotOpciones = new List<string>(p.Opciones),
                SnapshotCorrectaIdx = p.CorrectaIdx,
                SnapshotCategoria = p.Categoria,
                SnapshotDificultad = p.Dificultad,
                CreatedAt = now
            }).ToList();

            _db.EventoPreguntas.AddRange(nuevas);
            await _db.SaveChangesAsync(ct);
            return nuevas.OrderBy(n => n.Orden).Select(MapEventoPregunta).ToList();
        }
    }

    public async Task<IReadOnlyList<EventoPreguntaResponse>> ListarPorEventoAsync(int eventoId, CancellationToken ct = default)
    {
        var evento = await _db.Eventos.IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == eventoId, ct);
        if (evento is null)
            throw new EventoNoEncontradoException(eventoId);

        if (!EsPlatformAdmin())
        {
            if (CurrentOrganizadorId is null || evento.OrganizadorId != CurrentOrganizadorId.Value)
                throw new EventoNoEncontradoException(eventoId);
        }

        var lista = await _db.EventoPreguntas
            .AsNoTracking()
            .Where(ep => ep.EventoId == eventoId)
            .OrderBy(ep => ep.Orden)
            .ToListAsync(ct);

        return lista.Select(MapEventoPregunta).ToList();
    }

    public async Task<bool> QuitarAsync(int eventoId, int preguntaId, CancellationToken ct = default)
    {
        var evento = await _db.Eventos.IgnoreQueryFilters()
            .FirstOrDefaultAsync(e => e.Id == eventoId, ct);
        if (evento is null)
            throw new EventoNoEncontradoException(eventoId);

        if (!EsPlatformAdmin())
        {
            if (CurrentOrganizadorId is null || evento.OrganizadorId != CurrentOrganizadorId.Value)
                throw new EventoNoEncontradoException(eventoId);
        }

        if (evento.PreguntasCongeladas)
            throw new PreguntasCongeladasException(eventoId);

        if (evento.Estado is EstadoEvento.EnVivo or EstadoEvento.Finalizado or EstadoEvento.Archivado or EstadoEvento.Cancelado)
            throw new EventoNoDisponibleException(eventoId, evento.Estado);

        var ep = await _db.EventoPreguntas
            .FirstOrDefaultAsync(x => x.EventoId == eventoId && x.PreguntaId == preguntaId, ct);
        if (ep is null) return false;

        _db.EventoPreguntas.Remove(ep);
        await _db.SaveChangesAsync(ct);

        // reindexar orden de las restantes
        var restantes = await _db.EventoPreguntas
            .Where(x => x.EventoId == eventoId)
            .OrderBy(x => x.Orden)
            .ToListAsync(ct);

        for (int i = 0; i < restantes.Count; i++)
        {
            restantes[i].Orden = i;
        }
        if (restantes.Count > 0)
            await _db.SaveChangesAsync(ct);

        return true;
    }

    public async Task<IReadOnlyList<EventoPreguntaResponse>> ReordenarAsync(int eventoId, ReordenarPreguntasRequest request, CancellationToken ct = default)
    {
        if (request.PreguntaIds is null || request.PreguntaIds.Count == 0)
            throw new OrdenInvalidoException("orden_invalido");

        var evento = await _db.Eventos.IgnoreQueryFilters()
            .FirstOrDefaultAsync(e => e.Id == eventoId, ct);
        if (evento is null)
            throw new EventoNoEncontradoException(eventoId);

        if (!EsPlatformAdmin())
        {
            if (CurrentOrganizadorId is null || evento.OrganizadorId != CurrentOrganizadorId.Value)
                throw new EventoNoEncontradoException(eventoId);
        }

        if (evento.PreguntasCongeladas)
            throw new PreguntasCongeladasException(eventoId);

        if (evento.Estado is EstadoEvento.EnVivo or EstadoEvento.Finalizado or EstadoEvento.Archivado or EstadoEvento.Cancelado)
            throw new EventoNoDisponibleException(eventoId, evento.Estado);

        var existentes = await _db.EventoPreguntas
            .Where(ep => ep.EventoId == eventoId)
            .ToListAsync(ct);

        if (existentes.Count == 0)
            throw new OrdenInvalidoException("orden_invalido");

        if (request.PreguntaIds.Count != existentes.Count)
            throw new OrdenInvalidoException("orden_invalido");

        var setExistentes = new HashSet<int>(existentes.Select(e => e.PreguntaId));
        var setRequest = new HashSet<int>(request.PreguntaIds);
        if (!setExistentes.SetEquals(setRequest))
            throw new OrdenInvalidoException("orden_invalido");

        if (request.PreguntaIds.Distinct().Count() != request.PreguntaIds.Count)
            throw new OrdenInvalidoException("orden_invalido");

        // asignar orden según indice del array recibido
        var dict = existentes.ToDictionary(e => e.PreguntaId);
        for (int i = 0; i < request.PreguntaIds.Count; i++)
        {
            var pid = request.PreguntaIds[i];
            dict[pid].Orden = i;
        }

        await _db.SaveChangesAsync(ct);

        var ordenadas = await _db.EventoPreguntas
            .AsNoTracking()
            .Where(ep => ep.EventoId == eventoId)
            .OrderBy(ep => ep.Orden)
            .ToListAsync(ct);

        return ordenadas.Select(MapEventoPregunta).ToList();
    }

    public async Task<EventoPreguntaResponse> AgregarAsync(int eventoId, int preguntaId, CancellationToken ct = default)
    {
        var evento = await _db.Eventos.IgnoreQueryFilters()
            .FirstOrDefaultAsync(e => e.Id == eventoId, ct);
        if (evento is null)
            throw new EventoNoEncontradoException(eventoId);

        if (!EsPlatformAdmin())
        {
            if (CurrentOrganizadorId is null || evento.OrganizadorId != CurrentOrganizadorId.Value)
                throw new EventoNoEncontradoException(eventoId);
        }

        if (evento.PreguntasCongeladas)
            throw new PreguntasCongeladasException(eventoId);

        if (evento.Estado is EstadoEvento.EnVivo or EstadoEvento.Finalizado or EstadoEvento.Archivado or EstadoEvento.Cancelado)
            throw new EventoNoDisponibleException(eventoId, evento.Estado);

        // validar pregunta existe y pertenece al organizador del evento
        IQueryable<Pregunta> preguntaQuery = EsPlatformAdmin()
            ? _db.Preguntas.IgnoreQueryFilters().AsNoTracking()
            : _db.Preguntas.AsNoTracking();

        var pregunta = await preguntaQuery.FirstOrDefaultAsync(p => p.Id == preguntaId, ct);
        if (pregunta is null)
            throw new PreguntaNoEncontradaException(preguntaId);

        if (!EsPlatformAdmin() && pregunta.OrganizadorId != evento.OrganizadorId)
            throw new PreguntaNoEncontradaException(preguntaId);
        if (EsPlatformAdmin() && pregunta.OrganizadorId != evento.OrganizadorId)
            throw new PreguntaNoEncontradaException(preguntaId);

        var yaExiste = await _db.EventoPreguntas
            .AnyAsync(ep => ep.EventoId == eventoId && ep.PreguntaId == preguntaId, ct);
        if (yaExiste)
            throw new FormatoInvalidoException("pregunta_ya_seleccionada");

        var count = await _db.EventoPreguntas.CountAsync(ep => ep.EventoId == eventoId, ct);
        if (count >= 20)
            throw new FormatoInvalidoException("seleccion_completa");

        var maxOrden = await _db.EventoPreguntas
            .Where(ep => ep.EventoId == eventoId)
            .MaxAsync(ep => (int?)ep.Orden, ct);
        var nuevoOrden = (maxOrden ?? -1) + 1;

        var ep = new EventoPregunta
        {
            EventoId = eventoId,
            PreguntaId = pregunta.Id,
            Orden = nuevoOrden,
            SnapshotEnunciado = pregunta.Enunciado,
            SnapshotOpciones = new List<string>(pregunta.Opciones),
            SnapshotCorrectaIdx = pregunta.CorrectaIdx,
            SnapshotCategoria = pregunta.Categoria,
            SnapshotDificultad = pregunta.Dificultad,
            CreatedAt = DateTime.UtcNow
        };

        _db.EventoPreguntas.Add(ep);
        await _db.SaveChangesAsync(ct);
        return MapEventoPregunta(ep);
    }

    public async Task ConfirmarAsync(int eventoId, CancellationToken ct = default)
    {
        var evento = await _db.Eventos.IgnoreQueryFilters()
            .FirstOrDefaultAsync(e => e.Id == eventoId, ct);
        if (evento is null)
            throw new EventoNoEncontradoException(eventoId);

        if (!EsPlatformAdmin())
        {
            if (CurrentOrganizadorId is null || evento.OrganizadorId != CurrentOrganizadorId.Value)
                throw new EventoNoEncontradoException(eventoId);
        }

        if (evento.PreguntasCongeladas)
            throw new PreguntasCongeladasException(eventoId);

        if (evento.Estado is EstadoEvento.EnVivo or EstadoEvento.Finalizado or EstadoEvento.Archivado or EstadoEvento.Cancelado)
            throw new EventoNoDisponibleException(eventoId, evento.Estado);

        var tieneSeleccion = await _db.EventoPreguntas.AnyAsync(ep => ep.EventoId == eventoId, ct);
        if (!tieneSeleccion)
            throw new FormatoInvalidoException("seleccion_vacia");

        evento.PreguntasCongeladas = true;
        evento.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
    }
}
