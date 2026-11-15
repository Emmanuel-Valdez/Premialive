using System.Net;
using System.Net.Http.Json;

namespace LiveContest.Tests;

public class EventosApiTests
{
    [Fact]
    public async Task Crear_listar_cambiar_estado_y_eliminar()
    {
        using var factory = new LiveContestFactory();
        var organizadorId = await TestData.CrearOrganizador(factory.CreateClient(), "ukiyo");
        var client = TestData.ConOrganizador(factory, organizadorId);

        var crear = await client.PostAsJsonAsync(
            "/api/eventos", TestData.Evento(organizadorId, "navidad-2026"));
        Assert.Equal(HttpStatusCode.Created, crear.StatusCode);
        var evento = await TestData.ReadJson(crear);
        var eventoId = evento.GetProperty("id").GetInt32();
        Assert.Equal("borrador", evento.GetProperty("estado").GetString());

        var listar = await client.GetAsync($"/api/eventos?organizador_id={organizadorId}");
        Assert.Equal(HttpStatusCode.OK, listar.StatusCode);
        var lista = await TestData.ReadJson(listar);
        Assert.Equal(1, lista.GetProperty("total").GetInt32());
        Assert.Equal("navidad-2026", lista.GetProperty("items")[0].GetProperty("slug").GetString());

        var cambiarEstado = await client.PatchAsJsonAsync(
            $"/api/eventos/{eventoId}/estado", new { estado = "programado" });
        Assert.Equal(HttpStatusCode.OK, cambiarEstado.StatusCode);
        var programado = await TestData.ReadJson(cambiarEstado);
        Assert.Equal("programado", programado.GetProperty("estado").GetString());

        var crearBorrador = await client.PostAsJsonAsync(
            "/api/eventos", TestData.Evento(organizadorId, "aniversario"));
        Assert.Equal(HttpStatusCode.Created, crearBorrador.StatusCode);
        var borradorId = (await TestData.ReadJson(crearBorrador)).GetProperty("id").GetInt32();

        var eliminar = await client.DeleteAsync($"/api/eventos/{borradorId}");
        Assert.Equal(HttpStatusCode.NoContent, eliminar.StatusCode);
    }
}
