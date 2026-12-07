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
}
