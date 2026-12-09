using System.Net;
using System.Text.Json;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace LiveContest.Tests;

public class MediaListDeleteTests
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
                if (i > 0 && !char.IsDigit(name[i - 1]) && sb.Length > 0 && sb[^1] != '_') sb.Append('_');
                sb.Append(c);
            }
            else sb.Append(c);
        }
        return sb.ToString();
    }

    private static JsonElement GetItems(JsonElement root)
    {
        if (root.TryGetProperty("items", out var a)) return a;
        if (root.TryGetProperty("Items", out var b)) return b;
        if (root.TryGetProperty("items", out var c) && c.ValueKind == JsonValueKind.Array) return c;
        return default;
    }

    private static int GetTotal(JsonElement root)
    {
        if (root.TryGetProperty("total", out var a) && a.TryGetInt32(out var va)) return va;
        if (root.TryGetProperty("Total", out var b) && b.TryGetInt32(out var vb)) return vb;
        return 0;
    }

    private static int GetPageSize(JsonElement root)
    {
        if (root.TryGetProperty("pageSize", out var a) && a.TryGetInt32(out var va)) return va;
        if (root.TryGetProperty("page_size", out var b) && b.TryGetInt32(out var vb)) return vb;
        if (root.TryGetProperty("PageSize", out var c) && c.TryGetInt32(out var vc)) return vc;
        return 0;
    }

    private static byte[] GenerarImagenValida(int width = 100, int height = 100)
    {
        using var img = new Image<Rgba32>(width, height);
        img.ProcessPixelRows(accessor =>
        {
            for (int y = 0; y < accessor.Height; y++)
            {
                var row = accessor.GetRowSpan(y);
                for (int x = 0; x < row.Length; x++)
                    row[x] = new Rgba32(255, 0, 0, 255);
            }
        });
        using var ms = new MemoryStream();
        img.SaveAsJpeg(ms);
        return ms.ToArray();
    }

    [Fact]
    public async Task Listar_paginado_del_organizador()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (auth, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);

        var img = GenerarImagenValida();
        // Upload 3 assets
        await TestAuthHelper.SubirMediaAsync(auth, img, "a1.jpg", "image/jpeg", "elemento");
        await TestAuthHelper.SubirMediaAsync(auth, img, "a2.jpg", "image/jpeg", "elemento");
        await TestAuthHelper.SubirMediaAsync(auth, img, "a3.jpg", "image/jpeg", "elemento");

        // Page 1, size 2
        var resp1 = await TestAuthHelper.ListarMediaConRespuestaAsync(auth, page: 1, pageSize: 2);
        Assert.Equal(HttpStatusCode.OK, resp1.StatusCode);
        var json1 = await TestData.ReadJson(resp1);
        Assert.Equal(3, GetTotal(json1));
        var items1 = GetItems(json1);
        Assert.Equal(2, items1.GetArrayLength());

        // Page 2, size 2 -> remaining 1
        var resp2 = await TestAuthHelper.ListarMediaConRespuestaAsync(auth, page: 2, pageSize: 2);
        Assert.Equal(HttpStatusCode.OK, resp2.StatusCode);
        var json2 = await TestData.ReadJson(resp2);
        Assert.Equal(3, GetTotal(json2));
        var items2 = GetItems(json2);
        Assert.Equal(1, items2.GetArrayLength());
    }

    [Fact]
    public async Task Filtros_por_tipo_y_entidad()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (auth, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);

        var elemento = await TestAuthHelper.CrearElementoAsync(auth, nombre: $"Elem-{Guid.NewGuid():N}"[..8]);
        var elementoId = GetInt(elemento, "id");
        Assert.True(elementoId > 0, $"elemento id missing {elemento}");

        var img = GenerarImagenValida();

        // Upload with tipo=elemento + entidad_id
        var linked = await TestAuthHelper.SubirMediaAsync(auth, img, "linked.jpg", "image/jpeg", "elemento", elementoId);
        var linkedId = GetInt(linked, "id");
        Assert.True(linkedId > 0);

        // Upload without entidad (orphan) same tipo
        var orphan = await TestAuthHelper.SubirMediaAsync(auth, img, "orphan.jpg", "image/jpeg", "elemento");
        var orphanId = GetInt(orphan, "id");
        Assert.True(orphanId > 0);
        Assert.NotEqual(linkedId, orphanId);

        // Filter by tipo=elemento & entidad_id
        var filtradoResp = await TestAuthHelper.ListarMediaConRespuestaAsync(auth, tipo: "elemento", entidadId: elementoId, page: 1, pageSize: 20);
        Assert.Equal(HttpStatusCode.OK, filtradoResp.StatusCode);
        var filtradoJson = await TestData.ReadJson(filtradoResp);
        Assert.Equal(1, GetTotal(filtradoJson));
        var fItems = GetItems(filtradoJson);
        Assert.Equal(1, fItems.GetArrayLength());
        var firstId = GetInt(fItems[0], "id");
        Assert.Equal(linkedId, firstId);

        // Also verify filtro solo por tipo returns both (at least 2)
        var soloTipoResp = await TestAuthHelper.ListarMediaConRespuestaAsync(auth, tipo: "elemento", page: 1, pageSize: 20);
        var soloTipoJson = await TestData.ReadJson(soloTipoResp);
        Assert.True(GetTotal(soloTipoJson) >= 2);
    }

    [Fact]
    public async Task PlatformAdmin_ve_todo()
    {
        using var factory = new LiveContestFactory();

        var clientA = factory.CreateClient();
        var (authA, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientA, slug: $"adm-a-{Guid.NewGuid():N}"[..6]);
        var img = GenerarImagenValida();
        await TestAuthHelper.SubirMediaAsync(authA, img, "pa1.jpg", "image/jpeg", "elemento");

        var clientB = factory.CreateClient();
        var (authB, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientB, slug: $"adm-b-{Guid.NewGuid():N}"[..6]);
        await TestAuthHelper.SubirMediaAsync(authB, img, "pb1.jpg", "image/jpeg", "elemento");

        var admin = await TestAuthHelper.CrearClienteAdminAsync(factory);
        var resp = await TestAuthHelper.ListarMediaConRespuestaAsync(admin, page: 1, pageSize: 20);
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var json = await TestData.ReadJson(resp);
        // admin should see at least 2 (all tenants)
        Assert.True(GetTotal(json) >= 2, $"PlatformAdmin total expected >=2 but was {GetTotal(json)} body {json}");
        var items = GetItems(json);
        Assert.True(items.GetArrayLength() >= 2);
    }

    [Fact]
    public async Task Borrar_propio_204_y_no_aparece_en_listado()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (auth, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var img = GenerarImagenValida();
        var media = await TestAuthHelper.SubirMediaAsync(auth, img, "del.jpg", "image/jpeg", "elemento");
        var mediaId = GetInt(media, "id");
        Assert.True(mediaId > 0);

        var delResp = await TestAuthHelper.EliminarMediaConRespuestaAsync(auth, mediaId);
        Assert.Equal(HttpStatusCode.NoContent, delResp.StatusCode);

        var getResp = await auth.GetAsync($"/api/media/{mediaId}");
        Assert.Equal(HttpStatusCode.NotFound, getResp.StatusCode);

        var list = await TestAuthHelper.ListarMediaAsync(auth, page: 1, pageSize: 20);
        Assert.Equal(0, GetTotal(list));
    }
}

public class MediaMultiTenancyTests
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
                if (i > 0 && !char.IsDigit(name[i - 1]) && sb.Length > 0 && sb[^1] != '_') sb.Append('_');
                sb.Append(c);
            }
            else sb.Append(c);
        }
        return sb.ToString();
    }

    private static JsonElement GetItems(JsonElement root)
    {
        if (root.TryGetProperty("items", out var a)) return a;
        if (root.TryGetProperty("Items", out var b)) return b;
        return default;
    }

    private static int GetTotal(JsonElement root)
    {
        if (root.TryGetProperty("total", out var a) && a.TryGetInt32(out var va)) return va;
        if (root.TryGetProperty("Total", out var b) && b.TryGetInt32(out var vb)) return vb;
        return 0;
    }

    private static byte[] GenerarImagenValida(int width = 100, int height = 100)
    {
        using var img = new Image<Rgba32>(width, height);
        img.ProcessPixelRows(accessor =>
        {
            for (int y = 0; y < accessor.Height; y++)
            {
                var row = accessor.GetRowSpan(y);
                for (int x = 0; x < row.Length; x++)
                    row[x] = new Rgba32(255, 0, 0, 255);
            }
        });
        using var ms = new MemoryStream();
        img.SaveAsJpeg(ms);
        return ms.ToArray();
    }

    [Fact]
    public async Task Dos_organizadores_aislados_listar_y_borrar_cross_tenant_404()
    {
        using var factory = new LiveContestFactory();

        var clientA = factory.CreateClient();
        var (authA, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientA, slug: $"mt-a-{Guid.NewGuid():N}"[..6]);

        var clientB = factory.CreateClient();
        var (authB, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientB, slug: $"mt-b-{Guid.NewGuid():N}"[..6]);

        var img = GenerarImagenValida();

        var mediaA = await TestAuthHelper.SubirMediaAsync(authA, img, "a.jpg", "image/jpeg", "elemento");
        var idA = GetInt(mediaA, "id");
        Assert.True(idA > 0, $"idA missing {mediaA}");

        var mediaB = await TestAuthHelper.SubirMediaAsync(authB, img, "b.jpg", "image/jpeg", "elemento");
        var idB = GetInt(mediaB, "id");
        Assert.True(idB > 0);

        // A lista solo la suya
        var listA = await TestAuthHelper.ListarMediaAsync(authA, page: 1, pageSize: 20);
        Assert.Equal(1, GetTotal(listA));
        var itemsA = GetItems(listA);
        Assert.Equal(1, itemsA.GetArrayLength());
        Assert.Equal(idA, GetInt(itemsA[0], "id"));

        // B lista solo la suya
        var listB = await TestAuthHelper.ListarMediaAsync(authB, page: 1, pageSize: 20);
        Assert.Equal(1, GetTotal(listB));
        var itemsB = GetItems(listB);
        Assert.Equal(1, itemsB.GetArrayLength());
        Assert.Equal(idB, GetInt(itemsB[0], "id"));

        // B intenta DELETE de A -> 404
        var delCross = await TestAuthHelper.EliminarMediaConRespuestaAsync(authB, idA);
        Assert.Equal(HttpStatusCode.NotFound, delCross.StatusCode);

        // B intenta GET de A -> 404
        var getCross = await authB.GetAsync($"/api/media/{idA}");
        Assert.Equal(HttpStatusCode.NotFound, getCross.StatusCode);

        // A sigue viendo la suya (no fue borrada)
        var getA = await authA.GetAsync($"/api/media/{idA}");
        Assert.Equal(HttpStatusCode.OK, getA.StatusCode);

        // A también no puede ver la de B
        var getCross2 = await authA.GetAsync($"/api/media/{idB}");
        Assert.Equal(HttpStatusCode.NotFound, getCross2.StatusCode);

        var delCross2 = await TestAuthHelper.EliminarMediaConRespuestaAsync(authA, idB);
        Assert.Equal(HttpStatusCode.NotFound, delCross2.StatusCode);
    }
}
