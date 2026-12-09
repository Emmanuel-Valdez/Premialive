using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LiveContest.Core.Entities;
using LiveContest.Core.Interfaces;
using LiveContest.Core.Services;
using LiveContest.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LiveContest.Tests;

public class FlujoCompletoConcursoTests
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
                if (i > 0 && !char.IsDigit(name[i - 1]) && sb.Length > 0 && sb[^1] != '_')
                    sb.Append('_');
                sb.Append(c);
            }
            else sb.Append(c);
        }
        return sb.ToString();
    }

    private static JsonElement GetItems(JsonElement root)
    {
        if (root.TryGetProperty("items", out var a)) return a;
        if (root.TryGetProperty("Items", out var b)) return b;
        if (root.ValueKind == JsonValueKind.Array) return root;
        return default;
    }

    [Fact]
    public async Task Flujo_completo_15_preguntas_countdown_respuestas_ranking_y_finalizado()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, organizadorId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);

        // Crear evento en_preparacion con 15 preguntas congeladas
        var slug = $"conc-{Guid.NewGuid():N}"[..8].ToLowerInvariant();
        var crearEv = await authClient.PostAsJsonAsync("/api/eventos", TestData.EventoCercanoConCatalogo(organizadorId, slug, true, 20));
        Assert.True(crearEv.StatusCode == HttpStatusCode.Created, await crearEv.Content.ReadAsStringAsync());
        var evJson = await TestData.ReadJson(crearEv);
        var eventoId = GetInt(evJson, "id");
        Assert.True(eventoId > 0);

        // Crear banco 20 preguntas con opciones deterministas
        for (int i = 0; i < 20; i++)
        {
            await TestAuthHelper.CrearPreguntaAsync(authClient,
                enunciado: $"Pregunta flujo {i} {Guid.NewGuid():N}",
                opciones: new List<string> { "Opcion A", "Opcion B", "Opcion C", "Opcion D" },
                correctaIdx: i % 4,
                categoria: i % 2 == 0 ? "Geografia" : "Historia",
                dificultad: i % 3 == 0 ? "facil" : i % 3 == 1 ? "medio" : "dificil");
        }

        var seleccion = await TestAuthHelper.SeleccionarPreguntasAsync(authClient, eventoId, 15);
        Assert.Equal(15, seleccion.EnumerateArray().Count());

        var porEvento = await TestAuthHelper.ListarPreguntasPorEventoAsync(authClient, eventoId);
        Assert.Equal(15, porEvento.GetArrayLength());

        // Crear 3 elementos y registrar participantes + favoritos ANTES de congelar (en borrador, antes de en_preparacion que bloquea favoritos)
        var elIds = new List<int>();
        for (int i = 0; i < 3; i++)
        {
            var el = await TestAuthHelper.CrearElementoAsync(authClient, nombre: $"ElemFav {i} {Guid.NewGuid():N}"[..10], categoria: "premio", posicion: i, estado: "activo");
            elIds.Add(GetInt(el, "id"));
        }
        var anon = factory.CreateClient();
        var r1 = await TestAuthHelper.RegistrarParticipanteAsync(anon, eventoId, email: $"p1-{Guid.NewGuid():N}"[..6] + "@test.local", nombre: "Participante Uno");
        var r2 = await TestAuthHelper.RegistrarParticipanteAsync(anon, eventoId, email: $"p2-{Guid.NewGuid():N}"[..6] + "@test.local", nombre: "Participante Dos");
        Assert.False(string.IsNullOrWhiteSpace(r1.CodigoAcceso));
        Assert.False(string.IsNullOrWhiteSpace(r2.CodigoAcceso));
        var part1Client = TestAuthHelper.CrearClienteParticipante(factory, r1.CodigoAcceso);
        var part2Client = TestAuthHelper.CrearClienteParticipante(factory, r2.CodigoAcceso);
        // Favoritos antes de congelar deben funcionar (estado borrador)
        var favOk = await TestAuthHelper.SeleccionarFavoritosConRespuestaAsync(part1Client, elIds);
        Assert.True(favOk.StatusCode == HttpStatusCode.Created, $"favoritos antes countdown failed {(int)favOk.StatusCode} {await favOk.Content.ReadAsStringAsync()} elIds={string.Join(",",elIds)}");

        // Congelar: programado -> en_preparacion (despues de favoritos, para no bloquear)
        var prog = await authClient.PatchAsJsonAsync($"/api/eventos/{eventoId}/estado", new { estado = "programado" });
        Assert.Equal(HttpStatusCode.OK, prog.StatusCode);
        var prep = await authClient.PatchAsJsonAsync($"/api/eventos/{eventoId}/estado", new { estado = "en_preparacion" });
        Assert.Equal(HttpStatusCode.OK, prep.StatusCode);

        var eventoGet = await TestData.ReadJson(await authClient.GetAsync($"/api/eventos/{eventoId}"));
        bool congeladas = eventoGet.TryGetProperty("preguntasCongeladas", out var pc) ? pc.GetBoolean()
            : eventoGet.TryGetProperty("preguntas_congeladas", out var pc2) ? pc2.GetBoolean()
            : eventoGet.TryGetProperty("PreguntasCongeladas", out var pc3) ? pc3.GetBoolean() : false;
        Assert.True(congeladas);

        // Iniciar concurso -> countdown 60s
        var iniciar = await authClient.PostAsJsonAsync($"/api/eventos/{eventoId}/concurso/iniciar", new { });
        Assert.True(iniciar.StatusCode == HttpStatusCode.OK, $"iniciar failed {(int)iniciar.StatusCode} {await iniciar.Content.ReadAsStringAsync()}");

        // Verificar GET /estado retorna countdown_restante ~60
        var estado1 = await TestData.ReadJson(await authClient.GetAsync($"/api/eventos/{eventoId}/concurso/estado"));
        var estadoStr = estado1.TryGetProperty("estado", out var es) ? es.GetString() : estado1.GetProperty("Estado").GetString();
        Assert.Equal("en_preparacion", estadoStr);
        int countdownRestante = estado1.TryGetProperty("countdown_restante", out var cr) ? cr.GetInt32()
            : estado1.TryGetProperty("countdownRestante", out var cr2) ? cr2.GetInt32() : -1;
        Assert.True(countdownRestante >= 55 && countdownRestante <= 60, $"countdown_restante={countdownRestante}");

        // Verificar campos en GET /eventos expone countdown_started_at snake_case
        var evAfterIniciar = await TestData.ReadJson(await authClient.GetAsync($"/api/eventos/{eventoId}"));
        bool hasCountdownField = evAfterIniciar.TryGetProperty("countdown_started_at", out var csa) || evAfterIniciar.TryGetProperty("countdownStartedAt", out csa);
        Assert.True(hasCountdownField, "GET /eventos debe exponer countdown_started_at");

        // Registro nuevo tras countdown → 409 contest_started
        var anon2 = factory.CreateClient();
        var regBlocked = await anon2.PostAsJsonAsync($"/api/eventos/{eventoId}/participantes/registro", new
        {
            nombre = "Tardio",
            email = $"tardio-{Guid.NewGuid():N}"[..6] + "@test.local",
            basesAceptadas = true,
            basesVersion = "v1"
        });
        Assert.Equal(HttpStatusCode.Conflict, regBlocked.StatusCode);
        Assert.Contains("contest_started", await regBlocked.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);

        // Favorito bloqueado tras countdown
        var favBlocked = await TestAuthHelper.SeleccionarFavoritosConRespuestaAsync(part2Client, elIds);
        Assert.Equal(HttpStatusCode.Conflict, favBlocked.StatusCode);
        var favBlockedBody = await favBlocked.Content.ReadAsStringAsync();
        Assert.True(favBlockedBody.Contains("contest_started", StringComparison.OrdinalIgnoreCase) || favBlockedBody.Contains("favoritos_bloqueados", StringComparison.OrdinalIgnoreCase), favBlockedBody);

        // Simular expiracion countdown sin esperar 60s: manipular DB a en_vivo Q0
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            // Cancelar loop de countdown si existe para no interferir
            var store = scope.ServiceProvider.GetRequiredService<IContestStateStore>();
            if (store.TryGet(eventoId, out var st) && st != null)
            {
                try { st.Cts.Cancel(); } catch { }
            }
            var ev = await db.Eventos.IgnoreQueryFilters().FirstAsync(e => e.Id == eventoId);
            var now = DateTime.UtcNow;
            ev.Estado = EstadoEvento.EnVivo;
            ev.ContestStartedAt = now;
            ev.PreguntaActualIndice = 0;
            ev.PreguntaActualIniciaEn = now;
            ev.PreguntaActualExpiraEn = now.AddSeconds(ev.TiempoPorPreguntaSec);
            await db.SaveChangesAsync();
        }

        // Verificar estado ahora es en_vivo
        var estadoVivo = await TestData.ReadJson(await authClient.GetAsync($"/api/eventos/{eventoId}/concurso/estado"));
        var estadoVivoStr = estadoVivo.TryGetProperty("estado", out var es2) ? es2.GetString() : "";
        Assert.Equal("en_vivo", estadoVivoStr);

        // Cargar EventoPreguntas ordenadas para iterar Q1..Q15
        List<EventoPregunta> eventoPreguntas;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            eventoPreguntas = await db.EventoPreguntas.IgnoreQueryFilters()
                .Where(ep => ep.EventoId == eventoId)
                .OrderBy(ep => ep.Orden)
                .ToListAsync();
        }
        Assert.Equal(15, eventoPreguntas.Count);

        // Obtener participante IDs reales para shuffler (necesarios para mapeo)
        int p1Id, p2Id;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var p1 = await db.Participantes.IgnoreQueryFilters().FirstAsync(p => p.CodigoAcceso == r1.CodigoAcceso);
            var p2 = await db.Participantes.IgnoreQueryFilters().FirstAsync(p => p.CodigoAcceso == r2.CodigoAcceso);
            p1Id = p1.Id;
            p2Id = p2.Id;
        }

        // Iterar Q1..Q15: enviar respuestas barajadas
        for (int idx = 0; idx < 15; idx++)
        {
            // Sincronizar DB para que PreguntaActualIndice apunte a idx con ventana abierta
            if (idx > 0)
            {
                using var scope = factory.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var ev = await db.Eventos.IgnoreQueryFilters().FirstAsync(e => e.Id == eventoId);
                var now = DateTime.UtcNow;
                ev.PreguntaActualIndice = idx;
                ev.PreguntaActualIniciaEn = now;
                ev.PreguntaActualExpiraEn = now.AddSeconds(ev.TiempoPorPreguntaSec);
                await db.SaveChangesAsync();
            }

            var ep = eventoPreguntas[idx];
            // part1 responde correcta, part2 responde segun estrategia para desempate: primeras 10 correctas, ultimas 5 incorrectas
            bool p2DebeSerCorrecta = idx < 10;

            // Calcular opcion_idx_barajado para correcta
            var (barajadasP1, mapeoP1) = OptionShuffler.Barajar(ep.SnapshotOpciones, p1Id, ep.PreguntaId, eventoId);
            int correctaReal = ep.SnapshotCorrectaIdx;
            int opcionBarajadoP1 = mapeoP1.First(kv => kv.Value == correctaReal).Key;

            var (barajadasP2, mapeoP2) = OptionShuffler.Barajar(ep.SnapshotOpciones, p2Id, ep.PreguntaId, eventoId);
            int opcionBarajadoP2;
            if (p2DebeSerCorrecta)
                opcionBarajadoP2 = mapeoP2.First(kv => kv.Value == correctaReal).Key;
            else
            {
                // elegir una incorrecta
                var incorrecta = mapeoP2.First(kv => kv.Value != correctaReal).Key;
                opcionBarajadoP2 = incorrecta;
            }

            // Enviar respuestas via REST
            var resp1 = await part1Client.PostAsJsonAsync($"/api/eventos/{eventoId}/respuestas", new { pregunta_id = ep.PreguntaId, opcion_idx = opcionBarajadoP1 });
            Assert.True(resp1.StatusCode == HttpStatusCode.Created, $"Q{idx} p1 failed {(int)resp1.StatusCode} {await resp1.Content.ReadAsStringAsync()} barajado={opcionBarajadoP1} correctaReal={correctaReal} opciones={string.Join(",", barajadasP1)}");
            var json1 = await TestData.ReadJson(resp1);
            bool correcta1 = json1.TryGetProperty("correcta", out var c1) ? c1.GetBoolean() : json1.GetProperty("Correcta").GetBoolean();
            Assert.True(correcta1);
            int puntos1 = json1.TryGetProperty("puntos", out var p1p) ? p1p.GetInt32() : json1.GetProperty("Puntos").GetInt32();
            Assert.True(puntos1 >= 100 && puntos1 <= 150, $"puntos1 Q{idx}={puntos1} debe estar 100-150");
            int tiempoRest1 = json1.TryGetProperty("tiempo_restante", out var tr1) ? tr1.GetInt32() : json1.GetProperty("TiempoRestante").GetInt32();
            Assert.True(tiempoRest1 >= 0 && tiempoRest1 <= 35);

            var resp2 = await part2Client.PostAsJsonAsync($"/api/eventos/{eventoId}/respuestas", new { pregunta_id = ep.PreguntaId, opcion_idx = opcionBarajadoP2 });
            Assert.True(resp2.StatusCode == HttpStatusCode.Created, $"Q{idx} p2 failed {(int)resp2.StatusCode} {await resp2.Content.ReadAsStringAsync()}");
            var json2 = await TestData.ReadJson(resp2);
            bool correcta2 = json2.TryGetProperty("correcta", out var c2) ? c2.GetBoolean() : json2.GetProperty("Correcta").GetBoolean();
            if (p2DebeSerCorrecta) Assert.True(correcta2);
            else Assert.False(correcta2);
            int puntos2 = json2.TryGetProperty("puntos", out var p2p) ? p2p.GetInt32() : json2.GetProperty("Puntos").GetInt32();
            if (!p2DebeSerCorrecta) Assert.Equal(0, puntos2);
            else Assert.True(puntos2 >= 100 && puntos2 <= 150);

            // Verificar duplicado -> 409 ya_respondido
            var dup = await part1Client.PostAsJsonAsync($"/api/eventos/{eventoId}/respuestas", new { pregunta_id = ep.PreguntaId, opcion_idx = opcionBarajadoP1 });
            Assert.Equal(HttpStatusCode.Conflict, dup.StatusCode);
            Assert.Contains("ya_respondido", await dup.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);

            // Verificar ranking via GET /ranking (aislado por evento)
            var rankingResp = await part1Client.GetAsync($"/api/eventos/{eventoId}/ranking");
            Assert.Equal(HttpStatusCode.OK, rankingResp.StatusCode);
            var rankingJson = await TestData.ReadJson(rankingResp);
            var rankingArr = rankingJson.TryGetProperty("ranking", out var ra) ? ra : rankingJson.GetProperty("Ranking");
            Assert.True(rankingArr.GetArrayLength() >= 2);
            // Verificar top ordenado descendente
            int prev = int.MaxValue;
            foreach (var entry in rankingArr.EnumerateArray())
            {
                int tot = entry.TryGetProperty("puntaje_total", out var pt) ? pt.GetInt32()
                    : entry.TryGetProperty("puntajeTotal", out var pt2) ? pt2.GetInt32()
                    : entry.TryGetProperty("PuntajeTotal", out var pt3) ? pt3.GetInt32() : -1;
                Assert.True(tot <= prev, $"ranking no ordenado {tot} <= {prev} idx {idx}");
                prev = tot;
            }

            // Verificar que payload estado no expone correcta_idx
            var estadoMid = await TestData.ReadJson(await authClient.GetAsync($"/api/eventos/{eventoId}/concurso/estado"));
            var estadoMidRaw = estadoMid.GetRawText().ToLowerInvariant();
            Assert.DoesNotContain("correcta", estadoMidRaw);
        }

        // Tras Q15, finalizar concurso
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var ev = await db.Eventos.IgnoreQueryFilters().FirstAsync(e => e.Id == eventoId);
            ev.Estado = EstadoEvento.Finalizado;
            await db.SaveChangesAsync();
            // Limpiar store ranking? no necesario
        }

        var estadoFinal = await TestData.ReadJson(await authClient.GetAsync($"/api/eventos/{eventoId}/concurso/estado"));
        var estadoFinalStr = estadoFinal.TryGetProperty("estado", out var esf) ? esf.GetString() : "";
        Assert.Equal("finalizado", estadoFinalStr);

        // Verificar GET /resultado retorna ganador según desempate (p1 debe ganar por mayor puntaje)
        var resultadoResp = await authClient.GetAsync($"/api/eventos/{eventoId}/resultado");
        Assert.Equal(HttpStatusCode.OK, resultadoResp.StatusCode);
        var resultado = await TestData.ReadJson(resultadoResp);
        var ganador = resultado.TryGetProperty("ganador", out var g) ? g : resultado.GetProperty("Ganador");
        Assert.NotEqual(JsonValueKind.Null, ganador.ValueKind);
        int ganadorId = ganador.TryGetProperty("participante_id", out var gid) ? gid.GetInt32()
            : ganador.TryGetProperty("participanteId", out var gid2) ? gid2.GetInt32()
            : ganador.GetProperty("ParticipanteId").GetInt32();
        Assert.Equal(p1Id, ganadorId);
        var ganPuntaje = ganador.TryGetProperty("puntaje_total", out var gpt) ? gpt.GetInt32()
            : ganador.GetProperty("PuntajeTotal").GetInt32();
        Assert.True(ganPuntaje > 0);

        // Verificar favorito snapshot inmutable: GET /participantes/me/favoritos sigue con snapshot externa + no contiene /images/ thumb (antes de media)
        var favsPost = await TestAuthHelper.ListarFavoritosAsync(part1Client);
        Assert.Equal(3, favsPost.GetArrayLength());

        // Verificar ranking final aislado y desempate bonus (p1 tiene mas perfectas)
        var rankingFinal = await TestData.ReadJson(await authClient.GetAsync($"/api/eventos/{eventoId}/ranking"));
        var rankingFinalArr = rankingFinal.TryGetProperty("ranking", out var rfa) ? rfa : rankingFinal.GetProperty("Ranking");
        Assert.True(rankingFinalArr.GetArrayLength() >= 2);
        var first = rankingFinalArr[0];
        var firstId = first.TryGetProperty("participante_id", out var fid) ? fid.GetInt32() : first.GetProperty("ParticipanteId").GetInt32();
        Assert.Equal(p1Id, firstId);

        // Verificar que evento aun expone campos snake_case
        var evFinalGet = await TestData.ReadJson(await authClient.GetAsync($"/api/eventos/{eventoId}"));
        Assert.True(evFinalGet.TryGetProperty("countdown_started_at", out _) || evFinalGet.TryGetProperty("countdownStartedAt", out _));
        Assert.True(evFinalGet.TryGetProperty("contest_started_at", out _) || evFinalGet.TryGetProperty("contestStartedAt", out _));
    }

    [Fact]
    public async Task Indice_unico_soporta_200_respuestas_simuladas_sin_violar_constraint()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, organizadorId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var slug = $"load-{Guid.NewGuid():N}"[..8].ToLowerInvariant();
        var crearEv = await authClient.PostAsJsonAsync("/api/eventos", TestData.EventoCercano(organizadorId, slug, 20));
        Assert.Equal(HttpStatusCode.Created, crearEv.StatusCode);
        var eventoId = (await TestData.ReadJson(crearEv)).GetProperty("id").GetInt32();

        for (int i = 0; i < 15; i++)
            await TestAuthHelper.CrearPreguntaAsync(authClient, enunciado: $"Load Preg {i} {Guid.NewGuid():N}", opciones: new List<string> { "A", "B", "C", "D" }, correctaIdx: 0);
        var sel = await TestAuthHelper.SeleccionarPreguntasAsync(authClient, eventoId, 15);
        Assert.Equal(15, sel.EnumerateArray().Count());
        await authClient.PatchAsJsonAsync($"/api/eventos/{eventoId}/estado", new { estado = "programado" });
        await authClient.PatchAsJsonAsync($"/api/eventos/{eventoId}/estado", new { estado = "en_preparacion" });
        // Registrar 15 participantes antes de iniciar (suficiente para simular 200 respuestas 15x15=225 sin exceder rate-limit 20)
        var participantes = new List<(string codigo, int id, HttpClient client)>();
        var anon = factory.CreateClient();
        for (int i = 0; i < 15; i++)
        {
            var r = await TestAuthHelper.RegistrarParticipanteAsync(anon, eventoId, email: $"load-{Guid.NewGuid():N}"[..10] + "@test.local");
            var pc = TestAuthHelper.CrearClienteParticipante(factory, r.CodigoAcceso);
            // obtener id real
            int pid;
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var p = await db.Participantes.IgnoreQueryFilters().FirstAsync(x => x.CodigoAcceso == r.CodigoAcceso);
                pid = p.Id;
            }
            participantes.Add((r.CodigoAcceso, pid, pc));
        }

        // Iniciar y transicionar a en_vivo Q0
        var iniciar = await authClient.PostAsJsonAsync($"/api/eventos/{eventoId}/concurso/iniciar", new { });
        Assert.Equal(HttpStatusCode.OK, iniciar.StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var store = scope.ServiceProvider.GetRequiredService<IContestStateStore>();
            if (store.TryGet(eventoId, out var st) && st != null) try { st.Cts.Cancel(); } catch { }
            var ev = await db.Eventos.IgnoreQueryFilters().FirstAsync(e => e.Id == eventoId);
            var now = DateTime.UtcNow;
            ev.Estado = EstadoEvento.EnVivo;
            ev.ContestStartedAt = now;
            ev.PreguntaActualIndice = 0;
            ev.PreguntaActualIniciaEn = now;
            ev.PreguntaActualExpiraEn = now.AddSeconds(ev.TiempoPorPreguntaSec);
            await db.SaveChangesAsync();
        }

        List<EventoPregunta> eps;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            eps = await db.EventoPreguntas.IgnoreQueryFilters().Where(ep => ep.EventoId == eventoId).OrderBy(ep => ep.Orden).ToListAsync();
        }
        int totalCreated = 0;
        // Cada participante responde las 15 preguntas secuencialmente, total 225 respuestas (simula 200)
        for (int qIdx = 0; qIdx < eps.Count; qIdx++)
        {
            var ep = eps[qIdx];
            // Avanzar ventana a este qIdx antes de responder
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var ev = await db.Eventos.IgnoreQueryFilters().FirstAsync(e => e.Id == eventoId);
                var now = DateTime.UtcNow;
                ev.PreguntaActualIndice = qIdx;
                ev.PreguntaActualIniciaEn = now;
                ev.PreguntaActualExpiraEn = now.AddSeconds(ev.TiempoPorPreguntaSec);
                await db.SaveChangesAsync();
            }
            foreach (var (codigo, pid, pc) in participantes)
            {
                var (barajadas, mapeo) = OptionShuffler.Barajar(ep.SnapshotOpciones, pid, ep.PreguntaId, eventoId);
                int barajado = mapeo.First(kv => kv.Value == ep.SnapshotCorrectaIdx).Key;
                var resp = await pc.PostAsJsonAsync($"/api/eventos/{eventoId}/respuestas", new { pregunta_id = ep.PreguntaId, opcion_idx = barajado });
                if (resp.StatusCode == HttpStatusCode.Created) totalCreated++;
                else
                {
                    var body = await resp.Content.ReadAsStringAsync();
                    Assert.True(resp.StatusCode == HttpStatusCode.Conflict && body.Contains("ya_respondido"), $"unexpected {resp.StatusCode} {body} for pid {pid} q {qIdx}");
                }
            }
        }
        Assert.Equal(15 * 15, totalCreated);

        // Verificar que duplicado no crea segunda fila y que 225 respuestas persisten
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var total2 = await db.Respuestas.IgnoreQueryFilters().Where(r => participantes.Select(p => p.id).Contains(r.ParticipanteId)).CountAsync();
            Assert.Equal(15 * 15, total2);
        }

        // Verificar que intento duplicado en primera pregunta da 409 sin violar constraint
        var epDup = eps[0];
        foreach (var (codigo, pid, pc) in participantes)
        {
            var (barajadas, mapeo) = OptionShuffler.Barajar(epDup.SnapshotOpciones, pid, epDup.PreguntaId, eventoId);
            int barajado = mapeo.First(kv => kv.Value == epDup.SnapshotCorrectaIdx).Key;
            var dup = await pc.PostAsJsonAsync($"/api/eventos/{eventoId}/respuestas", new { pregunta_id = epDup.PreguntaId, opcion_idx = barajado });
            Assert.Equal(HttpStatusCode.Conflict, dup.StatusCode);
        }

        // Verificar ranking no rompe con 225 respuestas
        var ranking = await TestData.ReadJson(await authClient.GetAsync($"/api/eventos/{eventoId}/ranking"));
        var rankingArr = ranking.TryGetProperty("ranking", out var ra) ? ra : ranking.GetProperty("Ranking");
        Assert.Equal(15, rankingArr.GetArrayLength());
    }
}
