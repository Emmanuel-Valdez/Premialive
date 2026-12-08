using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace LiveContest.Tests;

public class CatalogoPublicoTests
{
    [Fact]
    public async Task Listar_catalogo_publico_paginado_con_filtros_para_participante()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var reg = await TestAuthHelper.RegistrarYLoginAsync(client);
        var auth = reg.Client;
        var orgId = reg.OrganizadorId;
        var crearEv = await auth.PostAsJsonAsync("/api/eventos", TestData.EventoConCatalogo(orgId, $"evt-{Guid.NewGuid():N}"[..6], true, 20));
        var eventoId = (await TestData.ReadJson(crearEv)).GetProperty("id").GetInt32();

        await TestAuthHelper.CrearElementoAsync(auth, nombre: "Remera Ukiyo Premium", categoria: "remeras", estado: "activo", posicion: 1);
        await TestAuthHelper.CrearElementoAsync(auth, nombre: "Remera Basica", categoria: "remeras", estado: "activo", posicion: 2);
        await TestAuthHelper.CrearElementoAsync(auth, nombre: "Pantalon", categoria: "pantalones", estado: "activo", posicion: 3);
        await TestAuthHelper.CrearElementoAsync(auth, nombre: "Zapatillas", categoria: "calzado", estado: "inactivo", posicion: 4);
        await TestAuthHelper.CrearElementoAsync(auth, nombre: "Ukiyo especial", categoria: "remeras", estado: "activo", posicion: 0);

        var anon = factory.CreateClient();
        var r = await TestAuthHelper.RegistrarParticipanteAsync(anon, eventoId, email: $"cat-{Guid.NewGuid():N}"[..6]+"@test.local");
        var part = TestAuthHelper.CrearClienteParticipante(factory, r.CodigoAcceso);

        var catAll = await TestAuthHelper.ListarCatalogoPublicoAsync(part, eventoId);
        Assert.Equal(4, catAll.GetProperty("total").GetInt32());
        var itemsAll = catAll.TryGetProperty("items", out var ia) ? ia : catAll.GetProperty("Items");
        Assert.Equal(4, itemsAll.GetArrayLength());
        var pos0 = itemsAll[0].TryGetProperty("posicion", out var p0) ? p0.GetInt32() : itemsAll[0].TryGetProperty("Posicion", out var p0b) ? p0b.GetInt32() : -1;
        Assert.Equal(0, pos0);

        var cat = await TestAuthHelper.ListarCatalogoPublicoAsync(part, eventoId, categoria: "remeras");
        Assert.Equal(3, cat.GetProperty("total").GetInt32());

        var buscar = await TestAuthHelper.ListarCatalogoPublicoAsync(part, eventoId, buscar: "ukiyo");
        Assert.Equal(2, buscar.GetProperty("total").GetInt32());
        var buscarUp = await TestAuthHelper.ListarCatalogoPublicoAsync(part, eventoId, buscar: "UKIYO");
        Assert.Equal(2, buscarUp.GetProperty("total").GetInt32());

        var combinado = await TestAuthHelper.ListarCatalogoPublicoAsync(part, eventoId, buscar: "ukiyo", categoria: "remeras");
        Assert.Equal(2, combinado.GetProperty("total").GetInt32());

        var page1 = await TestAuthHelper.ListarCatalogoPublicoAsync(part, eventoId, page: 1, pageSize: 2);
        Assert.Equal(2, (page1.TryGetProperty("items", out var i1) ? i1 : page1.GetProperty("Items")).GetArrayLength());
        var page2 = await TestAuthHelper.ListarCatalogoPublicoAsync(part, eventoId, page: 2, pageSize: 2);
        Assert.Equal(2, (page2.TryGetProperty("items", out var i2) ? i2 : page2.GetProperty("Items")).GetArrayLength());

        var allNames = itemsAll.EnumerateArray().Select(e => e.TryGetProperty("nombre", out var n) ? n.GetString() : e.TryGetProperty("Nombre", out var n2) ? n2.GetString() : "").ToList();
        Assert.DoesNotContain("Zapatillas", allNames);
    }

    [Fact]
    public async Task Catalogo_publico_solo_ve_su_evento_404_cross()
    {
        using var factory = new LiveContestFactory();
        var clientA = factory.CreateClient();
        var regA = await TestAuthHelper.RegistrarYLoginAsync(clientA);
        var crearA = await regA.Client.PostAsJsonAsync("/api/eventos", TestData.EventoConCatalogo(regA.OrganizadorId, $"evt-a-{Guid.NewGuid():N}"[..10], true, 20));
        var eventoA = (await TestData.ReadJson(crearA)).GetProperty("id").GetInt32();
        var clientB = factory.CreateClient();
        var regB = await TestAuthHelper.RegistrarYLoginAsync(clientB);
        var crearB = await regB.Client.PostAsJsonAsync("/api/eventos", TestData.EventoConCatalogo(regB.OrganizadorId, $"evt-b-{Guid.NewGuid():N}"[..10], true, 20));
        var eventoB = (await TestData.ReadJson(crearB)).GetProperty("id").GetInt32();

        await TestAuthHelper.CrearElementoAsync(regA.Client, nombre: "Elem A");
        await TestAuthHelper.CrearElementoAsync(regB.Client, nombre: "Elem B");

        var anon = factory.CreateClient();
        var rA = await TestAuthHelper.RegistrarParticipanteAsync(anon, eventoA, email: $"a-{Guid.NewGuid():N}"[..6]+"@test.local");
        var partA = TestAuthHelper.CrearClienteParticipante(factory, rA.CodigoAcceso);

        var catA = await TestAuthHelper.ListarCatalogoPublicoAsync(partA, eventoA);
        Assert.Equal(1, catA.GetProperty("total").GetInt32());
        var cross = await TestAuthHelper.ListarCatalogoConRespuestaAsync(partA, eventoB);
        Assert.Equal(HttpStatusCode.NotFound, cross.StatusCode);
    }

    [Fact]
    public async Task Catalogo_publico_sin_codigo_401()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var reg = await TestAuthHelper.RegistrarYLoginAsync(client);
        var crearEv = await reg.Client.PostAsJsonAsync("/api/eventos", TestData.EventoConCatalogo(reg.OrganizadorId, $"evt-{Guid.NewGuid():N}"[..6], true, 20));
        var eventoId = (await TestData.ReadJson(crearEv)).GetProperty("id").GetInt32();
        var anon = factory.CreateClient();
        var resp = await anon.GetAsync($"/api/eventos/{eventoId}/catalogo");
        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
        var resp2 = await anon.GetAsync($"/api/eventos/{eventoId}/catalogo?codigo=invalido");
        Assert.Equal(HttpStatusCode.Unauthorized, resp2.StatusCode);
    }

    [Fact]
    public async Task Catalogo_publico_catalogo_no_habilitado_409()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var reg = await TestAuthHelper.RegistrarYLoginAsync(client);
        var crearEv = await reg.Client.PostAsJsonAsync("/api/eventos", TestData.EventoConCatalogo(reg.OrganizadorId, $"evt-{Guid.NewGuid():N}"[..6], false, 20));
        var eventoId = (await TestData.ReadJson(crearEv)).GetProperty("id").GetInt32();
        await TestAuthHelper.CrearElementoAsync(reg.Client, nombre: "Elem");
        var anon = factory.CreateClient();
        var r = await TestAuthHelper.RegistrarParticipanteAsync(anon, eventoId, email: $"no-hab-{Guid.NewGuid():N}"[..6]+"@test.local");
        var part = TestAuthHelper.CrearClienteParticipante(factory, r.CodigoAcceso);
        var resp = await TestAuthHelper.ListarCatalogoConRespuestaAsync(part, eventoId);
        Assert.Equal(HttpStatusCode.Conflict, resp.StatusCode);
        Assert.Contains("catalogo_no_habilitado", await resp.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Catalogo_publico_codigos_distintos_no_comparten_datos()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var reg = await TestAuthHelper.RegistrarYLoginAsync(client);
        var crearEv = await reg.Client.PostAsJsonAsync("/api/eventos", TestData.EventoConCatalogo(reg.OrganizadorId, $"evt-{Guid.NewGuid():N}"[..6], true, 20));
        var eventoId = (await TestData.ReadJson(crearEv)).GetProperty("id").GetInt32();
        await TestAuthHelper.CrearElementoAsync(reg.Client, nombre: "Elem1");
        await TestAuthHelper.CrearElementoAsync(reg.Client, nombre: "Elem2");
        var anon = factory.CreateClient();
        var r1 = await TestAuthHelper.RegistrarParticipanteAsync(anon, eventoId, email: $"c1-{Guid.NewGuid():N}"[..6]+"@test.local");
        var r2 = await TestAuthHelper.RegistrarParticipanteAsync(anon, eventoId, email: $"c2-{Guid.NewGuid():N}"[..6]+"@test.local");
        var part1 = TestAuthHelper.CrearClienteParticipante(factory, r1.CodigoAcceso);
        var part2 = TestAuthHelper.CrearClienteParticipante(factory, r2.CodigoAcceso);
        var cat1 = await TestAuthHelper.ListarCatalogoPublicoAsync(part1, eventoId);
        var cat2 = await TestAuthHelper.ListarCatalogoPublicoAsync(part2, eventoId);
        Assert.Equal(cat1.GetProperty("total").GetInt32(), cat2.GetProperty("total").GetInt32());
        Assert.Equal(2, cat1.GetProperty("total").GetInt32());
    }
}
