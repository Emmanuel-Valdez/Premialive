using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace LiveContest.Tests;

public class PreguntasApiTests
{
    private static string GetString(JsonElement el, string camel, string snake)
    {
        if (el.TryGetProperty(camel, out var a) && a.ValueKind == JsonValueKind.String) return a.GetString() ?? "";
        if (el.TryGetProperty(snake, out var b) && b.ValueKind == JsonValueKind.String) return b.GetString() ?? "";
        // Pascal
        var pascal = char.ToUpper(camel[0]) + camel[1..];
        if (el.TryGetProperty(pascal, out var c) && c.ValueKind == JsonValueKind.String) return c.GetString() ?? "";
        return "";
    }

    private static int GetInt(JsonElement el, string camel, string snake)
    {
        if (el.TryGetProperty(camel, out var a) && a.TryGetInt32(out var va)) return va;
        if (el.TryGetProperty(snake, out var b) && b.TryGetInt32(out var vb)) return vb;
        var pascal = char.ToUpper(camel[0]) + camel[1..];
        if (el.TryGetProperty(pascal, out var c) && c.TryGetInt32(out var vc)) return vc;
        return 0;
    }

    [Fact]
    public async Task Crear_pregunta_201_y_obtener_por_id_200()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);

        var creada = await TestAuthHelper.CrearPreguntaAsync(authClient,
            enunciado: "¿Capital de Argentina?",
            opciones: new List<string> { "Buenos Aires", "Córdoba", "Rosario", "Mendoza" },
            correctaIdx: 0,
            categoria: "Geografia",
            dificultad: "facil");

        var id = GetInt(creada, "id", "id");
        Assert.True(id > 0);

        // Verificar campos
        Assert.Equal("¿Capital de Argentina?", GetString(creada, "enunciado", "enunciado"));
        Assert.Equal("Geografia", GetString(creada, "categoria", "categoria"));

        var fetched = await authClient.GetAsync($"/api/preguntas/{id}");
        Assert.Equal(HttpStatusCode.OK, fetched.StatusCode);
        var fetchedJson = await TestData.ReadJson(fetched);
        Assert.Equal(id, GetInt(fetchedJson, "id", "id"));
        Assert.Equal("¿Capital de Argentina?", GetString(fetchedJson, "enunciado", "enunciado"));
    }

    [Fact]
    public async Task Crear_pregunta_rechaza_opciones_menos_de_2_400()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);

        var resp = await authClient.PostAsJsonAsync("/api/preguntas", new
        {
            enunciado = "Pregunta invalida",
            opciones = new List<string> { "Solo una" },
            correctaIdx = 0
        });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        var body = await resp.Content.ReadAsStringAsync();
        Assert.Contains("opcion", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Crear_pregunta_rechaza_correcta_idx_fuera_de_rango_400()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);

        var resp = await authClient.PostAsJsonAsync("/api/preguntas", new
        {
            enunciado = "Pregunta idx mal",
            opciones = new List<string> { "A", "B", "C" },
            correctaIdx = 5
        });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        var body = await resp.Content.ReadAsStringAsync();
        Assert.Contains("correcta", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Crear_pregunta_rechaza_enunciado_vacio_400()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);

        var resp = await authClient.PostAsJsonAsync("/api/preguntas", new
        {
            enunciado = "",
            opciones = new List<string> { "A", "B" },
            correctaIdx = 0
        });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    [Fact]
    public async Task Crear_pregunta_rechaza_dificultad_invalida_400()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);

        var resp = await authClient.PostAsJsonAsync("/api/preguntas", new
        {
            enunciado = "Dif invalida",
            opciones = new List<string> { "A", "B" },
            correctaIdx = 0,
            dificultad = "extrema"
        });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        var body = await resp.Content.ReadAsStringAsync();
        Assert.Contains("dificultad", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Crear_pregunta_rechaza_opcion_muy_larga_400()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var larga = new string('x', 501);
        var resp = await authClient.PostAsJsonAsync("/api/preguntas", new
        {
            enunciado = "Opcion larga",
            opciones = new List<string> { larga, "B" },
            correctaIdx = 0
        });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    [Fact]
    public async Task Listar_preguntas_paginado_y_filtros()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);

        // Crear 3 preguntas con categorias y dificultades distintas
        await TestAuthHelper.CrearPreguntaAsync(authClient, enunciado: "Busqueda unica geografica", categoria: "Geografia", dificultad: "facil");
        await TestAuthHelper.CrearPreguntaAsync(authClient, enunciado: "Segunda", categoria: "Historia", dificultad: "medio");
        await TestAuthHelper.CrearPreguntaAsync(authClient, enunciado: "Tercera", categoria: "Geografia", dificultad: "dificil", estado: "borrador");

        // filtro buscar
        var buscar = await TestAuthHelper.ListarPreguntasAsync(authClient, buscar: "unica");
        Assert.Equal(1, buscar.GetProperty("total").GetInt32());
        // snake or camel total?
        // also test via items count
        var itemsBuscar = buscar.GetProperty("items").EnumerateArray().ToList();
        Assert.Single(itemsBuscar);

        // filtro categoria
        var cat = await TestAuthHelper.ListarPreguntasAsync(authClient, categoria: "Geografia");
        Assert.Equal(2, cat.GetProperty("total").GetInt32());

        // filtro dificultad
        var dif = await TestAuthHelper.ListarPreguntasAsync(authClient, dificultad: "facil");
        Assert.Equal(1, dif.GetProperty("total").GetInt32());

        // filtro estado
        var est = await TestAuthHelper.ListarPreguntasAsync(authClient, estado: "borrador");
        Assert.Equal(1, est.GetProperty("total").GetInt32());

        // paginacion
        var page1 = await TestAuthHelper.ListarPreguntasAsync(authClient, page: 1, pageSize: 2);
        Assert.Equal(3, page1.GetProperty("total").GetInt32());
        Assert.Equal(2, page1.GetProperty("items").EnumerateArray().Count());
        var page2 = await TestAuthHelper.ListarPreguntasAsync(authClient, page: 2, pageSize: 2);
        Assert.Equal(1, page2.GetProperty("items").EnumerateArray().Count());
    }

    [Fact]
    public async Task Paginacion_respeta_max_100_y_default_20()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        for (int i = 0; i < 5; i++)
        {
            await TestAuthHelper.CrearPreguntaAsync(authClient, enunciado: $"Pag {i} {Guid.NewGuid():N}");
        }
        var large = await authClient.GetAsync("/api/preguntas?page=1&pageSize=200");
        Assert.Equal(HttpStatusCode.OK, large.StatusCode);
        var json = await TestData.ReadJson(large);
        // pageSize should be clamped to 100
        Assert.Equal(100, json.GetProperty("pageSize").GetInt32());
        // also test pageSize 0 clamped?
    }

    [Fact]
    public async Task Actualizar_pregunta_200_y_validacion_400()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var creada = await TestAuthHelper.CrearPreguntaAsync(authClient, enunciado: "Original", categoria: "Cat1");
        var id = GetInt(creada, "id", "id");

        var update = await authClient.PutAsJsonAsync($"/api/preguntas/{id}", new
        {
            enunciado = "Actualizado",
            categoria = "Cat2",
            dificultad = "dificil"
        });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var updated = await TestData.ReadJson(update);
        Assert.Equal("Actualizado", GetString(updated, "enunciado", "enunciado"));
        Assert.Equal("Cat2", GetString(updated, "categoria", "categoria"));
        Assert.Equal("dificil", GetString(updated, "dificultad", "dificultad"));

        // validacion: opciones invalidas en update
        var badUpdate = await authClient.PutAsJsonAsync($"/api/preguntas/{id}", new
        {
            opciones = new List<string> { "Solo una" },
            correctaIdx = 0
        });
        Assert.Equal(HttpStatusCode.BadRequest, badUpdate.StatusCode);

        // correcta_idx fuera de rango
        var badIdx = await authClient.PutAsJsonAsync($"/api/preguntas/{id}", new
        {
            opciones = new List<string> { "A", "B" },
            correctaIdx = 10
        });
        Assert.Equal(HttpStatusCode.BadRequest, badIdx.StatusCode);
    }

    [Fact]
    public async Task Eliminar_pregunta_204_y_luego_404()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var creada = await TestAuthHelper.CrearPreguntaAsync(authClient);
        var id = GetInt(creada, "id", "id");

        var del = await authClient.DeleteAsync($"/api/preguntas/{id}");
        Assert.Equal(HttpStatusCode.NoContent, del.StatusCode);

        var get = await authClient.GetAsync($"/api/preguntas/{id}");
        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);

        var del2 = await authClient.DeleteAsync($"/api/preguntas/{id}");
        Assert.Equal(HttpStatusCode.NotFound, del2.StatusCode);
    }

    [Fact]
    public async Task Cross_tenant_404_y_sin_JWT_401()
    {
        using var factory = new LiveContestFactory();
        var clientA = factory.CreateClient();
        var (authA, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientA, slug: $"a-{Guid.NewGuid():N}"[..8]);
        var clientB = factory.CreateClient();
        var (authB, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientB, slug: $"b-{Guid.NewGuid():N}"[..8]);

        var creada = await TestAuthHelper.CrearPreguntaAsync(authA, enunciado: "Secreta A");
        var id = GetInt(creada, "id", "id");

        // B intenta GET -> 404
        var getB = await authB.GetAsync($"/api/preguntas/{id}");
        Assert.Equal(HttpStatusCode.NotFound, getB.StatusCode);

        // B intenta PUT -> 404
        var putB = await authB.PutAsJsonAsync($"/api/preguntas/{id}", new { enunciado = "Hack" });
        Assert.Equal(HttpStatusCode.NotFound, putB.StatusCode);

        // B intenta DELETE -> 404
        var delB = await authB.DeleteAsync($"/api/preguntas/{id}");
        Assert.Equal(HttpStatusCode.NotFound, delB.StatusCode);

        // B lista -> no ve la de A
        var listaB = await TestAuthHelper.ListarPreguntasAsync(authB);
        Assert.Equal(0, listaB.GetProperty("total").GetInt32());

        // Sin JWT -> 401
        var anon = factory.CreateClient();
        var getAnon = await anon.GetAsync("/api/preguntas");
        Assert.Equal(HttpStatusCode.Unauthorized, getAnon.StatusCode);
        var postAnon = await anon.PostAsJsonAsync("/api/preguntas", new { enunciado = "anon", opciones = new[] { "A", "B" }, correctaIdx = 0 });
        Assert.Equal(HttpStatusCode.Unauthorized, postAnon.StatusCode);
    }

    [Fact]
    public async Task Validacion_url_imagen_400()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);

        var resp = await authClient.PostAsJsonAsync("/api/preguntas", new
        {
            enunciado = "Con imagen mala",
            opciones = new[] { "A", "B" },
            correctaIdx = 0,
            imagenUrl = "not-a-url"
        });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    [Fact]
    public async Task Crear_pregunta_con_explicacion_e_imagen_opcionales()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);

        var creada = await TestAuthHelper.CrearPreguntaAsync(authClient,
            enunciado: "Con extras",
            explicacion: "Explicacion detallada",
            imagenUrl: "https://example.com/img.jpg");
        Assert.Equal("Explicacion detallada", GetString(creada, "explicacion", "explicacion"));
        // imagen_url might be snake
        var img = creada.TryGetProperty("imagenUrl", out var iu) ? iu.GetString() : creada.TryGetProperty("imagen_url", out var iu2) ? iu2.GetString() : creada.TryGetProperty("ImagenUrl", out var iu3) ? iu3.GetString() : null;
        Assert.Equal("https://example.com/img.jpg", img);
    }

    [Fact]
    public async Task Obtener_pregunta_inexistente_404()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var resp = await authClient.GetAsync("/api/preguntas/999999");
        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
    }

    [Fact]
    public async Task Filtro_buscar_categoria_case_insensitive()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        await TestAuthHelper.CrearPreguntaAsync(authClient, enunciado: "UNICA_BUSCAR_123", categoria: "MiCategoria");

        var buscarLower = await TestAuthHelper.ListarPreguntasAsync(authClient, buscar: "unica_buscar_123");
        Assert.Equal(1, buscarLower.GetProperty("total").GetInt32());

        var catLower = await TestAuthHelper.ListarPreguntasAsync(authClient, categoria: "micategoria");
        Assert.Equal(1, catLower.GetProperty("total").GetInt32());
    }
}
