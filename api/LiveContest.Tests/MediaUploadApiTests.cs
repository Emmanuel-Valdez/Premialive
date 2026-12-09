using System.Net;
using System.Text;
using System.Text.Json;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Formats.Jpeg;

namespace LiveContest.Tests;

public class MediaUploadApiTests
{
    private static string ToSnake(string name)
    {
        if (string.IsNullOrEmpty(name)) return name;
        var sb = new StringBuilder();
        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            if (char.IsUpper(c))
            {
                if (i > 0) sb.Append('_');
                sb.Append(char.ToLowerInvariant(c));
            }
            else if (char.IsDigit(c))
            {
                if (i > 0 && !char.IsDigit(name[i - 1]) && sb.Length > 0 && sb[^1] != '_')
                    sb.Append('_');
                sb.Append(c);
            }
            else sb.Append(c);
        }
        return sb.ToString();
    }

    private static int GetInt(JsonElement el, string name)
    {
        if (el.TryGetProperty(name, out var a) && a.TryGetInt32(out var va)) return va;
        var snake = ToSnake(name);
        if (el.TryGetProperty(snake, out var b) && b.TryGetInt32(out var vb)) return vb;
        var pascal = char.ToUpper(name[0]) + name[1..];
        if (el.TryGetProperty(pascal, out var c) && c.TryGetInt32(out var vc)) return vc;
        var camel = char.ToLower(name[0]) + name[1..];
        if (el.TryGetProperty(camel, out var d) && d.TryGetInt32(out var vd)) return vd;
        return 0;
    }

    private static string GetString(JsonElement el, string name)
    {
        if (el.TryGetProperty(name, out var a) && a.ValueKind == JsonValueKind.String) return a.GetString() ?? "";
        var snake = ToSnake(name);
        if (el.TryGetProperty(snake, out var b) && b.ValueKind == JsonValueKind.String) return b.GetString() ?? "";
        var pascal = char.ToUpper(name[0]) + name[1..];
        if (el.TryGetProperty(pascal, out var c) && c.ValueKind == JsonValueKind.String) return c.GetString() ?? "";
        var camel = char.ToLower(name[0]) + name[1..];
        if (el.TryGetProperty(camel, out var d) && d.ValueKind == JsonValueKind.String) return d.GetString() ?? "";
        return "";
    }

    private static JsonElement GetVariantes(JsonElement el)
    {
        if (el.TryGetProperty("variantes", out var v)) return v;
        if (el.TryGetProperty("Variantes", out var v2)) return v2;
        return default;
    }

    private static byte[] GenerarJpegGrande(int ancho, int alto)
    {
        using var img = new Image<Rgba32>(ancho, alto);
        // relleno blanco
        img.ProcessPixelRows(accessor =>
        {
            for (int y = 0; y < accessor.Height; y++)
            {
                var row = accessor.GetRowSpan(y);
                for (int x = 0; x < row.Length; x++)
                    row[x] = new Rgba32(200, 200, 200, 255);
            }
        });
        using var ms = new MemoryStream();
        img.Save(ms, new JpegEncoder { Quality = 80 });
        return ms.ToArray();
    }

    private static byte[] GenerarJpegValidoLocal(int ancho = 100, int alto = 100)
    {
        using var img = new Image<Rgba32>(ancho, alto);
        img.ProcessPixelRows(accessor =>
        {
            for (int y = 0; y < accessor.Height; y++)
            {
                var row = accessor.GetRowSpan(y);
                for (int x = 0; x < row.Length; x++)
                    row[x] = new Rgba32(120, 180, 200, 255);
            }
        });
        using var ms = new MemoryStream();
        img.Save(ms, new JpegEncoder { Quality = 80 });
        return ms.ToArray();
    }

    private static byte[] GenerarPngValidoLocal(int ancho = 100, int alto = 100)
    {
        using var img = new Image<Rgba32>(ancho, alto);
        img.ProcessPixelRows(accessor =>
        {
            for (int y = 0; y < accessor.Height; y++)
            {
                var row = accessor.GetRowSpan(y);
                for (int x = 0; x < row.Length; x++)
                    row[x] = new Rgba32(100, 150, 100, 255);
            }
        });
        using var ms = new MemoryStream();
        img.Save(ms, new SixLabors.ImageSharp.Formats.Png.PngEncoder());
        return ms.ToArray();
    }

    private static byte[] GenerarWebPValidoLocal(int ancho = 100, int alto = 100)
    {
        using var img = new Image<Rgba32>(ancho, alto);
        img.ProcessPixelRows(accessor =>
        {
            for (int y = 0; y < accessor.Height; y++)
            {
                var row = accessor.GetRowSpan(y);
                for (int x = 0; x < row.Length; x++)
                    row[x] = new Rgba32(180, 120, 120, 255);
            }
        });
        using var ms = new MemoryStream();
        img.Save(ms, new SixLabors.ImageSharp.Formats.Webp.WebpEncoder { Quality = 80 });
        return ms.ToArray();
    }

    private static async Task<(HttpClient auth, int elementoId)> CrearOrganizadorConElementoAsync(LiveContestFactory factory)
    {
        var client = factory.CreateClient();
        var (auth, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var elem = await TestAuthHelper.CrearElementoAsync(auth, nombre: $"Elem {Guid.NewGuid():N}"[..8], categoria: "remeras", estado: "activo");
        var id = GetInt(elem, "id");
        return (auth, id);
    }

    private static void AssertVariantesValidas(JsonElement json)
    {
        var variantes = GetVariantes(json);
        Assert.True(variantes.ValueKind == JsonValueKind.Object, "variantes debe ser object");
        Assert.True(variantes.TryGetProperty("webp", out var webp) && webp.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(webp.GetString()), "webp no vacio");
        Assert.True(variantes.TryGetProperty("thumb", out var thumb) && thumb.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(thumb.GetString()), "thumb no vacio");
        Assert.True(variantes.TryGetProperty("original", out var orig) && orig.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(orig.GetString()), "original no vacio");
        var urlPublica = GetString(json, "url_publica");
        if (string.IsNullOrWhiteSpace(urlPublica)) urlPublica = GetString(json, "urlPublica");
        Assert.False(string.IsNullOrWhiteSpace(urlPublica), "url_publica no vacia");
        Assert.Contains("/images/", urlPublica);
        // thumbnails y webp tambien deben contener /images/
        Assert.Contains("/images/", webp.GetString() ?? "");
        Assert.Contains("/images/", thumb.GetString() ?? "");
    }

    [Fact]
    public async Task Upload_JPEG_valido_201_con_variantes_webp_thumb()
    {
        using var factory = new LiveContestFactory();
        var (auth, elementoId) = await CrearOrganizadorConElementoAsync(factory);
        var bytes = GenerarJpegValidoLocal();
        var resp = await TestAuthHelper.SubirMediaConRespuestaAsync(auth, bytes, "foto.jpg", "image/jpeg", "elemento", elementoId);
        var body = await resp.Content.ReadAsStringAsync();
        Assert.True(resp.StatusCode == HttpStatusCode.Created, $"JPEG upload esperaba 201 pero fue {(int)resp.StatusCode} {body}");
        var json = System.Text.Json.JsonDocument.Parse(body).RootElement.Clone();
        AssertVariantesValidas(json);
        Assert.Equal("elemento", GetString(json, "tipo"));
        Assert.Equal(elementoId, GetInt(json, "entidad_id"));
    }

    [Fact]
    public async Task Upload_PNG_valido_201_con_variantes_webp_thumb()
    {
        using var factory = new LiveContestFactory();
        var (auth, elementoId) = await CrearOrganizadorConElementoAsync(factory);
        var bytes = GenerarPngValidoLocal();
        var resp = await TestAuthHelper.SubirMediaConRespuestaAsync(auth, bytes, "imagen.png", "image/png", "elemento", elementoId);
        var body = await resp.Content.ReadAsStringAsync();
        Assert.True(resp.StatusCode == HttpStatusCode.Created, $"PNG upload esperaba 201 pero fue {(int)resp.StatusCode} {body}");
        var json = System.Text.Json.JsonDocument.Parse(body).RootElement.Clone();
        AssertVariantesValidas(json);
    }

    [Fact]
    public async Task Upload_WebP_valido_201_con_variantes_webp_thumb()
    {
        using var factory = new LiveContestFactory();
        var (auth, elementoId) = await CrearOrganizadorConElementoAsync(factory);
        var bytes = GenerarWebPValidoLocal();
        var resp = await TestAuthHelper.SubirMediaConRespuestaAsync(auth, bytes, "imagen.webp", "image/webp", "elemento", elementoId);
        var body = await resp.Content.ReadAsStringAsync();
        Assert.True(resp.StatusCode == HttpStatusCode.Created, $"WebP upload esperaba 201 pero fue {(int)resp.StatusCode} {body}");
        var json = System.Text.Json.JsonDocument.Parse(body).RootElement.Clone();
        AssertVariantesValidas(json);
    }

    [Fact]
    public async Task Upload_SVG_rechazado_400_tipo_no_soportado()
    {
        using var factory = new LiveContestFactory();
        var (auth, elementoId) = await CrearOrganizadorConElementoAsync(factory);
        var svgBytes = Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg' width='100' height='100'><rect width='100' height='100' fill='red'/></svg>");
        var resp = await TestAuthHelper.SubirMediaConRespuestaAsync(auth, svgBytes, "imagen.svg", "image/svg+xml", "elemento", elementoId);
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        var body = await resp.Content.ReadAsStringAsync();
        Assert.Contains("tipo_no_soportado", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Upload_GIF_rechazado_400_tipo_no_soportado()
    {
        using var factory = new LiveContestFactory();
        var (auth, elementoId) = await CrearOrganizadorConElementoAsync(factory);
        // Minimal GIF89a header, 1x1
        var gifBytes = new byte[] { 0x47, 0x49, 0x46, 0x38, 0x39, 0x61, 0x01, 0x00, 0x01, 0x00, 0x80, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0x2C, 0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x01, 0x00, 0x00, 0x02, 0x02, 0x44, 0x01, 0x00, 0x3B };
        var resp = await TestAuthHelper.SubirMediaConRespuestaAsync(auth, gifBytes, "anim.gif", "image/gif", "elemento", elementoId);
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        var body = await resp.Content.ReadAsStringAsync();
        Assert.Contains("tipo_no_soportado", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Upload_mayor_10MB_400_imagen_muy_grande()
    {
        using var factory = new LiveContestFactory();
        var (auth, elementoId) = await CrearOrganizadorConElementoAsync(factory);
        var size = 10 * 1024 * 1024 + 1;
        var large = new byte[size];
        // JPEG magic header para que no falle antes por magic, pero tamaño excede
        large[0] = 0xFF; large[1] = 0xD8; large[2] = 0xFF; large[3] = 0xE0;
        if (large.Length >= 12)
        {
            // no es WebP, se deja JPEG
        }
        var resp = await TestAuthHelper.SubirMediaConRespuestaAsync(auth, large, "grande.jpg", "image/jpeg", "elemento", elementoId);
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        var body = await resp.Content.ReadAsStringAsync();
        Assert.Contains("imagen_muy_grande", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Upload_magic_bytes_mismatch_400_imagen_no_valida()
    {
        using var factory = new LiveContestFactory();
        var (auth, elementoId) = await CrearOrganizadorConElementoAsync(factory);
        var txtBytes = Encoding.UTF8.GetBytes("Hello World - esto no es una imagen");
        var resp = await TestAuthHelper.SubirMediaConRespuestaAsync(auth, txtBytes, "foto.jpg", "image/jpeg", "elemento", elementoId);
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        var body = await resp.Content.ReadAsStringAsync();
        // puede ser imagen_no_valida o imagen_invalida o imagen_no_valida
        Assert.True(body.Contains("imagen_no_valida", StringComparison.OrdinalIgnoreCase) ||
                    body.Contains("imagen_invalida", StringComparison.OrdinalIgnoreCase),
                    $"body debe contener imagen_no_valida/invalida pero fue: {body}");
    }

    [Fact]
    public async Task Upload_dimensiones_mayor_4000_downsample_201()
    {
        using var factory = new LiveContestFactory();
        var (auth, elementoId) = await CrearOrganizadorConElementoAsync(factory);
        byte[] jpegGrande;
        try
        {
            jpegGrande = GenerarJpegGrande(5000, 5000);
        }
        catch (Exception ex)
        {
            // Fallback: si ImageSharp falla, usar jpeg valido pequeño y verificar ancho/alto resuelto
            throw new InvalidOperationException($"No se pudo generar imagen grande para test downsample: {ex}");
        }

        var resp = await TestAuthHelper.SubirMediaConRespuestaAsync(auth, jpegGrande, "grande5000.jpg", "image/jpeg", "elemento", elementoId);
        Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
        var json = await TestData.ReadJson(resp);
        AssertVariantesValidas(json);
        var ancho = GetInt(json, "ancho");
        if (ancho == 0) ancho = GetInt(json, "Ancho");
        var alto = GetInt(json, "alto");
        if (alto == 0) alto = GetInt(json, "Alto");
        // Debe haber sido downsampleado a 4000 max
        Assert.True(ancho == 4000 || alto == 4000, $"ancho={ancho} alto={alto} esperaba 4000 downsample");
        Assert.True(ancho <= 4000 && alto <= 4000, $"dimensiones deben ser <=4000 pero fueron {ancho}x{alto}");
    }

    [Fact]
    public async Task Upload_entidad_de_otro_organizador_404()
    {
        using var factory = new LiveContestFactory();
        var clientA = factory.CreateClient();
        var (authA, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientA, slug: $"orga-{Guid.NewGuid():N}"[..8]);
        var elemA = await TestAuthHelper.CrearElementoAsync(authA, nombre: "Secreto A");
        var idA = GetInt(elemA, "id");

        var clientB = factory.CreateClient();
        var (authB, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientB, slug: $"orgb-{Guid.NewGuid():N}"[..8]);

        var bytes = GenerarJpegValidoLocal();
        var resp = await TestAuthHelper.SubirMediaConRespuestaAsync(authB, bytes, "foto.jpg", "image/jpeg", "elemento", idA);
        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
        var body = await resp.Content.ReadAsStringAsync();
        Assert.Contains("no_encontrado", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Upload_sin_JWT_401()
    {
        using var factory = new LiveContestFactory();
        // Crear un elemento valido para usar entidad_id, pero subir sin JWT aunque el id exista
        var client = factory.CreateClient();
        var (auth, elementoId) = await CrearOrganizadorConElementoAsync(factory);
        // cliente anonimo
        var anon = factory.CreateClient();
        var bytes = GenerarJpegValidoLocal();
        var resp = await TestAuthHelper.SubirMediaConRespuestaAsync(anon, bytes, "foto.jpg", "image/jpeg", "elemento", elementoId);
        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
    }
}
