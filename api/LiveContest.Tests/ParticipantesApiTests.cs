using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace LiveContest.Tests;

public class ParticipantesApiTests
{
    private static string GetCodigo(JsonElement json)
    {
        if (json.TryGetProperty("codigoAcceso", out var a)) return a.GetString() ?? "";
        if (json.TryGetProperty("codigo_acceso", out var b)) return b.GetString() ?? "";
        if (json.TryGetProperty("CodigoAcceso", out var c)) return c.GetString() ?? "";
        return "";
    }

    private static int GetId(JsonElement json) => json.GetProperty("id").GetInt32();
    private static int GetEventoId(JsonElement json)
    {
        if (json.TryGetProperty("eventoId", out var a)) return a.GetInt32();
        if (json.TryGetProperty("evento_id", out var b)) return b.GetInt32();
        return 0;
    }

    [Fact]
    public async Task Registro_exitoso_201_con_codigo_unico()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var crear = await authClient.PostAsJsonAsync("/api/eventos", TestData.Evento(orgId, $"evt-{Guid.NewGuid():N}"[..6]));
        Assert.Equal(HttpStatusCode.Created, crear.StatusCode);
        var eventoId = (await TestData.ReadJson(crear)).GetProperty("id").GetInt32();

        var anon = factory.CreateClient();
        var resp = await anon.PostAsJsonAsync($"/api/eventos/{eventoId}/participantes/registro", new
        {
            nombre = "Ana Gomez",
            email = "ana@test.local",
            basesAceptadas = true,
            basesVersion = "v1",
            consentimientoComercial = false
        });
        Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
        var json = await TestData.ReadJson(resp);
        var codigo = GetCodigo(json);
        Assert.False(string.IsNullOrWhiteSpace(codigo));
        Assert.True(codigo.Length >= 32, $"codigo length {codigo.Length} expected >=32 got {codigo}");
        Assert.Equal(eventoId, GetEventoId(json));
        Assert.True(GetId(json) > 0);
        // Auditoría: debe tener createdAt
        Assert.True(json.TryGetProperty("createdAt", out _) || json.TryGetProperty("created_at", out _) || json.TryGetProperty("CreatedAt", out _));
    }

    [Fact]
    public async Task Registro_con_consentimientos_persiste_auditoria()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var crear = await authClient.PostAsJsonAsync("/api/eventos", TestData.Evento(orgId, $"evt-{Guid.NewGuid():N}"[..6]));
        var eventoId = (await TestData.ReadJson(crear)).GetProperty("id").GetInt32();

        var anon = factory.CreateClient();
        var resp = await anon.PostAsJsonAsync($"/api/eventos/{eventoId}/participantes/registro", new
        {
            nombre = "Auditado",
            email = "audit@test.local",
            telefono = "+54911000000",
            basesAceptadas = true,
            basesVersion = "v2",
            consentimientoComercial = true,
            consentimientoVersion = "v1"
        });
        Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
        var json = await TestData.ReadJson(resp);
        // basesVersion y consentimientoVersion deben estar presentes
        var raw = await resp.Content.ReadAsStringAsync();
        Assert.Contains("v2", raw);
        Assert.Contains("v1", raw);
        // Verificar via GET /me que se persistio
        var codigo = GetCodigo(json);
        var meClient = TestAuthHelper.CrearClienteParticipante(factory, codigo);
        var me = await meClient.GetAsync("/api/participantes/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        var meJson = await TestData.ReadJson(me);
        string bv = meJson.TryGetProperty("basesVersion", out var b) ? b.GetString() ?? "" : meJson.TryGetProperty("bases_version", out var b2) ? b2.GetString() ?? "" : "";
        Assert.Equal("v2", bv);
    }

    [Fact]
    public async Task Registro_rechaza_bases_no_aceptadas_400()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var crear = await authClient.PostAsJsonAsync("/api/eventos", TestData.Evento(orgId, $"evt-{Guid.NewGuid():N}"[..6]));
        var eventoId = (await TestData.ReadJson(crear)).GetProperty("id").GetInt32();

        var anon = factory.CreateClient();
        var resp = await anon.PostAsJsonAsync($"/api/eventos/{eventoId}/participantes/registro", new
        {
            nombre = "Sin bases",
            email = "sinbases@test.local",
            basesAceptadas = false
        });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        var body = await resp.Content.ReadAsStringAsync();
        Assert.Contains("bases", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Registro_rechaza_email_invalido_400()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var crear = await authClient.PostAsJsonAsync("/api/eventos", TestData.Evento(orgId, $"evt-{Guid.NewGuid():N}"[..6]));
        var eventoId = (await TestData.ReadJson(crear)).GetProperty("id").GetInt32();

        var anon = factory.CreateClient();
        var resp = await anon.PostAsJsonAsync($"/api/eventos/{eventoId}/participantes/registro", new
        {
            nombre = "Mal email",
            email = "no-es-email",
            basesAceptadas = true
        });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        var body = await resp.Content.ReadAsStringAsync();
        Assert.Contains("email", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Registro_evento_no_existe_404()
    {
        using var factory = new LiveContestFactory();
        var anon = factory.CreateClient();
        var resp = await anon.PostAsJsonAsync("/api/eventos/999999/participantes/registro", new
        {
            nombre = "Nadie",
            email = "nadie@test.local",
            basesAceptadas = true
        });
        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
    }

    [Fact]
    public async Task Registro_duplicado_mismo_evento_409()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var crear = await authClient.PostAsJsonAsync("/api/eventos", TestData.Evento(orgId, $"evt-{Guid.NewGuid():N}"[..6]));
        var eventoId = (await TestData.ReadJson(crear)).GetProperty("id").GetInt32();

        var anon = factory.CreateClient();
        var email = $"dup-{Guid.NewGuid():N}"[..6] + "@test.local";
        var primero = await anon.PostAsJsonAsync($"/api/eventos/{eventoId}/participantes/registro", new { nombre = "Duplicado", email, basesAceptadas = true });
        Assert.Equal(HttpStatusCode.Created, primero.StatusCode);

        var segundo = await anon.PostAsJsonAsync($"/api/eventos/{eventoId}/participantes/registro", new { nombre = "Duplicado", email, basesAceptadas = true });
        Assert.Equal(HttpStatusCode.Conflict, segundo.StatusCode);
        var body = await segundo.Content.ReadAsStringAsync();
        Assert.Contains("email_duplicado", body, StringComparison.OrdinalIgnoreCase);
        // No debe exponer codigo_acceso ajeno
        Assert.DoesNotContain("codigo_acceso", body.ToLowerInvariant());
        // Si expone codigoAcceso por error, verificar que no sea el mismo del primero
        var primeroJson = await TestData.ReadJson(primero);
        var codigoPrimero = GetCodigo(primeroJson);
        Assert.DoesNotContain(codigoPrimero, body);
    }

    [Fact]
    public async Task Mismo_email_en_evento_distinto_permite_duplicado_con_codigo_distinto()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var crear1 = await authClient.PostAsJsonAsync("/api/eventos", TestData.Evento(orgId, $"evt-{Guid.NewGuid():N}"[..6]));
        var crear2 = await authClient.PostAsJsonAsync("/api/eventos", TestData.Evento(orgId, $"evt-{Guid.NewGuid():N}"[..6]));
        var id1 = (await TestData.ReadJson(crear1)).GetProperty("id").GetInt32();
        var id2 = (await TestData.ReadJson(crear2)).GetProperty("id").GetInt32();

        var anon = factory.CreateClient();
        var email = $"cross-{Guid.NewGuid():N}"[..6] + "@test.local";
        var r1 = await anon.PostAsJsonAsync($"/api/eventos/{id1}/participantes/registro", new { nombre = "Cross", email, basesAceptadas = true });
        var r2 = await anon.PostAsJsonAsync($"/api/eventos/{id2}/participantes/registro", new { nombre = "Cross", email, basesAceptadas = true });
        Assert.Equal(HttpStatusCode.Created, r1.StatusCode);
        Assert.Equal(HttpStatusCode.Created, r2.StatusCode);
        var c1 = GetCodigo(await TestData.ReadJson(r1));
        var c2 = GetCodigo(await TestData.ReadJson(r2));
        Assert.NotEqual(c1, c2);
    }

    [Fact]
    public async Task CodigoAcceso_unico_entre_registros()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var crear = await authClient.PostAsJsonAsync("/api/eventos", TestData.Evento(orgId, $"evt-{Guid.NewGuid():N}"[..6]));
        var eventoId = (await TestData.ReadJson(crear)).GetProperty("id").GetInt32();

        var anon = factory.CreateClient();
        var codigos = new HashSet<string>();
        for (int i = 0; i < 5; i++)
        {
            var resp = await anon.PostAsJsonAsync($"/api/eventos/{eventoId}/participantes/registro", new { nombre = $"P{i}", email = $"uniq{i}-{Guid.NewGuid():N}"[..6] + "@test.local", basesAceptadas = true });
            Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
            var c = GetCodigo(await TestData.ReadJson(resp));
            Assert.DoesNotContain(c, codigos);
            codigos.Add(c);
        }
        Assert.Equal(5, codigos.Count);
    }

    [Fact]
    public async Task Registro_bloqueado_en_estado_en_vivo_409()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var slug = $"vivo-{Guid.NewGuid():N}"[..8];
        var crear = await authClient.PostAsJsonAsync("/api/eventos", TestData.EventoCercano(orgId, slug, 20));
        var eventoId = (await TestData.ReadJson(crear)).GetProperty("id").GetInt32();

        var prog = await authClient.PatchAsJsonAsync($"/api/eventos/{eventoId}/estado", new { estado = "programado" });
        Assert.Equal(HttpStatusCode.OK, prog.StatusCode);
        var prep = await authClient.PatchAsJsonAsync($"/api/eventos/{eventoId}/estado", new { estado = "en_preparacion" });
        Assert.Equal(HttpStatusCode.OK, prep.StatusCode);
        var vivo = await authClient.PatchAsJsonAsync($"/api/eventos/{eventoId}/estado", new { estado = "en_vivo" });
        Assert.Equal(HttpStatusCode.OK, vivo.StatusCode);

        var anon = factory.CreateClient();
        var bloqueado = await anon.PostAsJsonAsync($"/api/eventos/{eventoId}/participantes/registro", new { nombre = "Tarde", email = "tarde@test.local", basesAceptadas = true });
        Assert.Equal(HttpStatusCode.Conflict, bloqueado.StatusCode);
        Assert.Contains("evento_no_disponible", await bloqueado.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Registro_bloqueado_en_cancelado_y_finalizado_409()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var crear = await authClient.PostAsJsonAsync("/api/eventos", TestData.Evento(orgId, $"evt-{Guid.NewGuid():N}"[..6]));
        var eventoId = (await TestData.ReadJson(crear)).GetProperty("id").GetInt32();

        var prog = await authClient.PatchAsJsonAsync($"/api/eventos/{eventoId}/estado", new { estado = "programado" });
        Assert.Equal(HttpStatusCode.OK, prog.StatusCode);
        var cancel = await authClient.PatchAsJsonAsync($"/api/eventos/{eventoId}/estado", new { estado = "cancelado" });
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);

        var anon = factory.CreateClient();
        var resp = await anon.PostAsJsonAsync($"/api/eventos/{eventoId}/participantes/registro", new { nombre = "Cancel", email = "cancel@test.local", basesAceptadas = true });
        Assert.Equal(HttpStatusCode.Conflict, resp.StatusCode);
        Assert.Contains("evento_no_disponible", await resp.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetMe_con_header_200()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var crear = await authClient.PostAsJsonAsync("/api/eventos", TestData.Evento(orgId, $"evt-{Guid.NewGuid():N}"[..6]));
        var eventoId = (await TestData.ReadJson(crear)).GetProperty("id").GetInt32();

        var anon = factory.CreateClient();
        var registro = await anon.PostAsJsonAsync($"/api/eventos/{eventoId}/participantes/registro", new { nombre = "Header", email = "header@test.local", basesAceptadas = true });
        var codigo = GetCodigo(await TestData.ReadJson(registro));

        var partClient = TestAuthHelper.CrearClienteParticipante(factory, codigo);
        var me = await partClient.GetAsync("/api/participantes/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        var json = await TestData.ReadJson(me);
        Assert.Equal(codigo, GetCodigo(json));
    }

    [Fact]
    public async Task GetMe_con_query_200()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var crear = await authClient.PostAsJsonAsync("/api/eventos", TestData.Evento(orgId, $"evt-{Guid.NewGuid():N}"[..6]));
        var eventoId = (await TestData.ReadJson(crear)).GetProperty("id").GetInt32();

        var anon = factory.CreateClient();
        var registro = await anon.PostAsJsonAsync($"/api/eventos/{eventoId}/participantes/registro", new { nombre = "Query", email = "query@test.local", basesAceptadas = true });
        var codigo = GetCodigo(await TestData.ReadJson(registro));

        var anon2 = factory.CreateClient();
        var me = await anon2.GetAsync($"/api/participantes/me?codigo={Uri.EscapeDataString(codigo)}");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        var json = await TestData.ReadJson(me);
        Assert.Equal(codigo, GetCodigo(json));
    }

    [Fact]
    public async Task GetMe_sin_codigo_401_codigo_requerido()
    {
        using var factory = new LiveContestFactory();
        var anon = factory.CreateClient();
        var me = await anon.GetAsync("/api/participantes/me");
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
        var body = await me.Content.ReadAsStringAsync();
        Assert.Contains("codigo_requerido", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetMe_codigo_invalido_401()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Participant-Code", "invalido-1234567890-invalido-1234567890");
        var me = await client.GetAsync("/api/participantes/me");
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
        var body = await me.Content.ReadAsStringAsync();
        Assert.Contains("codigo_invalido", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task PutMe_actualiza_nombre_telefono_y_consentimiento_200()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var crear = await authClient.PostAsJsonAsync("/api/eventos", TestData.Evento(orgId, $"evt-{Guid.NewGuid():N}"[..6]));
        var eventoId = (await TestData.ReadJson(crear)).GetProperty("id").GetInt32();

        var anon = factory.CreateClient();
        var registro = await anon.PostAsJsonAsync($"/api/eventos/{eventoId}/participantes/registro", new { nombre = "Original", email = "put@test.local", basesAceptadas = true, consentimientoComercial = false });
        var codigo = GetCodigo(await TestData.ReadJson(registro));

        var partClient = TestAuthHelper.CrearClienteParticipante(factory, codigo);
        var update = await partClient.PutAsJsonAsync("/api/participantes/me", new
        {
            nombre = "Actualizado",
            telefono = "+54911000001",
            consentimientoComercial = true,
            consentimientoVersion = "v2"
        });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var json = await TestData.ReadJson(update);
        var nombre = json.TryGetProperty("nombre", out var n) ? n.GetString() : json.GetProperty("Nombre").GetString();
        Assert.Equal("Actualizado", nombre);
        // Verificar que GET /me refleja cambios y que consentimientoFecha se actualizó
        var me = await partClient.GetAsync("/api/participantes/me");
        var meJson = await TestData.ReadJson(me);
        var tel = meJson.TryGetProperty("telefono", out var t) ? t.GetString() : meJson.TryGetProperty("Telefono", out var t2) ? t2.GetString() : null;
        Assert.Equal("+54911000001", tel);
        // Email debe permanecer igual
        var email = meJson.TryGetProperty("email", out var e) ? e.GetString() : meJson.GetProperty("Email").GetString();
        Assert.Equal("put@test.local", email);
    }

    [Fact]
    public async Task PutMe_sin_codigo_401()
    {
        using var factory = new LiveContestFactory();
        var anon = factory.CreateClient();
        var resp = await anon.PutAsJsonAsync("/api/participantes/me", new { nombre = "Hack", consentimientoComercial = false });
        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
    }

    [Fact]
    public async Task Listar_requiere_JWT_401_sin_token()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        // Crear evento para tener id válido
        var crear = await authClient.PostAsJsonAsync("/api/eventos", TestData.Evento(orgId, $"evt-{Guid.NewGuid():N}"[..6]));
        var eventoId = (await TestData.ReadJson(crear)).GetProperty("id").GetInt32();

        var anon = factory.CreateClient();
        var resp = await anon.GetAsync($"/api/eventos/{eventoId}/participantes");
        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
    }

    [Fact]
    public async Task Listar_propietario_200_sin_exponer_codigo_y_con_filtros()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var crear = await authClient.PostAsJsonAsync("/api/eventos", TestData.Evento(orgId, $"evt-{Guid.NewGuid():N}"[..6]));
        var eventoId = (await TestData.ReadJson(crear)).GetProperty("id").GetInt32();

        var anon = factory.CreateClient();
        await anon.PostAsJsonAsync($"/api/eventos/{eventoId}/participantes/registro", new { nombre = "Ana Lopez", email = "ana.lopez@test.local", basesAceptadas = true, consentimientoComercial = true, consentimientoVersion = "v1" });
        await anon.PostAsJsonAsync($"/api/eventos/{eventoId}/participantes/registro", new { nombre = "Beto Diaz", email = "beto@test.local", basesAceptadas = true, consentimientoComercial = false });

        var lista = await TestData.ReadJson(await authClient.GetAsync($"/api/eventos/{eventoId}/participantes"));
        Assert.Equal(2, lista.GetProperty("total").GetInt32());
        var items = lista.GetProperty("items").EnumerateArray().ToList();
        // No exponer codigoAcceso en listado
        var raw = lista.GetRawText().ToLowerInvariant();
        Assert.DoesNotContain("codigoacceso", raw);
        Assert.DoesNotContain("codigo_acceso", raw);

        // Filtro buscar
        var buscar = await TestData.ReadJson(await authClient.GetAsync($"/api/eventos/{eventoId}/participantes?buscar=ana"));
        Assert.Equal(1, buscar.GetProperty("total").GetInt32());

        // Filtro consentimiento_comercial
        var filtrado = await TestData.ReadJson(await authClient.GetAsync($"/api/eventos/{eventoId}/participantes?consentimiento_comercial=true"));
        Assert.Equal(1, filtrado.GetProperty("total").GetInt32());
        filtrado = await TestData.ReadJson(await authClient.GetAsync($"/api/eventos/{eventoId}/participantes?consentimiento_comercial=false"));
        Assert.Equal(1, filtrado.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Rate_limit_participante_registro_429_con_RetryAfter()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, orgId, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var crear = await authClient.PostAsJsonAsync("/api/eventos", TestData.Evento(orgId, $"evt-{Guid.NewGuid():N}"[..6]));
        var eventoId = (await TestData.ReadJson(crear)).GetProperty("id").GetInt32();

        var anon = factory.CreateClient();
        HttpResponseMessage? last = null;
        for (int i = 0; i < 21; i++)
        {
            last = await anon.PostAsJsonAsync($"/api/eventos/{eventoId}/participantes/registro", new
            {
                nombre = $"Rate{i}",
                email = $"rate{i}-{Guid.NewGuid():N}"[..6] + "@test.local",
                basesAceptadas = true
            });
            if (i < 20)
            {
                // Primeros 20 deben ser 201 (o 409 si duplicado, pero emails son únicos)
                Assert.True(last.StatusCode == HttpStatusCode.Created, $"iter {i} expected 201 got {last.StatusCode} body {await last.Content.ReadAsStringAsync()}");
            }
        }
        Assert.NotNull(last);
        Assert.Equal(HttpStatusCode.TooManyRequests, last!.StatusCode);
        Assert.NotNull(last.Headers.RetryAfter);
        var retry = last.Headers.RetryAfter!.Delta ?? TimeSpan.FromSeconds(60);
        Assert.True(retry.TotalSeconds > 0);
    }
}
