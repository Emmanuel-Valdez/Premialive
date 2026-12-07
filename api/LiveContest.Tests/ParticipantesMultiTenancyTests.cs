using System.Net;
using System.Net.Http.Json;

namespace LiveContest.Tests;

public class ParticipantesMultiTenancyTests
{
    private static string GetCodigo(System.Text.Json.JsonElement json)
    {
        if (json.TryGetProperty("codigoAcceso", out var a)) return a.GetString() ?? "";
        if (json.TryGetProperty("codigo_acceso", out var b)) return b.GetString() ?? "";
        return "";
    }

    [Fact]
    public async Task Cada_organizador_solo_lista_sus_participantes()
    {
        using var factory = new LiveContestFactory();
        var clientA = factory.CreateClient();
        var (authA, idA, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientA, slug: $"tienda-a-{Guid.NewGuid():N}"[..8]);
        var clientB = factory.CreateClient();
        var (authB, idB, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientB, slug: $"tienda-b-{Guid.NewGuid():N}"[..8]);

        var crearA = await authA.PostAsJsonAsync("/api/eventos", TestData.Evento(idA, "evento-a"));
        var crearB = await authB.PostAsJsonAsync("/api/eventos", TestData.Evento(idB, "evento-b"));
        var eventoA = (await TestData.ReadJson(crearA)).GetProperty("id").GetInt32();
        var eventoB = (await TestData.ReadJson(crearB)).GetProperty("id").GetInt32();

        var anon = factory.CreateClient();
        await anon.PostAsJsonAsync($"/api/eventos/{eventoA}/participantes/registro", new { nombre = "Participante A1", email = "a1@test.local", basesAceptadas = true });
        await anon.PostAsJsonAsync($"/api/eventos/{eventoA}/participantes/registro", new { nombre = "Participante A2", email = "a2@test.local", basesAceptadas = true });
        await anon.PostAsJsonAsync($"/api/eventos/{eventoB}/participantes/registro", new { nombre = "Participante B1", email = "b1@test.local", basesAceptadas = true });

        var listaA = await TestData.ReadJson(await authA.GetAsync($"/api/eventos/{eventoA}/participantes"));
        Assert.Equal(2, listaA.GetProperty("total").GetInt32());
        Assert.All(listaA.GetProperty("items").EnumerateArray(), item =>
        {
            Assert.True(item.TryGetProperty("eventoId", out var eid) ? eid.GetInt32() == eventoA : item.GetProperty("evento_id").GetInt32() == eventoA);
        });

        var listaB = await TestData.ReadJson(await authB.GetAsync($"/api/eventos/{eventoB}/participantes"));
        Assert.Equal(1, listaB.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Cross_tenant_listar_retorna_404_no_revela_existencia()
    {
        using var factory = new LiveContestFactory();
        var clientA = factory.CreateClient();
        var (authA, idA, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientA);
        var crearA = await authA.PostAsJsonAsync("/api/eventos", TestData.Evento(idA, "privado-a"));
        var eventoA = (await TestData.ReadJson(crearA)).GetProperty("id").GetInt32();

        var clientB = factory.CreateClient();
        var (authB, idB, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientB);

        var cross = await authB.GetAsync($"/api/eventos/{eventoA}/participantes");
        Assert.Equal(HttpStatusCode.NotFound, cross.StatusCode);
        var body = await cross.Content.ReadAsStringAsync();
        Assert.Contains("no_encontrado", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task PlatformAdmin_lista_transversal_cualquier_evento()
    {
        using var factory = new LiveContestFactory();
        var clientOrg = factory.CreateClient();
        var (authOrg, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientOrg);
        var crear = await authOrg.PostAsJsonAsync("/api/eventos", TestData.Evento(orgId, "evento-admin"));
        var eventoId = (await TestData.ReadJson(crear)).GetProperty("id").GetInt32();

        var anon = factory.CreateClient();
        await anon.PostAsJsonAsync($"/api/eventos/{eventoId}/participantes/registro", new { nombre = "Admin View", email = "adminview@test.local", basesAceptadas = true });

        var admin = await TestAuthHelper.CrearClienteAdminAsync(factory);
        var lista = await admin.GetAsync($"/api/eventos/{eventoId}/participantes");
        Assert.Equal(HttpStatusCode.OK, lista.StatusCode);
        var json = await TestData.ReadJson(lista);
        Assert.Equal(1, json.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Mismo_email_en_eventos_distintos_mismo_organizador_permite_duplicado()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (auth, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var crear1 = await auth.PostAsJsonAsync("/api/eventos", TestData.Evento(orgId, $"evt-{Guid.NewGuid():N}"[..6]));
        var crear2 = await auth.PostAsJsonAsync("/api/eventos", TestData.Evento(orgId, $"evt-{Guid.NewGuid():N}"[..6]));
        var id1 = (await TestData.ReadJson(crear1)).GetProperty("id").GetInt32();
        var id2 = (await TestData.ReadJson(crear2)).GetProperty("id").GetInt32();

        var anon = factory.CreateClient();
        var email = $"shared-{Guid.NewGuid():N}"[..6] + "@test.local";
        var r1 = await anon.PostAsJsonAsync($"/api/eventos/{id1}/participantes/registro", new { nombre = "Shared", email, basesAceptadas = true });
        var r2 = await anon.PostAsJsonAsync($"/api/eventos/{id2}/participantes/registro", new { nombre = "Shared", email, basesAceptadas = true });
        Assert.Equal(HttpStatusCode.Created, r1.StatusCode);
        Assert.Equal(HttpStatusCode.Created, r2.StatusCode);
        var c1 = GetCodigo(await TestData.ReadJson(r1));
        var c2 = GetCodigo(await TestData.ReadJson(r2));
        Assert.NotEqual(c1, c2);

        // Cada evento lista 1 participante con ese email
        var lista1 = await TestData.ReadJson(await auth.GetAsync($"/api/eventos/{id1}/participantes?buscar={email}"));
        var lista2 = await TestData.ReadJson(await auth.GetAsync($"/api/eventos/{id2}/participantes?buscar={email}"));
        Assert.Equal(1, lista1.GetProperty("total").GetInt32());
        Assert.Equal(1, lista2.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Mismo_email_cross_organizador_permite_duplicado()
    {
        using var factory = new LiveContestFactory();
        var clientA = factory.CreateClient();
        var (authA, idA, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientA, slug: $"org-a-{Guid.NewGuid():N}"[..6]);
        var clientB = factory.CreateClient();
        var (authB, idB, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientB, slug: $"org-b-{Guid.NewGuid():N}"[..6]);

        var crearA = await authA.PostAsJsonAsync("/api/eventos", TestData.Evento(idA, "evento-a"));
        var crearB = await authB.PostAsJsonAsync("/api/eventos", TestData.Evento(idB, "evento-b"));
        var eventoA = (await TestData.ReadJson(crearA)).GetProperty("id").GetInt32();
        var eventoB = (await TestData.ReadJson(crearB)).GetProperty("id").GetInt32();

        var anon = factory.CreateClient();
        var email = $"crossorg-{Guid.NewGuid():N}"[..6] + "@test.local";
        var rA = await anon.PostAsJsonAsync($"/api/eventos/{eventoA}/participantes/registro", new { nombre = "Cross Org", email, basesAceptadas = true });
        var rB = await anon.PostAsJsonAsync($"/api/eventos/{eventoB}/participantes/registro", new { nombre = "Cross Org", email, basesAceptadas = true });
        Assert.Equal(HttpStatusCode.Created, rA.StatusCode);
        Assert.Equal(HttpStatusCode.Created, rB.StatusCode);
        Assert.NotEqual(GetCodigo(await TestData.ReadJson(rA)), GetCodigo(await TestData.ReadJson(rB)));
    }

    [Fact]
    public async Task Aislamiento_por_codigo_participante_solo_ve_sus_datos()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (auth, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var crear = await auth.PostAsJsonAsync("/api/eventos", TestData.Evento(orgId, $"evt-{Guid.NewGuid():N}"[..6]));
        var eventoId = (await TestData.ReadJson(crear)).GetProperty("id").GetInt32();

        var anon = factory.CreateClient();
        var r1 = await anon.PostAsJsonAsync($"/api/eventos/{eventoId}/participantes/registro", new { nombre = "Ana", email = "ana.isolate@test.local", basesAceptadas = true });
        var r2 = await anon.PostAsJsonAsync($"/api/eventos/{eventoId}/participantes/registro", new { nombre = "Beto", email = "beto.isolate@test.local", basesAceptadas = true });
        var c1 = GetCodigo(await TestData.ReadJson(r1));
        var c2 = GetCodigo(await TestData.ReadJson(r2));

        var client1 = TestAuthHelper.CrearClienteParticipante(factory, c1);
        var me1 = await TestData.ReadJson(await client1.GetAsync("/api/participantes/me"));
        var email1 = me1.TryGetProperty("email", out var e1) ? e1.GetString() : me1.GetProperty("Email").GetString();
        Assert.Equal("ana.isolate@test.local", email1);

        var client2 = TestAuthHelper.CrearClienteParticipante(factory, c2);
        var me2 = await TestData.ReadJson(await client2.GetAsync("/api/participantes/me"));
        var email2 = me2.TryGetProperty("email", out var e2) ? e2.GetString() : me2.GetProperty("Email").GetString();
        Assert.Equal("beto.isolate@test.local", email2);
        Assert.NotEqual(email1, email2);
    }

    [Fact]
    public async Task Listado_no_expone_codigo_en_ningun_caso()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (auth, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var crear = await auth.PostAsJsonAsync("/api/eventos", TestData.Evento(orgId, $"evt-{Guid.NewGuid():N}"[..6]));
        var eventoId = (await TestData.ReadJson(crear)).GetProperty("id").GetInt32();

        var anon = factory.CreateClient();
        var reg = await anon.PostAsJsonAsync($"/api/eventos/{eventoId}/participantes/registro", new { nombre = "NoExpose", email = "noexpose@test.local", basesAceptadas = true });
        var codigo = GetCodigo(await TestData.ReadJson(reg));
        Assert.False(string.IsNullOrWhiteSpace(codigo));

        var lista = await auth.GetAsync($"/api/eventos/{eventoId}/participantes");
        var body = await lista.Content.ReadAsStringAsync();
        Assert.DoesNotContain(codigo, body);
        Assert.DoesNotContain("codigoAcceso", body.ToLowerInvariant());
    }

    [Fact]
    public async Task Registro_duplicado_no_expone_codigo_en_409()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (auth, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var crear = await auth.PostAsJsonAsync("/api/eventos", TestData.Evento(orgId, $"evt-{Guid.NewGuid():N}"[..6]));
        var eventoId = (await TestData.ReadJson(crear)).GetProperty("id").GetInt32();

        var anon = factory.CreateClient();
        var email = $"nodisclose-{Guid.NewGuid():N}"[..6] + "@test.local";
        var primero = await anon.PostAsJsonAsync($"/api/eventos/{eventoId}/participantes/registro", new { nombre = "Primero", email, basesAceptadas = true });
        var codigoPrimero = GetCodigo(await TestData.ReadJson(primero));

        var dup = await anon.PostAsJsonAsync($"/api/eventos/{eventoId}/participantes/registro", new { nombre = "Primero", email, basesAceptadas = true });
        Assert.Equal(HttpStatusCode.Conflict, dup.StatusCode);
        var bodyDup = await dup.Content.ReadAsStringAsync();
        Assert.DoesNotContain(codigoPrimero, bodyDup);
    }
}
