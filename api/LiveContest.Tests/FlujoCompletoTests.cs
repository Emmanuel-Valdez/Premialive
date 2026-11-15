using System.Net;
using System.Net.Http.Json;

namespace LiveContest.Tests;

public class FlujoCompletoTests
{
    [Fact]
    public async Task Organizador_crea_evento_y_lo_lista()
    {
        using var factory = new LiveContestFactory();
        var organizadorId = await TestData.CrearOrganizador(factory.CreateClient(), "tienda-uno");
        var client = TestData.ConOrganizador(factory, organizadorId);

        var crear = await client.PostAsJsonAsync(
            "/api/eventos", TestData.Evento(organizadorId, "concurso-verano"));
        Assert.Equal(HttpStatusCode.Created, crear.StatusCode);
        var creado = await TestData.ReadJson(crear);
        Assert.Equal(organizadorId, creado.GetProperty("organizadorId").GetInt32());

        var listar = await client.GetAsync(
            $"/api/eventos?organizador_id={organizadorId}&buscar=verano");
        Assert.Equal(HttpStatusCode.OK, listar.StatusCode);
        var lista = await TestData.ReadJson(listar);
        Assert.Equal(1, lista.GetProperty("total").GetInt32());
        Assert.Equal(
            "concurso-verano",
            lista.GetProperty("items")[0].GetProperty("slug").GetString());
    }
}
