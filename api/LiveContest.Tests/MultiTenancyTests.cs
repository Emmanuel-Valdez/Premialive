using System.Net;
using System.Net.Http.Json;

namespace LiveContest.Tests;

public class MultiTenancyTests
{
    [Fact]
    public async Task Cada_organizador_solo_ve_sus_eventos()
    {
        using var factory = new LiveContestFactory();
        var organizadorA = await TestData.CrearOrganizador(factory.CreateClient(), "tienda-a");
        var organizadorB = await TestData.CrearOrganizador(factory.CreateClient(), "tienda-b");

        var clientA = TestData.ConOrganizador(factory, organizadorA);
        var clientB = TestData.ConOrganizador(factory, organizadorB);

        var crearA = await clientA.PostAsJsonAsync(
            "/api/eventos", TestData.Evento(organizadorA, "evento-a"));
        Assert.Equal(HttpStatusCode.Created, crearA.StatusCode);

        var crearB = await clientB.PostAsJsonAsync(
            "/api/eventos", TestData.Evento(organizadorB, "evento-b"));
        Assert.Equal(HttpStatusCode.Created, crearB.StatusCode);
        var eventoBId = (await TestData.ReadJson(crearB)).GetProperty("id").GetInt32();

        var listaA = await TestData.ReadJson(await clientA.GetAsync("/api/eventos"));
        Assert.Equal(1, listaA.GetProperty("total").GetInt32());
        Assert.Equal(
            organizadorA,
            listaA.GetProperty("items")[0].GetProperty("organizadorId").GetInt32());

        var listaB = await TestData.ReadJson(await clientB.GetAsync("/api/eventos"));
        Assert.Equal(1, listaB.GetProperty("total").GetInt32());
        Assert.Equal(
            organizadorB,
            listaB.GetProperty("items")[0].GetProperty("organizadorId").GetInt32());

        var cruzado = await clientA.GetAsync($"/api/eventos/{eventoBId}");
        Assert.Equal(HttpStatusCode.NotFound, cruzado.StatusCode);
    }
}
