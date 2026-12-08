using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace LiveContest.Tests;

public class FavoritosMetricsTests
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
    private static double GetDouble(JsonElement el, string name)
    {
        if (el.TryGetProperty(name, out var a) && a.ValueKind == JsonValueKind.Number && a.TryGetDouble(out var va)) return va;
        var snake = ToSnake(name);
        if (el.TryGetProperty(snake, out var b) && b.TryGetDouble(out var vb)) return vb;
        var pascal = char.ToUpper(name[0]) + name[1..];
        if (el.TryGetProperty(pascal, out var c) && c.TryGetDouble(out var vc)) return vc;
        var camel = char.ToLower(name[0]) + name[1..];
        if (el.TryGetProperty(camel, out var d) && d.TryGetDouble(out var vd)) return vd;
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

    private static JsonElement GetRanking(JsonElement metricas)
    {
        if (metricas.TryGetProperty("ranking", out var a)) return a;
        if (metricas.TryGetProperty("Ranking", out var b)) return b;
        return default;
    }

    [Fact]
    public async Task Metricas_votos_y_popularidad_con_ranking()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var reg = await TestAuthHelper.RegistrarYLoginAsync(client);
        var auth = reg.Client;
        var orgId = reg.OrganizadorId;
        var crearEv = await auth.PostAsJsonAsync("/api/eventos", TestData.EventoConCatalogo(orgId, $"evt-{Guid.NewGuid():N}"[..6], true, 20));
        var eventoId = (await TestData.ReadJson(crearEv)).GetProperty("id").GetInt32();

        var el10 = await TestAuthHelper.CrearElementoAsync(auth, nombre: "Elem10");
        var el20 = await TestAuthHelper.CrearElementoAsync(auth, nombre: "Elem20");
        var el30 = await TestAuthHelper.CrearElementoAsync(auth, nombre: "Elem30");
        var id10 = GetInt(el10, "id");
        var id20 = GetInt(el20, "id");
        var id30 = GetInt(el30, "id");

        var anon = factory.CreateClient();
        var r1 = await TestAuthHelper.RegistrarParticipanteAsync(anon, eventoId, email: $"p1-{Guid.NewGuid():N}"[..6]+"@test.local");
        var codigo1 = r1.CodigoAcceso;
        var part1 = TestAuthHelper.CrearClienteParticipante(factory, codigo1);
        var r2 = await TestAuthHelper.RegistrarParticipanteAsync(anon, eventoId, email: $"p2-{Guid.NewGuid():N}"[..6]+"@test.local");
        var codigo2 = r2.CodigoAcceso;
        var part2 = TestAuthHelper.CrearClienteParticipante(factory, codigo2);

        await TestAuthHelper.SeleccionarFavoritosAsync(part1, new List<int> { id10, id20, id30 });
        await TestAuthHelper.SeleccionarFavoritosAsync(part2, new List<int> { id10, id30, id20 });

        var metricas = await TestAuthHelper.ObtenerMetricasAsync(auth, eventoId);
        Assert.Equal(eventoId, GetInt(metricas, "eventoId"));
        Assert.Equal(2, GetInt(metricas, "totalParticipantes"));
        Assert.Equal(2, GetInt(metricas, "participantesConFavoritos"));
        Assert.Equal(1.0, GetDouble(metricas, "tasaCompletitud"), precision: 2);

        var ranking = GetRanking(metricas);
        Assert.Equal(3, ranking.GetArrayLength());
        var first = ranking[0];
        Assert.Equal(id10, GetInt(first, "elementoId"));
        var v1first = first.TryGetProperty("votos_1ra", out var vv1) ? vv1.GetInt32() : first.TryGetProperty("votos1ra", out var vv1b) ? vv1b.GetInt32() : first.TryGetProperty("Votos1ra", out var vv1c) ? vv1c.GetInt32() : 0;
        Assert.Equal(2, v1first);
        Assert.Equal(6, GetInt(first, "popularidad"));

        foreach (var elem in ranking.EnumerateArray())
        {
            var v1s = elem.TryGetProperty("votos_1ra", out var a1) ? a1.GetInt32() : elem.TryGetProperty("votos1ra", out var b1) ? b1.GetInt32() : elem.TryGetProperty("Votos1ra", out var c1) ? c1.GetInt32() : 0;
            var v2s = elem.TryGetProperty("votos_2da", out var a2) ? a2.GetInt32() : elem.TryGetProperty("votos2da", out var b2) ? b2.GetInt32() : elem.TryGetProperty("Votos2da", out var c2) ? c2.GetInt32() : 0;
            var v3s = elem.TryGetProperty("votos_3ra", out var a3) ? a3.GetInt32() : elem.TryGetProperty("votos3ra", out var b3) ? b3.GetInt32() : elem.TryGetProperty("Votos3ra", out var c3) ? c3.GetInt32() : 0;
            var pop = elem.TryGetProperty("popularidad", out var pp) ? pp.GetInt32() : elem.TryGetProperty("Popularidad", out var pp2) ? pp2.GetInt32() : 0;
            Assert.Equal(v1s * 3 + v2s * 2 + v3s * 1, pop);
        }
    }

    [Fact]
    public async Task Metricas_tasa_completitud_50_porciento()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var reg = await TestAuthHelper.RegistrarYLoginAsync(client);
        var auth = reg.Client;
        var orgId = reg.OrganizadorId;
        var crearEv = await auth.PostAsJsonAsync("/api/eventos", TestData.EventoConCatalogo(orgId, $"evt-{Guid.NewGuid():N}"[..6], true, 20));
        var eventoId = (await TestData.ReadJson(crearEv)).GetProperty("id").GetInt32();
        var elIds = new List<int>();
        for (int i = 0; i < 3; i++) elIds.Add(GetInt(await TestAuthHelper.CrearElementoAsync(auth, nombre: $"Elem{i} {Guid.NewGuid():N}"), "id"));

        var anon = factory.CreateClient();
        var r1 = await TestAuthHelper.RegistrarParticipanteAsync(anon, eventoId, email: $"p1-{Guid.NewGuid():N}"[..6]+"@test.local");
        var part1 = TestAuthHelper.CrearClienteParticipante(factory, r1.CodigoAcceso);
        await TestAuthHelper.SeleccionarFavoritosAsync(part1, elIds);
        await TestAuthHelper.RegistrarParticipanteAsync(anon, eventoId, email: $"p2-{Guid.NewGuid():N}"[..6]+"@test.local");

        var metricas = await TestAuthHelper.ObtenerMetricasAsync(auth, eventoId);
        Assert.Equal(2, GetInt(metricas, "totalParticipantes"));
        Assert.Equal(1, GetInt(metricas, "participantesConFavoritos"));
        Assert.Equal(0.5, GetDouble(metricas, "tasaCompletitud"), precision: 2);
    }

    [Fact]
    public async Task Metricas_impresiones_y_clics_contados()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var reg = await TestAuthHelper.RegistrarYLoginAsync(client);
        var auth = reg.Client;
        var orgId = reg.OrganizadorId;
        var crearEv = await auth.PostAsJsonAsync("/api/eventos", TestData.EventoConCatalogo(orgId, $"evt-{Guid.NewGuid():N}"[..6], true, 20));
        var eventoId = (await TestData.ReadJson(crearEv)).GetProperty("id").GetInt32();
        var el = await TestAuthHelper.CrearElementoAsync(auth, nombre: "ElemImp");
        var elId = GetInt(el, "id");
        var anon = factory.CreateClient();
        var r = await TestAuthHelper.RegistrarParticipanteAsync(anon, eventoId, email: $"imp-{Guid.NewGuid():N}"[..6]+"@test.local");
        var part = TestAuthHelper.CrearClienteParticipante(factory, r.CodigoAcceso);

        var impResp = await TestAuthHelper.RegistrarImpresionConRespuestaAsync(part, elId);
        Assert.Equal(HttpStatusCode.NoContent, impResp.StatusCode);
        var imp2 = await TestAuthHelper.RegistrarImpresionConRespuestaAsync(part, elId);
        Assert.Equal(HttpStatusCode.NoContent, imp2.StatusCode);
        var clickResp = await TestAuthHelper.RegistrarClickConRespuestaAsync(part, elId);
        Assert.Equal(HttpStatusCode.NoContent, clickResp.StatusCode);
        var click2 = await TestAuthHelper.RegistrarClickConRespuestaAsync(part, elId);
        Assert.Equal(HttpStatusCode.NoContent, click2.StatusCode);

        var metricas = await TestAuthHelper.ObtenerMetricasAsync(auth, eventoId);
        var ranking = GetRanking(metricas);
        var entry = ranking.EnumerateArray().First(e => GetInt(e, "elementoId") == elId);
        Assert.Equal(1, GetInt(entry, "impresiones"));
        var clics = entry.TryGetProperty("clicsExternos", out var ce) ? ce.GetInt32() : entry.TryGetProperty("clics_externos", out var ce2) ? ce2.GetInt32() : entry.TryGetProperty("ClicsExternos", out var ce3) ? ce3.GetInt32() : entry.TryGetProperty("clics", out var ce4) ? ce4.GetInt32() : 0;
        Assert.Equal(1, clics);
    }

    [Fact]
    public async Task Metricas_export_csv_con_header_y_orden_popularidad()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var reg = await TestAuthHelper.RegistrarYLoginAsync(client);
        var auth = reg.Client;
        var orgId = reg.OrganizadorId;
        var crearEv = await auth.PostAsJsonAsync("/api/eventos", TestData.EventoConCatalogo(orgId, $"evt-{Guid.NewGuid():N}"[..6], true, 20));
        var eventoId = (await TestData.ReadJson(crearEv)).GetProperty("id").GetInt32();
        var ids = new List<int>();
        for (int i = 0; i < 3; i++) ids.Add(GetInt(await TestAuthHelper.CrearElementoAsync(auth, nombre: $"ExportElem{i} {Guid.NewGuid():N}"), "id"));
        var anon = factory.CreateClient();
        var r = await TestAuthHelper.RegistrarParticipanteAsync(anon, eventoId, email: $"exp-{Guid.NewGuid():N}"[..6]+"@test.local");
        var part = TestAuthHelper.CrearClienteParticipante(factory, r.CodigoAcceso);
        await TestAuthHelper.SeleccionarFavoritosAsync(part, ids);

        var resp = await TestAuthHelper.ExportarMetricasConRespuestaAsync(auth, eventoId, "csv");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Equal("text/csv", resp.Content.Headers.ContentType?.MediaType);
        var csv = await resp.Content.ReadAsStringAsync();
        Assert.Contains("elemento_id", csv, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("popularidad", csv, StringComparison.OrdinalIgnoreCase);
        var lines = csv.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
        Assert.True(lines.Length >= 4);
        Assert.StartsWith("elemento_id", lines[0], StringComparison.OrdinalIgnoreCase);
        foreach (var id in ids) Assert.Contains(id.ToString(), csv);
    }

    [Fact]
    public async Task Metricas_cross_tenant_404()
    {
        using var factory = new LiveContestFactory();
        var clientA = factory.CreateClient();
        var regA = await TestAuthHelper.RegistrarYLoginAsync(clientA);
        var crearA = await regA.Client.PostAsJsonAsync("/api/eventos", TestData.EventoConCatalogo(regA.OrganizadorId, $"evt-a-{Guid.NewGuid():N}"[..10], true, 20));
        var eventoA = (await TestData.ReadJson(crearA)).GetProperty("id").GetInt32();
        var clientB = factory.CreateClient();
        var regB = await TestAuthHelper.RegistrarYLoginAsync(clientB);
        var resp = await TestAuthHelper.ObtenerMetricasConRespuestaAsync(regB.Client, eventoA);
        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
        var exp = await TestAuthHelper.ExportarMetricasConRespuestaAsync(regB.Client, eventoA);
        Assert.Equal(HttpStatusCode.NotFound, exp.StatusCode);
    }

    [Fact]
    public async Task Metricas_sin_favoritos_retorna_ranking_en_cero()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var reg = await TestAuthHelper.RegistrarYLoginAsync(client);
        var crearEv = await reg.Client.PostAsJsonAsync("/api/eventos", TestData.EventoConCatalogo(reg.OrganizadorId, $"evt-{Guid.NewGuid():N}"[..6], true, 20));
        var eventoId = (await TestData.ReadJson(crearEv)).GetProperty("id").GetInt32();
        await TestAuthHelper.CrearElementoAsync(reg.Client, nombre: "SinVotos");
        var metricas = await TestAuthHelper.ObtenerMetricasAsync(reg.Client, eventoId);
        Assert.Equal(0, GetInt(metricas, "participantesConFavoritos"));
        Assert.Equal(0.0, GetDouble(metricas, "tasaCompletitud"));
        var ranking = GetRanking(metricas);
        Assert.True(ranking.GetArrayLength() >= 1);
        var first = ranking[0];
        Assert.Equal(0, GetInt(first, "popularidad"));
    }
}
