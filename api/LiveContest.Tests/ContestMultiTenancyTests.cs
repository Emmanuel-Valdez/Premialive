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

public class ContestMultiTenancyTests
{
    [Fact]
    public async Task Aislamiento_ranking_estado_y_respuestas_entre_organizadores()
    {
        using var factory = new LiveContestFactory();

        // Org A
        var clientA = factory.CreateClient();
        var (authA, orgAId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientA, slug: $"orga-{Guid.NewGuid():N}"[..8].ToLowerInvariant());
        var slugA = $"ev-a-{Guid.NewGuid():N}"[..6].ToLowerInvariant();
        var crearA = await authA.PostAsJsonAsync("/api/eventos", TestData.EventoCercano(orgAId, slugA, 20));
        Assert.Equal(HttpStatusCode.Created, crearA.StatusCode);
        var evAId = (await TestData.ReadJson(crearA)).GetProperty("id").GetInt32();

        // Org B
        var clientB = factory.CreateClient();
        var (authB, orgBId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientB, slug: $"orgb-{Guid.NewGuid():N}"[..8].ToLowerInvariant());
        var slugB = $"ev-b-{Guid.NewGuid():N}"[..6].ToLowerInvariant();
        var crearB = await authB.PostAsJsonAsync("/api/eventos", TestData.EventoCercano(orgBId, slugB, 20));
        Assert.Equal(HttpStatusCode.Created, crearB.StatusCode);
        var evBId = (await TestData.ReadJson(crearB)).GetProperty("id").GetInt32();

        // Banco y seleccion para ambos (mínimo 15 para congelar)
        for (int i = 0; i < 15; i++)
            await TestAuthHelper.CrearPreguntaAsync(authA, enunciado: $"A Preg {i} {Guid.NewGuid():N}", opciones: new List<string> { "A", "B", "C", "D" }, correctaIdx: 0);
        for (int i = 0; i < 15; i++)
            await TestAuthHelper.CrearPreguntaAsync(authB, enunciado: $"B Preg {i} {Guid.NewGuid():N}", opciones: new List<string> { "A", "B", "C", "D" }, correctaIdx: 1);

        var selA = await TestAuthHelper.SeleccionarPreguntasAsync(authA, evAId, 15);
        Assert.Equal(15, selA.EnumerateArray().Count());
        var selB = await TestAuthHelper.SeleccionarPreguntasAsync(authB, evBId, 15);
        Assert.Equal(15, selB.EnumerateArray().Count());

        await authA.PatchAsJsonAsync($"/api/eventos/{evAId}/estado", new { estado = "programado" });
        await authA.PatchAsJsonAsync($"/api/eventos/{evAId}/estado", new { estado = "en_preparacion" });
        await authB.PatchAsJsonAsync($"/api/eventos/{evBId}/estado", new { estado = "programado" });
        await authB.PatchAsJsonAsync($"/api/eventos/{evBId}/estado", new { estado = "en_preparacion" });

        // Registrar participantes para cada evento
        var anon = factory.CreateClient();
        var rA = await TestAuthHelper.RegistrarParticipanteAsync(anon, evAId, email: $"a-{Guid.NewGuid():N}"[..6] + "@test.local");
        var rB = await TestAuthHelper.RegistrarParticipanteAsync(anon, evBId, email: $"b-{Guid.NewGuid():N}"[..6] + "@test.local");
        var partAClient = TestAuthHelper.CrearClienteParticipante(factory, rA.CodigoAcceso);
        var partBClient = TestAuthHelper.CrearClienteParticipante(factory, rB.CodigoAcceso);

        int pAId, pBId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            pAId = (await db.Participantes.IgnoreQueryFilters().FirstAsync(p => p.CodigoAcceso == rA.CodigoAcceso)).Id;
            pBId = (await db.Participantes.IgnoreQueryFilters().FirstAsync(p => p.CodigoAcceso == rB.CodigoAcceso)).Id;
        }

        // Iniciar ambos concursos
        var initA = await authA.PostAsJsonAsync($"/api/eventos/{evAId}/concurso/iniciar", new { });
        Assert.Equal(HttpStatusCode.OK, initA.StatusCode);
        var initB = await authB.PostAsJsonAsync($"/api/eventos/{evBId}/concurso/iniciar", new { });
        Assert.Equal(HttpStatusCode.OK, initB.StatusCode);

        // Transicionar ambos a en_vivo Q0
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var store = scope.ServiceProvider.GetRequiredService<IContestStateStore>();
            foreach (var eid in new[] { evAId, evBId })
            {
                if (store.TryGet(eid, out var st) && st != null) try { st.Cts.Cancel(); } catch { }
                var ev = await db.Eventos.IgnoreQueryFilters().FirstAsync(e => e.Id == eid);
                var now = DateTime.UtcNow;
                ev.Estado = EstadoEvento.EnVivo;
                ev.ContestStartedAt = now;
                ev.PreguntaActualIndice = 0;
                ev.PreguntaActualIniciaEn = now;
                ev.PreguntaActualExpiraEn = now.AddSeconds(ev.TiempoPorPreguntaSec);
            }
            await db.SaveChangesAsync();
        }

        // B no puede ver ranking de A → 404
        var rankingCrossB = await authB.GetAsync($"/api/eventos/{evAId}/ranking");
        Assert.Equal(HttpStatusCode.NotFound, rankingCrossB.StatusCode);
        var rankingCrossA = await authA.GetAsync($"/api/eventos/{evBId}/ranking");
        Assert.Equal(HttpStatusCode.NotFound, rankingCrossA.StatusCode);

        // B no puede ver estado de A → 404
        var estadoCrossB = await authB.GetAsync($"/api/eventos/{evAId}/concurso/estado");
        Assert.Equal(HttpStatusCode.NotFound, estadoCrossB.StatusCode);
        var estadoCrossA = await authA.GetAsync($"/api/eventos/{evBId}/concurso/estado");
        Assert.Equal(HttpStatusCode.NotFound, estadoCrossA.StatusCode);

        // Participante de A no puede POST /respuestas en B → 404
        List<EventoPregunta> epsB;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            epsB = await db.EventoPreguntas.IgnoreQueryFilters().Where(ep => ep.EventoId == evBId).OrderBy(ep => ep.Orden).ToListAsync();
        }
        var epB0 = epsB[0];
        var (barajB, mapB) = OptionShuffler.Barajar(epB0.SnapshotOpciones, pAId, epB0.PreguntaId, evBId);
        // participant A trying to answer in B's event (eventoId mismatch) should be 404 because eventoClaim != id
        var crossResp = await partAClient.PostAsJsonAsync($"/api/eventos/{evBId}/respuestas", new { pregunta_id = epB0.PreguntaId, opcion_idx = mapB.First(kv => kv.Value == epB0.SnapshotCorrectaIdx).Key });
        Assert.True(crossResp.StatusCode == HttpStatusCode.NotFound || crossResp.StatusCode == HttpStatusCode.Forbidden, $"cross expected 404/403 got {(int)crossResp.StatusCode} {await crossResp.Content.ReadAsStringAsync()}");

        // Participante de B no puede responder en A
        List<EventoPregunta> epsA;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            epsA = await db.EventoPreguntas.IgnoreQueryFilters().Where(ep => ep.EventoId == evAId).OrderBy(ep => ep.Orden).ToListAsync();
        }
        var epA0 = epsA[0];
        var (barajA, mapA) = OptionShuffler.Barajar(epA0.SnapshotOpciones, pBId, epA0.PreguntaId, evAId);
        var crossResp2 = await partBClient.PostAsJsonAsync($"/api/eventos/{evAId}/respuestas", new { pregunta_id = epA0.PreguntaId, opcion_idx = mapA.First(kv => kv.Value == epA0.SnapshotCorrectaIdx).Key });
        Assert.True(crossResp2.StatusCode == HttpStatusCode.NotFound || crossResp2.StatusCode == HttpStatusCode.Forbidden, $"cross2 {(int)crossResp2.StatusCode} {await crossResp2.Content.ReadAsStringAsync()}");

        // Verificar aislamiento ranking por evento: responder correctamente en A y verificar que ranking de B sigue vacío
        var (barajA2, mapA2) = OptionShuffler.Barajar(epA0.SnapshotOpciones, pAId, epA0.PreguntaId, evAId);
        var barajIdxA = mapA2.First(kv => kv.Value == epA0.SnapshotCorrectaIdx).Key;
        var okA = await partAClient.PostAsJsonAsync($"/api/eventos/{evAId}/respuestas", new { pregunta_id = epA0.PreguntaId, opcion_idx = barajIdxA });
        Assert.Equal(HttpStatusCode.Created, okA.StatusCode);

        var rankingA = await TestData.ReadJson(await partAClient.GetAsync($"/api/eventos/{evAId}/ranking"));
        var rankingAArr = rankingA.TryGetProperty("ranking", out var ra) ? ra : rankingA.GetProperty("Ranking");
        Assert.True(rankingAArr.GetArrayLength() >= 1);
        var rankingB = await TestData.ReadJson(await partBClient.GetAsync($"/api/eventos/{evBId}/ranking"));
        var rankingBArr = rankingB.TryGetProperty("ranking", out var rb) ? rb : rankingB.GetProperty("Ranking");
        // B no ha respondido, debe estar vacío (aislado)
        Assert.Equal(0, rankingBArr.GetArrayLength());

        // PlatformAdmin transversal puede ver ranking de ambos? ContestController CargarEventoConOwnerCheck allows PlatformAdmin -> should be 200
        var admin = await TestAuthHelper.CrearClienteAdminAsync(factory);
        var rankingAdminA = await admin.GetAsync($"/api/eventos/{evAId}/ranking");
        Assert.Equal(HttpStatusCode.OK, rankingAdminA.StatusCode);
        var estadoAdminA = await admin.GetAsync($"/api/eventos/{evAId}/concurso/estado");
        Assert.Equal(HttpStatusCode.OK, estadoAdminA.StatusCode);
    }
}
