using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace LiveContest.Tests;

public class ElementosApiTests
{
    private static string GetString(JsonElement el, string name)
    {
        if (el.TryGetProperty(name, out var a) && a.ValueKind == JsonValueKind.String) return a.GetString() ?? "";
        var snake = ToSnake(name);
        if (el.TryGetProperty(snake, out var b) && b.ValueKind == JsonValueKind.String) return b.GetString() ?? "";
        var pascal = char.ToUpper(name[0]) + name[1..];
        if (el.TryGetProperty(pascal, out var c) && c.ValueKind == JsonValueKind.String) return c.GetString() ?? "";
        // try lower first char
        var camel = char.ToLower(name[0]) + name[1..];
        if (el.TryGetProperty(camel, out var d) && d.ValueKind == JsonValueKind.String) return d.GetString() ?? "";
        return "";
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
    private static double GetDouble(JsonElement el, string name)
    {
        if (el.TryGetProperty(name, out var a) && a.TryGetDouble(out var va)) return va;
        var snake = ToSnake(name);
        if (el.TryGetProperty(snake, out var b) && b.TryGetDouble(out var vb)) return vb;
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
                if (i > 0 && !char.IsDigit(name[i - 1]) && sb.Length > 0 && sb[^1] != '_')
                    sb.Append('_');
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

    [Fact]
    public async Task Crear_elemento_201_con_campos_completos()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (auth, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var payload = new
        {
            nombre = "Remera Ukiyo",
            descripcion = "Algodon 100%",
            precio = 10000,
            moneda = "ARS",
            enlace_externo = "https://tienda.com/p/1",
            categoria = "remeras",
            posicion = 1,
            estado = "activo",
            imagenes = new[] { "https://cdn.com/img1.webp", "https://cdn.com/img2.webp" }
        };
        var resp = await TestAuthHelper.CrearElementoConRespuestaAsync(auth, payload);
        Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
        var json = await TestData.ReadJson(resp);
        Assert.True(GetInt(json, "id") > 0);
        Assert.Equal("Remera Ukiyo", GetString(json, "nombre"));
        Assert.Equal("remeras", GetString(json, "categoria"));
        Assert.Equal("activo", GetString(json, "estado"));
        Assert.Equal(10000, GetDouble(json, "precio"));
        Assert.Equal("ARS", GetString(json, "moneda"));
        Assert.Equal("https://tienda.com/p/1", GetString(json, "enlaceExt") != "" ? GetString(json, "enlaceExt") : GetString(json, "enlace_ext"));
        // imagenes
        var imgs = json.TryGetProperty("imagenes", out var im) ? im : json.TryGetProperty("Imagenes", out var im2) ? im2 : default;
        Assert.Equal(2, imgs.GetArrayLength());
        // created_at
        Assert.True(json.TryGetProperty("created_at", out _) || json.TryGetProperty("createdAt", out _) || json.TryGetProperty("CreatedAt", out _));
    }

    [Fact]
    public async Task Crear_elemento_201_minimo_solo_nombre()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (auth, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var json = await TestAuthHelper.CrearElementoAsync(auth, nombre: "Solo nombre");
        Assert.Equal("Solo nombre", GetString(json, "nombre"));
        Assert.Equal("activo", GetString(json, "estado")); // default
    }

    [Fact]
    public async Task Crear_elemento_rechaza_nombre_vacio_400()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (auth, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var resp = await TestAuthHelper.CrearElementoConRespuestaAsync(auth, new { nombre = "", categoria = "x" });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    [Fact]
    public async Task Crear_elemento_rechaza_precio_sin_moneda_400()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (auth, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var resp = await TestAuthHelper.CrearElementoConRespuestaAsync(auth, new { nombre = "Bad1", precio = 100 });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        var body = await resp.Content.ReadAsStringAsync();
        Assert.Contains("moneda", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Crear_elemento_rechaza_moneda_sin_precio_400()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (auth, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var resp = await TestAuthHelper.CrearElementoConRespuestaAsync(auth, new { nombre = "Bad2", moneda = "ARS" });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    [Fact]
    public async Task Crear_elemento_rechaza_moneda_invalida_400()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (auth, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var resp = await TestAuthHelper.CrearElementoConRespuestaAsync(auth, new { nombre = "Bad3", precio = 100, moneda = "XYZ12" });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        var resp2 = await TestAuthHelper.CrearElementoConRespuestaAsync(auth, new { nombre = "Bad4", precio = 100, moneda = "ar" });
        Assert.Equal(HttpStatusCode.BadRequest, resp2.StatusCode);
        var resp3 = await TestAuthHelper.CrearElementoConRespuestaAsync(auth, new { nombre = "Bad5", precio = -5, moneda = "ARS" });
        Assert.Equal(HttpStatusCode.BadRequest, resp3.StatusCode);
    }

    [Fact]
    public async Task Crear_elemento_rechaza_url_invalida_400()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (auth, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var resp = await TestAuthHelper.CrearElementoConRespuestaAsync(auth, new { nombre = "UrlBad", enlace_externo = "not-a-url" });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        var resp2 = await TestAuthHelper.CrearElementoConRespuestaAsync(auth, new { nombre = "ImgBad", imagenes = new[] { "ftp://bad.com/img.jpg" } });
        Assert.Equal(HttpStatusCode.BadRequest, resp2.StatusCode);
        var resp3 = await TestAuthHelper.CrearElementoConRespuestaAsync(auth, new { nombre = "ImgMany", imagenes = new[] { "https://a.com/1.jpg", "https://a.com/2.jpg", "https://a.com/3.jpg", "https://a.com/4.jpg", "https://a.com/5.jpg", "https://a.com/6.jpg" } });
        Assert.Equal(HttpStatusCode.BadRequest, resp3.StatusCode);
    }

    [Fact]
    public async Task Crear_elemento_rechaza_categoria_muy_larga_400()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (auth, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var cat = new string('x', 101);
        var resp = await TestAuthHelper.CrearElementoConRespuestaAsync(auth, new { nombre = "CatLong", categoria = cat });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    [Fact]
    public async Task Obtener_actualizar_eliminar_propio_200_204()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (auth, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var creado = await TestAuthHelper.CrearElementoAsync(auth, nombre: "Para CRUD", categoria: "cat1", posicion: 5);
        var id = GetInt(creado, "id");
        // GET
        var get = await auth.GetAsync($"/api/elementos/{id}");
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        var getJson = await TestData.ReadJson(get);
        Assert.Equal("Para CRUD", GetString(getJson, "nombre"));
        // PUT
        var put = await auth.PutAsJsonAsync($"/api/elementos/{id}", new { nombre = "Actualizado", categoria = "cat2", posicion = 10 });
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        var putJson = await TestData.ReadJson(put);
        Assert.Equal("Actualizado", GetString(putJson, "nombre"));
        Assert.Equal("cat2", GetString(putJson, "categoria"));
        // DELETE
        var del = await auth.DeleteAsync($"/api/elementos/{id}");
        Assert.Equal(HttpStatusCode.NoContent, del.StatusCode);
        var get2 = await auth.GetAsync($"/api/elementos/{id}");
        Assert.Equal(HttpStatusCode.NotFound, get2.StatusCode);
    }

    [Fact]
    public async Task Actualizar_rechaza_precio_moneda_desacoplados_400()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (auth, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var creado = await TestAuthHelper.CrearElementoAsync(auth, nombre: "Acoplado");
        var id = GetInt(creado, "id");
        // intentar agregar moneda sin precio
        var resp = await auth.PutAsJsonAsync($"/api/elementos/{id}", new { moneda = "ARS" });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    [Fact]
    public async Task Listar_paginado_orden_posicion_y_filtros()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (auth, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        // crear 5 con posicion desordenada
        await TestAuthHelper.CrearElementoAsync(auth, nombre: "Zeta", categoria: "remeras", estado: "activo", posicion: 30);
        await TestAuthHelper.CrearElementoAsync(auth, nombre: "Algodon especial", categoria: "remeras", estado: "activo", posicion: 1);
        await TestAuthHelper.CrearElementoAsync(auth, nombre: "Otra", categoria: "otros", estado: "inactivo", posicion: 2);
        await TestAuthHelper.CrearElementoAsync(auth, nombre: "Ukiyo premium", categoria: "remeras", estado: "activo", posicion: 10);
        await TestAuthHelper.CrearElementoAsync(auth, nombre: "Busqueda Ukiyo", categoria: "otros", estado: "activo", posicion: 5);

        // paginacion
        var page1 = await TestAuthHelper.ListarElementosAsync(auth, page: 1, pageSize: 2);
        Assert.Equal(5, page1.GetProperty("total").GetInt32());
        var items1 = GetItems(page1).EnumerateArray().ToList();
        Assert.Equal(2, items1.Count);
        // orden posicion ASC: primer elemento debe ser posicion 1
        var pos0 = items1[0].TryGetProperty("posicion", out var p0) ? p0.GetInt32() : items1[0].TryGetProperty("Posicion", out var p0b) ? p0b.GetInt32() : -1;
        Assert.Equal(1, pos0);

        var page2 = await TestAuthHelper.ListarElementosAsync(auth, page: 2, pageSize: 2);
        Assert.Equal(2, GetItems(page2).EnumerateArray().Count());

        // filtro categoria
        var cat = await TestAuthHelper.ListarElementosAsync(auth, categoria: "remeras");
        Assert.Equal(3, cat.GetProperty("total").GetInt32());

        // filtro estado
        var est = await TestAuthHelper.ListarElementosAsync(auth, estado: "inactivo");
        Assert.Equal(1, est.GetProperty("total").GetInt32());

        // buscar por texto (nombre/descripcion/categoria) case-insensitive
        var buscar = await TestAuthHelper.ListarElementosAsync(auth, buscar: "ukiyo");
        Assert.True(buscar.GetProperty("total").GetInt32() >= 2);
        var buscar2 = await TestAuthHelper.ListarElementosAsync(auth, buscar: "ALGODON");
        Assert.Equal(1, buscar2.GetProperty("total").GetInt32());

        // filtro combinado
        var combinado = await TestAuthHelper.ListarElementosAsync(auth, buscar: "ukiyo", categoria: "remeras", estado: "activo");
        Assert.True(combinado.GetProperty("total").GetInt32() >= 1);
    }

    [Fact]
    public async Task Listar_case_insensitive_categoria_y_estado()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (auth, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        await TestAuthHelper.CrearElementoAsync(auth, nombre: "CaseTest", categoria: "MiCategoria", estado: "activo");
        var catLower = await TestAuthHelper.ListarElementosAsync(auth, categoria: "micategoria");
        Assert.Equal(1, catLower.GetProperty("total").GetInt32());
        var estUpper = await TestAuthHelper.ListarElementosAsync(auth, estado: "ACTIVO");
        Assert.True(estUpper.GetProperty("total").GetInt32() >= 1);
    }

    [Fact]
    public async Task Cross_tenant_404()
    {
        using var factory = new LiveContestFactory();
        var clientA = factory.CreateClient();
        var (authA, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientA, slug: $"a-{Guid.NewGuid():N}"[..8]);
        var clientB = factory.CreateClient();
        var (authB, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientB, slug: $"b-{Guid.NewGuid():N}"[..8]);
        var creado = await TestAuthHelper.CrearElementoAsync(authA, nombre: "Secreto A");
        var id = GetInt(creado, "id");
        var getB = await authB.GetAsync($"/api/elementos/{id}");
        Assert.Equal(HttpStatusCode.NotFound, getB.StatusCode);
        var putB = await authB.PutAsJsonAsync($"/api/elementos/{id}", new { nombre = "Hack" });
        Assert.Equal(HttpStatusCode.NotFound, putB.StatusCode);
        var delB = await authB.DeleteAsync($"/api/elementos/{id}");
        Assert.Equal(HttpStatusCode.NotFound, delB.StatusCode);
        var listaB = await TestAuthHelper.ListarElementosAsync(authB);
        Assert.Equal(0, listaB.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Sin_JWT_401()
    {
        using var factory = new LiveContestFactory();
        var anon = factory.CreateClient();
        var get = await anon.GetAsync("/api/elementos");
        Assert.Equal(HttpStatusCode.Unauthorized, get.StatusCode);
        var post = await anon.PostAsJsonAsync("/api/elementos", new { nombre = "anon" });
        Assert.Equal(HttpStatusCode.Unauthorized, post.StatusCode);
        var put = await anon.PutAsJsonAsync("/api/elementos/1", new { nombre = "anon" });
        Assert.Equal(HttpStatusCode.Unauthorized, put.StatusCode);
        var del = await anon.DeleteAsync("/api/elementos/1");
        Assert.Equal(HttpStatusCode.Unauthorized, del.StatusCode);
        using var form = new System.Net.Http.MultipartFormDataContent();
        var resp = await anon.PostAsync("/api/elementos/import", form);
        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
    }

    [Fact]
    public async Task PlatformAdmin_ve_todo_transversal()
    {
        using var factory = new LiveContestFactory();
        var clientOrg = factory.CreateClient();
        var (authOrg, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientOrg, slug: $"org-{Guid.NewGuid():N}"[..8]);
        var creado = await TestAuthHelper.CrearElementoAsync(authOrg, nombre: "AdminVisible");
        var id = GetInt(creado, "id");
        var admin = await TestAuthHelper.CrearClienteAdminAsync(factory);
        var getAdmin = await admin.GetAsync($"/api/elementos/{id}");
        Assert.Equal(HttpStatusCode.OK, getAdmin.StatusCode);
        var listaAdmin = await TestAuthHelper.ListarElementosAsync(admin);
        Assert.True(listaAdmin.GetProperty("total").GetInt32() >= 1);
    }

    [Fact]
    public async Task Obtener_inexistente_404()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (auth, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var resp = await auth.GetAsync("/api/elementos/999999");
        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
    }

    [Fact]
    public async Task Paginacion_respeta_max_100()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (auth, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        for (int i = 0; i < 3; i++) await TestAuthHelper.CrearElementoAsync(auth, nombre: $"Pag {i} {Guid.NewGuid():N}");
        var resp = await auth.GetAsync("/api/elementos?page=1&pageSize=200");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var json = await TestData.ReadJson(resp);
        Assert.Equal(100, json.GetProperty("pageSize").GetInt32());
    }
}
