using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LiveContest.Core.Entities;
using LiveContest.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LiveContest.Tests;

public class PremioEntregaStateTests
{
    private static int GetInt(JsonElement el, string name)
    {
        if (el.TryGetProperty(name, out var a) && a.ValueKind==JsonValueKind.Number && a.TryGetInt32(out var va)) return va;
        var snake = ToSnake(name);
        if (el.TryGetProperty(snake, out var b) && b.ValueKind==JsonValueKind.Number && b.TryGetInt32(out var vb)) return vb;
        return 0;
    }
    private static string ToSnake(string name){ var sb=new System.Text.StringBuilder(); for(int i=0;i<name.Length;i++){char c=name[i]; if(char.IsUpper(c)){if(i>0) sb.Append('_'); sb.Append(char.ToLowerInvariant(c));} else sb.Append(c);} return sb.ToString(); }

    private static async Task<(int eventoId, int premioIdPrincipal, int premioIdConsuelo)> PrepararEventoConPremiosPendientesAsync(LiveContestFactory factory, HttpClient authClient, int orgId)
    {
        var slug=$"prem-{Guid.NewGuid():N}"[..6].ToLowerInvariant();
        var crearEv=await authClient.PostAsJsonAsync("/api/eventos", new{organizadorId=orgId, nombre=$"Concurso {slug}", slug, fechaHora=DateTime.UtcNow.AddMinutes(20), duracionSegundos=600, cantidadPreguntas=15, premio="Principal", premioConsuelo="Consuelo", consueloHabilitado=true, consueloMinRespuestas=0});
        var eventoId=(await TestData.ReadJson(crearEv)).GetProperty("id").GetInt32();
        for(int i=0;i<15;i++) await TestAuthHelper.CrearPreguntaAsync(authClient, enunciado: $"Prem Preg {i} {Guid.NewGuid():N}", opciones: new List<string>{"A","B","C","D"}, correctaIdx:0);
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
            var p1=new Participante{EventoId=eventoId, OrganizadorId=orgId, Nombre="P1", Email=$"p1-{Guid.NewGuid():N}"[..6]+"@test.local", CodigoAcceso=Guid.NewGuid().ToString("N"), CreatedAt=now, AceptoByC=true, BasesVersion="v1"};
            var p2=new Participante{EventoId=eventoId, OrganizadorId=orgId, Nombre="P2", Email=$"p2-{Guid.NewGuid():N}"[..6]+"@test.local", CodigoAcceso=Guid.NewGuid().ToString("N"), CreatedAt=now, AceptoByC=true, BasesVersion="v1"};
            var p3=new Participante{EventoId=eventoId, OrganizadorId=orgId, Nombre="P3", Email=$"p3-{Guid.NewGuid():N}"[..6]+"@test.local", CodigoAcceso=Guid.NewGuid().ToString("N"), CreatedAt=now, AceptoByC=true, BasesVersion="v1"};
            db.Participantes.AddRange(p1,p2,p3); await db.SaveChangesAsync();
            foreach(var ep in eps){
                db.Respuestas.Add(new Respuesta{ParticipanteId=p1.Id, PreguntaId=ep.PreguntaId, OpcionElegida=ep.SnapshotCorrectaIdx, Correcta=true, PuntosObtenidos=150, TiempoRestante=35, TimestampRespuesta=now});
                db.Respuestas.Add(new Respuesta{ParticipanteId=p2.Id, PreguntaId=ep.PreguntaId, OpcionElegida=ep.SnapshotCorrectaIdx, Correcta=true, PuntosObtenidos=120, TiempoRestante=20, TimestampRespuesta=now});
                db.Respuestas.Add(new Respuesta{ParticipanteId=p3.Id, PreguntaId=ep.PreguntaId, OpcionElegida=ep.SnapshotCorrectaIdx, Correcta=true, PuntosObtenidos=100, TiempoRestante=10, TimestampRespuesta=now});
            }
            await db.SaveChangesAsync();
            var ev=await db.Eventos.IgnoreQueryFilters().FirstAsync(e=>e.Id==eventoId);
            ev.Estado=EstadoEvento.Finalizado;
            await db.SaveChangesAsync();
        }
        var conf=await authClient.PostAsJsonAsync($"/api/eventos/{eventoId}/premios/ganador/confirmar", new{});
        if(conf.StatusCode!=HttpStatusCode.OK) throw new InvalidOperationException($"confirm {await conf.Content.ReadAsStringAsync()}");
        var premiosAntes=await authClient.GetAsync($"/api/eventos/{eventoId}/premios");
        var pjAntes=await TestData.ReadJson(premiosAntes);
        JsonElement premiosArr = pjAntes.TryGetProperty("premios", out var pa)?pa:pjAntes.GetProperty("Premios");
        int principalId=0;
        foreach(var pr in premiosArr.EnumerateArray()){
            string tipo=pr.TryGetProperty("tipo", out var t)?t.GetString()??"" : "";
            if(tipo=="principal") principalId=pr.TryGetProperty("id", out var id)?id.GetInt32():0;
        }
        // sortear consuelo
        var sort=await authClient.PostAsJsonAsync($"/api/eventos/{eventoId}/premios/consuelo/sortear", new{});
        if(sort.StatusCode!=HttpStatusCode.OK) throw new InvalidOperationException($"sort {await sort.Content.ReadAsStringAsync()}");
        var premAfter=await authClient.GetAsync($"/api/eventos/{eventoId}/premios");
        var pjAfter=await TestData.ReadJson(premAfter);
        JsonElement arr2 = pjAfter.TryGetProperty("premios", out var pa2)?pa2:pjAfter.GetProperty("Premios");
        int consueloId=0;
        foreach(var pr in arr2.EnumerateArray()){
            string tipo=pr.TryGetProperty("tipo", out var t)?t.GetString()??"" : "";
            if(tipo=="consuelo") consueloId=pr.TryGetProperty("id", out var id)?id.GetInt32():0;
        }
        return (eventoId, principalId, consueloId);
    }

    [Fact]
    public async Task Avance_pendiente_a_contactado_ok()
    {
        using var factory=new LiveContestFactory();
        var client=factory.CreateClient();
        var (authClient, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var (eventoId, principalId, _) = await PrepararEventoConPremiosPendientesAsync(factory, authClient, orgId);
        var patch=await authClient.PatchAsJsonAsync($"/api/eventos/{eventoId}/premios/{principalId}/estado", new{estado="contactado"});
        Assert.Equal(HttpStatusCode.OK, patch.StatusCode);
        var j=await TestData.ReadJson(patch);
        string estado=j.TryGetProperty("estado", out var es)?es.GetString()??"" : "";
        Assert.Equal("contactado", estado);

        var premiosResp=await authClient.GetAsync($"/api/eventos/{eventoId}/premios");
        var pj=await TestData.ReadJson(premiosResp);
        JsonElement arr = pj.TryGetProperty("premios", out var a)?a:pj.GetProperty("Premios");
        var premio = arr.EnumerateArray().First(p=>p.TryGetProperty("id", out var id) && id.GetInt32()==principalId);
        string est2=premio.TryGetProperty("estado", out var es2)?es2.GetString()??"" : "";
        Assert.Equal("contactado", est2);
        bool hasUpdated = premio.TryGetProperty("updated_at", out var ua) || premio.TryGetProperty("updatedAt", out ua);
        Assert.True(hasUpdated);
    }

    [Fact]
    public async Task Avance_pendiente_a_entregado_409_transicion_invalida()
    {
        using var factory=new LiveContestFactory();
        var client=factory.CreateClient();
        var (authClient, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var (eventoId, principalId, _) = await PrepararEventoConPremiosPendientesAsync(factory, authClient, orgId);
        var patch=await authClient.PatchAsJsonAsync($"/api/eventos/{eventoId}/premios/{principalId}/estado", new{estado="entregado"});
        Assert.Equal(HttpStatusCode.Conflict, patch.StatusCode);
        Assert.Contains("transicion_invalida", await patch.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Regresion_no_permitida_409()
    {
        using var factory=new LiveContestFactory();
        var client=factory.CreateClient();
        var (authClient, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var (eventoId, principalId, _) = await PrepararEventoConPremiosPendientesAsync(factory, authClient, orgId);
        // pendiente->contactado->reservado
        var r1=await authClient.PatchAsJsonAsync($"/api/eventos/{eventoId}/premios/{principalId}/estado", new{estado="contactado"});
        Assert.Equal(HttpStatusCode.OK, r1.StatusCode);
        var r2=await authClient.PatchAsJsonAsync($"/api/eventos/{eventoId}/premios/{principalId}/estado", new{estado="reservado"});
        Assert.Equal(HttpStatusCode.OK, r2.StatusCode);
        // intentar volver a pendiente
        var back=await authClient.PatchAsJsonAsync($"/api/eventos/{eventoId}/premios/{principalId}/estado", new{estado="pendiente"});
        Assert.Equal(HttpStatusCode.Conflict, back.StatusCode);
        Assert.Contains("transicion_invalida", await back.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
        // intentar volver a contactado
        var back2=await authClient.PatchAsJsonAsync($"/api/eventos/{eventoId}/premios/{principalId}/estado", new{estado="contactado"});
        Assert.Equal(HttpStatusCode.Conflict, back2.StatusCode);
    }

    [Fact]
    public async Task Listar_premios_aislado_por_tenant_404()
    {
        using var factory=new LiveContestFactory();
        var clientA=factory.CreateClient();
        var (authA, orgA, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientA, slug:$"orga-{Guid.NewGuid():N}"[..8].ToLowerInvariant());
        var (eventoId, principalId, _) = await PrepararEventoConPremiosPendientesAsync(factory, authA, orgA);

        var clientB=factory.CreateClient();
        var (authB, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientB, slug:$"orgb-{Guid.NewGuid():N}"[..8].ToLowerInvariant());
        var crossList=await authB.GetAsync($"/api/eventos/{eventoId}/premios");
        Assert.Equal(HttpStatusCode.NotFound, crossList.StatusCode);
        var crossPatch=await authB.PatchAsJsonAsync($"/api/eventos/{eventoId}/premios/{principalId}/estado", new{estado="contactado"});
        Assert.Equal(HttpStatusCode.NotFound, crossPatch.StatusCode);

        var anon=factory.CreateClient();
        var noJwt=await anon.GetAsync($"/api/eventos/{eventoId}/premios");
        Assert.Equal(HttpStatusCode.Unauthorized, noJwt.StatusCode);
    }

    [Fact]
    public async Task Archivado_bloquea_patch_409_evento_archivado()
    {
        using var factory=new LiveContestFactory();
        var client=factory.CreateClient();
        var (authClient, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var (eventoId, principalId, _) = await PrepararEventoConPremiosPendientesAsync(factory, authClient, orgId);
        // archivar requiere ganador confirmado y consuelo sorteado (tenemos ambos)
        var arch=await authClient.PatchAsJsonAsync($"/api/eventos/{eventoId}/estado", new{estado="archivado"});
        Assert.Equal(HttpStatusCode.OK, arch.StatusCode);

        var patch=await authClient.PatchAsJsonAsync($"/api/eventos/{eventoId}/premios/{principalId}/estado", new{estado="contactado"});
        Assert.Equal(HttpStatusCode.Conflict, patch.StatusCode);
        Assert.Contains("evento_archivado", await patch.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);

        // GET /premios still works but shows archivado? Let's verify it still returns 200
        var getPrem=await authClient.GetAsync($"/api/eventos/{eventoId}/premios");
        Assert.Equal(HttpStatusCode.OK, getPrem.StatusCode);
    }

    [Fact]
    public async Task Avance_completo_pendiente_a_entregado_secuencial()
    {
        using var factory=new LiveContestFactory();
        var client=factory.CreateClient();
        var (authClient, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var (eventoId, principalId, _) = await PrepararEventoConPremiosPendientesAsync(factory, authClient, orgId);
        var estados=new[]{"contactado","reservado","en_preparacion","entregado"};
        foreach(var est in estados){
            var r=await authClient.PatchAsJsonAsync($"/api/eventos/{eventoId}/premios/{principalId}/estado", new{estado=est});
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            var j=await TestData.ReadJson(r);
            string s=j.TryGetProperty("estado", out var es)?es.GetString()??"" : "";
            Assert.Equal(est, s);
        }
        // after entregado, further advance should 409 (no next state)
        var extra=await authClient.PatchAsJsonAsync($"/api/eventos/{eventoId}/premios/{principalId}/estado", new{estado="entregado"});
        Assert.Equal(HttpStatusCode.Conflict, extra.StatusCode);
    }
}
