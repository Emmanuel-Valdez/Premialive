using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.PixelFormats;

namespace LiveContest.Tests;

public class CatalogoPublicoConMediaTests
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
                if (i > 0 && !char.IsDigit(name[i - 1]) && sb.Length > 0 && sb[^1] != '_') sb.Append(c);
                else sb.Append(c);
            }
            else sb.Append(c);
        }
        return sb.ToString();
    }

    private static JsonElement FindCatalogItem(JsonElement catalog, int elementoId)
    {
        JsonElement items;
        if (catalog.TryGetProperty("items", out var ia)) items = ia;
        else if (catalog.TryGetProperty("Items", out var ib)) items = ib;
        else throw new InvalidOperationException("Catalog sin items");
        foreach (var el in items.EnumerateArray())
        {
            var id = el.TryGetProperty("id", out var a) ? a.GetInt32() : el.TryGetProperty("Id", out var b) ? b.GetInt32() : -1;
            if (id == elementoId) return el;
        }
        throw new InvalidOperationException($"Elemento {elementoId} no encontrado en catalogo");
    }

    private static byte[] GenerarImagenValida(int w = 200, int h = 200)
    {
        using var img = new Image<Rgba32>(w, h);
        img.ProcessPixelRows(accessor =>
        {
            for (int y = 0; y < accessor.Height; y++)
            {
                var row = accessor.GetRowSpan(y);
                for (int x = 0; x < row.Length; x++) row[x] = new Rgba32(120, 180, 220);
            }
        });
        using var ms = new MemoryStream();
        img.Save(ms, new JpegEncoder { Quality = 80 });
        return ms.ToArray();
    }

    private static List<string> GetImagenes(JsonElement catalogItem)
    {
        if (catalogItem.TryGetProperty("imagenes", out var a) && a.ValueKind == JsonValueKind.Array)
            return a.EnumerateArray().Select(v => v.GetString() ?? "").ToList();
        if (catalogItem.TryGetProperty("Imagenes", out var b) && b.ValueKind == JsonValueKind.Array)
            return b.EnumerateArray().Select(v => v.GetString() ?? "").ToList();
        if (catalogItem.TryGetProperty("imagenes_detalle", out var c) && c.ValueKind == JsonValueKind.Array) // fallback
            return c.EnumerateArray().Select(v => v.GetString() ?? "").ToList();
        return new List<string>();
    }

    [Fact]
    public async Task CatalogoPublicoConMedia_ve_thumb_Minio_si_existe()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var reg = await TestAuthHelper.RegistrarYLoginAsync(client);
        var auth = reg.Client;
        var orgId = reg.OrganizadorId;

        var crearEv = await auth.PostAsJsonAsync("/api/eventos", TestData.EventoConCatalogo(orgId, $"evt-catmedia-{Guid.NewGuid():N}"[..6], true, 20));
        Assert.Equal(HttpStatusCode.Created, crearEv.StatusCode);
        var eventoId = GetInt(await TestData.ReadJson(crearEv), "id");

        var externa1 = $"https://cdn.example.com/cat-ext-{Guid.NewGuid():N}.webp";
        var el1 = await TestAuthHelper.CrearElementoAsync(auth, nombre: $"CatMedia A {Guid.NewGuid():N}"[..8], categoria: "catmedia", estado: "activo", posicion: 0, imagenes: new List<string> { externa1 });
        var id1 = GetInt(el1, "id");
        var el2 = await TestAuthHelper.CrearElementoAsync(auth, nombre: $"CatMedia B {Guid.NewGuid():N}"[..8], categoria: "catmedia", estado: "activo", posicion: 1, imagenes: new List<string> { $"https://cdn.example.com/cat-ext-{Guid.NewGuid():N}.webp" });
        var id2 = GetInt(el2, "id");

        // subida MinIO al elemento 1
        var jpeg = GenerarImagenValida(200, 200);
        var uploadResp = await TestAuthHelper.SubirImagenAElementoConRespuestaAsync(auth, id1, jpeg, "thumb-test.jpg", "image/jpeg");
        Assert.Equal(HttpStatusCode.Created, uploadResp.StatusCode);

        // participante registra y consulta catalogo
        var anon = factory.CreateClient();
        var partReg = await TestAuthHelper.RegistrarParticipanteAsync(anon, eventoId, email: $"catmedia-{Guid.NewGuid():N}"[..6] + "@test.local");
        var part = TestAuthHelper.CrearClienteParticipante(factory, partReg.CodigoAcceso);

        var catalog = await TestAuthHelper.ListarCatalogoPublicoAsync(part, eventoId);
        // total debe incluir ambos activos
        var total = catalog.TryGetProperty("total", out var t) ? t.GetInt32() : catalog.GetProperty("Total").GetInt32();
        Assert.True(total >= 2);

        var item1 = FindCatalogItem(catalog, id1);
        var imagenes1 = GetImagenes(item1);
        Assert.True(imagenes1.Count > 0, "Elemento con MinIO debe tener imagenes");
        // debe contener url thumb/minio con /images/
        Assert.Contains(imagenes1, img => img.Contains("/images/"));
        // thumb priorizado: al menos una con /images/
        Assert.True(imagenes1.Any(s => s.Contains("/images/")), $"Esperaba thumb de MinIO, obtuvo: {string.Join(", ", imagenes1)}");
    }

    [Fact]
    public async Task CatalogoPublicoConMedia_fallback_a_externa_si_no_hay_Minio()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var reg = await TestAuthHelper.RegistrarYLoginAsync(client);
        var auth = reg.Client;
        var orgId = reg.OrganizadorId;

        var crearEv = await auth.PostAsJsonAsync("/api/eventos", TestData.EventoConCatalogo(orgId, $"evt-fallback-{Guid.NewGuid():N}"[..6], true, 20));
        Assert.Equal(HttpStatusCode.Created, crearEv.StatusCode);
        var eventoId = GetInt(await TestData.ReadJson(crearEv), "id");

        var externaSolo = $"https://cdn.example.com/fallback-{Guid.NewGuid():N}.webp";
        var elSolo = await TestAuthHelper.CrearElementoAsync(auth, nombre: $"FallbackOnly {Guid.NewGuid():N}"[..8], categoria: "fallbackcat", estado: "activo", posicion: 0, imagenes: new List<string> { externaSolo });
        var idSolo = GetInt(elSolo, "id");

        var anon = factory.CreateClient();
        var partReg = await TestAuthHelper.RegistrarParticipanteAsync(anon, eventoId, email: $"fallback-{Guid.NewGuid():N}"[..6] + "@test.local");
        var part = TestAuthHelper.CrearClienteParticipante(factory, partReg.CodigoAcceso);

        var catalog = await TestAuthHelper.ListarCatalogoPublicoAsync(part, eventoId);
        var item = FindCatalogItem(catalog, idSolo);
        var imagenes = GetImagenes(item);
        Assert.True(imagenes.Count > 0, "Debe tener al menos la externa");
        Assert.Contains(externaSolo, imagenes);
        // no debe tener /images/ porque no hay MinIO
        Assert.DoesNotContain(imagenes, s => s.Contains("/images/") && !s.Contains(externaSolo));
        // todas las imagenes deben ser externa (o contener externa)
        Assert.Contains(imagenes, s => s == externaSolo);
    }

    [Fact]
    public async Task CatalogoPublicoConMedia_mixto_thumb_y_fallback()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var reg = await TestAuthHelper.RegistrarYLoginAsync(client);
        var auth = reg.Client;
        var orgId = reg.OrganizadorId;

        var crearEv = await auth.PostAsJsonAsync("/api/eventos", TestData.EventoConCatalogo(orgId, $"evt-mixto-{Guid.NewGuid():N}"[..6], true, 20));
        Assert.Equal(HttpStatusCode.Created, crearEv.StatusCode);
        var eventoId = GetInt(await TestData.ReadJson(crearEv), "id");

        var externaA = $"https://cdn.example.com/mixto-a-{Guid.NewGuid():N}.webp";
        var externaB = $"https://cdn.example.com/mixto-b-{Guid.NewGuid():N}.webp";
        var elA = await TestAuthHelper.CrearElementoAsync(auth, nombre: $"MixtoA {Guid.NewGuid():N}"[..8], categoria: "mixtocat", estado: "activo", posicion: 0, imagenes: new List<string> { externaA });
        var idA = GetInt(elA, "id");
        var elB = await TestAuthHelper.CrearElementoAsync(auth, nombre: $"MixtoB {Guid.NewGuid():N}"[..8], categoria: "mixtocat", estado: "activo", posicion: 1, imagenes: new List<string> { externaB });
        var idB = GetInt(elB, "id");

        // solo A recibe imagen MinIO adicional
        var jpeg = GenerarImagenValida(200, 200);
        var up = await TestAuthHelper.SubirImagenAElementoConRespuestaAsync(auth, idA, jpeg, "mixto.jpg", "image/jpeg");
        Assert.Equal(HttpStatusCode.Created, up.StatusCode);

        var anon = factory.CreateClient();
        var partReg = await TestAuthHelper.RegistrarParticipanteAsync(anon, eventoId, email: $"mixto-{Guid.NewGuid():N}"[..6] + "@test.local");
        var part = TestAuthHelper.CrearClienteParticipante(factory, partReg.CodigoAcceso);
        var catalog = await TestAuthHelper.ListarCatalogoPublicoAsync(part, eventoId);

        var itemA = FindCatalogItem(catalog, idA);
        var imgsA = GetImagenes(itemA);
        Assert.Contains(imgsA, s => s.Contains("/images/"));

        var itemB = FindCatalogItem(catalog, idB);
        var imgsB = GetImagenes(itemB);
        Assert.Contains(externaB, imgsB);
        // B no debe tener thumb minio
        Assert.DoesNotContain(imgsB, s => s.Contains("/images/"));
    }
}
