using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LiveContest.Core.Entities;
using LiveContest.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LiveContest.Tests;

public class WinnerMultiTenancyTests
{
    private static async Task<(int eventoId, int principalPremioId)> PrepararEventoConPremios(LiveContestFactory factory, HttpClient authClient, int orgId)
    {
        var slug=$"mt-{Guid.NewGuid():N}"[..6].ToLowerInvariant();
        var crearEv=await authClient.PostAsJsonAsync("/api/eventos", new{organizadorId=orgId, nombre=$"Concurso {slug}", slug, fechaHora=DateTime.UtcNow.AddMinutes(20), duracionSegundos=600, cantidadPreguntas=15, premio="P", premioConsuelo="C", consueloHabilitado=true, consueloMinRespuestas=0});
        var eventoId=(await TestData.ReadJson(crearEv)).GetProperty("id").GetInt32();
        for(int i=0;i<15;i++) await TestAuthHelper.CrearPreguntaAsync(authClient, enunciado: $"MT Preg {i} {Guid.NewGuid():N}", opciones: new List<string>{"A","B","C","D"}, correctaIdx:0);
        await TestAuthHelper.SeleccionarPreguntasAsync(authClient, eventoId, 15);
        await authClient.PatchAsJsonAsync($"/api/eventos/{eventoId}/estado", new{estado="programado"});
        await authClient.PatchAsJsonAsync($"/api/eventos/{eventoId}/estado", new{estado="en_preparacion"});
        List<EventoPregunta> eps;
        using(var scope=factory.Services.CreateScope()){var db=scope.ServiceProvider.GetRequiredService<ApplicationDbContext>(); eps=await db.EventoPreguntas.IgnoreQueryFilters().Where(ep=>ep.EventoId==eventoId).OrderBy(ep=>ep.Orden).ToListAsync();}
        using(var scope=factory.Services.CreateScope())
        {
            var db=scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var store=scope.ServiceProvider.GetRequiredService<LiveContest.Core.Interfaces.IContestStateStore>();
            if(store.TryGet(eventoId,out var st)&&st!=null) try{st.Cts.Cancel();}catch{}
            var now=DateTime.UtcNow;
            var p1=new Participante{EventoId=eventoId, OrganizadorId=orgId, Nombre="P1", Email=$"mt1-{Guid.NewGuid():N}"[..6]+"@test.local", CodigoAcceso=Guid.NewGuid().ToString("N"), CreatedAt=now, AceptoByC=true, BasesVersion="v1"};
            var p2=new Participante{EventoId=eventoId, OrganizadorId=orgId, Nombre="P2", Email=$"mt2-{Guid.NewGuid():N}"[..6]+"@test.local", CodigoAcceso=Guid.NewGuid().ToString("N"), CreatedAt=now, AceptoByC=true, BasesVersion="v1"};
            db.Participantes.AddRange(p1,p2); await db.SaveChangesAsync();
            foreach(var ep in eps){
                db.Respuestas.Add(new Respuesta{ParticipanteId=p1.Id, PreguntaId=ep.PreguntaId, OpcionElegida=ep.SnapshotCorrectaIdx, Correcta=true, PuntosObtenidos=150, TiempoRestante=35, TimestampRespuesta=now});
                db.Respuestas.Add(new Respuesta{ParticipanteId=p2.Id, PreguntaId=ep.PreguntaId, OpcionElegida=ep.SnapshotCorrectaIdx, Correcta=true, PuntosObtenidos=100, TiempoRestante=10, TimestampRespuesta=now});
            }
            await db.SaveChangesAsync();
            var ev=await db.Eventos.IgnoreQueryFilters().FirstAsync(e=>e.Id==eventoId);
            ev.Estado=EstadoEvento.Finalizado;
            await db.SaveChangesAsync();
        }
        var conf=await authClient.PostAsJsonAsync($"/api/eventos/{eventoId}/premios/ganador/confirmar", new{});
        if(conf.StatusCode!=HttpStatusCode.OK) throw new InvalidOperationException($"confirm {await conf.Content.ReadAsStringAsync()}");
        // get premio id
        var prem=await authClient.GetAsync($"/api/eventos/{eventoId}/premios");
        var pj=await TestData.ReadJson(prem);
        JsonElement arr = pj.TryGetProperty("premios", out var a)?a:pj.GetProperty("Premios");
        int pid=0;
        foreach(var pr in arr.EnumerateArray()){
            string tipo=pr.TryGetProperty("tipo", out var t)?t.GetString()??"" : "";
            if(tipo=="principal") pid=pr.TryGetProperty("id", out var id)?id.GetInt32():0;
        }
        // also sortear consuelo to have data
        var sort=await authClient.PostAsJsonAsync($"/api/eventos/{eventoId}/premios/consuelo/sortear", new{});
        // may succeed or sin_elegibles depending on counts? We have 1 elegible (p2) since p1 is winner, p2 has 15 -> eligible, so should succeed
        return (eventoId, pid);
    }

    [Fact]
    public async Task Org_A_vs_B_404_para_todos_endpoints_premios()
    {
        using var factory=new LiveContestFactory();
        var clientA=factory.CreateClient();
        var (authA, orgA, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientA, slug:$"orga-{Guid.NewGuid():N}"[..8].ToLowerInvariant());
        var (eventoId, premioId) = await PrepararEventoConPremios(factory, authA, orgA);

        var clientB=factory.CreateClient();
        var (authB, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientB, slug:$"orgb-{Guid.NewGuid():N}"[..8].ToLowerInvariant());

        // 1. GET /premios
        var r1=await authB.GetAsync($"/api/eventos/{eventoId}/premios");
        Assert.Equal(HttpStatusCode.NotFound, r1.StatusCode);

        // 2. POST confirmar
        var r2=await authB.PostAsJsonAsync($"/api/eventos/{eventoId}/premios/ganador/confirmar", new{});
        Assert.Equal(HttpStatusCode.NotFound, r2.StatusCode);

        // 3. POST consuelo sortear
        var r3=await authB.PostAsJsonAsync($"/api/eventos/{eventoId}/premios/consuelo/sortear", new{});
        Assert.Equal(HttpStatusCode.NotFound, r3.StatusCode);

        // 4. POST consuelo descartar
        var r4=await authB.PostAsJsonAsync($"/api/eventos/{eventoId}/premios/consuelo/descartar", new{});
        Assert.Equal(HttpStatusCode.NotFound, r4.StatusCode);

        // 5. PATCH estado
        var r5=await authB.PatchAsJsonAsync($"/api/eventos/{eventoId}/premios/{premioId}/estado", new{estado="contactado"});
        Assert.Equal(HttpStatusCode.NotFound, r5.StatusCode);

        // 6. GET premios/export
        var r6=await authB.GetAsync($"/api/eventos/{eventoId}/premios/export?format=csv");
        Assert.Equal(HttpStatusCode.NotFound, r6.StatusCode);

        // 7. GET ranking/export
        var r7=await authB.GetAsync($"/api/eventos/{eventoId}/ranking/export?format=csv");
        Assert.Equal(HttpStatusCode.NotFound, r7.StatusCode);

        // 8. GET resultado/export
        var r8=await authB.GetAsync($"/api/eventos/{eventoId}/resultado/export?format=csv");
        Assert.Equal(HttpStatusCode.NotFound, r8.StatusCode);

        // 9. GET resultado
        var r9=await authB.GetAsync($"/api/eventos/{eventoId}/resultado");
        Assert.Equal(HttpStatusCode.NotFound, r9.StatusCode);

        // 10. GET concurso/estado
        var r10=await authB.GetAsync($"/api/eventos/{eventoId}/concurso/estado");
        Assert.Equal(HttpStatusCode.NotFound, r10.StatusCode);

        // Ensure not 403 leaks
        foreach(var r in new[]{r1,r2,r3,r4,r5,r6,r7,r8,r9,r10}){
            var body=await r.Content.ReadAsStringAsync();
            Assert.DoesNotContain("403", body);
            Assert.DoesNotContain("forbidden", body, StringComparison.OrdinalIgnoreCase);
        }

        // Sin JWT 401 for each
        var anon=factory.CreateClient();
        var a1=await anon.GetAsync($"/api/eventos/{eventoId}/premios");
        Assert.Equal(HttpStatusCode.Unauthorized, a1.StatusCode);
        var a2=await anon.PostAsJsonAsync($"/api/eventos/{eventoId}/premios/ganador/confirmar", new{});
        Assert.Equal(HttpStatusCode.Unauthorized, a2.StatusCode);
        var a3=await anon.GetAsync($"/api/eventos/{eventoId}/premios/export?format=csv");
        Assert.Equal(HttpStatusCode.Unauthorized, a3.StatusCode);
        var a4=await anon.GetAsync($"/api/eventos/{eventoId}/ranking/export?format=csv");
        Assert.Equal(HttpStatusCode.Unauthorized, a4.StatusCode);
    }
}
