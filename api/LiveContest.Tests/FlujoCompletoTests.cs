using System.Net;
using System.Net.Http.Json;

namespace LiveContest.Tests;

public class FlujoCompletoTests
{
    [Fact]
    public async Task Flujo_registro_login_crear_evento_y_listar_filtrado_JWT()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();

        var slug = $"tienda-{Guid.NewGuid():N}"[..8];
        var email = $"{slug}@test.local";
        var (authClient, organizadorId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client, slug, email, "Password1");

        // Verificar que /me funciona
        var me = await authClient.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);

        var crear = await authClient.PostAsJsonAsync(
            "/api/eventos", TestData.Evento(organizadorId, "concurso-verano"));
        Assert.True(crear.StatusCode == HttpStatusCode.Created, await crear.Content.ReadAsStringAsync());
        var creado = await TestData.ReadJson(crear);
        Assert.Equal(organizadorId, creado.GetProperty("organizadorId").GetInt32());

        var listar = await authClient.GetAsync(
            $"/api/eventos?buscar=verano");
        Assert.Equal(HttpStatusCode.OK, listar.StatusCode);
        var lista = await TestData.ReadJson(listar);
        Assert.Equal(1, lista.GetProperty("total").GetInt32());
        Assert.Equal(
            "concurso-verano",
            lista.GetProperty("items")[0].GetProperty("slug").GetString());

        // Listar sin filtro de búsqueda también debe devolver el evento por token
        var listarTodo = await TestData.ReadJson(await authClient.GetAsync("/api/eventos"));
        Assert.Equal(1, listarTodo.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Organizador_crea_evento_y_lo_lista_con_JWT()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, organizadorId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);

        var crear = await authClient.PostAsJsonAsync(
            "/api/eventos", TestData.Evento(organizadorId, "concurso-verano"));
        Assert.Equal(HttpStatusCode.Created, crear.StatusCode);
        var creado = await TestData.ReadJson(crear);
        Assert.Equal(organizadorId, creado.GetProperty("organizadorId").GetInt32());

        var listar = await authClient.GetAsync(
            $"/api/eventos?buscar=verano");
        Assert.Equal(HttpStatusCode.OK, listar.StatusCode);
        var lista = await TestData.ReadJson(listar);
        Assert.Equal(1, lista.GetProperty("total").GetInt32());
        Assert.Equal(
            "concurso-verano",
            lista.GetProperty("items")[0].GetProperty("slug").GetString());
    }

    [Fact]
    public async Task Flujo_completo_participante_registro_me_actualizacion_y_listado_organizador()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, organizadorId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);

        // Crear evento
        var slug = $"flujo-{Guid.NewGuid():N}"[..10];
        var crear = await authClient.PostAsJsonAsync("/api/eventos", TestData.Evento(organizadorId, slug));
        Assert.True(crear.StatusCode == HttpStatusCode.Created, $"crear flujo failed {crear.StatusCode} body {await crear.Content.ReadAsStringAsync()}");
        var eventoId = (await TestData.ReadJson(crear)).GetProperty("id").GetInt32();

        // Registrar participante (público, sin JWT)
        var anon = factory.CreateClient();
        var registro = await anon.PostAsJsonAsync($"/api/eventos/{eventoId}/participantes/registro", new
        {
            nombre = "Flujo Participante",
            email = "flujo@test.local",
            telefono = "+54911000000",
            basesAceptadas = true,
            basesVersion = "v1",
            consentimientoComercial = false
        });
        Assert.Equal(HttpStatusCode.Created, registro.StatusCode);
        var registroJson = await TestData.ReadJson(registro);
        string codigo = "";
        if (registroJson.TryGetProperty("codigoAcceso", out var ca)) codigo = ca.GetString() ?? "";
        else if (registroJson.TryGetProperty("codigo_acceso", out var ca2)) codigo = ca2.GetString() ?? "";
        Assert.False(string.IsNullOrWhiteSpace(codigo));

        // GET /me via header
        var partClient = TestAuthHelper.CrearClienteParticipante(factory, codigo);
        var me = await partClient.GetAsync("/api/participantes/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        var meJson = await TestData.ReadJson(me);
        var emailMe = meJson.TryGetProperty("email", out var e) ? e.GetString() : meJson.GetProperty("Email").GetString();
        Assert.Equal("flujo@test.local", emailMe);

        // PUT /me actualiza
        var put = await partClient.PutAsJsonAsync("/api/participantes/me", new
        {
            nombre = "Flujo Actualizado",
            telefono = "+54911000001",
            consentimientoComercial = true,
            consentimientoVersion = "v2"
        });
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        var putJson = await TestData.ReadJson(put);
        var nombrePut = putJson.TryGetProperty("nombre", out var n) ? n.GetString() : putJson.GetProperty("Nombre").GetString();
        Assert.Equal("Flujo Actualizado", nombrePut);

        // Verificar GET /me refleja actualización
        var me2 = await partClient.GetAsync("/api/participantes/me");
        var me2Json = await TestData.ReadJson(me2);
        var nombre2 = me2Json.TryGetProperty("nombre", out var n2) ? n2.GetString() : me2Json.GetProperty("Nombre").GetString();
        Assert.Equal("Flujo Actualizado", nombre2);

        // Listar como organizador propietario
        var lista = await TestData.ReadJson(await authClient.GetAsync($"/api/eventos/{eventoId}/participantes"));
        Assert.Equal(1, lista.GetProperty("total").GetInt32());
        var rawLista = lista.GetRawText().ToLowerInvariant();
        Assert.DoesNotContain("codigoacceso", rawLista);
        // Filtro buscar debe encontrarlo
        var buscar = await TestData.ReadJson(await authClient.GetAsync($"/api/eventos/{eventoId}/participantes?buscar=flujo"));
        Assert.Equal(1, buscar.GetProperty("total").GetInt32());
        // Consentimiento comercial ahora true
        var filtro = await TestData.ReadJson(await authClient.GetAsync($"/api/eventos/{eventoId}/participantes?consentimiento_comercial=true"));
        Assert.Equal(1, filtro.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Flujo_completo_banco_seleccion_congelacion_y_tenant()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, organizadorId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);

        // Crear evento cercano para permitir transicion a en_preparacion (<30min)
        var slug = $"flujo-preg-{Guid.NewGuid():N}"[..8];
        var crear = await authClient.PostAsJsonAsync("/api/eventos", TestData.EventoCercano(organizadorId, slug, 20));
        Assert.True(crear.StatusCode == HttpStatusCode.Created, await crear.Content.ReadAsStringAsync());
        var eventoId = (await TestData.ReadJson(crear)).GetProperty("id").GetInt32();

        // Crear 20 preguntas via helper (usa TestAuthHelper)
        for (int i = 0; i < 20; i++)
        {
            await TestAuthHelper.CrearPreguntaAsync(authClient,
                enunciado: $"Pregunta flujo {i} {Guid.NewGuid():N}",
                opciones: new List<string> { "A", "B", "C", "D" },
                correctaIdx: i % 4,
                categoria: i % 2 == 0 ? "Geografia" : "Historia",
                dificultad: i % 3 == 0 ? "facil" : i % 3 == 1 ? "medio" : "dificil");
        }

        // Seleccionar 15 para evento (usa helper)
        var seleccion = await TestAuthHelper.SeleccionarPreguntasAsync(authClient, eventoId, 15);
        Assert.Equal(15, seleccion.EnumerateArray().Count());
        Assert.Equal(15, seleccion.EnumerateArray().Select(e => e.GetProperty("preguntaId").GetInt32()).Distinct().Count());

        // Verificar GET por evento con orden (usa helper)
        var porEvento = await TestAuthHelper.ListarPreguntasPorEventoAsync(authClient, eventoId);
        Assert.Equal(15, porEvento.GetArrayLength());
        var ordenes = porEvento.EnumerateArray().Select(e => e.GetProperty("orden").GetInt32()).OrderBy(o => o).ToList();
        Assert.Equal(Enumerable.Range(0, 15), ordenes);

        // Verificar que listar banco general sigue viendo 20
        var banco = await TestAuthHelper.ListarPreguntasAsync(authClient);
        Assert.Equal(20, banco.GetProperty("total").GetInt32());

        // Transicionar a en_preparacion (congelado)
        var prog = await authClient.PatchAsJsonAsync($"/api/eventos/{eventoId}/estado", new { estado = "programado" });
        Assert.Equal(HttpStatusCode.OK, prog.StatusCode);
        var prep = await authClient.PatchAsJsonAsync($"/api/eventos/{eventoId}/estado", new { estado = "en_preparacion" });
        Assert.Equal(HttpStatusCode.OK, prep.StatusCode);

        // Verificar flag preguntas_congeladas true en GET evento
        var eventoGet = await TestData.ReadJson(await authClient.GetAsync($"/api/eventos/{eventoId}"));
        bool congeladas = false;
        if (eventoGet.TryGetProperty("preguntasCongeladas", out var pc)) congeladas = pc.GetBoolean();
        else if (eventoGet.TryGetProperty("preguntas_congeladas", out var pc2)) congeladas = pc2.GetBoolean();
        else if (eventoGet.TryGetProperty("PreguntasCongeladas", out var pc3)) congeladas = pc3.GetBoolean();
        Assert.True(congeladas);

        // Intentar re-seleccionar debe dar 409 preguntas_congeladas
        var reSel = await TestAuthHelper.SeleccionarPreguntasConRespuestaAsync(authClient, eventoId, 15);
        Assert.Equal(HttpStatusCode.Conflict, reSel.StatusCode);
        Assert.Contains("preguntas_congeladas", await reSel.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);

        // Listar como otro organizador debe dar 404 (no revela)
        var clientB = factory.CreateClient();
        var (authB, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientB, slug: $"otro-{Guid.NewGuid():N}"[..8]);
        var getCross = await authB.GetAsync($"/api/eventos/{eventoId}/preguntas");
        Assert.Equal(HttpStatusCode.NotFound, getCross.StatusCode);

        // Organizador original sigue viendo su lista congelada
        var listaFinal = await TestAuthHelper.ListarPreguntasPorEventoAsync(authClient, eventoId);
        Assert.Equal(15, listaFinal.GetArrayLength());
    }
}
