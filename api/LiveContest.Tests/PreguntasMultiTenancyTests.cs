using System.Net;
using System.Net.Http.Json;

namespace LiveContest.Tests;

public class PreguntasMultiTenancyTests
{
    [Fact]
    public async Task Bancos_separados_cada_organizador_solo_ve_sus_preguntas()
    {
        using var factory = new LiveContestFactory();
        var clientA = factory.CreateClient();
        var (authA, orgA, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientA, slug: $"tienda-a-{Guid.NewGuid():N}"[..8]);
        var clientB = factory.CreateClient();
        var (authB, orgB, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientB, slug: $"tienda-b-{Guid.NewGuid():N}"[..8]);

        // A crea 3 preguntas
        for (int i = 0; i < 3; i++) await TestAuthHelper.CrearPreguntaAsync(authA, enunciado: $"Pregunta A{i} {Guid.NewGuid():N}");
        // B crea 2 preguntas
        for (int i = 0; i < 2; i++) await TestAuthHelper.CrearPreguntaAsync(authB, enunciado: $"Pregunta B{i} {Guid.NewGuid():N}");

        var listaA = await TestAuthHelper.ListarPreguntasAsync(authA);
        Assert.Equal(3, listaA.GetProperty("total").GetInt32());

        var listaB = await TestAuthHelper.ListarPreguntasAsync(authB);
        Assert.Equal(2, listaB.GetProperty("total").GetInt32());

        // Cross-tenant: A no ve las de B via GET por id
        var creadaB = await TestAuthHelper.CrearPreguntaAsync(authB, enunciado: "Secreta B");
        var idB = creadaB.GetProperty("id").GetInt32();
        var getCross = await authA.GetAsync($"/api/preguntas/{idB}");
        Assert.Equal(HttpStatusCode.NotFound, getCross.StatusCode);

        // B no ve las de A
        var creadaA = await TestAuthHelper.CrearPreguntaAsync(authA, enunciado: "Secreta A");
        var idA = creadaA.GetProperty("id").GetInt32();
        var getCrossB = await authB.GetAsync($"/api/preguntas/{idA}");
        Assert.Equal(HttpStatusCode.NotFound, getCrossB.StatusCode);
    }

    [Fact]
    public async Task Seleccion_por_evento_aislada_cross_tenant_404()
    {
        using var factory = new LiveContestFactory();
        var clientA = factory.CreateClient();
        var (authA, orgA, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientA, slug: $"sel-a-{Guid.NewGuid():N}"[..8]);
        var clientB = factory.CreateClient();
        var (authB, orgB, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientB, slug: $"sel-b-{Guid.NewGuid():N}"[..8]);

        // Crear eventos
        var crearA = await authA.PostAsJsonAsync("/api/eventos", TestData.Evento(orgA, $"evt-a-{Guid.NewGuid():N}"[..10]));
        var crearB = await authB.PostAsJsonAsync("/api/eventos", TestData.Evento(orgB, $"evt-b-{Guid.NewGuid():N}"[..10]));
        var eventoA = (await TestData.ReadJson(crearA)).GetProperty("id").GetInt32();
        var eventoB = (await TestData.ReadJson(crearB)).GetProperty("id").GetInt32();

        // A crea banco 15
        for (int i = 0; i < 15; i++) await TestAuthHelper.CrearPreguntaAsync(authA);
        // B crea banco 15
        for (int i = 0; i < 15; i++) await TestAuthHelper.CrearPreguntaAsync(authB);

        // A selecciona para su evento OK
        var selA = await TestAuthHelper.SeleccionarPreguntasAsync(authA, eventoA, 15);
        Assert.Equal(15, selA.EnumerateArray().Count());

        // B intenta seleccionar para evento de A -> 404
        var selCross = await TestAuthHelper.SeleccionarPreguntasConRespuestaAsync(authB, eventoA, 15);
        Assert.Equal(HttpStatusCode.NotFound, selCross.StatusCode);

        // A intenta listar preguntas por evento de B -> 404
        var listCross = await authA.GetAsync($"/api/eventos/{eventoB}/preguntas");
        Assert.Equal(HttpStatusCode.NotFound, listCross.StatusCode);

        // B lista su evento -> debe tener 0 porque no seleccionó aún (o si selecciona, debe tener 15)
        var listB = await TestAuthHelper.ListarPreguntasPorEventoAsync(authB, eventoB);
        Assert.Equal(0, listB.GetArrayLength());

        // B selecciona para su evento y verifica aislamiento
        var selB = await TestAuthHelper.SeleccionarPreguntasAsync(authB, eventoB, 15);
        Assert.Equal(15, selB.EnumerateArray().Count());

        // A sigue viendo 15 en su evento, no ve las de B
        var listA2 = await TestAuthHelper.ListarPreguntasPorEventoAsync(authA, eventoA);
        Assert.Equal(15, listA2.GetArrayLength());
        var idsA = listA2.EnumerateArray().Select(e => e.GetProperty("preguntaId").GetInt32()).ToHashSet();
        var idsB = selB.EnumerateArray().Select(e => e.GetProperty("preguntaId").GetInt32()).ToHashSet();
        Assert.Empty(idsA.Intersect(idsB));
    }

    [Fact]
    public async Task Cross_tenant_delete_y_reorden_404()
    {
        using var factory = new LiveContestFactory();
        var clientA = factory.CreateClient();
        var (authA, orgA, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientA, slug: $"cross-a-{Guid.NewGuid():N}"[..8]);
        var clientB = factory.CreateClient();
        var (authB, orgB, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientB, slug: $"cross-b-{Guid.NewGuid():N}"[..8]);

        var crearA = await authA.PostAsJsonAsync("/api/eventos", TestData.Evento(orgA, $"evt-{Guid.NewGuid():N}"[..6]));
        var eventoA = (await TestData.ReadJson(crearA)).GetProperty("id").GetInt32();
        for (int i = 0; i < 15; i++) await TestAuthHelper.CrearPreguntaAsync(authA);
        var sel = await TestAuthHelper.SeleccionarPreguntasAsync(authA, eventoA, 15);
        var firstId = sel.EnumerateArray().First().GetProperty("preguntaId").GetInt32();
        var ids = sel.EnumerateArray().Select(e => e.GetProperty("preguntaId").GetInt32()).ToList();

        // B intenta DELETE -> 404 (evento no encontrado para B)
        var delCross = await authB.DeleteAsync($"/api/eventos/{eventoA}/preguntas/{firstId}");
        Assert.Equal(HttpStatusCode.NotFound, delCross.StatusCode);

        // B intenta reorden -> 404
        var reordCross = await authB.PutAsJsonAsync($"/api/eventos/{eventoA}/preguntas/orden", new { preguntaIds = ids });
        Assert.Equal(HttpStatusCode.NotFound, reordCross.StatusCode);
    }

    [Fact]
    public async Task PlatformAdmin_ve_cualquier_banco_y_seleccion()
    {
        using var factory = new LiveContestFactory();
        var clientOrg = factory.CreateClient();
        var (authOrg, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientOrg, slug: $"org-{Guid.NewGuid():N}"[..8]);
        for (int i = 0; i < 5; i++) await TestAuthHelper.CrearPreguntaAsync(authOrg);

        var admin = await TestAuthHelper.CrearClienteAdminAsync(factory);
        // Admin lista preguntas -> debe ver todas (IgnoreQueryFilters, sin filtro organizador)
        // Pero actual ListarAsync para admin usa IgnoreQueryFilters y Where organizadorId == evento.OrganizadorId para seleccion,
        // para banco lista sin where organizador, entonces ve todo. Debería ver al menos 5
        var listaAdmin = await TestAuthHelper.ListarPreguntasAsync(admin);
        Assert.True(listaAdmin.GetProperty("total").GetInt32() >= 5);

        // Admin obtiene una pregunta por id
        var creada = await TestAuthHelper.CrearPreguntaAsync(authOrg, enunciado: "Admin visible");
        var id = creada.GetProperty("id").GetInt32();
        var getAdmin = await admin.GetAsync($"/api/preguntas/{id}");
        Assert.Equal(HttpStatusCode.OK, getAdmin.StatusCode);

        // Admin puede seleccionar para evento de org (transversal)
        var crear = await authOrg.PostAsJsonAsync("/api/eventos", TestData.Evento(orgId, $"evt-admin-{Guid.NewGuid():N}"[..6]));
        var eventoId = (await TestData.ReadJson(crear)).GetProperty("id").GetInt32();
        // Crear suficientes para 15
        for (int i = 0; i < 10; i++) await TestAuthHelper.CrearPreguntaAsync(authOrg);
        var selAdmin = await TestAuthHelper.SeleccionarPreguntasConRespuestaAsync(admin, eventoId, 15);
        // Admin debería poder seleccionar aun sin ser dueño, si IgnoreQueryFilters lo permite
        Assert.True(selAdmin.StatusCode == HttpStatusCode.Created || selAdmin.StatusCode == HttpStatusCode.OK,
            $"Admin seleccion expected 201 got {selAdmin.StatusCode} body {await selAdmin.Content.ReadAsStringAsync()}");

        var listAdminPorEvento = await admin.GetAsync($"/api/eventos/{eventoId}/preguntas");
        Assert.Equal(HttpStatusCode.OK, listAdminPorEvento.StatusCode);
    }
}
