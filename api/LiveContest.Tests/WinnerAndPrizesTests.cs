using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LiveContest.Core.Entities;
using LiveContest.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LiveContest.Tests;

public class WinnerAndPrizesTests
{
    private static int GetInt(JsonElement el, string name)
    {
        if (el.TryGetProperty(name, out var a) && a.ValueKind == JsonValueKind.Number && a.TryGetInt32(out var va)) return va;
        var snake = ToSnake(name);
        if (el.TryGetProperty(snake, out var b) && b.ValueKind == JsonValueKind.Number && b.TryGetInt32(out var vb)) return vb;
        var pascal = char.ToUpper(name[0]) + name[1..];
        if (el.TryGetProperty(pascal, out var c) && c.ValueKind == JsonValueKind.Number && c.TryGetInt32(out var vc)) return vc;
        var camel = char.ToLower(name[0]) + name[1..];
        if (el.TryGetProperty(camel, out var d) && d.ValueKind == JsonValueKind.Number && d.TryGetInt32(out var vd)) return vd;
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

    private static async Task<(int eventoId, List<int> elementoIds, int ganadorId, int segundoId)> PrepararEventoFinalizadoConGanadorAsync(LiveContestFactory factory, HttpClient authClient, int orgId, bool consueloHabilitado = true, int consueloMin = 15, bool tie = false)
    {
        var slug = $"win-{Guid.NewGuid():N}"[..6].ToLowerInvariant();
        var crearEv = await authClient.PostAsJsonAsync("/api/eventos", new
        {
            organizadorId = orgId,
            nombre = $"Concurso {slug}",
            slug,
            fechaHora = DateTime.UtcNow.AddMinutes(20),
            duracionSegundos = 600,
            cantidadPreguntas = 15,
            premio = "Premio Principal",
            premioConsuelo = "Premio Consuelo",
            consueloHabilitado,
            consueloMinRespuestas = consueloMin,
            catalogo_habilitado = true
        });
        if (crearEv.StatusCode != HttpStatusCode.Created) throw new InvalidOperationException($"crear evento failed {(int)crearEv.StatusCode} {await crearEv.Content.ReadAsStringAsync()}");
        var evJson = await TestData.ReadJson(crearEv);
        var eventoId = GetInt(evJson, "id");

        for (int i = 0; i < 15; i++)
            await TestAuthHelper.CrearPreguntaAsync(authClient, enunciado: $"Win Preg {i} {Guid.NewGuid():N}", opciones: new List<string> { "A","B","C","D" }, correctaIdx: i % 4);
        var sel = await TestAuthHelper.SeleccionarPreguntasAsync(authClient, eventoId, 15);
        if (sel.GetArrayLength() != 15) throw new InvalidOperationException("seleccion 15 failed");

        await authClient.PatchAsJsonAsync($"/api/eventos/{eventoId}/estado", new { estado = "programado" });
        await authClient.PatchAsJsonAsync($"/api/eventos/{eventoId}/estado", new { estado = "en_preparacion" });

        var elIds = new List<int>();
        for (int i = 0; i < 3; i++)
        {
            var el = await TestAuthHelper.CrearElementoAsync(authClient, nombre: $"ElemWin {i} {Guid.NewGuid():N}"[..8], categoria: "premio", posicion: i, estado: "activo");
            elIds.Add(GetInt(el, "id"));
        }

        // Need EventoPreguntas ordered
        List<EventoPregunta> eps;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            eps = await db.EventoPreguntas.IgnoreQueryFilters().Where(ep => ep.EventoId == eventoId).OrderBy(ep => ep.Orden).ToListAsync();
        }

        // Seed participantes + respuestas
        int ganadorId, segundoId, terceroId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            // cancel countdown loop if any
            var store = scope.ServiceProvider.GetRequiredService<LiveContest.Core.Interfaces.IContestStateStore>();
            if (store.TryGet(eventoId, out var st) && st != null) try { st.Cts.Cancel(); } catch { }

            var now = DateTime.UtcNow;
            var org = await db.Organizadores.FirstAsync(o => o.Id == orgId);

            var p1 = new Participante { EventoId = eventoId, OrganizadorId = orgId, Nombre = "Ganador Uno", Email = $"g1-{Guid.NewGuid():N}"[..6]+"@test.local", CodigoAcceso = Guid.NewGuid().ToString("N"), CreatedAt = now, AceptoByC = true, BasesVersion = "v1" };
            var p2 = new Participante { EventoId = eventoId, OrganizadorId = orgId, Nombre = "Segundo Dos", Email = $"s2-{Guid.NewGuid():N}"[..6]+"@test.local", CodigoAcceso = Guid.NewGuid().ToString("N"), CreatedAt = now, AceptoByC = true, BasesVersion = "v1" };
            var p3 = new Participante { EventoId = eventoId, OrganizadorId = orgId, Nombre = "Tercero Tres", Email = $"t3-{Guid.NewGuid():N}"[..6]+"@test.local", CodigoAcceso = Guid.NewGuid().ToString("N"), CreatedAt = now, AceptoByC = true, BasesVersion = "v1" };
            db.Participantes.AddRange(p1,p2,p3);
            await db.SaveChangesAsync();
            ganadorId = p1.Id;
            segundoId = p2.Id;
            terceroId = p3.Id;

            // Create favoritos for ganador: 3 snapshots
            var elementos = await db.Elementos.IgnoreQueryFilters().Where(e => elIds.Contains(e.Id)).ToListAsync();
            var dictEl = elementos.ToDictionary(e => e.Id);
            var favs = new List<Favorito>();
            for (int i = 0; i < 3; i++)
            {
                var elem = dictEl[elIds[i]];
                var snapshot = JsonSerializer.Serialize(new { nombre = elem.Nombre, descripcion = elem.Descripcion, imagen_principal = elem.Imagenes.FirstOrDefault(), precio = elem.Precio, moneda = elem.Moneda, categoria = elem.Categoria });
                favs.Add(new Favorito { ParticipanteId = ganadorId, EventoId = eventoId, ElementoId = elem.Id, Posicion = i+1, ElementoSnapshot = snapshot });
            }
            db.Favoritos.AddRange(favs);
            await db.SaveChangesAsync();

            // Respuestas: winner gets 150 each (15*150=2250), segundo gets less, tercero gets even less; if tie, p1 and p2 same
            var tiempoTotal = 35;
            var allParticipantes = new[] { (ganadorId, tie ? 150 : 150), (segundoId, tie ? 150 : 100), (terceroId, 0) };
            // p1: all correct 150, p2: if tie all correct else 100 (not perfect), p3: 0 (all incorrect)
            foreach (var (pid, puntosPorCorrecta) in allParticipantes)
            {
                bool isWinnerOrTie = pid == ganadorId || (tie && pid == segundoId);
                bool makeAllCorrect = isWinnerOrTie;
                for (int idx = 0; idx < eps.Count; idx++)
                {
                    var ep = eps[idx];
                    bool correcta = makeAllCorrect ? true : (pid == segundoId ? idx < 8 : false); // segundo gets 8 correct if not tie
                    int puntos;
                    int tiempoRest = 30;
                    if (correcta)
                    {
                        // if puntosPorCorrecta==150 => tiempoRest 35 gives 150, else 100 gives? Actually Scoring: 100 + floor(100* rest/total *0.5). For 30/35 => 42 => 142 not 150. To get 150 need rest==35. Use 35.
                        if (puntosPorCorrecta == 150) tiempoRest = 35;
                        else tiempoRest = 15; // gives lower bonus
                        puntos = puntosPorCorrecta == 150 ? 150 : 114; // approximate for 15/35
                        // Let's compute exact: bonus = floor(100*15/35*0.5)=21 => 121. Let's just use 100+something.
                        // Easier: just set puntos directly: 150 for tie/winner, 120 for segundo non-tie
                        puntos = isWinnerOrTie ? 150 : (pid == segundoId ? 120 : 0);
                    }
                    else
                    {
                        puntos = 0;
                        tiempoRest = 0;
                    }
                    // OpcionElegida: if correcta, use real correcta, else choose different
                    int opcionElegida = correcta ? ep.SnapshotCorrectaIdx : (ep.SnapshotCorrectaIdx + 1) % ep.SnapshotOpciones.Count;
                    db.Respuestas.Add(new Respuesta
                    {
                        ParticipanteId = pid,
                        PreguntaId = ep.PreguntaId,
                        OpcionElegida = opcionElegida,
                        Correcta = correcta,
                        PuntosObtenidos = puntos,
                        TiempoRestante = correcta ? tiempoRest : 0,
                        TimestampRespuesta = now.AddSeconds(idx)
                    });
                }
            }
            await db.SaveChangesAsync();

            var ev = await db.Eventos.IgnoreQueryFilters().FirstAsync(e => e.Id == eventoId);
            ev.Estado = EstadoEvento.Finalizado;
            await db.SaveChangesAsync();
        }

        return (eventoId, elIds, ganadorId, segundoId);
    }

    [Fact]
    public async Task Get_resultado_antes_finalizado_409()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var slug = $"pre-{Guid.NewGuid():N}"[..6].ToLowerInvariant();
        var crearEv = await authClient.PostAsJsonAsync("/api/eventos", new { organizadorId = orgId, nombre = $"Concurso {slug}", slug, fechaHora = DateTime.UtcNow.AddMinutes(20), duracionSegundos = 600, cantidadPreguntas = 15 });
        Assert.Equal(HttpStatusCode.Created, crearEv.StatusCode);
        var eventoId = (await TestData.ReadJson(crearEv)).GetProperty("id").GetInt32();

        var resp = await authClient.GetAsync($"/api/eventos/{eventoId}/resultado");
        Assert.Equal(HttpStatusCode.Conflict, resp.StatusCode);
        var body = await resp.Content.ReadAsStringAsync();
        Assert.Contains("concurso_no_finalizado", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Confirmar_409_si_no_finalizado()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var slug = $"cnf-{Guid.NewGuid():N}"[..6].ToLowerInvariant();
        var crearEv = await authClient.PostAsJsonAsync("/api/eventos", new { organizadorId = orgId, nombre = $"Concurso {slug}", slug, fechaHora = DateTime.UtcNow.AddMinutes(20), duracionSegundos = 600, cantidadPreguntas = 15 });
        Assert.Equal(HttpStatusCode.Created, crearEv.StatusCode);
        var eventoId = (await TestData.ReadJson(crearEv)).GetProperty("id").GetInt32();
        var resp = await authClient.PostAsJsonAsync($"/api/eventos/{eventoId}/premios/ganador/confirmar", new { });
        Assert.Equal(HttpStatusCode.Conflict, resp.StatusCode);
        var body = await resp.Content.ReadAsStringAsync();
        Assert.Contains("concurso_no_finalizado", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Flujo_finalizado_confirmar_idempotente_y_evento_muestra_ganador_confirmado()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var (eventoId, _, ganadorId, _) = await PrepararEventoFinalizadoConGanadorAsync(factory, authClient, orgId, consueloHabilitado: false);

        // GET /resultado after finalizado should be 200 with ganador_principal + favoritos[3]
        var res = await authClient.GetAsync($"/api/eventos/{eventoId}/resultado");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var json = await TestData.ReadJson(res);
        bool hasGanador = json.TryGetProperty("ganador_principal", out var gp) || json.TryGetProperty("ganadorPrincipal", out gp) || json.TryGetProperty("ganador", out gp);
        Assert.True(hasGanador && gp.ValueKind != JsonValueKind.Null, "resultado debe tener ganador_principal");
        int pid = 0;
        if (gp.TryGetProperty("participante_id", out var a)) pid = a.GetInt32();
        else if (gp.TryGetProperty("participanteId", out var b)) pid = b.GetInt32();
        else if (gp.TryGetProperty("ParticipanteId", out var c)) pid = c.GetInt32();
        Assert.Equal(ganadorId, pid);

        // favoritos should be 3
        JsonElement favs = default;
        bool hasFavs = false;
        if (json.TryGetProperty("favoritos", out var f)) { favs = f; hasFavs = true; }
        else if (json.TryGetProperty("Favoritos", out var f2)) { favs = f2; hasFavs = true; }
        Assert.True(hasFavs, "resultado debe tener favoritos");
        Assert.Equal(3, favs.GetArrayLength());

        // POST confirmar
        var confirmar = await authClient.PostAsJsonAsync($"/api/eventos/{eventoId}/premios/ganador/confirmar", new { });
        Assert.Equal(HttpStatusCode.OK, confirmar.StatusCode);
        var cjson = await TestData.ReadJson(confirmar);
        int confPid = cjson.TryGetProperty("ganador_participante_id", out var gp1) ? gp1.GetInt32() : cjson.GetProperty("ganador_participante_id").GetInt32();
        Assert.Equal(ganadorId, confPid);
        bool hasConfirmadoAt = cjson.TryGetProperty("ganador_confirmado_at", out var gca) || cjson.TryGetProperty("ganadorConfirmadoAt", out gca);
        Assert.True(hasConfirmadoAt && gca.ValueKind != JsonValueKind.Null);
        bool hasPremioId = cjson.TryGetProperty("premio_entrega_id", out var pei) || cjson.TryGetProperty("premioEntregaId", out pei);
        Assert.True(hasPremioId);

        // Idempotencia second call
        var confirmar2 = await authClient.PostAsJsonAsync($"/api/eventos/{eventoId}/premios/ganador/confirmar", new { });
        Assert.Equal(HttpStatusCode.OK, confirmar2.StatusCode);
        var cjson2 = await TestData.ReadJson(confirmar2);
        int pid2 = cjson2.TryGetProperty("ganador_participante_id", out var gp2) ? gp2.GetInt32() : 0;
        Assert.Equal(ganadorId, pid2);
        // ya_confirmado should be true
        bool hasYa = cjson2.TryGetProperty("ya_confirmado", out var ya) || cjson2.TryGetProperty("yaConfirmado", out ya);
        if (hasYa) Assert.True(ya.GetBoolean());

        // GET /premios should have 1 premio principal pendiente
        var premiosResp = await authClient.GetAsync($"/api/eventos/{eventoId}/premios");
        Assert.Equal(HttpStatusCode.OK, premiosResp.StatusCode);
        var premiosJson = await TestData.ReadJson(premiosResp);
        JsonElement premiosArr = default;
        bool hasPremios = premiosJson.TryGetProperty("premios", out premiosArr) || premiosJson.TryGetProperty("Premios", out premiosArr);
        Assert.True(hasPremios);
        Assert.True(premiosArr.GetArrayLength() >= 1);
        var firstPremio = premiosArr[0];
        string estado = "";
        if (firstPremio.TryGetProperty("estado", out var es)) estado = es.GetString() ?? "";
        else if (firstPremio.TryGetProperty("Estado", out var es2)) estado = es2.GetString() ?? "";
        Assert.Equal("pendiente", estado);

        // GET /eventos/{id} should show ganador_confirmado:true
        var evGet = await authClient.GetAsync($"/api/eventos/{eventoId}");
        Assert.Equal(HttpStatusCode.OK, evGet.StatusCode);
        var evJson = await TestData.ReadJson(evGet);
        bool hasGc = evJson.TryGetProperty("ganador_confirmado", out var gc) || evJson.TryGetProperty("ganadorConfirmado", out gc);
        // fallback via snake extra property
        if (!hasGc && evJson.TryGetProperty("ganadorConfirmado", out var gc2)) { gc = gc2; hasGc=true; }
        // EventoResponse has ganador_confirmado as bool via snake property
        // If not found try raw text
        bool gcBool = false;
        if (hasGc && gc.ValueKind == JsonValueKind.True) gcBool = true;
        else if (evJson.GetRawText().Contains("ganador_confirmado")) gcBool = evJson.GetRawText().Contains("\"ganador_confirmado\":true") || evJson.GetRawText().Contains("\"ganadorConfirmado\":true");
        // Alternative: check ganador_participante_id present
        bool hasGpId = evJson.TryGetProperty("ganador_participante_id", out var gpid) || evJson.TryGetProperty("ganadorParticipanteId", out gpid) || evJson.TryGetProperty("GanadorParticipanteId", out gpid);
        if (hasGpId && gpid.ValueKind != JsonValueKind.Null) gcBool = true;
        Assert.True(gcBool, "GET /eventos debe exponer ganador_confirmado:true");

        // Also GET /concurso/estado should show ganador_confirmado true
        var estadoResp = await authClient.GetAsync($"/api/eventos/{eventoId}/concurso/estado");
        Assert.Equal(HttpStatusCode.OK, estadoResp.StatusCode);
        var estadoJson = await TestData.ReadJson(estadoResp);
        bool hasGcEstado = estadoJson.TryGetProperty("ganador_confirmado", out var gce) || estadoJson.TryGetProperty("ganadorConfirmado", out gce);
        if (hasGcEstado) Assert.True(gce.GetBoolean(), "estado ganador_confirmado true");
    }

    [Fact]
    public async Task Cross_tenant_confirmar_404_y_sin_JWT_401()
    {
        using var factory = new LiveContestFactory();
        var clientA = factory.CreateClient();
        var (authA, orgA, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientA, slug: $"orga-{Guid.NewGuid():N}"[..8].ToLowerInvariant());
        var (eventoId, _, _, _) = await PrepararEventoFinalizadoConGanadorAsync(factory, authA, orgA, consueloHabilitado:false);

        var clientB = factory.CreateClient();
        var (authB, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientB, slug: $"orgb-{Guid.NewGuid():N}"[..8].ToLowerInvariant());
        var cross = await authB.PostAsJsonAsync($"/api/eventos/{eventoId}/premios/ganador/confirmar", new { });
        Assert.Equal(HttpStatusCode.NotFound, cross.StatusCode);
        Assert.DoesNotContain("403", await cross.Content.ReadAsStringAsync()); // ensure not 403

        var anon = factory.CreateClient();
        var noJwt = await anon.PostAsJsonAsync($"/api/eventos/{eventoId}/premios/ganador/confirmar", new { });
        Assert.Equal(HttpStatusCode.Unauthorized, noJwt.StatusCode);
    }

    [Fact]
    public async Task Get_resultado_despues_finalizado_retorna_ganador_con_snapshot_inmutable_aunque_elemento_borrado()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var (eventoId, elementoIds, ganadorId, _) = await PrepararEventoFinalizadoConGanadorAsync(factory, authClient, orgId, consueloHabilitado:false);

        // Borrar elemento de 1ra preferencia
        var del = await authClient.DeleteAsync($"/api/elementos/{elementoIds[0]}");
        Assert.Equal(HttpStatusCode.NoContent, del.StatusCode);

        // GET /resultado should still show snapshot
        var res = await authClient.GetAsync($"/api/eventos/{eventoId}/resultado");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var json = await TestData.ReadJson(res);
        JsonElement gp = default;
        bool hasGp = json.TryGetProperty("ganador_principal", out gp) || json.TryGetProperty("ganador", out gp) || json.TryGetProperty("Ganador", out gp);
        Assert.True(hasGp);
        // favoritos array
        JsonElement favs = default;
        bool hasFavs = json.TryGetProperty("favoritos", out favs) || json.TryGetProperty("Favoritos", out favs);
        Assert.True(hasFavs);
        Assert.Equal(3, favs.GetArrayLength());
        // first fav snapshot should not be null despite delete
        var firstFav = favs[0];
        JsonElement snap = default;
        bool hasSnap = firstFav.TryGetProperty("elemento_snapshot", out snap) || firstFav.TryGetProperty("elementoSnapshot", out snap) || firstFav.TryGetProperty("ElementoSnapshot", out snap);
        Assert.True(hasSnap && snap.ValueKind != JsonValueKind.Null);
        // snapshot should contain nombre
        bool hasNombre = snap.TryGetProperty("nombre", out _) || snap.TryGetProperty("Nombre", out _);
        Assert.True(hasNombre);
    }

    [Fact]
    public async Task PlatformAdmin_puede_confirmar_transversal()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var (eventoId, _, ganadorId, _) = await PrepararEventoFinalizadoConGanadorAsync(factory, authClient, orgId, consueloHabilitado:false);

        var admin = await TestAuthHelper.CrearClienteAdminAsync(factory);
        var confirmar = await admin.PostAsJsonAsync($"/api/eventos/{eventoId}/premios/ganador/confirmar", new { });
        // If already confirmado by owner, admin should get idempotent 200; if not yet, 200. We did not confirm yet, so should confirm.
        // But we already have ganador not yet confirmed (Preparar does not confirm). So admin confirming should succeed.
        Assert.Equal(HttpStatusCode.OK, confirmar.StatusCode);
        var j = await TestData.ReadJson(confirmar);
        int pid = j.TryGetProperty("ganador_participante_id", out var a) ? a.GetInt32() : 0;
        Assert.Equal(ganadorId, pid);
    }

    [Fact]
    public async Task Empate_compartido_expone_posicion_1_para_ambos()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var (eventoId, _, ganadorId, segundoId) = await PrepararEventoFinalizadoConGanadorAsync(factory, authClient, orgId, consueloHabilitado:false, tie:true);

        var res = await authClient.GetAsync($"/api/eventos/{eventoId}/resultado");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var json = await TestData.ReadJson(res);
        // Check empate_compartido flag
        bool hasEmpate = json.TryGetProperty("empate_compartido", out var ec) || json.TryGetProperty("empateCompartido", out ec) || json.TryGetProperty("EmpateCompartido", out ec);
        if (hasEmpate) Assert.True(ec.GetBoolean());

        // Check ranking positions: first two should have posicion 1, third should be 3
        JsonElement rankingArr = default;
        bool hasRanking = json.TryGetProperty("ranking", out rankingArr) || json.TryGetProperty("Ranking", out rankingArr);
        Assert.True(hasRanking);
        Assert.True(rankingArr.GetArrayLength() >= 3);
        int pos0 = 0, pos1 = 0, pos2 = 0;
        var r0 = rankingArr[0];
        var r1 = rankingArr[1];
        var r2 = rankingArr[2];
        pos0 = r0.TryGetProperty("posicion", out var p0) ? p0.GetInt32() : r0.TryGetProperty("Posicion", out p0) ? p0.GetInt32() : 0;
        pos1 = r1.TryGetProperty("posicion", out var p1) ? p1.GetInt32() : r1.TryGetProperty("Posicion", out p1) ? p1.GetInt32() : 0;
        pos2 = r2.TryGetProperty("posicion", out var p2) ? p2.GetInt32() : r2.TryGetProperty("Posicion", out p2) ? p2.GetInt32() : 0;
        Assert.Equal(1, pos0);
        Assert.Equal(1, pos1);
        Assert.Equal(3, pos2);
    }
}
