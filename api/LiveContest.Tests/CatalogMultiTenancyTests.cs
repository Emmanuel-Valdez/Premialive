using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace LiveContest.Tests;

public class CatalogMultiTenancyTests
{
    [Fact]
    public async Task Galerias_separadas_cada_organizador_solo_ve_sus_elementos()
    {
        using var factory = new LiveContestFactory();
        var clientA = factory.CreateClient();
        var regA = await TestAuthHelper.RegistrarYLoginAsync(clientA);
        var authA = regA.Client;
        var clientB = factory.CreateClient();
        var regB = await TestAuthHelper.RegistrarYLoginAsync(clientB);
        var authB = regB.Client;

        for (int i = 0; i < 5; i++) await TestAuthHelper.CrearElementoAsync(authA, nombre: $"A Elem {i} {Guid.NewGuid():N}", categoria: "remeras", posicion: i);
        for (int i = 0; i < 3; i++) await TestAuthHelper.CrearElementoAsync(authB, nombre: $"B Elem {i} {Guid.NewGuid():N}", categoria: "otros", posicion: i);

        var listaA = await TestAuthHelper.ListarElementosAsync(authA);
        Assert.Equal(5, listaA.GetProperty("total").GetInt32());
        var listaB = await TestAuthHelper.ListarElementosAsync(authB);
        Assert.Equal(3, listaB.GetProperty("total").GetInt32());

        var creadoB = await TestAuthHelper.CrearElementoAsync(authB, nombre: "Secreto B");
        var idB = creadoB.GetProperty("id").GetInt32();
        var getCross = await authA.GetAsync($"/api/elementos/{idB}");
        Assert.Equal(HttpStatusCode.NotFound, getCross.StatusCode);

        var creadoA = await TestAuthHelper.CrearElementoAsync(authA, nombre: "Secreto A");
        var idA = creadoA.GetProperty("id").GetInt32();
        var getCrossB = await authB.GetAsync($"/api/elementos/{idA}");
        Assert.Equal(HttpStatusCode.NotFound, getCrossB.StatusCode);

        var csvA = "nombre,descripcion,precio,moneda,enlace_externo,categoria,posicion,estado,imagenes\n" +
            $"ImportA{Guid.NewGuid():N},Desc,10,ARS,https://tienda.com/a,remeras,1,activo,\n";
        await TestAuthHelper.ImportarElementosAsync(authA, csvA);
        var listaAAfter = await TestAuthHelper.ListarElementosAsync(authA);
        Assert.Equal(7, listaAAfter.GetProperty("total").GetInt32());
        var listaBAfter = await TestAuthHelper.ListarElementosAsync(authB);
        Assert.Equal(4, listaBAfter.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task PlatformAdmin_ve_cualquier_galeria()
    {
        using var factory = new LiveContestFactory();
        var clientOrg = factory.CreateClient();
        var regOrg = await TestAuthHelper.RegistrarYLoginAsync(clientOrg);
        var authOrg = regOrg.Client;
        for (int i = 0; i < 2; i++) await TestAuthHelper.CrearElementoAsync(authOrg, nombre: $"OrgElem {i} {Guid.NewGuid():N}");
        var admin = await TestAuthHelper.CrearClienteAdminAsync(factory);
        var listaAdmin = await TestAuthHelper.ListarElementosAsync(admin);
        Assert.True(listaAdmin.GetProperty("total").GetInt32() >= 2);
        var creado = await TestAuthHelper.CrearElementoAsync(authOrg, nombre: "AdminVer");
        var id = creado.GetProperty("id").GetInt32();
        var getAdmin = await admin.GetAsync($"/api/elementos/{id}");
        Assert.Equal(HttpStatusCode.OK, getAdmin.StatusCode);
    }

    [Fact]
    public async Task Catalogo_publico_aislado_entre_organizadores()
    {
        using var factory = new LiveContestFactory();
        var clientA = factory.CreateClient();
        var regA = await TestAuthHelper.RegistrarYLoginAsync(clientA);
        var authA = regA.Client;
        var orgA = regA.OrganizadorId;
        var clientB = factory.CreateClient();
        var regB = await TestAuthHelper.RegistrarYLoginAsync(clientB);
        var authB = regB.Client;
        var orgB = regB.OrganizadorId;

        var crearA = await authA.PostAsJsonAsync("/api/eventos", TestData.EventoConCatalogo(orgA, $"evt-a-{Guid.NewGuid():N}"[..10], true, 20));
        Assert.Equal(HttpStatusCode.Created, crearA.StatusCode);
        var eventoA = (await TestData.ReadJson(crearA)).GetProperty("id").GetInt32();
        var crearB = await authB.PostAsJsonAsync("/api/eventos", TestData.EventoConCatalogo(orgB, $"evt-b-{Guid.NewGuid():N}"[..10], true, 20));
        var eventoB = (await TestData.ReadJson(crearB)).GetProperty("id").GetInt32();

        await TestAuthHelper.CrearElementoAsync(authA, nombre: "Elem A1", categoria: "remeras", estado: "activo");
        await TestAuthHelper.CrearElementoAsync(authB, nombre: "Elem B1", categoria: "remeras", estado: "activo");

        var anon = factory.CreateClient();
        var rA = await TestAuthHelper.RegistrarParticipanteAsync(anon, eventoA, email: $"a-{Guid.NewGuid():N}"[..6]+"@test.local");
        var partA = TestAuthHelper.CrearClienteParticipante(factory, rA.CodigoAcceso);

        var catA = await TestAuthHelper.ListarCatalogoPublicoAsync(partA, eventoA);
        Assert.Equal(1, catA.GetProperty("total").GetInt32());

        var catCross = await TestAuthHelper.ListarCatalogoConRespuestaAsync(partA, eventoB);
        Assert.Equal(HttpStatusCode.NotFound, catCross.StatusCode);

        var metrCross = await TestAuthHelper.ObtenerMetricasConRespuestaAsync(authB, eventoA);
        Assert.Equal(HttpStatusCode.NotFound, metrCross.StatusCode);
    }
}
