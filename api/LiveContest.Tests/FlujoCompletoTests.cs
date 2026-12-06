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
}
