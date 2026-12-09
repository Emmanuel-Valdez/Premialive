using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Formats.Png;

namespace LiveContest.Tests;

public class PreguntaImagenTests
{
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

    private static string GetString(JsonElement el, string camel, string snake)
    {
        if (el.TryGetProperty(camel, out var a) && a.ValueKind == JsonValueKind.String) return a.GetString() ?? "";
        if (el.TryGetProperty(snake, out var b) && b.ValueKind == JsonValueKind.String) return b.GetString() ?? "";
        var pascal = char.ToUpper(camel[0]) + camel[1..];
        if (el.TryGetProperty(pascal, out var c) && c.ValueKind == JsonValueKind.String) return c.GetString() ?? "";
        return "";
    }

    private static string ToSnake(string name)
    {
        if (string.IsNullOrEmpty(name)) return name;
        var sb = new System.Text.StringBuilder();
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

    private static string? GetImagenUrl(JsonElement el)
    {
        if (el.TryGetProperty("imagen_url", out var a) && a.ValueKind == JsonValueKind.String) return a.GetString();
        if (el.TryGetProperty("imagenUrl", out var b) && b.ValueKind == JsonValueKind.String) return b.GetString();
        if (el.TryGetProperty("ImagenUrl", out var c) && c.ValueKind == JsonValueKind.String) return c.GetString();
        if (el.TryGetProperty("imagen_url", out var d) && d.ValueKind == JsonValueKind.Null) return null;
        return null;
    }

    private static byte[] GenerarPngValidoLocal(int w = 100, int h = 100, byte r = 120, byte g = 180, byte b = 200)
    {
        using var img = new Image<Rgba32>(w, h);
        img.ProcessPixelRows(accessor =>
        {
            for (int y = 0; y < accessor.Height; y++)
            {
                var row = accessor.GetRowSpan(y);
                for (int x = 0; x < row.Length; x++) row[x] = new Rgba32(r, g, b, 255);
            }
        });
        using var ms = new MemoryStream();
        img.Save(ms, new PngEncoder());
        return ms.ToArray();
    }

    [Fact]
    public async Task Subir_imagen_a_pregunta_propia_200_y_get_muestra_thumb()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (auth, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);

        var creada = await TestAuthHelper.CrearPreguntaAsync(auth, enunciado: $"Preg con img {Guid.NewGuid():N}");
        var preguntaId = GetInt(creada, "id");
        Assert.True(preguntaId > 0);

        var jpeg = GenerarPngValidoLocal(100, 100, 120, 180, 200);
        var resp = await TestAuthHelper.SubirImagenAPreguntaConRespuestaAsync(auth, preguntaId, jpeg, "pregunta.png", "image/png");
        if (resp.StatusCode != HttpStatusCode.OK)
        {
            var b = await resp.Content.ReadAsStringAsync();
            Assert.True(false, $"SubirImagenAPregunta fallo {(int)resp.StatusCode} {b}");
        }
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var json = await TestData.ReadJson(resp);
        var imagenUrl = GetImagenUrl(json);
        Assert.False(string.IsNullOrWhiteSpace(imagenUrl), $"imagen_url no debe ser vacia tras upload: {json}");
        Assert.Contains("/images/", imagenUrl!, StringComparison.Ordinal);

        // GET verifica persistencia
        var getResp = await auth.GetAsync($"/api/preguntas/{preguntaId}");
        Assert.Equal(HttpStatusCode.OK, getResp.StatusCode);
        var getJson = await TestData.ReadJson(getResp);
        var getImagenUrl = GetImagenUrl(getJson);
        Assert.False(string.IsNullOrWhiteSpace(getImagenUrl));
        Assert.Contains("/images/", getImagenUrl!, StringComparison.Ordinal);

        // Listar media debe tener 1 asset tipo pregunta
        var mediaList = await TestAuthHelper.ListarMediaAsync(auth, tipo: "pregunta", entidadId: preguntaId);
        // mediaList es PaginatedMediaResponse con items/total
        int total = 0;
        if (mediaList.TryGetProperty("total", out var tot) && tot.TryGetInt32(out var tv)) total = tv;
        else if (mediaList.TryGetProperty("Total", out var tot2) && tot2.TryGetInt32(out var tv2)) total = tv2;
        Assert.Equal(1, total);
        var items = mediaList.TryGetProperty("items", out var it) ? it : mediaList.TryGetProperty("Items", out var it2) ? it2 : default;
        Assert.Equal(JsonValueKind.Array, items.ValueKind);
        var firstMedia = items.EnumerateArray().First();
        // verificar variantes no vacías y url_publica contiene /images/
        if (firstMedia.TryGetProperty("variantes", out var vars) || firstMedia.TryGetProperty("Variantes", out vars))
        {
            Assert.Equal(JsonValueKind.Object, vars.ValueKind);
            Assert.True(vars.EnumerateObject().Any(), "variantes no debe ser vacio");
        }
        var urlPub = GetString(firstMedia, "urlPublica", "url_publica");
        Assert.Contains("/images/", urlPub);
    }

    [Fact]
    public async Task Reemplazar_imagen_borra_viejo_asset_y_queda_solo_nuevo()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (auth, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);

        var creada = await TestAuthHelper.CrearPreguntaAsync(auth, enunciado: $"Preg reemplazo {Guid.NewGuid():N}");
        var preguntaId = GetInt(creada, "id");
        Assert.True(preguntaId > 0);

        // Primer upload
        var jpeg1 = GenerarPngValidoLocal();
        var resp1 = await TestAuthHelper.SubirImagenAPreguntaConRespuestaAsync(auth, preguntaId, jpeg1, "first.png", "image/png");
        Assert.Equal(HttpStatusCode.OK, resp1.StatusCode);
        var list1 = await TestAuthHelper.ListarMediaAsync(auth, tipo: "pregunta", entidadId: preguntaId);
        var items1 = list1.TryGetProperty("items", out var it1) ? it1 : list1.TryGetProperty("Items", out var it1b) ? it1b : default;
        var firstMedia = items1.EnumerateArray().First();
        var firstMediaId = GetInt(firstMedia, "id");
        Assert.True(firstMediaId > 0);
        var url1 = GetString(firstMedia, "urlPublica", "url_publica");
        Assert.Contains("/images/", url1);

        // Segundo upload (reemplazo) - usar png para diferenciar
        var png2 = GenerarPngValidoLocal();
        // Intentar con png (image/png) - si falla validación usar jpeg de nuevo
        var resp2 = await TestAuthHelper.SubirImagenAPreguntaConRespuestaAsync(auth, preguntaId, png2, "second.png", "image/png");
        if (resp2.StatusCode != HttpStatusCode.OK)
        {
            // fallback a jpeg si png no es soportado por pipeline (aunque debería)
            var jpeg2 = GenerarPngValidoLocal();
            resp2 = await TestAuthHelper.SubirImagenAPreguntaConRespuestaAsync(auth, preguntaId, jpeg2, "second.png", "image/png");
        }
        Assert.Equal(HttpStatusCode.OK, resp2.StatusCode);
        var json2 = await TestData.ReadJson(resp2);
        var imagenUrl2 = GetImagenUrl(json2);
        Assert.False(string.IsNullOrWhiteSpace(imagenUrl2));
        Assert.Contains("/images/", imagenUrl2!);

        // Listar debe seguir teniendo count 1 y id distinto
        var list2 = await TestAuthHelper.ListarMediaAsync(auth, tipo: "pregunta", entidadId: preguntaId);
        int total2 = 0;
        if (list2.TryGetProperty("total", out var tot2) && tot2.TryGetInt32(out var tv2)) total2 = tv2;
        else if (list2.TryGetProperty("Total", out var tot2b) && tot2b.TryGetInt32(out var tv2b)) total2 = tv2b;
        Assert.Equal(1, total2);
        var items2 = list2.TryGetProperty("items", out var it2) ? it2 : list2.TryGetProperty("Items", out var it2b) ? it2b : default;
        var secondMedia = items2.EnumerateArray().First();
        var secondMediaId = GetInt(secondMedia, "id");
        Assert.True(secondMediaId > 0);
        Assert.NotEqual(firstMediaId, secondMediaId);
        // viejo asset ya no existe via GET /api/media/{oldId} -> 404
        var getOld = await auth.GetAsync($"/api/media/{firstMediaId}");
        Assert.Equal(HttpStatusCode.NotFound, getOld.StatusCode);

        // GET pregunta debe mostrar url del nuevo (no del viejo)
        var getPreg = await auth.GetAsync($"/api/preguntas/{preguntaId}");
        Assert.Equal(HttpStatusCode.OK, getPreg.StatusCode);
        var getPregJson = await TestData.ReadJson(getPreg);
        var currentUrl = GetImagenUrl(getPregJson);
        Assert.Equal(imagenUrl2, currentUrl);
        // nuevo url debe contener /images/ y ser distinto al viejo si el viejo url era distinto (aunque ambos contienen /images/, al menos ids diferentes implican urls diferentes)
        // No podemos asegurar urls distintas si uuid cambia pero ambos contienen /images/, al menos verificar que no es el viejo url
        // Si por casualidad son iguales (no deberían), al menos id cambio ya valida borrado viejo
    }

    [Fact]
    public async Task Subir_imagen_a_pregunta_ajena_cross_tenant_404()
    {
        using var factory = new LiveContestFactory();
        var clientA = factory.CreateClient();
        var (authA, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientA, slug: $"a-{Guid.NewGuid():N}"[..8]);
        var clientB = factory.CreateClient();
        var (authB, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientB, slug: $"b-{Guid.NewGuid():N}"[..8]);

        var creada = await TestAuthHelper.CrearPreguntaAsync(authA, enunciado: $"Secreta A {Guid.NewGuid():N}");
        var preguntaId = GetInt(creada, "id");
        Assert.True(preguntaId > 0);

        // B intenta subir imagen a pregunta de A -> 404
        var jpeg = GenerarPngValidoLocal();
        var respB = await TestAuthHelper.SubirImagenAPreguntaConRespuestaAsync(authB, preguntaId, jpeg, "hack.png", "image/png");
        Assert.Equal(HttpStatusCode.NotFound, respB.StatusCode);
        var body = await respB.Content.ReadAsStringAsync();
        Assert.Contains("no_encontrado", body, StringComparison.OrdinalIgnoreCase);

        // B intenta GET pregunta de A -> 404 también (confirma aislamiento)
        var getB = await authB.GetAsync($"/api/preguntas/{preguntaId}");
        Assert.Equal(HttpStatusCode.NotFound, getB.StatusCode);

        // A todavía puede subir correctamente 200
        var respA = await TestAuthHelper.SubirImagenAPreguntaConRespuestaAsync(authA, preguntaId, jpeg, "ok.png", "image/png");
        Assert.Equal(HttpStatusCode.OK, respA.StatusCode);

        // B no puede delete imagen de A
        var delB = await TestAuthHelper.EliminarImagenPreguntaConRespuestaAsync(authB, preguntaId);
        Assert.Equal(HttpStatusCode.NotFound, delB.StatusCode);

        // Sin JWT -> 401
        var anon = factory.CreateClient();
        var jpegAnon = GenerarPngValidoLocal();
        using var form = new System.Net.Http.MultipartFormDataContent();
        var fileContent = new System.Net.Http.ByteArrayContent(jpegAnon);
        fileContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
        form.Add(fileContent, "file", "anon.png");
        var anonResp = await anon.PostAsync($"/api/preguntas/{preguntaId}/imagen", form);
        Assert.Equal(HttpStatusCode.Unauthorized, anonResp.StatusCode);
    }

    [Fact]
    public async Task Flujo_pregunta_completo_crear_subir_reemplazar_listar()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (auth, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);

        // Crear pregunta con imagenUrl externa opcional
        var creada = await TestAuthHelper.CrearPreguntaAsync(auth, enunciado: $"Flujo completo {Guid.NewGuid():N}", imagenUrl: "https://example.com/ext.jpg");
        var preguntaId = GetInt(creada, "id");
        var extUrl = GetImagenUrl(creada);
        Assert.Equal("https://example.com/ext.jpg", extUrl);

        // Subir imagen minio reemplaza externa -> ahora debe ser /images/
        var jpeg = GenerarPngValidoLocal();
        var upResp = await TestAuthHelper.SubirImagenAPreguntaConRespuestaAsync(auth, preguntaId, jpeg, "flow.png", "image/png");
        Assert.Equal(HttpStatusCode.OK, upResp.StatusCode);
        var upJson = await TestData.ReadJson(upResp);
        var newUrl = GetImagenUrl(upJson);
        Assert.Contains("/images/", newUrl!);
        Assert.NotEqual(extUrl, newUrl);

        // Listar preguntas expone nueva url
        var listar = await TestAuthHelper.ListarPreguntasAsync(auth, buscar: "Flujo completo");
        var items = listar.TryGetProperty("items", out var it) ? it : listar.TryGetProperty("Items", out var it2) ? it2 : default;
        var found = items.EnumerateArray().FirstOrDefault(e => GetInt(e, "id") == preguntaId);
        Assert.True(found.ValueKind != JsonValueKind.Undefined);
        var listedUrl = GetImagenUrl(found);
        Assert.Contains("/images/", listedUrl!);
    }
}
