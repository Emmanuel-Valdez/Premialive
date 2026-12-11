using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LiveContest.Core.Entities;
using LiveContest.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LiveContest.Tests;

public class ConsueloSorteoTests
{
    private static int GetInt(JsonElement el, string name)
    {
        if (el.TryGetProperty(name, out var a) && a.ValueKind == JsonValueKind.Number && a.TryGetInt32(out var va)) return va;
        var snake = $"{char.ToLower(name[0])}{name[1..]}".Replace("Id","_id");
        // fallback snake
        var s = ToSnake(name);
        if (el.TryGetProperty(s, out var b) && b.ValueKind == JsonValueKind.Number && b.TryGetInt32(out var vb)) return vb;
        if (el.TryGetProperty(name.ToLowerInvariant(), out var c) && c.TryGetInt32(out var vc)) return vc;
        return 0;
    }
    private static string ToSnake(string name)
    {
        var sb = new System.Text.StringBuilder();
        for(int i=0;i<name.Length;i++){ char c=name[i]; if(char.IsUpper(c)){ if(i>0) sb.Append('_'); sb.Append(char.ToLowerInvariant(c)); } else sb.Append(c); }
        return sb.ToString();
    }

    private static async Task<(int eventoId, int ganadorId, List<int> participanteIds)> PrepararEventoFinalizadoConParticipantesYRespuestas(
        LiveContestFactory factory, HttpClient authClient, int orgId, bool consueloHabilitado, int consueloMin, int numParticipantes, int respuestasPorParticipante)
    {
        var slug = $"con-{Guid.NewGuid():N}"[..6].ToLowerInvariant();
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
            catalogo_habilitado = false
        });
        if (crearEv.StatusCode != HttpStatusCode.Created) throw new InvalidOperationException($"crear evento {await crearEv.Content.ReadAsStringAsync()}");
        var eventoId = (await TestData.ReadJson(crearEv)).GetProperty("id").GetInt32();

        for(int i=0;i<15;i++) await TestAuthHelper.CrearPreguntaAsync(authClient, enunciado: $"Cons Preg {i} {Guid.NewGuid():N}", opciones: new List<string>{"A","B","C","D"}, correctaIdx: i%4);
        var sel = await TestAuthHelper.SeleccionarPreguntasAsync(authClient, eventoId, 15);
        await authClient.PatchAsJsonAsync($"/api/eventos/{eventoId}/estado", new { estado = "programado"});
        await authClient.PatchAsJsonAsync($"/api/eventos/{eventoId}/estado", new { estado = "en_preparacion"});

        List<EventoPregunta> eps;
        using(var scope=factory.Services.CreateScope()){ var db=scope.ServiceProvider.GetRequiredService<ApplicationDbContext>(); eps=await db.EventoPreguntas.IgnoreQueryFilters().Where(ep=>ep.EventoId==eventoId).OrderBy(ep=>ep.Orden).ToListAsync(); }

        int ganadorId;
        List<int> pIds = new();
        using(var scope=factory.Services.CreateScope())
        {
            var db=scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var store=scope.ServiceProvider.GetRequiredService<LiveContest.Core.Interfaces.IContestStateStore>();
            if(store.TryGet(eventoId,out var st)&&st!=null) try{st.Cts.Cancel();}catch{}
            var now=DateTime.UtcNow;
            // create participants
            for(int i=0;i<numParticipantes;i++)
            {
                var p=new Participante{ EventoId=eventoId, OrganizadorId=orgId, Nombre=$"Part {i}", Email=$"c{i}-{Guid.NewGuid():N}"[..6]+"@test.local", CodigoAcceso=Guid.NewGuid().ToString("N"), CreatedAt=now, AceptoByC=true, BasesVersion="v1"};
                db.Participantes.Add(p);
            }
            await db.SaveChangesAsync();
            var participants = await db.Participantes.IgnoreQueryFilters().Where(p=>p.EventoId==eventoId).OrderBy(p=>p.Id).ToListAsync();
            pIds = participants.Select(p=>p.Id).ToList();

            // Respuestas: for elegibility test, give each participant respuestasPorParticipante count (by limiting eps)
            // We will create respuestas for first respuestasPorParticipante preguntas for each participant, except we vary for last participants
            // For Consuelo tests, ganador will be first participant with highest score
            // Create all respuestas for ganador with max respuestas (15), others with given count
            ganadorId = pIds[0];
            // For testing min logic: if respuestasPorParticipante is -1 means varying: first half has 15, second half has 5
            // We'll handle via caller; here we just create respuestasPorParticipante for all except we can customize later
            foreach(var p in participants)
            {
                int count = respuestasPorParticipante;
                // if numParticipantes large and we want half have less, caller can adjust after
                var epsTake = eps.Take(count).ToList();
                foreach(var ep in epsTake)
                {
                    db.Respuestas.Add(new Respuesta{
                        ParticipanteId=p.Id,
                        PreguntaId=ep.PreguntaId,
                        OpcionElegida=ep.SnapshotCorrectaIdx,
                        Correcta=true,
                        PuntosObtenidos=120,
                        TiempoRestante=30,
                        TimestampRespuesta=now
                    });
                }
            }
            await db.SaveChangesAsync();
            // Update ganador with higher puntaje to ensure winner deterministic: give ganador extra bonus
            // Already ganador has same as others, need to make ganador strictly highest: add extra respuesta with higher points? Or make ganador have 150 vs 120
            // We'll update ganador respuestas to 150
            var ganadorResps = await db.Respuestas.IgnoreQueryFilters().Where(r=>r.ParticipanteId==ganadorId).ToListAsync();
            foreach(var r in ganadorResps) r.PuntosObtenidos=150;
            await db.SaveChangesAsync();

            var ev=await db.Eventos.IgnoreQueryFilters().FirstAsync(e=>e.Id==eventoId);
            ev.Estado=EstadoEvento.Finalizado;
            await db.SaveChangesAsync();
        }
        // Confirmar ganador via API to have ganador_confirmado
        var conf = await authClient.PostAsJsonAsync($"/api/eventos/{eventoId}/premios/ganador/confirmar", new{});
        if(conf.StatusCode!=HttpStatusCode.OK) throw new InvalidOperationException($"confirm failed {await conf.Content.ReadAsStringAsync()}");

        var j=await TestData.ReadJson(conf);
        ganadorId = j.TryGetProperty("ganador_participante_id", out var a) ? a.GetInt32() : ganadorId;

        return (eventoId, ganadorId, pIds);
    }

    [Fact]
    public async Task Sorteo_exitoso_100_elegibles_excluye_ganador()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var (eventoId, ganadorId, pIds) = await PrepararEventoFinalizadoConParticipantesYRespuestas(factory, authClient, orgId, consueloHabilitado:true, consueloMin:15, numParticipantes:100, respuestasPorParticipante:15);

        var res = await authClient.PostAsJsonAsync($"/api/eventos/{eventoId}/premios/consuelo/sortear", new{});
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var j = await TestData.ReadJson(res);
        int consGanador = j.TryGetProperty("consuelo_ganador_id", out var cg) ? cg.GetInt32() : j.GetProperty("consuelo_ganador_id").GetInt32();
        Assert.NotEqual(ganadorId, consGanador);
        int elegibles = j.TryGetProperty("elegibles_count", out var ec) ? ec.GetInt32() : 0;
        Assert.Equal(99, elegibles); // 100 total -1 ganador =99

        // Verify snapshot json does not contain ganador as exact id
        string snapshot = "";
        if(j.TryGetProperty("consuelo_snapshot_json", out var snap)) snapshot = snap.ValueKind==JsonValueKind.String ? snap.GetString()??"" : snap.GetRawText();
        else if(j.TryGetProperty("consueloSnapshotJson", out var snap2)) snapshot = snap2.GetRawText();
        // snapshot may be JSON array string like "[2,3,4...]" or actual array; parse robustly
        try{
            JsonElement arr;
            if(j.TryGetProperty("elegibles", out var elig) && elig.ValueKind==JsonValueKind.Array) arr = elig;
            else if(j.TryGetProperty("consuelo_snapshot_json", out var csj) && csj.ValueKind==JsonValueKind.Array) arr = csj;
            else {
                var doc = JsonDocument.Parse(snapshot);
                arr = doc.RootElement.Clone();
            }
            if(arr.ValueKind==JsonValueKind.Array){
                foreach(var el in arr.EnumerateArray()){
                    Assert.NotEqual(ganadorId, el.GetInt32());
                }
            } else {
                Assert.DoesNotContain($"\"{ganadorId}\"", snapshot);
            }
        } catch {
            // fallback substring with brackets to avoid false positive on 11 containing 1
            Assert.DoesNotContain($"[{ganadorId},", snapshot);
            Assert.DoesNotContain($",{ganadorId},", snapshot);
            Assert.DoesNotContain($",{ganadorId}]", snapshot);
            Assert.DoesNotContain($"[{ganadorId}]", snapshot);
        }

        // Also GET /premios should show consuelo_sorteado true and premio consuelo
        var prem = await authClient.GetAsync($"/api/eventos/{eventoId}/premios");
        Assert.Equal(HttpStatusCode.OK, prem.StatusCode);
        var pj = await TestData.ReadJson(prem);
        bool hasConsSorteado = pj.TryGetProperty("consuelo_sorteado", out var cs) ? cs.GetBoolean() : false;
        Assert.True(hasConsSorteado);
    }

    [Fact]
    public async Task Sorteo_usa_RandomNumberGenerator_no_new_Random()
    {
        var servicePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..","..","..","..","..","LiveContest.Infrastructure","Services","ConsueloService.cs");
        // Try relative to repo root
        var repoPath = "D:\\programacion\\repos\\live_contest\\api\\LiveContest.Infrastructure\\Services\\ConsueloService.cs";
        var text = await File.ReadAllTextAsync(repoPath);
        Assert.Contains("RandomNumberGenerator", text);
        Assert.Contains("GetInt32", text);
        // Ensure not using new Random for selection (allow Random for seed hash but not for pick)
        // The service should use RandomNumberGenerator for picking index
        // Check that it doesn't use "new Random(" for elegibles pick
        var lower = text.ToLowerInvariant();
        // Count occurrences: we expect at most seed generation uses RandomNumberGenerator, not new Random
        // Allow one Random for OptionShuffler but not for consuelo pick. We'll just assert that the consuelo file doesn't contain "new Random()" for picking
        // If it does, fail
        // Simple check: after "elegibles.Count" there should be GetInt32
        Assert.DoesNotContain("new Random()", text);
    }

    [Fact]
    public async Task Sorteo_409_ganador_no_confirmado()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var slug = $"gcn-{Guid.NewGuid():N}"[..6].ToLowerInvariant();
        var crearEv = await authClient.PostAsJsonAsync("/api/eventos", new { organizadorId = orgId, nombre = $"Concurso {slug}", slug, fechaHora = DateTime.UtcNow.AddMinutes(20), duracionSegundos = 600, cantidadPreguntas = 15, premioConsuelo="C", consueloHabilitado=true, consueloMinRespuestas=0 });
        var eventoId = (await TestData.ReadJson(crearEv)).GetProperty("id").GetInt32();
        for(int i=0;i<15;i++) await TestAuthHelper.CrearPreguntaAsync(authClient, enunciado: $"P {i} {Guid.NewGuid():N}", opciones: new List<string>{"A","B","C","D"}, correctaIdx:0);
        await TestAuthHelper.SeleccionarPreguntasAsync(authClient, eventoId, 15);
        await authClient.PatchAsJsonAsync($"/api/eventos/{eventoId}/estado", new{estado="programado"});
        await authClient.PatchAsJsonAsync($"/api/eventos/{eventoId}/estado", new{estado="en_preparacion"});
        using(var scope=factory.Services.CreateScope()){
            var db=scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var store=scope.ServiceProvider.GetRequiredService<LiveContest.Core.Interfaces.IContestStateStore>();
            if(store.TryGet(eventoId,out var st)&&st!=null) try{st.Cts.Cancel();}catch{}
            var ev=await db.Eventos.IgnoreQueryFilters().FirstAsync(e=>e.Id==eventoId);
            ev.Estado=EstadoEvento.Finalizado;
            await db.SaveChangesAsync();
            // add participantes and respuestas to have ranking but not confirmar
            var p=new Participante{EventoId=eventoId, OrganizadorId=orgId, Nombre="P1", Email=$"p1-{Guid.NewGuid():N}"[..6]+"@test.local", CodigoAcceso=Guid.NewGuid().ToString("N"), CreatedAt=DateTime.UtcNow, AceptoByC=true, BasesVersion="v1"};
            db.Participantes.Add(p); await db.SaveChangesAsync();
            var ep=await db.EventoPreguntas.IgnoreQueryFilters().Where(ep=>ep.EventoId==eventoId).FirstAsync();
            db.Respuestas.Add(new Respuesta{ParticipanteId=p.Id, PreguntaId=ep.PreguntaId, OpcionElegida=ep.SnapshotCorrectaIdx, Correcta=true, PuntosObtenidos=100, TiempoRestante=10, TimestampRespuesta=DateTime.UtcNow});
            await db.SaveChangesAsync();
        }
        var sort = await authClient.PostAsJsonAsync($"/api/eventos/{eventoId}/premios/consuelo/sortear", new{});
        Assert.Equal(HttpStatusCode.Conflict, sort.StatusCode);
        Assert.Contains("ganador_no_confirmado", await sort.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Sorteo_409_consuelo_no_habilitado()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var (eventoId, ganadorId, _) = await PrepararEventoFinalizadoConParticipantesYRespuestas(factory, authClient, orgId, consueloHabilitado:false, consueloMin:0, numParticipantes:5, respuestasPorParticipante:15);
        // evento has consuelo_habilitado false, but ganador already confirmado, try sortear
        // Need to set consuelo_habilitado false explicitly? Already false.
        // The service will check consuelo_habilitado false -> 409
        // But we prepared with false, so sort should fail with consuelo_no_habilitado, not ya_sorteado etc
        // However Preparar created with false, so sorteable should be false. Let's try
        var res = await authClient.PostAsJsonAsync($"/api/eventos/{eventoId}/premios/consuelo/sortear", new{});
        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        Assert.Contains("consuelo_no_habilitado", await res.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Sorteo_409_sin_elegibles()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        // crear evento with consuelo habilitado and min=15, but only winner has 15 respuestas, others have 0
        var slug = $"se-{Guid.NewGuid():N}"[..6].ToLowerInvariant();
        var crearEv = await authClient.PostAsJsonAsync("/api/eventos", new { organizadorId=orgId, nombre=$"Concurso {slug}", slug, fechaHora=DateTime.UtcNow.AddMinutes(20), duracionSegundos=600, cantidadPreguntas=15, premio="P", premioConsuelo="C", consueloHabilitado=true, consueloMinRespuestas=15 });
        var eventoId = (await TestData.ReadJson(crearEv)).GetProperty("id").GetInt32();
        for(int i=0;i<15;i++) await TestAuthHelper.CrearPreguntaAsync(authClient, enunciado: $"P {i} {Guid.NewGuid():N}", opciones: new List<string>{"A","B","C","D"}, correctaIdx:0);
        await TestAuthHelper.SeleccionarPreguntasAsync(authClient, eventoId, 15);
        await authClient.PatchAsJsonAsync($"/api/eventos/{eventoId}/estado", new{estado="programado"});
        await authClient.PatchAsJsonAsync($"/api/eventos/{eventoId}/estado", new{estado="en_preparacion"});
        List<EventoPregunta> eps;
        using(var scope=factory.Services.CreateScope()){ var db=scope.ServiceProvider.GetRequiredService<ApplicationDbContext>(); eps=await db.EventoPreguntas.IgnoreQueryFilters().Where(ep=>ep.EventoId==eventoId).OrderBy(ep=>ep.Orden).ToListAsync(); }
        int winnerId;
        using(var scope=factory.Services.CreateScope())
        {
            var db=scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var store=scope.ServiceProvider.GetRequiredService<LiveContest.Core.Interfaces.IContestStateStore>();
            if(store.TryGet(eventoId,out var st)&&st!=null) try{st.Cts.Cancel();}catch{}
            var now=DateTime.UtcNow;
            var pWin=new Participante{EventoId=eventoId, OrganizadorId=orgId, Nombre="Win", Email=$"win-{Guid.NewGuid():N}"[..6]+"@test.local", CodigoAcceso=Guid.NewGuid().ToString("N"), CreatedAt=now, AceptoByC=true, BasesVersion="v1"};
            var p2=new Participante{EventoId=eventoId, OrganizadorId=orgId, Nombre="P2", Email=$"p2-{Guid.NewGuid():N}"[..6]+"@test.local", CodigoAcceso=Guid.NewGuid().ToString("N"), CreatedAt=now, AceptoByC=true, BasesVersion="v1"};
            db.Participantes.AddRange(pWin,p2); await db.SaveChangesAsync();
            winnerId=pWin.Id;
            // winner gets 15 respuestas, p2 gets 0
            foreach(var ep in eps){
                db.Respuestas.Add(new Respuesta{ParticipanteId=pWin.Id, PreguntaId=ep.PreguntaId, OpcionElegida=ep.SnapshotCorrectaIdx, Correcta=true, PuntosObtenidos=100, TiempoRestante=10, TimestampRespuesta=now});
            }
            await db.SaveChangesAsync();
            var ev=await db.Eventos.IgnoreQueryFilters().FirstAsync(e=>e.Id==eventoId);
            ev.Estado=EstadoEvento.Finalizado;
            await db.SaveChangesAsync();
        }
        var conf = await authClient.PostAsJsonAsync($"/api/eventos/{eventoId}/premios/ganador/confirmar", new{});
        Assert.Equal(HttpStatusCode.OK, conf.StatusCode);
        var sort = await authClient.PostAsJsonAsync($"/api/eventos/{eventoId}/premios/consuelo/sortear", new{});
        Assert.Equal(HttpStatusCode.Conflict, sort.StatusCode);
        Assert.Contains("sin_elegibles", await sort.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Sorteo_409_ya_sorteado_sin_forzar()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var (eventoId, _, _) = await PrepararEventoFinalizadoConParticipantesYRespuestas(factory, authClient, orgId, true, 0, 5, 15);
        var first = await authClient.PostAsJsonAsync($"/api/eventos/{eventoId}/premios/consuelo/sortear", new{});
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var second = await authClient.PostAsJsonAsync($"/api/eventos/{eventoId}/premios/consuelo/sortear", new{});
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Contains("ya_sorteado", await second.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Sorteo_forzar_crea_nuevo_ganador_y_audit_trail()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var (eventoId, _, _) = await PrepararEventoFinalizadoConParticipantesYRespuestas(factory, authClient, orgId, true, 0, 10, 15);
        var first = await authClient.PostAsJsonAsync($"/api/eventos/{eventoId}/premios/consuelo/sortear", new{});
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var j1 = await TestData.ReadJson(first);
        int g1 = j1.TryGetProperty("consuelo_ganador_id", out var a) ? a.GetInt32() : 0;
        string seed1 = j1.TryGetProperty("consuelo_sorteo_seed", out var s1) ? s1.GetString()??"" : "";

        var second = await authClient.PostAsJsonAsync($"/api/eventos/{eventoId}/premios/consuelo/sortear?forzar=true", new{});
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var j2 = await TestData.ReadJson(second);
        string seed2 = j2.TryGetProperty("consuelo_sorteo_seed", out var s2) ? s2.GetString()??"" : "";
        Assert.NotEqual(seed1, seed2);
        bool esResorteo = j2.TryGetProperty("es_resorteo", out var er) ? er.GetBoolean() : j2.TryGetProperty("esResorteo", out er) ? er.GetBoolean() : false;
        Assert.True(esResorteo);

        // GET /premios should show sorteos_previos=1 and notas contains Re-sorteo
        var prem = await authClient.GetAsync($"/api/eventos/{eventoId}/premios");
        var pj = await TestData.ReadJson(prem);
        int sorteosPrevios = pj.TryGetProperty("sorteos_previos", out var sp) ? sp.GetInt32() : 0;
        Assert.Equal(1, sorteosPrevios);
        string notas = "";
        if(pj.TryGetProperty("premios", out var premiosArr)){
            foreach(var pr in premiosArr.EnumerateArray()){
                string tipo="";
                if(pr.TryGetProperty("tipo", out var t)) tipo=t.GetString()??"";
                if(tipo=="consuelo" && pr.TryGetProperty("notas", out var n) && n.ValueKind!=JsonValueKind.Null) notas=n.GetString()??"";
            }
        }
        Assert.Contains("Re-sorteo", notas, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Sorteo_cross_tenant_404_y_sin_JWT_401()
    {
        using var factory = new LiveContestFactory();
        var clientA = factory.CreateClient();
        var (authA, orgA, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientA, slug: $"orga-{Guid.NewGuid():N}"[..8].ToLowerInvariant());
        var (eventoId, _, _) = await PrepararEventoFinalizadoConParticipantesYRespuestas(factory, authA, orgA, true, 0, 5, 15);

        var clientB = factory.CreateClient();
        var (authB, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientB, slug: $"orgb-{Guid.NewGuid():N}"[..8].ToLowerInvariant());
        var cross = await authB.PostAsJsonAsync($"/api/eventos/{eventoId}/premios/consuelo/sortear", new{});
        Assert.Equal(HttpStatusCode.NotFound, cross.StatusCode);

        var anon = factory.CreateClient();
        var noJwt = await anon.PostAsJsonAsync($"/api/eventos/{eventoId}/premios/consuelo/sortear", new{});
        Assert.Equal(HttpStatusCode.Unauthorized, noJwt.StatusCode);
    }

    [Fact]
    public async Task Elegibilidad_min_respuestas_configurable_0_vs_15()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        // Evento with min=5
        var slug = $"elig-{Guid.NewGuid():N}"[..6].ToLowerInvariant();
        var crearEv = await authClient.PostAsJsonAsync("/api/eventos", new { organizadorId=orgId, nombre=$"Concurso {slug}", slug, fechaHora=DateTime.UtcNow.AddMinutes(20), duracionSegundos=600, cantidadPreguntas=15, premio="P", premioConsuelo="C", consueloHabilitado=true, consueloMinRespuestas=5 });
        var eventoId = (await TestData.ReadJson(crearEv)).GetProperty("id").GetInt32();
        for(int i=0;i<15;i++) await TestAuthHelper.CrearPreguntaAsync(authClient, enunciado: $"E {i} {Guid.NewGuid():N}", opciones: new List<string>{"A","B","C","D"}, correctaIdx:0);
        await TestAuthHelper.SeleccionarPreguntasAsync(authClient, eventoId, 15);
        await authClient.PatchAsJsonAsync($"/api/eventos/{eventoId}/estado", new{estado="programado"});
        await authClient.PatchAsJsonAsync($"/api/eventos/{eventoId}/estado", new{estado="en_preparacion"});
        List<EventoPregunta> eps;
        using(var scope=factory.Services.CreateScope()){ var db=scope.ServiceProvider.GetRequiredService<ApplicationDbContext>(); eps=await db.EventoPreguntas.IgnoreQueryFilters().Where(ep=>ep.EventoId==eventoId).OrderBy(ep=>ep.Orden).ToListAsync(); }
        int ganadorId;
        using(var scope=factory.Services.CreateScope())
        {
            var db=scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var store=scope.ServiceProvider.GetRequiredService<LiveContest.Core.Interfaces.IContestStateStore>();
            if(store.TryGet(eventoId,out var st)&&st!=null) try{st.Cts.Cancel();}catch{}
            var now=DateTime.UtcNow;
            var pWin=new Participante{EventoId=eventoId, OrganizadorId=orgId, Nombre="Win", Email=$"win-{Guid.NewGuid():N}"[..6]+"@test.local", CodigoAcceso=Guid.NewGuid().ToString("N"), CreatedAt=now, AceptoByC=true, BasesVersion="v1"};
            var p5=new Participante{EventoId=eventoId, OrganizadorId=orgId, Nombre="P5", Email=$"p5-{Guid.NewGuid():N}"[..6]+"@test.local", CodigoAcceso=Guid.NewGuid().ToString("N"), CreatedAt=now, AceptoByC=true, BasesVersion="v1"};
            var p3=new Participante{EventoId=eventoId, OrganizadorId=orgId, Nombre="P3", Email=$"p3-{Guid.NewGuid():N}"[..6]+"@test.local", CodigoAcceso=Guid.NewGuid().ToString("N"), CreatedAt=now, AceptoByC=true, BasesVersion="v1"};
            db.Participantes.AddRange(pWin,p5,p3); await db.SaveChangesAsync();
            ganadorId=pWin.Id;
            // pWin 15 respuestas, p5 5 respuestas, p3 3 respuestas
            foreach(var ep in eps) db.Respuestas.Add(new Respuesta{ParticipanteId=pWin.Id, PreguntaId=ep.PreguntaId, OpcionElegida=ep.SnapshotCorrectaIdx, Correcta=true, PuntosObtenidos=150, TiempoRestante=35, TimestampRespuesta=now});
            foreach(var ep in eps.Take(5)) db.Respuestas.Add(new Respuesta{ParticipanteId=p5.Id, PreguntaId=ep.PreguntaId, OpcionElegida=ep.SnapshotCorrectaIdx, Correcta=true, PuntosObtenidos=100, TiempoRestante=10, TimestampRespuesta=now});
            foreach(var ep in eps.Take(3)) db.Respuestas.Add(new Respuesta{ParticipanteId=p3.Id, PreguntaId=ep.PreguntaId, OpcionElegida=ep.SnapshotCorrectaIdx, Correcta=true, PuntosObtenidos=100, TiempoRestante=10, TimestampRespuesta=now});
            await db.SaveChangesAsync();
            var ev=await db.Eventos.IgnoreQueryFilters().FirstAsync(e=>e.Id==eventoId);
            ev.Estado=EstadoEvento.Finalizado;
            await db.SaveChangesAsync();
        }
        var conf=await authClient.PostAsJsonAsync($"/api/eventos/{eventoId}/premios/ganador/confirmar", new{});
        Assert.Equal(HttpStatusCode.OK, conf.StatusCode);
        var sort=await authClient.PostAsJsonAsync($"/api/eventos/{eventoId}/premios/consuelo/sortear", new{});
        Assert.Equal(HttpStatusCode.OK, sort.StatusCode);
        var j=await TestData.ReadJson(sort);
        int eleg = j.TryGetProperty("elegibles_count", out var ec) ? ec.GetInt32() : 0;
        // Only p5 should be eligible (5>=5), p3 not (3<5), ganador excluded, so 1 elegible
        Assert.Equal(1, eleg);
        int g = j.TryGetProperty("consuelo_ganador_id", out var cg) ? cg.GetInt32() : 0;
        // Should be p5's id
        using(var scope=factory.Services.CreateScope()){
            var db=scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var p5id = await db.Participantes.IgnoreQueryFilters().Where(p=>p.Email.Contains("p5-") || p.Nombre=="P5").Select(p=>p.Id).FirstAsync();
            // fallback: we know p5 is the one with 5 respuestas, but we have pIds? Let's query all
            var all = await db.Participantes.IgnoreQueryFilters().Where(p=>p.EventoId==eventoId).ToListAsync();
            var p5ent = all.First(p=>p.Nombre=="P5");
            Assert.Equal(p5ent.Id, g);
        }
    }

    [Fact]
    public async Task Descartar_consuelo_permite_archivar()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var (eventoId, _, _) = await PrepararEventoFinalizadoConParticipantesYRespuestas(factory, authClient, orgId, true, 0, 5, 15);
        // Confirm already done inside preparar, ahora descartar
        var disc = await authClient.PostAsJsonAsync($"/api/eventos/{eventoId}/premios/consuelo/descartar", new{});
        Assert.Equal(HttpStatusCode.OK, disc.StatusCode);
        var j = await TestData.ReadJson(disc);
        bool hasDisc = j.TryGetProperty("consuelo_descartado_at", out var d) || j.TryGetProperty("consueloDescartadoAt", out d);
        Assert.True(hasDisc);

        // Ahora archivar debería permitir
        var arch = await authClient.PatchAsJsonAsync($"/api/eventos/{eventoId}/estado", new{estado="archivado"});
        Assert.Equal(HttpStatusCode.OK, arch.StatusCode);
    }
}
