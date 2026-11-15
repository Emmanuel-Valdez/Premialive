using System.Net;
using System.Net.Http.Json;
using LiveContest.Core.DTOs.Organizador;

namespace LiveContest.Tests;

public class OrganizadoresApiTests
{
    [Fact]
    public async Task Crud_completo()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();

        var crear = await client.PostAsJsonAsync("/api/organizadores", new
        {
            nombre = "Ukiyo",
            slug = "ukiyo",
            contactoEmail = "hola@ukiyo.test"
        });
        Assert.Equal(HttpStatusCode.Created, crear.StatusCode);
        var creado = await crear.Content.ReadFromJsonAsync<OrganizadorResponse>();
        Assert.NotNull(creado);
        Assert.True(creado!.Id > 0);

        var listar = await client.GetAsync("/api/organizadores");
        Assert.Equal(HttpStatusCode.OK, listar.StatusCode);
        var lista = await listar.Content.ReadFromJsonAsync<OrganizadorListResponse>();
        Assert.NotNull(lista);
        Assert.Contains(lista!.Items, o => o.Id == creado.Id);

        var obtener = await client.GetAsync($"/api/organizadores/{creado.Id}");
        Assert.Equal(HttpStatusCode.OK, obtener.StatusCode);

        var actualizar = await client.PutAsJsonAsync($"/api/organizadores/{creado.Id}", new
        {
            nombre = "Ukiyo Studio",
            slug = "ukiyo",
            contactoEmail = "hola@ukiyo.test"
        });
        Assert.Equal(HttpStatusCode.OK, actualizar.StatusCode);
        var actualizado = await actualizar.Content.ReadFromJsonAsync<OrganizadorResponse>();
        Assert.Equal("Ukiyo Studio", actualizado!.Nombre);

        var eliminar = await client.DeleteAsync($"/api/organizadores/{creado.Id}");
        Assert.Equal(HttpStatusCode.NoContent, eliminar.StatusCode);

        var obtenerEliminado = await client.GetAsync($"/api/organizadores/{creado.Id}");
        Assert.Equal(HttpStatusCode.NotFound, obtenerEliminado.StatusCode);
    }
}
