using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace LiveContest.Tests;

public class MultiTenancyTests
{
    [Fact]
    public async Task Cada_organizador_solo_ve_sus_eventos_con_JWT()
    {
        using var factory = new LiveContestFactory();

        var clientA = factory.CreateClient();
        var (authA, idA, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientA, slug: $"tienda-a-{Guid.NewGuid():N}"[..10]);

        var clientB = factory.CreateClient();
        var (authB, idB, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientB, slug: $"tienda-b-{Guid.NewGuid():N}"[..10]);

        var crearA = await authA.PostAsJsonAsync(
            "/api/eventos", TestData.Evento(idA, "evento-a"));
        Assert.Equal(HttpStatusCode.Created, crearA.StatusCode);

        var crearB = await authB.PostAsJsonAsync(
            "/api/eventos", TestData.Evento(idB, "evento-b"));
        Assert.Equal(HttpStatusCode.Created, crearB.StatusCode);
        var eventoBId = (await TestData.ReadJson(crearB)).GetProperty("id").GetInt32();

        var listaA = await TestData.ReadJson(await authA.GetAsync("/api/eventos"));
        Assert.Equal(1, listaA.GetProperty("total").GetInt32());
        Assert.Equal(
            idA,
            listaA.GetProperty("items")[0].GetProperty("organizadorId").GetInt32());

        var listaB = await TestData.ReadJson(await authB.GetAsync("/api/eventos"));
        Assert.Equal(1, listaB.GetProperty("total").GetInt32());
        Assert.Equal(
            idB,
            listaB.GetProperty("items")[0].GetProperty("organizadorId").GetInt32());

        var cruzado = await authA.GetAsync($"/api/eventos/{eventoBId}");
        Assert.Equal(HttpStatusCode.NotFound, cruzado.StatusCode);
    }

    [Fact]
    public async Task PlatformAdmin_no_ve_datos_de_tenant_query_filter_null()
    {
        using var factory = new LiveContestFactory();

        var clientA = factory.CreateClient();
        var (authA, idA, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientA);
        await authA.PostAsJsonAsync("/api/eventos", TestData.Evento(idA, "evento-a"));

        var clientB = factory.CreateClient();
        var (authB, idB, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientB);
        await authB.PostAsJsonAsync("/api/eventos", TestData.Evento(idB, "evento-b"));

        var admin = await TestAuthHelper.CrearClienteAdminAsync(factory);

        // Admin lista eventos -> 0 por query filter null (deny-by-default)
        var listaAdmin = await TestData.ReadJson(await admin.GetAsync("/api/eventos"));
        Assert.Equal(0, listaAdmin.GetProperty("total").GetInt32());

        // Admin intenta obtener evento de A -> 404
        var anyEvento = await TestData.ReadJson(await authA.GetAsync("/api/eventos"));
        var eventoId = anyEvento.GetProperty("items")[0].GetProperty("id").GetInt32();
        var cruzadoAdmin = await admin.GetAsync($"/api/eventos/{eventoId}");
        Assert.Equal(HttpStatusCode.NotFound, cruzadoAdmin.StatusCode);
    }

    [Fact]
    public async Task Organizador_no_puede_acceder_a_evento_de_otro_via_obtener_actualizar_eliminar()
    {
        using var factory = new LiveContestFactory();

        var clientA = factory.CreateClient();
        var (authA, idA, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientA);
        var crearA = await authA.PostAsJsonAsync("/api/eventos", TestData.Evento(idA, "privado-a"));
        var eventoId = (await TestData.ReadJson(crearA)).GetProperty("id").GetInt32();

        var clientB = factory.CreateClient();
        var (authB, idB, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientB);

        // B intenta GET
        var get = await authB.GetAsync($"/api/eventos/{eventoId}");
        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);

        // B intenta PUT
        var put = await authB.PutAsJsonAsync($"/api/eventos/{eventoId}", new
        {
            nombre = "Hack",
            slug = "hack",
            fechaHora = DateTime.UtcNow.AddHours(2),
            duracionSegundos = 600,
            cantidadPreguntas = 15,
            consueloHabilitado = false,
            consueloMinRespuestas = 0
        });
        Assert.Equal(HttpStatusCode.NotFound, put.StatusCode);

        // B intenta PATCH estado
        var patch = await authB.PatchAsJsonAsync($"/api/eventos/{eventoId}/estado", new { estado = "programado" });
        Assert.Equal(HttpStatusCode.NotFound, patch.StatusCode);

        // B intenta DELETE
        var del = await authB.DeleteAsync($"/api/eventos/{eventoId}");
        Assert.Equal(HttpStatusCode.NotFound, del.StatusCode);
    }

    [Fact]
    public async Task Cross_tenant_con_dos_organizadores_distintos_y_slug_unico()
    {
        using var factory = new LiveContestFactory();

        var clientA = factory.CreateClient();
        var (authA, idA, emailA, slugA) = await TestAuthHelper.RegistrarYLoginAsync(clientA);
        var clientB = factory.CreateClient();
        var (authB, idB, emailB, slugB) = await TestAuthHelper.RegistrarYLoginAsync(clientB);

        Assert.NotEqual(slugA, slugB);
        Assert.NotEqual(emailA, emailB);
        Assert.NotEqual(idA, idB);

        // Ambos pueden crear evento con mismo slug sin conflicto
        var slug = "mismo-slug";
        var eA = await authA.PostAsJsonAsync("/api/eventos", TestData.Evento(idA, slug));
        var eB = await authB.PostAsJsonAsync("/api/eventos", TestData.Evento(idB, slug));
        Assert.Equal(HttpStatusCode.Created, eA.StatusCode);
        Assert.Equal(HttpStatusCode.Created, eB.StatusCode);
    }
}
