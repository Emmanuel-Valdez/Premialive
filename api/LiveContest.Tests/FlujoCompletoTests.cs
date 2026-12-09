using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace LiveContest.Tests;

public class FlujoCompletoTests
{
    [Fact]
    public async Task Flujo_registro_login_crear_evento_y_listar_filtrado_JWT()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();

        var slug = $"tienda-{Guid.NewGuid():N}"[..8];
        var email = $"{slug}@test.local";
        var (authClient, organizadorId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client, slug, email, "Password1");

        var me = await authClient.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);

        var crear = await authClient.PostAsJsonAsync(
            "/api/eventos", TestData.Evento(organizadorId, "concurso-verano"));
        Assert.True(crear.StatusCode == HttpStatusCode.Created, await crear.Content.ReadAsStringAsync());
        var creado = await TestData.ReadJson(crear);
        Assert.Equal(organizadorId, creado.GetProperty("organizadorId").GetInt32());

        var listar = await authClient.GetAsync(
            $"/api/eventos?buscar=verano");
        Assert.Equal(HttpStatusCode.OK, listar.StatusCode);
        var lista = await TestData.ReadJson(listar);
        Assert.Equal(1, lista.GetProperty("total").GetInt32());
        Assert.Equal(
            "concurso-verano",
            lista.GetProperty("items")[0].GetProperty("slug").GetString());

        var listarTodo = await TestData.ReadJson(await authClient.GetAsync("/api/eventos"));
        Assert.Equal(1, listarTodo.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Organizador_crea_evento_y_lo_lista_con_JWT()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, organizadorId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);

        var crear = await authClient.PostAsJsonAsync(
            "/api/eventos", TestData.Evento(organizadorId, "concurso-verano"));
        Assert.Equal(HttpStatusCode.Created, crear.StatusCode);
        var creado = await TestData.ReadJson(crear);
        Assert.Equal(organizadorId, creado.GetProperty("organizadorId").GetInt32());

        var listar = await authClient.GetAsync(
            $"/api/eventos?buscar=verano");
        Assert.Equal(HttpStatusCode.OK, listar.StatusCode);
        var lista = await TestData.ReadJson(listar);
        Assert.Equal(1, lista.GetProperty("total").GetInt32());
        Assert.Equal(
            "concurso-verano",
            lista.GetProperty("items")[0].GetProperty("slug").GetString());
    }

    [Fact]
    public async Task Flujo_completo_participante_registro_me_actualizacion_y_listado_organizador()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, organizadorId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);

        var slug = $"flujo-{Guid.NewGuid():N}"[..10];
        var crear = await authClient.PostAsJsonAsync("/api/eventos", TestData.Evento(organizadorId, slug));
        Assert.True(crear.StatusCode == HttpStatusCode.Created, $"crear flujo failed {crear.StatusCode} body {await crear.Content.ReadAsStringAsync()}");
        var eventoId = (await TestData.ReadJson(crear)).GetProperty("id").GetInt32();

        var anon = factory.CreateClient();
        var registro = await anon.PostAsJsonAsync($"/api/eventos/{eventoId}/participantes/registro", new
        {
            nombre = "Flujo Participante",
            email = "flujo@test.local",
            telefono = "+54911000000",
            basesAceptadas = true,
            basesVersion = "v1",
            consentimientoComercial = false
        });
        Assert.Equal(HttpStatusCode.Created, registro.StatusCode);
        var registroJson = await TestData.ReadJson(registro);
        string codigo = "";
        if (registroJson.TryGetProperty("codigoAcceso", out var ca)) codigo = ca.GetString() ?? "";
        else if (registroJson.TryGetProperty("codigo_acceso", out var ca2)) codigo = ca2.GetString() ?? "";
        Assert.False(string.IsNullOrWhiteSpace(codigo));

        var partClient = TestAuthHelper.CrearClienteParticipante(factory, codigo);
        var me = await partClient.GetAsync("/api/participantes/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        var meJson = await TestData.ReadJson(me);
        var emailMe = meJson.TryGetProperty("email", out var e) ? e.GetString() : meJson.GetProperty("Email").GetString();
        Assert.Equal("flujo@test.local", emailMe);

        var put = await partClient.PutAsJsonAsync("/api/participantes/me", new
        {
            nombre = "Flujo Actualizado",
            telefono = "+54911000001",
            consentimientoComercial = true,
            consentimientoVersion = "v2"
        });
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        var putJson = await TestData.ReadJson(put);
        var nombrePut = putJson.TryGetProperty("nombre", out var n) ? n.GetString() : putJson.GetProperty("Nombre").GetString();
        Assert.Equal("Flujo Actualizado", nombrePut);

        var me2 = await partClient.GetAsync("/api/participantes/me");
        var me2Json = await TestData.ReadJson(me2);
        var nombre2 = me2Json.TryGetProperty("nombre", out var n2) ? n2.GetString() : me2Json.GetProperty("Nombre").GetString();
        Assert.Equal("Flujo Actualizado", nombre2);

        var lista = await TestData.ReadJson(await authClient.GetAsync($"/api/eventos/{eventoId}/participantes"));
        Assert.Equal(1, lista.GetProperty("total").GetInt32());
        var rawLista = lista.GetRawText().ToLowerInvariant();
        Assert.DoesNotContain("codigoacceso", rawLista);
        var buscar = await TestData.ReadJson(await authClient.GetAsync($"/api/eventos/{eventoId}/participantes?buscar=flujo"));
        Assert.Equal(1, buscar.GetProperty("total").GetInt32());
        var filtro = await TestData.ReadJson(await authClient.GetAsync($"/api/eventos/{eventoId}/participantes?consentimiento_comercial=true"));
        Assert.Equal(1, filtro.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Flujo_completo_banco_seleccion_congelacion_y_tenant()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, organizadorId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);

        var slug = $"flujo-preg-{Guid.NewGuid():N}"[..8];
        var crear = await authClient.PostAsJsonAsync("/api/eventos", TestData.EventoCercano(organizadorId, slug, 20));
        Assert.True(crear.StatusCode == HttpStatusCode.Created, await crear.Content.ReadAsStringAsync());
        var eventoId = (await TestData.ReadJson(crear)).GetProperty("id").GetInt32();

        for (int i = 0; i < 20; i++)
        {
            await TestAuthHelper.CrearPreguntaAsync(authClient,
                enunciado: $"Pregunta flujo {i} {Guid.NewGuid():N}",
                opciones: new List<string> { "A", "B", "C", "D" },
                correctaIdx: i % 4,
                categoria: i % 2 == 0 ? "Geografia" : "Historia",
                dificultad: i % 3 == 0 ? "facil" : i % 3 == 1 ? "medio" : "dificil");
        }

        var seleccion = await TestAuthHelper.SeleccionarPreguntasAsync(authClient, eventoId, 15);
        Assert.Equal(15, seleccion.EnumerateArray().Count());
        Assert.Equal(15, seleccion.EnumerateArray().Select(e => e.GetProperty("preguntaId").GetInt32()).Distinct().Count());

        var porEvento = await TestAuthHelper.ListarPreguntasPorEventoAsync(authClient, eventoId);
        Assert.Equal(15, porEvento.GetArrayLength());
        var ordenes = porEvento.EnumerateArray().Select(e => e.GetProperty("orden").GetInt32()).OrderBy(o => o).ToList();
        Assert.Equal(Enumerable.Range(0, 15), ordenes);

        var banco = await TestAuthHelper.ListarPreguntasAsync(authClient);
        Assert.Equal(20, banco.GetProperty("total").GetInt32());

        var prog = await authClient.PatchAsJsonAsync($"/api/eventos/{eventoId}/estado", new { estado = "programado" });
        Assert.Equal(HttpStatusCode.OK, prog.StatusCode);
        var prep = await authClient.PatchAsJsonAsync($"/api/eventos/{eventoId}/estado", new { estado = "en_preparacion" });
        Assert.Equal(HttpStatusCode.OK, prep.StatusCode);

        var eventoGet = await TestData.ReadJson(await authClient.GetAsync($"/api/eventos/{eventoId}"));
        bool congeladas = false;
        if (eventoGet.TryGetProperty("preguntasCongeladas", out var pc)) congeladas = pc.GetBoolean();
        else if (eventoGet.TryGetProperty("preguntas_congeladas", out var pc2)) congeladas = pc2.GetBoolean();
        else if (eventoGet.TryGetProperty("PreguntasCongeladas", out var pc3)) congeladas = pc3.GetBoolean();
        Assert.True(congeladas);

        var reSel = await TestAuthHelper.SeleccionarPreguntasConRespuestaAsync(authClient, eventoId, 15);
        Assert.Equal(HttpStatusCode.Conflict, reSel.StatusCode);
        Assert.Contains("preguntas_congeladas", await reSel.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);

        var clientB = factory.CreateClient();
        var regB = await TestAuthHelper.RegistrarYLoginAsync(clientB, slug: $"otro-{Guid.NewGuid():N}"[..8]);
        var getCross = await regB.Client.GetAsync($"/api/eventos/{eventoId}/preguntas");
        Assert.Equal(HttpStatusCode.NotFound, getCross.StatusCode);

        var listaFinal = await TestAuthHelper.ListarPreguntasPorEventoAsync(authClient, eventoId);
        Assert.Equal(15, listaFinal.GetArrayLength());
    }

    [Fact]
    public async Task Flujo_completo_catalogo_favoritos_metricas_y_bloqueo()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var reg = await TestAuthHelper.RegistrarYLoginAsync(client);
        var auth = reg.Client;
        var orgId = reg.OrganizadorId;
        var slug = $"cat-{Guid.NewGuid():N}"[..8];
        var crearEv = await auth.PostAsJsonAsync("/api/eventos", TestData.EventoConCatalogo(orgId, slug, true, 20));
        Assert.Equal(HttpStatusCode.Created, crearEv.StatusCode);
        var eventoId = (await TestData.ReadJson(crearEv)).GetProperty("id").GetInt32();
        var evJson = await TestData.ReadJson(crearEv);
        bool catHab = evJson.TryGetProperty("catalogoHabilitado", out var chA) ? chA.GetBoolean() : evJson.TryGetProperty("catalogo_habilitado", out var chB) ? chB.GetBoolean() : false;
        Assert.True(catHab);

        var ids = new List<int>();
        for (int i = 0; i < 5; i++)
        {
            var el = await TestAuthHelper.CrearElementoAsync(auth, nombre: $"Elem {i} {Guid.NewGuid():N}", categoria: i % 2 == 0 ? "remeras" : "otros", posicion: i, estado: "activo");
            ids.Add(el.GetProperty("id").GetInt32());
        }
        var listaInicial = await TestAuthHelper.ListarElementosAsync(auth);
        Assert.Equal(5, listaInicial.GetProperty("total").GetInt32());

        var csv = "nombre,descripcion,precio,moneda,enlace_externo,categoria,posicion,estado,imagenes\n" +
            $"Import1-{Guid.NewGuid():N},Desc,100,ARS,https://tienda.com/a,remeras,10,activo,https://cdn.com/a.webp\n" +
            $"Import2-{Guid.NewGuid():N},Desc2,200,USD,https://tienda.com/b,remeras,11,activo,https://cdn.com/b.webp|https://cdn.com/c.webp";
        var importResp = await TestAuthHelper.ImportarElementosConRespuestaAsync(auth, csv, "text/csv");
        Assert.Equal(HttpStatusCode.OK, importResp.StatusCode);
        var impJson = await TestData.ReadJson(importResp);
        Assert.Equal(2, impJson.GetProperty("total").GetInt32());
        Assert.Equal(2, impJson.GetProperty("creados").GetInt32());
        var listaTrasImport = await TestAuthHelper.ListarElementosAsync(auth);
        Assert.Equal(7, listaTrasImport.GetProperty("total").GetInt32());
        var todosIds = listaTrasImport.GetProperty("items").EnumerateArray().Select(e => e.GetProperty("id").GetInt32()).ToList();
        ids = todosIds.Take(5).ToList();

        var anon = factory.CreateClient();
        var r1 = await TestAuthHelper.RegistrarParticipanteAsync(anon, eventoId, email: $"p1-{Guid.NewGuid():N}"[..6]+"@test.local");
        var part1 = TestAuthHelper.CrearClienteParticipante(factory, r1.CodigoAcceso);
        var r2 = await TestAuthHelper.RegistrarParticipanteAsync(anon, eventoId, email: $"p2-{Guid.NewGuid():N}"[..6]+"@test.local");
        var part2 = TestAuthHelper.CrearClienteParticipante(factory, r2.CodigoAcceso);

        var sel1Ids = ids.Take(3).ToList();
        var sel1Resp = await TestAuthHelper.SeleccionarFavoritosConRespuestaAsync(part1, sel1Ids);
        Assert.Equal(HttpStatusCode.Created, sel1Resp.StatusCode);
        var sel2Ids = new List<int> { ids[2], ids[3], ids[4] };
        var sel2Resp = await TestAuthHelper.SeleccionarFavoritosConRespuestaAsync(part2, sel2Ids);
        Assert.Equal(HttpStatusCode.Created, sel2Resp.StatusCode);

        var fav1 = await TestAuthHelper.ListarFavoritosAsync(part1);
        Assert.Equal(3, fav1.GetArrayLength());
        for (int i = 0; i < 3; i++)
        {
            var f = fav1[i];
            var pos = f.TryGetProperty("posicion", out var pp) ? pp.GetInt32() : f.GetProperty("Posicion").GetInt32();
            Assert.Equal(i + 1, pos);
            var snap = f.TryGetProperty("elementoSnapshot", out var s) ? s : f.TryGetProperty("elemento_snapshot", out var s2) ? s2 : f.GetProperty("ElementoSnapshot");
            Assert.Equal(JsonValueKind.Object, snap.ValueKind);
            Assert.True(snap.TryGetProperty("nombre", out _) || snap.TryGetProperty("Nombre", out _));
        }
        var fav2 = await TestAuthHelper.ListarFavoritosAsync(part2);
        Assert.Equal(3, fav2.GetArrayLength());

        var imp1 = await TestAuthHelper.RegistrarImpresionConRespuestaAsync(part1, sel1Ids[0]);
        Assert.Equal(HttpStatusCode.NoContent, imp1.StatusCode);
        var click1 = await TestAuthHelper.RegistrarClickConRespuestaAsync(part1, sel1Ids[0]);
        Assert.Equal(HttpStatusCode.NoContent, click1.StatusCode);
        var imp1b = await TestAuthHelper.RegistrarImpresionConRespuestaAsync(part1, sel1Ids[0]);
        Assert.Equal(HttpStatusCode.NoContent, imp1b.StatusCode);
        var imp2 = await TestAuthHelper.RegistrarImpresionConRespuestaAsync(part2, sel2Ids[0]);
        Assert.Equal(HttpStatusCode.NoContent, imp2.StatusCode);

        var metricas = await TestAuthHelper.ObtenerMetricasAsync(auth, eventoId);
        int GetIntLocal(JsonElement el, string name)
        {
            if (el.TryGetProperty(name, out var a) && a.TryGetInt32(out var va)) return va;
            var snake = System.Text.RegularExpressions.Regex.Replace(name, @"([A-Z])", "_$1").ToLower().TrimStart('_');
            if (el.TryGetProperty(snake, out var b) && b.TryGetInt32(out var vb)) return vb;
            var pascal = char.ToUpper(name[0]) + name[1..];
            if (el.TryGetProperty(pascal, out var c) && c.TryGetInt32(out var vc)) return vc;
            return 0;
        }
        Assert.Equal(2, GetIntLocal(metricas, "totalParticipantes"));
        Assert.Equal(2, GetIntLocal(metricas, "participantesConFavoritos"));
        var ranking = metricas.TryGetProperty("ranking", out var r) ? r : metricas.GetProperty("Ranking");
        Assert.True(ranking.GetArrayLength() >= 3);
        int prevPop = int.MaxValue;
        foreach (var elem in ranking.EnumerateArray())
        {
            var v1 = elem.TryGetProperty("votos_1ra", out var vv1) ? vv1.GetInt32() : elem.TryGetProperty("votos1ra", out var vv1b) ? vv1b.GetInt32() : elem.TryGetProperty("Votos1ra", out var vv1c) ? vv1c.GetInt32() : 0;
            var v2 = elem.TryGetProperty("votos_2da", out var vv2) ? vv2.GetInt32() : elem.TryGetProperty("votos2da", out var vv2b) ? vv2b.GetInt32() : elem.TryGetProperty("Votos2da", out var vv2c) ? vv2c.GetInt32() : 0;
            var v3 = elem.TryGetProperty("votos_3ra", out var vv3) ? vv3.GetInt32() : elem.TryGetProperty("votos3ra", out var vv3b) ? vv3b.GetInt32() : elem.TryGetProperty("Votos3ra", out var vv3c) ? vv3c.GetInt32() : 0;
            var pop = elem.TryGetProperty("popularidad", out var pp) ? pp.GetInt32() : elem.TryGetProperty("Popularidad", out var pp2) ? pp2.GetInt32() : 0;
            Assert.Equal(v1 * 3 + v2 * 2 + v3 * 1, pop);
            Assert.True(pop <= prevPop);
            prevPop = pop;
        }
        var firstRank = ranking.EnumerateArray().FirstOrDefault(e => {
            var eid = e.TryGetProperty("elementoId", out var ee) ? ee.GetInt32() : e.TryGetProperty("elemento_id", out var ee2) ? ee2.GetInt32() : e.TryGetProperty("ElementoId", out var ee3) ? ee3.GetInt32() : -1;
            return eid == sel1Ids[0];
        });
        if (firstRank.ValueKind != JsonValueKind.Undefined)
        {
            var imp = firstRank.TryGetProperty("impresiones", out var im) ? im.GetInt32() : firstRank.TryGetProperty("Impresiones", out var im2) ? im2.GetInt32() : 0;
            Assert.True(imp >= 1);
        }

        var prog = await auth.PatchAsJsonAsync($"/api/eventos/{eventoId}/estado", new { estado = "programado" });
        Assert.Equal(HttpStatusCode.OK, prog.StatusCode);
        var prep = await auth.PatchAsJsonAsync($"/api/eventos/{eventoId}/estado", new { estado = "en_preparacion" });
        Assert.Equal(HttpStatusCode.OK, prep.StatusCode);

        var blocked = await TestAuthHelper.SeleccionarFavoritosConRespuestaAsync(part1, sel1Ids);
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Contains("favoritos_bloqueados", await blocked.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);

        var evGet = await TestData.ReadJson(await auth.GetAsync($"/api/eventos/{eventoId}"));
        bool catHab2 = evGet.TryGetProperty("catalogoHabilitado", out var chC) ? chC.GetBoolean() : evGet.TryGetProperty("catalogo_habilitado", out var chD) ? chD.GetBoolean() : evGet.TryGetProperty("CatalogoHabilitado", out var chE) ? chE.GetBoolean() : false;
        Assert.True(catHab2);

        var clientB = factory.CreateClient();
        var regB = await TestAuthHelper.RegistrarYLoginAsync(clientB, slug: $"otro-{Guid.NewGuid():N}"[..8]);
        var cross = await regB.Client.GetAsync($"/api/elementos/{ids[0]}");
        Assert.Equal(HttpStatusCode.NotFound, cross.StatusCode);
        var listaCross = await TestAuthHelper.ListarElementosAsync(regB.Client);
        Assert.Equal(0, listaCross.GetProperty("total").GetInt32());

        var export = await TestAuthHelper.ExportarMetricasConRespuestaAsync(auth, eventoId, "csv");
        Assert.Equal(HttpStatusCode.OK, export.StatusCode);
        Assert.Contains("elemento_id", await export.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Flujo_completo_media_upload_catalogo_favoritos_pregunta_y_cross_tenant()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();

        // 1. Registrar organizador A con slug/email únicos para evitar colisiones de rate limit
        var slugA = $"mflow-{Guid.NewGuid():N}"[..10].ToLowerInvariant();
        var emailA = $"{slugA}@test.local";
        var (authA, orgAId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client, slugA, emailA, "Password1");

        var eventoSlug = $"evt-{Guid.NewGuid():N}"[..8].ToLowerInvariant();
        var crearEv = await authA.PostAsJsonAsync("/api/eventos", TestData.EventoConCatalogo(orgAId, eventoSlug, true, 20));
        Assert.True(crearEv.StatusCode == HttpStatusCode.Created, $"crear evento catalogo_habilitado failed {(int)crearEv.StatusCode} {await crearEv.Content.ReadAsStringAsync()}");
        var evJson = await TestData.ReadJson(crearEv);
        var eventoId = evJson.TryGetProperty("id", out var eid) ? eid.GetInt32() : evJson.GetProperty("Id").GetInt32();
        bool catHab = evJson.TryGetProperty("catalogoHabilitado", out var chA) ? chA.GetBoolean() : evJson.TryGetProperty("catalogo_habilitado", out var chB) ? chB.GetBoolean() : evJson.TryGetProperty("CatalogoHabilitado", out var chC) ? chC.GetBoolean() : false;
        Assert.True(catHab, "evento debe crearse con catalogo_habilitado=true");

        // Helpers locales
        int GetIntLocal(JsonElement el, string name)
        {
            if (el.TryGetProperty(name, out var a) && a.TryGetInt32(out var va)) return va;
            var snake = System.Text.RegularExpressions.Regex.Replace(name, @"([A-Z])", "_$1").ToLower().TrimStart('_');
            if (el.TryGetProperty(snake, out var b) && b.TryGetInt32(out var vb)) return vb;
            var pascal = char.ToUpper(name[0]) + name[1..];
            if (el.TryGetProperty(pascal, out var c) && c.TryGetInt32(out var vc)) return vc;
            var camel = char.ToLower(name[0]) + name[1..];
            if (el.TryGetProperty(camel, out var d) && d.TryGetInt32(out var vd)) return vd;
            return 0;
        }
        List<string> GetImagenesLocal(JsonElement el)
        {
            if (el.TryGetProperty("imagenes", out var a) && a.ValueKind == JsonValueKind.Array)
                return a.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToList();
            if (el.TryGetProperty("Imagenes", out var b) && b.ValueKind == JsonValueKind.Array)
                return b.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToList();
            return new List<string>();
        }
        string? GetImagenUrlLocal(JsonElement el)
        {
            if (el.TryGetProperty("imagen_url", out var a) && a.ValueKind == JsonValueKind.String) return a.GetString();
            if (el.TryGetProperty("imagenUrl", out var b) && b.ValueKind == JsonValueKind.String) return b.GetString();
            if (el.TryGetProperty("ImagenUrl", out var c) && c.ValueKind == JsonValueKind.String) return c.GetString();
            return null;
        }
        string? GetSnapshotImagenPrincipal(JsonElement fav)
        {
            JsonElement snap;
            if (fav.TryGetProperty("elementoSnapshot", out var a)) snap = a;
            else if (fav.TryGetProperty("elemento_snapshot", out var b)) snap = b;
            else if (fav.TryGetProperty("ElementoSnapshot", out var c)) snap = c;
            else return null;
            if (snap.ValueKind == JsonValueKind.Null) return null;
            if (snap.TryGetProperty("imagen_principal", out var ip)) return ip.GetString();
            if (snap.TryGetProperty("imagenPrincipal", out var ip2)) return ip2.GetString();
            if (snap.TryGetProperty("ImagenPrincipal", out var ip3)) return ip3.GetString();
            return null;
        }

        // 2. Crear 3 elementos con URLs externas
        var ext1 = $"https://example.com/{Guid.NewGuid():N}.jpg";
        var ext2 = $"https://example.com/{Guid.NewGuid():N}.jpg";
        var ext3 = $"https://example.com/{Guid.NewGuid():N}.jpg";
        var el1 = await TestAuthHelper.CrearElementoAsync(authA, nombre: $"FlujoMedia Elem1 {Guid.NewGuid():N}"[..12], categoria: "flujomedia", posicion: 0, estado: "activo", imagenes: new List<string> { ext1 });
        var el2 = await TestAuthHelper.CrearElementoAsync(authA, nombre: $"FlujoMedia Elem2 {Guid.NewGuid():N}"[..12], categoria: "flujomedia", posicion: 1, estado: "activo", imagenes: new List<string> { ext2 });
        var el3 = await TestAuthHelper.CrearElementoAsync(authA, nombre: $"FlujoMedia Elem3 {Guid.NewGuid():N}"[..12], categoria: "flujomedia", posicion: 2, estado: "activo", imagenes: new List<string> { ext3 });
        var id1 = GetIntLocal(el1, "id");
        var id2 = GetIntLocal(el2, "id");
        var id3 = GetIntLocal(el3, "id");
        Assert.True(id1 > 0 && id2 > 0 && id3 > 0, $"ids deben ser >0: {id1},{id2},{id3}");

        // 3. Subir imagen MinIO a elemento 1 via POST /api/elementos/{id}/imagenes (multipart, image/jpeg, 201)
        var jpegBytes = TestAuthHelper.GenerarJpegValido(100, 100);
        var upResp = await TestAuthHelper.SubirImagenAElementoConRespuestaAsync(authA, id1, jpegBytes, "foto-flujo.jpg", "image/jpeg");
        Assert.True(upResp.StatusCode == HttpStatusCode.Created, $"SubirImagenAElemento fallo {(int)upResp.StatusCode} {await upResp.Content.ReadAsStringAsync()}");
        var upJson = await TestData.ReadJson(upResp);
        var mediaId = GetIntLocal(upJson, "id");
        Assert.True(mediaId > 0, $"mediaId debe ser >0: {upJson}");
        // verificar url_publica / variantes contienen /images/
        var hasThumbUrl = false;
        if (upJson.TryGetProperty("url_publica", out var upUrl) && upUrl.ValueKind == JsonValueKind.String && upUrl.GetString()!.Contains("/images/")) hasThumbUrl = true;
        if (upJson.TryGetProperty("urlPublica", out var upUrl2) && upUrl2.ValueKind == JsonValueKind.String && upUrl2.GetString()!.Contains("/images/")) hasThumbUrl = true;
        if (upJson.TryGetProperty("variantes", out var vars) && vars.ValueKind == JsonValueKind.Object)
        {
            foreach (var kv in vars.EnumerateObject())
                if (kv.Value.GetString() != null && kv.Value.GetString()!.Contains("/images/")) hasThumbUrl = true;
        }
        if (upJson.TryGetProperty("Variantes", out var vars2) && vars2.ValueKind == JsonValueKind.Object)
        {
            foreach (var kv in vars2.EnumerateObject())
                if (kv.Value.GetString() != null && kv.Value.GetString()!.Contains("/images/")) hasThumbUrl = true;
        }
        // fallback: variantes object contains thumb/webp/original keys that map to object_keys but url_publica must have /images/
        Assert.True(hasThumbUrl, $"Upload media debe exponer url con /images/: {upJson}");

        // verificar GET /api/elementos/{id} muestra 2 imagenes y una contiene /images/
        var getEl1Resp = await authA.GetAsync($"/api/elementos/{id1}");
        Assert.Equal(HttpStatusCode.OK, getEl1Resp.StatusCode);
        var getEl1Json = await TestData.ReadJson(getEl1Resp);
        var imgsEl1 = GetImagenesLocal(getEl1Json);
        Assert.Equal(2, imgsEl1.Count);
        Assert.Contains(ext1, imgsEl1);
        Assert.True(imgsEl1.Any(s => s.Contains("/images/")), $"GET elemento debe tener 1 url /images/ y 1 externa: {string.Join(",", imgsEl1)}");

        // 4. Registrar participante, listar catalogo publico con ParticipantCode ve thumb (/images/)
        var anon = factory.CreateClient();
        var emailPart = $"part-{Guid.NewGuid():N}"[..8] + "@test.local";
        var partReg = await TestAuthHelper.RegistrarParticipanteAsync(anon, eventoId, email: emailPart);
        Assert.False(string.IsNullOrWhiteSpace(partReg.CodigoAcceso), "codigoAcceso no debe ser vacio");
        var partClient = TestAuthHelper.CrearClienteParticipante(factory, partReg.CodigoAcceso);

        var catalog = await TestAuthHelper.ListarCatalogoPublicoAsync(partClient, eventoId);
        var catalogTotal = catalog.TryGetProperty("total", out var ct) ? ct.GetInt32() : catalog.TryGetProperty("Total", out var ct2) ? ct2.GetInt32() : 0;
        Assert.True(catalogTotal >= 3, $"catalog total debe >=3, era {catalogTotal}");
        JsonElement catalogItems = catalog.TryGetProperty("items", out var ci) ? ci : catalog.GetProperty("Items");
        JsonElement? foundEl1 = null;
        foreach (var it in catalogItems.EnumerateArray())
        {
            var iid = GetIntLocal(it, "id");
            if (iid == id1) { foundEl1 = it; break; }
        }
        Assert.True(foundEl1.HasValue, $"catalog debe contener elemento {id1}");
        var catImgs1 = GetImagenesLocal(foundEl1!.Value);
        Assert.True(catImgs1.Any(s => s.Contains("/images/")), $"catalog item {id1} debe ve thumb /images/: {string.Join(",", catImgs1)}");

        // 5. Seleccionar 3 favoritos, verificar GET /me/favoritos muestra snapshot con url externa (inmutable) y posiciones 1..3
        var selResp = await TestAuthHelper.SeleccionarFavoritosConRespuestaAsync(partClient, new List<int> { id1, id2, id3 });
        Assert.Equal(HttpStatusCode.Created, selResp.StatusCode);
        var favs = await TestAuthHelper.ListarFavoritosAsync(partClient);
        Assert.Equal(3, favs.GetArrayLength());
        for (int i = 0; i < 3; i++)
        {
            var f = favs[i];
            var pos = f.TryGetProperty("posicion", out var pp) ? pp.GetInt32() : f.TryGetProperty("Posicion", out var pp2) ? pp2.GetInt32() : -1;
            Assert.Equal(i + 1, pos);
        }
        var fav1 = favs.EnumerateArray().First(f =>
        {
            var eid = f.TryGetProperty("elementoId", out var a) ? a.GetInt32() : f.TryGetProperty("elemento_id", out var b) ? b.GetInt32() : f.GetProperty("ElementoId").GetInt32();
            return eid == id1;
        });
        var snapImg1 = GetSnapshotImagenPrincipal(fav1);
        // snapshot debe seguir siendo externa, no thumb /images/ (inmutable)
        Assert.Equal(ext1, snapImg1);

        // 6. Verificar metricas GET /api/eventos/{id}/metricas/catalogo muestra votos 3/2/1 y ranking ordenado por popularidad
        var metricas = await TestAuthHelper.ObtenerMetricasAsync(authA, eventoId);
        int GetMetricInt(JsonElement el, string name)
        {
            if (el.TryGetProperty(name, out var a) && a.TryGetInt32(out var va)) return va;
            var snake = System.Text.RegularExpressions.Regex.Replace(name, @"([A-Z])", "_$1").ToLower().TrimStart('_');
            if (el.TryGetProperty(snake, out var b) && b.TryGetInt32(out var vb)) return vb;
            var pascal = char.ToUpper(name[0]) + name[1..];
            if (el.TryGetProperty(pascal, out var c) && c.TryGetInt32(out var vc)) return vc;
            return 0;
        }
        Assert.Equal(1, GetMetricInt(metricas, "totalParticipantes"));
        Assert.Equal(1, GetMetricInt(metricas, "participantesConFavoritos"));
        var ranking = metricas.TryGetProperty("ranking", out var rk) ? rk : metricas.GetProperty("Ranking");
        Assert.True(ranking.GetArrayLength() >= 3, $"ranking debe tener >=3, era {ranking.GetArrayLength()}");
        // Verificar popularidad = votos_1ra*3 + votos_2da*2 + votos_3ra*1 y orden descendente
        int prevPop = int.MaxValue;
        foreach (var elem in ranking.EnumerateArray())
        {
            var v1 = elem.TryGetProperty("votos_1ra", out var vv1) ? vv1.GetInt32() : elem.TryGetProperty("votos1ra", out var vv1b) ? vv1b.GetInt32() : elem.TryGetProperty("Votos1ra", out var vv1c) ? vv1c.GetInt32() : 0;
            var v2 = elem.TryGetProperty("votos_2da", out var vv2) ? vv2.GetInt32() : elem.TryGetProperty("votos2da", out var vv2b) ? vv2b.GetInt32() : elem.TryGetProperty("Votos2da", out var vv2c) ? vv2c.GetInt32() : 0;
            var v3 = elem.TryGetProperty("votos_3ra", out var vv3) ? vv3.GetInt32() : elem.TryGetProperty("votos3ra", out var vv3b) ? vv3b.GetInt32() : elem.TryGetProperty("Votos3ra", out var vv3c) ? vv3c.GetInt32() : 0;
            var pop = elem.TryGetProperty("popularidad", out var pp) ? pp.GetInt32() : elem.TryGetProperty("Popularidad", out var pp2) ? pp2.GetInt32() : 0;
            Assert.Equal(v1 * 3 + v2 * 2 + v3 * 1, pop);
            Assert.True(pop <= prevPop, $"ranking debe estar ordenado por popularidad descendente: {pop} <= {prevPop}");
            prevPop = pop;
        }
        // Verificar que id1 tiene 1 voto 1ra = popularidad 3, id2 2da =2, id3 3ra=1
        var rankId1 = ranking.EnumerateArray().First(e => GetIntLocal(e, "elementoId") == id1);
        var rankV1 = rankId1.TryGetProperty("votos_1ra", out var rvv1) ? rvv1.GetInt32() : rankId1.TryGetProperty("votos1ra", out var rvv1b) ? rvv1b.GetInt32() : 0;
        Assert.Equal(1, rankV1);
        Assert.Equal(3, rankId1.TryGetProperty("popularidad", out var rp1) ? rp1.GetInt32() : rankId1.GetProperty("Popularidad").GetInt32());
        var rankId2 = ranking.EnumerateArray().First(e => GetIntLocal(e, "elementoId") == id2);
        var rankV2 = rankId2.TryGetProperty("votos_2da", out var rvv2) ? rvv2.GetInt32() : rankId2.TryGetProperty("votos2da", out var rvv2b) ? rvv2b.GetInt32() : 0;
        Assert.Equal(1, rankV2);
        var rankId3 = ranking.EnumerateArray().First(e => GetIntLocal(e, "elementoId") == id3);
        var rankV3 = rankId3.TryGetProperty("votos_3ra", out var rvv3) ? rvv3.GetInt32() : rankId3.TryGetProperty("votos3ra", out var rvv3b) ? rvv3b.GetInt32() : 0;
        Assert.Equal(1, rankV3);

        // 7. Crear pregunta, subir imagen via POST /api/preguntas/{id}/imagen 200, verificar GET expone imagen_url resuelta
        var preguntaCreada = await TestAuthHelper.CrearPreguntaAsync(authA, enunciado: $"Preg flujo media {Guid.NewGuid():N}");
        var preguntaId = GetIntLocal(preguntaCreada, "id");
        Assert.True(preguntaId > 0);
        var jpegPreg = TestAuthHelper.GenerarJpegValido(100, 100);
        var pregUpResp = await TestAuthHelper.SubirImagenAPreguntaConRespuestaAsync(authA, preguntaId, jpegPreg, "preg-flujo.jpg", "image/jpeg");
        Assert.Equal(HttpStatusCode.OK, pregUpResp.StatusCode);
        var pregUpJson = await TestData.ReadJson(pregUpResp);
        var imgUrlResp = GetImagenUrlLocal(pregUpJson);
        Assert.False(string.IsNullOrWhiteSpace(imgUrlResp), $"imagen_url tras upload no debe ser vacio: {pregUpJson}");
        Assert.Contains("/images/", imgUrlResp!);

        var getPregResp = await authA.GetAsync($"/api/preguntas/{preguntaId}");
        Assert.Equal(HttpStatusCode.OK, getPregResp.StatusCode);
        var getPregJson = await TestData.ReadJson(getPregResp);
        var getImgUrl = GetImagenUrlLocal(getPregJson);
        Assert.False(string.IsNullOrWhiteSpace(getImgUrl));
        Assert.Contains("/images/", getImgUrl!);

        // 8. Cross-tenant media 404: org B no puede acceder a media de A
        var clientB = factory.CreateClient();
        var slugB = $"mflow-{Guid.NewGuid():N}"[..10].ToLowerInvariant();
        var (authB, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(clientB, slugB, $"{slugB}@test.local", "Password1");
        var crossGet = await authB.GetAsync($"/api/media/{mediaId}");
        Assert.Equal(HttpStatusCode.NotFound, crossGet.StatusCode);
        var crossDel = await authB.DeleteAsync($"/api/media/{mediaId}");
        Assert.Equal(HttpStatusCode.NotFound, crossDel.StatusCode);
        // B tampoco puede subir imagen a elemento de A
        var crossElemUp = await TestAuthHelper.SubirImagenAElementoConRespuestaAsync(authB, id1, jpegBytes, "hack.jpg", "image/jpeg");
        Assert.Equal(HttpStatusCode.NotFound, crossElemUp.StatusCode);
        // B tampoco puede subir imagen a pregunta de A
        var crossPregUp = await TestAuthHelper.SubirImagenAPreguntaConRespuestaAsync(authB, preguntaId, jpegPreg, "hack-preg.jpg", "image/jpeg");
        Assert.Equal(HttpStatusCode.NotFound, crossPregUp.StatusCode);
    }
}
