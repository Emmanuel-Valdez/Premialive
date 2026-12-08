using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace LiveContest.Tests;

public class FavoritosApiTests
{
    private static int GetInt(JsonElement el, string name)
    {
        if (el.TryGetProperty(name, out var a) && a.TryGetInt32(out var va)) return va;
        var snake = ToSnake(name);
        if (el.TryGetProperty(snake, out var b) && b.TryGetInt32(out var vb)) return vb;
        var pascal = char.ToUpper(name[0]) + name[1..];
        if (el.TryGetProperty(pascal, out var c) && c.TryGetInt32(out var vc)) return vc;
        var camel = char.ToLower(name[0]) + name[1..];
        if (el.TryGetProperty(camel, out var d) && d.TryGetInt32(out var vd)) return vd;
        return 0;
    }
    private static string ToSnake(string name)
    {
        if (string.IsNullOrEmpty(name)) return name;
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            if (char.IsUpper(c))
            {
                if (i > 0) sb.Append('_');
                sb.Append(char.ToLowerInvariant(c));
            }
            else if (char.IsDigit(c))
            {
                if (i > 0 && !char.IsDigit(name[i - 1]) && sb.Length > 0 && sb[^1] != '_') sb.Append('_');
                sb.Append(c);
            }
            else sb.Append(c);
        }
        return sb.ToString();
    }

    private static async Task<(LiveContestFactory factory, HttpClient authOrg, int orgId, int eventoId, List<int> elementoIds)> SetupEventoConCatalogoAsync(bool catalogoHabilitado = true)
    {
        var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var reg = await TestAuthHelper.RegistrarYLoginAsync(client);
        var auth = reg.Client;
        var orgId = reg.OrganizadorId;
        var crearEv = await auth.PostAsJsonAsync("/api/eventos", TestData.EventoConCatalogo(orgId, $"evt-{Guid.NewGuid():N}"[..6], catalogoHabilitado, 20));
        if (crearEv.StatusCode != HttpStatusCode.Created)
            throw new InvalidOperationException($"crear evento failed {await crearEv.Content.ReadAsStringAsync()}");
        var eventoId = (await TestData.ReadJson(crearEv)).GetProperty("id").GetInt32();
        var ids = new List<int>();
        for (int i = 0; i < 5; i++)
        {
            var el = await TestAuthHelper.CrearElementoAsync(auth, nombre: $"Elem {Guid.NewGuid():N}"[..8], categoria: "remeras", estado: "activo", posicion: i);
            ids.Add(GetInt(el, "id"));
        }
        return (factory, auth, orgId, eventoId, ids);
    }

    [Fact]
    public async Task Seleccion_3_validos_201_y_GET_retorna_snapshot_ordenado()
    {
        var setup = await SetupEventoConCatalogoAsync(true);
        var factory = setup.factory;
        var eventoId = setup.eventoId;
        var ids = setup.elementoIds;
        var anon = factory.CreateClient();
        var r = await TestAuthHelper.RegistrarParticipanteAsync(anon, eventoId, email: $"p1-{Guid.NewGuid():N}"[..6]+"@test.local");
        var part = TestAuthHelper.CrearClienteParticipante(factory, r.CodigoAcceso);
        var seleccion = ids.Take(3).ToList();
        var resp = await TestAuthHelper.SeleccionarFavoritosConRespuestaAsync(part, seleccion);
        Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
        var json = await TestData.ReadJson(resp);
        Assert.Equal(3, json.GetArrayLength());
        for (int i = 0; i < 3; i++)
        {
            var fav = json[i];
            Assert.Equal(i + 1, GetInt(fav, "posicion"));
            Assert.Equal(seleccion[i], fav.TryGetProperty("elementoId", out var ei) ? ei.GetInt32() : fav.TryGetProperty("elemento_id", out var ei2) ? ei2.GetInt32() : fav.GetProperty("ElementoId").GetInt32());
            var snap = fav.TryGetProperty("elementoSnapshot", out var s) ? s : fav.TryGetProperty("elemento_snapshot", out var s2) ? s2 : fav.GetProperty("ElementoSnapshot");
            Assert.Equal(JsonValueKind.Object, snap.ValueKind);
            Assert.True(snap.TryGetProperty("nombre", out _) || snap.TryGetProperty("Nombre", out _));
        }
        var list = await TestAuthHelper.ListarFavoritosAsync(part);
        Assert.Equal(3, list.GetArrayLength());
        for (int i = 0; i < 3; i++)
        {
            Assert.Equal(i + 1, GetInt(list[i], "posicion"));
        }
    }

    [Fact]
    public async Task Re_POST_reemplaza_favoritos()
    {
        var setup = await SetupEventoConCatalogoAsync(true);
        var factory = setup.factory;
        var eventoId = setup.eventoId;
        var ids = setup.elementoIds;
        var anon = factory.CreateClient();
        var r = await TestAuthHelper.RegistrarParticipanteAsync(anon, eventoId, email: $"p2-{Guid.NewGuid():N}"[..6]+"@test.local");
        var part = TestAuthHelper.CrearClienteParticipante(factory, r.CodigoAcceso);
        var first = ids.Take(3).ToList();
        await TestAuthHelper.SeleccionarFavoritosAsync(part, first);
        var second = new List<int> { ids[2], ids[3], ids[4] };
        var resp = await TestAuthHelper.SeleccionarFavoritosConRespuestaAsync(part, second);
        Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
        var list = await TestAuthHelper.ListarFavoritosAsync(part);
        Assert.Equal(3, list.GetArrayLength());
        for (int i = 0; i < 3; i++)
        {
            var elementoId = list[i].TryGetProperty("elementoId", out var a) ? a.GetInt32() : list[i].TryGetProperty("elemento_id", out var b) ? b.GetInt32() : list[i].GetProperty("ElementoId").GetInt32();
            Assert.Equal(second[i], elementoId);
        }
    }

    [Fact]
    public async Task Seleccion_2_o_4_ids_400_favoritos_invalidos()
    {
        var setup = await SetupEventoConCatalogoAsync(true);
        var factory = setup.factory;
        var eventoId = setup.eventoId;
        var ids = setup.elementoIds;
        var anon = factory.CreateClient();
        var r = await TestAuthHelper.RegistrarParticipanteAsync(anon, eventoId, email: $"p3-{Guid.NewGuid():N}"[..6]+"@test.local");
        var part = TestAuthHelper.CrearClienteParticipante(factory, r.CodigoAcceso);
        var resp2 = await TestAuthHelper.SeleccionarFavoritosConRespuestaAsync(part, ids.Take(2).ToList());
        Assert.Equal(HttpStatusCode.BadRequest, resp2.StatusCode);
        Assert.Contains("favoritos", await resp2.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
        var resp4 = await TestAuthHelper.SeleccionarFavoritosConRespuestaAsync(part, new List<int> { ids[0], ids[1], ids[2], ids[3] });
        Assert.Equal(HttpStatusCode.BadRequest, resp4.StatusCode);
        var respDup = await TestAuthHelper.SeleccionarFavoritosConRespuestaAsync(part, new List<int> { ids[0], ids[0], ids[1] });
        Assert.Equal(HttpStatusCode.BadRequest, respDup.StatusCode);
    }

    [Fact]
    public async Task Seleccion_elemento_de_otro_organizador_404()
    {
        var setup = await SetupEventoConCatalogoAsync(true);
        var factory = setup.factory;
        var eventoA = setup.eventoId;
        var idsA = setup.elementoIds;
        var clientB = factory.CreateClient();
        var regB = await TestAuthHelper.RegistrarYLoginAsync(clientB);
        var otroEl = await TestAuthHelper.CrearElementoAsync(regB.Client, nombre: "OtroOrgElem");
        var otroId = GetInt(otroEl, "id");
        var anon = factory.CreateClient();
        var r = await TestAuthHelper.RegistrarParticipanteAsync(anon, eventoA, email: $"p4-{Guid.NewGuid():N}"[..6]+"@test.local");
        var part = TestAuthHelper.CrearClienteParticipante(factory, r.CodigoAcceso);
        var resp = await TestAuthHelper.SeleccionarFavoritosConRespuestaAsync(part, new List<int> { idsA[0], idsA[1], otroId });
        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
    }

    [Fact]
    public async Task Seleccion_elemento_inactivo_400()
    {
        var setup = await SetupEventoConCatalogoAsync(true);
        var factory = setup.factory;
        var authOrg = setup.authOrg;
        var eventoId = setup.eventoId;
        var ids = setup.elementoIds;
        var inactivo = await TestAuthHelper.CrearElementoAsync(authOrg, nombre: "Inactivo", estado: "inactivo");
        var inactivoId = GetInt(inactivo, "id");
        var anon = factory.CreateClient();
        var r = await TestAuthHelper.RegistrarParticipanteAsync(anon, eventoId, email: $"p5-{Guid.NewGuid():N}"[..6]+"@test.local");
        var part = TestAuthHelper.CrearClienteParticipante(factory, r.CodigoAcceso);
        var resp = await TestAuthHelper.SeleccionarFavoritosConRespuestaAsync(part, new List<int> { ids[0], ids[1], inactivoId });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        Assert.Contains("elemento", await resp.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Seleccion_catalogo_deshabilitado_409()
    {
        var setup = await SetupEventoConCatalogoAsync(false);
        var factory = setup.factory;
        var eventoId = setup.eventoId;
        var ids = setup.elementoIds;
        var anon = factory.CreateClient();
        var r = await TestAuthHelper.RegistrarParticipanteAsync(anon, eventoId, email: $"p6-{Guid.NewGuid():N}"[..6]+"@test.local");
        var part = TestAuthHelper.CrearClienteParticipante(factory, r.CodigoAcceso);
        var resp = await TestAuthHelper.SeleccionarFavoritosConRespuestaAsync(part, ids.Take(3).ToList());
        Assert.Equal(HttpStatusCode.Conflict, resp.StatusCode);
        Assert.Contains("catalogo_no_habilitado", await resp.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Seleccion_bloqueada_en_en_preparacion_409()
    {
        var setup = await SetupEventoConCatalogoAsync(true);
        var factory = setup.factory;
        var authOrg = setup.authOrg;
        var eventoId = setup.eventoId;
        var ids = setup.elementoIds;
        var anon = factory.CreateClient();
        var r = await TestAuthHelper.RegistrarParticipanteAsync(anon, eventoId, email: $"p7-{Guid.NewGuid():N}"[..6]+"@test.local");
        var part = TestAuthHelper.CrearClienteParticipante(factory, r.CodigoAcceso);
        var prog = await authOrg.PatchAsJsonAsync($"/api/eventos/{eventoId}/estado", new { estado = "programado" });
        Assert.Equal(HttpStatusCode.OK, prog.StatusCode);
        var prep = await authOrg.PatchAsJsonAsync($"/api/eventos/{eventoId}/estado", new { estado = "en_preparacion" });
        Assert.Equal(HttpStatusCode.OK, prep.StatusCode);
        var resp = await TestAuthHelper.SeleccionarFavoritosConRespuestaAsync(part, ids.Take(3).ToList());
        Assert.Equal(HttpStatusCode.Conflict, resp.StatusCode);
        Assert.Contains("favoritos_bloqueados", await resp.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
        var del = await part.DeleteAsync("/api/participantes/me/favoritos");
        Assert.Equal(HttpStatusCode.Conflict, del.StatusCode);
    }

    [Fact]
    public async Task Seleccion_sin_codigo_401()
    {
        var setup = await SetupEventoConCatalogoAsync(true);
        var factory = setup.factory;
        var eventoId = setup.eventoId;
        var ids = setup.elementoIds;
        var anon = factory.CreateClient();
        var resp = await anon.PostAsJsonAsync("/api/participantes/me/favoritos", new { elemento_ids = ids.Take(3).ToList() });
        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
        var get = await anon.GetAsync("/api/participantes/me/favoritos");
        Assert.Equal(HttpStatusCode.Unauthorized, get.StatusCode);
    }

    [Fact]
    public async Task Cross_tenant_favoritos_elemento_otro_organizador_404_repite()
    {
        using var factory = new LiveContestFactory();
        var clientA = factory.CreateClient();
        var regA = await TestAuthHelper.RegistrarYLoginAsync(clientA);
        var crearA = await regA.Client.PostAsJsonAsync("/api/eventos", TestData.EventoConCatalogo(regA.OrganizadorId, $"evt-a-{Guid.NewGuid():N}"[..10], true, 20));
        var eventoA = (await TestData.ReadJson(crearA)).GetProperty("id").GetInt32();
        var idsA = new List<int>();
        for (int i = 0; i < 3; i++) idsA.Add(GetInt(await TestAuthHelper.CrearElementoAsync(regA.Client, nombre: $"A{i} {Guid.NewGuid():N}"), "id"));
        var clientB = factory.CreateClient();
        var regB = await TestAuthHelper.RegistrarYLoginAsync(clientB);
        var crearB = await regB.Client.PostAsJsonAsync("/api/eventos", TestData.EventoConCatalogo(regB.OrganizadorId, $"evt-b-{Guid.NewGuid():N}"[..10], true, 20));
        var eventoB = (await TestData.ReadJson(crearB)).GetProperty("id").GetInt32();
        var anon = factory.CreateClient();
        var rA = await TestAuthHelper.RegistrarParticipanteAsync(anon, eventoA, email: $"cross-{Guid.NewGuid():N}"[..6]+"@test.local");
        var partA = TestAuthHelper.CrearClienteParticipante(factory, rA.CodigoAcceso);
        var elB = await TestAuthHelper.CrearElementoAsync(regB.Client, nombre: "ElemB");
        var idB = GetInt(elB, "id");
        var resp = await TestAuthHelper.SeleccionarFavoritosConRespuestaAsync(partA, new List<int> { idsA[0], idsA[1], idB });
        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
    }
}
