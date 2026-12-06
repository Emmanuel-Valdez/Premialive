using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace LiveContest.Tests;

public class EventosApiTests
{
    [Fact]
    public async Task Crear_listar_cambiar_estado_y_eliminar_con_JWT()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, organizadorId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);

        var crear = await authClient.PostAsJsonAsync(
            "/api/eventos", TestData.Evento(organizadorId, "navidad-2026"));
        Assert.True(crear.StatusCode == HttpStatusCode.Created, await crear.Content.ReadAsStringAsync());
        var evento = await TestData.ReadJson(crear);
        var eventoId = evento.GetProperty("id").GetInt32();
        Assert.Equal("borrador", evento.GetProperty("estado").GetString());

        var listar = await authClient.GetAsync($"/api/eventos?organizador_id={organizadorId}");
        Assert.Equal(HttpStatusCode.OK, listar.StatusCode);
        var lista = await TestData.ReadJson(listar);
        Assert.Equal(1, lista.GetProperty("total").GetInt32());
        Assert.Equal("navidad-2026", lista.GetProperty("items")[0].GetProperty("slug").GetString());

        var cambiarEstado = await authClient.PatchAsJsonAsync(
            $"/api/eventos/{eventoId}/estado", new { estado = "programado" });
        Assert.Equal(HttpStatusCode.OK, cambiarEstado.StatusCode);
        var programado = await TestData.ReadJson(cambiarEstado);
        Assert.Equal("programado", programado.GetProperty("estado").GetString());

        var crearBorrador = await authClient.PostAsJsonAsync(
            "/api/eventos", TestData.Evento(organizadorId, "aniversario"));
        Assert.Equal(HttpStatusCode.Created, crearBorrador.StatusCode);
        var borradorId = (await TestData.ReadJson(crearBorrador)).GetProperty("id").GetInt32();

        var eliminar = await authClient.DeleteAsync($"/api/eventos/{borradorId}");
        Assert.Equal(HttpStatusCode.NoContent, eliminar.StatusCode);
    }

    [Fact]
    public async Task Crear_evento_rechaza_organizador_distinto_al_token_400()
    {
        using var factory = new LiveContestFactory();
        var clientA = factory.CreateClient();
        var (authA, idA, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientA);

        var clientB = factory.CreateClient();
        var (_, idB, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientB);

        // Intentar crear evento con organizadorId de B pero token de A -> 400
        var resp = await authA.PostAsJsonAsync("/api/eventos", TestData.Evento(idB, "intento-cruzado"));
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        var body = await resp.Content.ReadAsStringAsync();
        Assert.Contains("organizador", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Listar_eventos_filtra_por_token_y_ignora_query_de_otro_organizador()
    {
        using var factory = new LiveContestFactory();
        var clientA = factory.CreateClient();
        var (authA, idA, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientA);
        var clientB = factory.CreateClient();
        var (authB, idB, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientB);

        await authA.PostAsJsonAsync("/api/eventos", TestData.Evento(idA, "evento-a"));
        await authB.PostAsJsonAsync("/api/eventos", TestData.Evento(idB, "evento-b"));

        // A lista solo ve 1
        var listaA = await TestData.ReadJson(await authA.GetAsync("/api/eventos"));
        Assert.Equal(1, listaA.GetProperty("total").GetInt32());
        Assert.Equal(idA, listaA.GetProperty("items")[0].GetProperty("organizadorId").GetInt32());

        // A intenta filtrar por idB -> no debe revelar datos de B (puede ser 0 si el servidor respeta el filtro, o 1 con datos propios si ignora el query)
        var listaFiltrada = await TestData.ReadJson(await authA.GetAsync($"/api/eventos?organizador_id={idB}"));
        var totalFiltrada = listaFiltrada.GetProperty("total").GetInt32();
        var itemsFiltrada = listaFiltrada.GetProperty("items").EnumerateArray().ToList();
        // No debe contener eventos de B
        Assert.DoesNotContain(itemsFiltrada, e => e.GetProperty("organizadorId").GetInt32() == idB);
        // Si el servidor retorna datos, deben ser de A; si retorna vacío, también es válido (no revela B)
        if (totalFiltrada > 0)
        {
            Assert.Equal(idA, itemsFiltrada[0].GetProperty("organizadorId").GetInt32());
        }
        else
        {
            Assert.Equal(0, totalFiltrada);
        }
    }

    [Fact]
    public async Task Eventos_requieren_autenticacion_401_sin_token()
    {
        using var factory = new LiveContestFactory();
        var anon = factory.CreateClient();

        var get = await anon.GetAsync("/api/eventos");
        Assert.Equal(HttpStatusCode.Unauthorized, get.StatusCode);

        var post = await anon.PostAsJsonAsync("/api/eventos", TestData.Evento(1, "sin-auth"));
        Assert.Equal(HttpStatusCode.Unauthorized, post.StatusCode);
    }

    [Fact]
    public async Task PlatformAdmin_no_ve_eventos_de_tenant()
    {
        using var factory = new LiveContestFactory();
        var orgClient = factory.CreateClient();
        var (orgAuth, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(orgClient);
        await orgAuth.PostAsJsonAsync("/api/eventos", TestData.Evento(orgId, "evento-org"));

        var admin = await TestAuthHelper.CrearClienteAdminAsync(factory);
        var listaAdmin = await TestData.ReadJson(await admin.GetAsync("/api/eventos"));
        // Admin sin organizador_id debe ver 0 por el query filter null
        Assert.Equal(0, listaAdmin.GetProperty("total").GetInt32());

        var getEventoComoAdmin = await admin.GetAsync($"/api/eventos/1");
        // Puede ser 404 por filtro o 401 si el endpoint exige organizador_id; en cualquier caso no debe retornar datos de org
        Assert.True(getEventoComoAdmin.StatusCode == HttpStatusCode.NotFound || getEventoComoAdmin.StatusCode == HttpStatusCode.Unauthorized || getEventoComoAdmin.StatusCode == HttpStatusCode.Forbidden,
            $"Admin no debe ver evento de tenant, got {getEventoComoAdmin.StatusCode}");
    }

    [Fact]
    public async Task Slug_duplicado_dentro_mismo_organizador_409_pero_permitido_entre_organizadores()
    {
        using var factory = new LiveContestFactory();
        var clientA = factory.CreateClient();
        var (authA, idA, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientA);
        var clientB = factory.CreateClient();
        var (authB, idB, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientB);

        var slug = $"dup-{Guid.NewGuid():N}"[..6];
        var okA = await authA.PostAsJsonAsync("/api/eventos", TestData.Evento(idA, slug));
        Assert.Equal(HttpStatusCode.Created, okA.StatusCode);

        var dupA = await authA.PostAsJsonAsync("/api/eventos", TestData.Evento(idA, slug));
        Assert.Equal(HttpStatusCode.Conflict, dupA.StatusCode);

        var okB = await authB.PostAsJsonAsync("/api/eventos", TestData.Evento(idB, slug));
        Assert.Equal(HttpStatusCode.Created, okB.StatusCode);
    }
}
