using System.Net.Http.Headers;
using System.Net.Http.Json;
using LiveContest.Core.DTOs.Auth;

namespace LiveContest.Tests;

internal static class TestAuthHelper
{
    private const string DefaultPassword = "Password1";

    public static async Task<HttpClient> CrearClienteAutenticadoAsync(HttpClient client, string email, string password)
    {
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        response.EnsureSuccessStatusCode();
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
        if (auth is null || string.IsNullOrWhiteSpace(auth.Token))
        {
            throw new InvalidOperationException($"Login fallido para {email}: {await response.Content.ReadAsStringAsync()}");
        }

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
        return client;
    }

    public static async Task<(HttpClient Client, int OrganizadorId, string Email, string Slug)> RegistrarYLoginAsync(HttpClient client, string? slug = null, string? email = null, string? password = null)
    {
        slug ??= $"test-{Guid.NewGuid():N}"[..12];
        // slug debe cumplir regex ^[a-z0-9]+(?:-[a-z0-9]+)*$
        slug = slug.ToLowerInvariant().Replace("_", "-");
        if (!System.Text.RegularExpressions.Regex.IsMatch(slug, @"^[a-z0-9]+(?:-[a-z0-9]+)*$"))
        {
            slug = $"test-{Guid.NewGuid():N}"[..8];
        }

        email ??= $"{slug}@test.local";
        password ??= DefaultPassword;

        var registro = await client.PostAsJsonAsync("/api/auth/registro", new
        {
            nombre = $"Organizador {slug}",
            slug,
            email,
            password
        });

        // 201 Created esperado; si es 429 por rate limit, reintentamos con otro slug no es ideal,
        // pero en tests el rate limit es por IP y 6 registros disparan 429. Para evitar flakiness,
        // usamos factory distinto por test (db aislada + rate limiter por IP compartido) => puede fallar.
        // Por eso esta helper no reintenta; el llamante debe asegurar no exceder limite.
        if (!registro.IsSuccessStatusCode)
        {
            var body = await registro.Content.ReadAsStringAsync();
            throw new InvalidOperationException($"Registro fallido para {email}/{slug}: {(int)registro.StatusCode} {body}");
        }

        var usuario = await registro.Content.ReadFromJsonAsync<UsuarioResponse>();
        var organizadorId = usuario?.OrganizadorId ?? throw new InvalidOperationException("Registro no retorno OrganizadorId");

        await CrearClienteAutenticadoAsync(client, email, password);

        return (client, organizadorId, email, slug);
    }

    public static async Task<HttpClient> RegistrarYLoginAsync(LiveContestFactory factory, string? slug = null, string? email = null, string? password = null)
    {
        var client = factory.CreateClient();
        await RegistrarYLoginAsync(client, slug, email, password);
        return client;
    }

    public static async Task<HttpClient> CrearClienteAdminAsync(HttpClient client)
    {
        return await CrearClienteAutenticadoAsync(client, "admin@livecontest.com", "AdminPass123!");
    }

    public static async Task<HttpClient> CrearClienteAdminAsync(LiveContestFactory factory)
    {
        var client = factory.CreateClient();
        return await CrearClienteAdminAsync(client);
    }

    public static async Task<HttpClient> CrearClienteOrganizadorSeedAsync(HttpClient client)
    {
        return await CrearClienteAutenticadoAsync(client, "organizador@test.com", "Password123!");
    }

    public static async Task<int> ObtenerOrganizadorIdAsync(HttpClient client)
    {
        var me = await client.GetAsync("/api/auth/me");
        me.EnsureSuccessStatusCode();
        var usuario = await me.Content.ReadFromJsonAsync<UsuarioResponse>();
        return usuario?.OrganizadorId ?? throw new InvalidOperationException("No se pudo obtener OrganizadorId desde /me");
    }

    public static string GenerarTokenExpirado(string jwtKey, string issuer = "LiveContest", string audience = "LiveContest", int? organizadorId = 1, string email = "expirado@test.local", string role = "Organizador", string userId = "test-user-id")
    {
        // Genera un JWT expirado para tests de 401. Usa mismo algoritmo que AuthService.
        var keyBytes = System.Text.Encoding.UTF8.GetBytes(jwtKey);
        var descriptor = new Microsoft.IdentityModel.Tokens.SecurityTokenDescriptor
        {
            Subject = new System.Security.Claims.ClaimsIdentity(new[]
            {
                new System.Security.Claims.Claim(Microsoft.IdentityModel.JsonWebTokens.JwtRegisteredClaimNames.Sub, userId),
                new System.Security.Claims.Claim(Microsoft.IdentityModel.JsonWebTokens.JwtRegisteredClaimNames.Email, email),
                new System.Security.Claims.Claim("role", role),
                new System.Security.Claims.Claim("organizador_id", organizadorId?.ToString() ?? "1")
            }),
            Issuer = issuer,
            Audience = audience,
            Expires = DateTime.UtcNow.AddMinutes(-5),
            SigningCredentials = new Microsoft.IdentityModel.Tokens.SigningCredentials(
                new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(keyBytes),
                Microsoft.IdentityModel.Tokens.SecurityAlgorithms.HmacSha256)
        };
        return new Microsoft.IdentityModel.JsonWebTokens.JsonWebTokenHandler().CreateToken(descriptor);
    }

    public static string GenerarTokenConFirmaInvalida(int? organizadorId = 1, string issuer = "LiveContest", string audience = "LiveContest")
    {
        var fakeKey = "fake-key-invalid-signature-at-least-32-bytes!!";
        var keyBytes = System.Text.Encoding.UTF8.GetBytes(fakeKey);
        var descriptor = new Microsoft.IdentityModel.Tokens.SecurityTokenDescriptor
        {
            Subject = new System.Security.Claims.ClaimsIdentity(new[]
            {
                new System.Security.Claims.Claim(Microsoft.IdentityModel.JsonWebTokens.JwtRegisteredClaimNames.Sub, "test-user-id"),
                new System.Security.Claims.Claim(Microsoft.IdentityModel.JsonWebTokens.JwtRegisteredClaimNames.Email, "fake@test.local"),
                new System.Security.Claims.Claim("role", "Organizador"),
                new System.Security.Claims.Claim("organizador_id", organizadorId?.ToString() ?? "1")
            }),
            Issuer = issuer,
            Audience = audience,
            Expires = DateTime.UtcNow.AddHours(1),
            SigningCredentials = new Microsoft.IdentityModel.Tokens.SigningCredentials(
                new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(keyBytes),
                Microsoft.IdentityModel.Tokens.SecurityAlgorithms.HmacSha256)
        };
        return new Microsoft.IdentityModel.JsonWebTokens.JsonWebTokenHandler().CreateToken(descriptor);
    }

    // --- Helpers de participante ---

    public static async Task<(string CodigoAcceso, int Id, System.Text.Json.JsonElement Raw)> RegistrarParticipanteAsync(
        HttpClient client, int eventoId, string? email = null, string? nombre = null,
        bool basesAceptadas = true, string? basesVersion = "v1",
        bool consentimientoComercial = false, string? consentimientoVersion = null,
        string? telefono = null)
    {
        email ??= $"part-{Guid.NewGuid():N}"[..8] + "@test.local";
        nombre ??= $"Participante {email[..4]}";
        var payload = new
        {
            nombre,
            email,
            telefono,
            basesAceptadas,
            basesVersion,
            consentimientoComercial,
            consentimientoVersion
        };
        var response = await client.PostAsJsonAsync($"/api/eventos/{eventoId}/participantes/registro", payload);
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Registro participante fallido {email} evento {eventoId}: {(int)response.StatusCode} {body}");
        }
        var json = System.Text.Json.JsonDocument.Parse(body).RootElement.Clone();
        // API retorna snake_case: codigo_acceso / id
        string codigo = "";
        if (json.TryGetProperty("codigoAcceso", out var ca) || json.TryGetProperty("codigo_acceso", out ca))
        {
            codigo = ca.GetString() ?? "";
        }
        int id = 0;
        if (json.TryGetProperty("id", out var idEl))
        {
            id = idEl.GetInt32();
        }
        return (codigo, id, json);
    }

    public static HttpClient CrearClienteParticipante(LiveContestFactory factory, string codigo)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(LiveContest.Api.Auth.ParticipantCodeAuthenticationDefaults.HeaderName, codigo);
        return client;
    }

    public static HttpClient CrearClienteParticipante(HttpClient client, string codigo)
    {
        client.DefaultRequestHeaders.Remove(LiveContest.Api.Auth.ParticipantCodeAuthenticationDefaults.HeaderName);
        client.DefaultRequestHeaders.Add(LiveContest.Api.Auth.ParticipantCodeAuthenticationDefaults.HeaderName, codigo);
        return client;
    }

    public static async Task<System.Text.Json.JsonElement> ListarParticipantesComoOrganizadorAsync(
        HttpClient authClient, int eventoId, string? buscar = null, bool? consentimientoComercial = null,
        int page = 1, int pageSize = 20)
    {
        var url = $"/api/eventos/{eventoId}/participantes?page={page}&pageSize={pageSize}";
        if (!string.IsNullOrWhiteSpace(buscar))
        {
            url += $"&buscar={Uri.EscapeDataString(buscar)}";
        }
        if (consentimientoComercial.HasValue)
        {
            url += $"&consentimiento_comercial={consentimientoComercial.Value.ToString().ToLowerInvariant()}";
        }
        var resp = await authClient.GetAsync(url);
        resp.EnsureSuccessStatusCode();
        return await TestData.ReadJson(resp);
    }

    // --- Helpers de banco de preguntas ---

    public static async Task<System.Text.Json.JsonElement> CrearPreguntaAsync(
        HttpClient authClient, string? enunciado = null, List<string>? opciones = null,
        int? correctaIdx = null, string? categoria = null, string? dificultad = null,
        string? estado = null, string? explicacion = null, string? imagenUrl = null)
    {
        enunciado ??= $"Pregunta {Guid.NewGuid():N}";
        opciones ??= new List<string> { "Opcion A", "Opcion B", "Opcion C", "Opcion D" };
        correctaIdx ??= 0;
        var payload = new
        {
            enunciado,
            opciones,
            correctaIdx,
            categoria,
            dificultad,
            estado,
            explicacion,
            imagenUrl
        };
        var response = await authClient.PostAsJsonAsync("/api/preguntas", payload);
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"CrearPregunta falló {(int)response.StatusCode} {body} payload {System.Text.Json.JsonSerializer.Serialize(payload)}");
        }
        return System.Text.Json.JsonDocument.Parse(body).RootElement.Clone();
    }

    public static async Task<System.Text.Json.JsonElement> ImportarPreguntasAsync(
        HttpClient authClient, string csvContent, string contentType = "text/csv")
    {
        using var form = new System.Net.Http.MultipartFormDataContent();
        var bytes = System.Text.Encoding.UTF8.GetBytes(csvContent);
        var fileContent = new System.Net.Http.ByteArrayContent(bytes);
        fileContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
        form.Add(fileContent, "file", "preguntas.csv");
        var response = await authClient.PostAsync("/api/preguntas/import", form);
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode && response.StatusCode != System.Net.HttpStatusCode.BadRequest)
        {
            throw new InvalidOperationException($"ImportarPreguntas falló {(int)response.StatusCode} {body}");
        }
        return System.Text.Json.JsonDocument.Parse(body).RootElement.Clone();
    }

    public static async Task<System.Net.Http.HttpResponseMessage> ImportarPreguntasConRespuestaAsync(
        HttpClient authClient, string csvContent, string contentType = "text/csv")
    {
        using var form = new System.Net.Http.MultipartFormDataContent();
        var bytes = System.Text.Encoding.UTF8.GetBytes(csvContent);
        var fileContent = new System.Net.Http.ByteArrayContent(bytes);
        fileContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
        form.Add(fileContent, "file", "preguntas.csv");
        return await authClient.PostAsync("/api/preguntas/import", form);
    }

    public static async Task<System.Text.Json.JsonElement> SeleccionarPreguntasAsync(
        HttpClient authClient, int eventoId, int cantidad, string? categoria = null, string? dificultad = null)
    {
        var payload = new { cantidad, categoria, dificultad };
        var response = await authClient.PostAsJsonAsync($"/api/eventos/{eventoId}/preguntas/seleccion", payload);
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"SeleccionarPreguntas falló {(int)response.StatusCode} {body}");
        }
        return System.Text.Json.JsonDocument.Parse(body).RootElement.Clone();
    }

    public static async Task<System.Net.Http.HttpResponseMessage> SeleccionarPreguntasConRespuestaAsync(
        HttpClient authClient, int eventoId, int cantidad, string? categoria = null, string? dificultad = null)
    {
        var payload = new { cantidad, categoria, dificultad };
        return await authClient.PostAsJsonAsync($"/api/eventos/{eventoId}/preguntas/seleccion", payload);
    }

    public static async Task<System.Text.Json.JsonElement> ListarPreguntasPorEventoAsync(
        HttpClient authClient, int eventoId)
    {
        var resp = await authClient.GetAsync($"/api/eventos/{eventoId}/preguntas");
        resp.EnsureSuccessStatusCode();
        return await TestData.ReadJson(resp);
    }

    public static async Task<System.Text.Json.JsonElement> ListarPreguntasAsync(
        HttpClient authClient, string? buscar = null, string? categoria = null,
        string? dificultad = null, string? estado = null, int page = 1, int pageSize = 20)
    {
        var url = $"/api/preguntas?page={page}&pageSize={pageSize}";
        if (!string.IsNullOrWhiteSpace(buscar)) url += $"&buscar={Uri.EscapeDataString(buscar)}";
        if (!string.IsNullOrWhiteSpace(categoria)) url += $"&categoria={Uri.EscapeDataString(categoria)}";
        if (!string.IsNullOrWhiteSpace(dificultad)) url += $"&dificultad={Uri.EscapeDataString(dificultad)}";
        if (!string.IsNullOrWhiteSpace(estado)) url += $"&estado={Uri.EscapeDataString(estado)}";
        var resp = await authClient.GetAsync(url);
        resp.EnsureSuccessStatusCode();
        return await TestData.ReadJson(resp);
    }

    // --- Helpers de catálogo y favoritos (task 5.1) ---

    public static async Task<System.Text.Json.JsonElement> CrearElementoAsync(
        HttpClient authClient,
        string? nombre = null,
        string? descripcion = null,
        decimal? precio = null,
        string? moneda = null,
        string? enlaceExterno = null,
        string? categoria = null,
        int? posicion = null,
        string? estado = null,
        List<string>? imagenes = null)
    {
        nombre ??= $"Elemento {Guid.NewGuid():N}";
        var payload = new
        {
            nombre,
            descripcion,
            precio,
            moneda,
            enlace_externo = enlaceExterno,
            categoria,
            posicion,
            estado,
            imagenes
        };
        var response = await authClient.PostAsJsonAsync("/api/elementos", payload);
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"CrearElemento fallo {(int)response.StatusCode} {body} payload {System.Text.Json.JsonSerializer.Serialize(payload)}");
        return System.Text.Json.JsonDocument.Parse(body).RootElement.Clone();
    }

    public static async Task<System.Net.Http.HttpResponseMessage> CrearElementoConRespuestaAsync(
        HttpClient authClient,
        object payload)
    {
        return await authClient.PostAsJsonAsync("/api/elementos", payload);
    }

    public static async Task<System.Text.Json.JsonElement> ListarElementosAsync(
        HttpClient authClient, string? buscar = null, string? categoria = null, string? estado = null, int page = 1, int pageSize = 20)
    {
        var url = $"/api/elementos?page={page}&pageSize={pageSize}";
        if (!string.IsNullOrWhiteSpace(buscar)) url += $"&buscar={Uri.EscapeDataString(buscar)}";
        if (!string.IsNullOrWhiteSpace(categoria)) url += $"&categoria={Uri.EscapeDataString(categoria)}";
        if (!string.IsNullOrWhiteSpace(estado)) url += $"&estado={Uri.EscapeDataString(estado)}";
        var resp = await authClient.GetAsync(url);
        resp.EnsureSuccessStatusCode();
        return await TestData.ReadJson(resp);
    }

    public static async Task<System.Net.Http.HttpResponseMessage> ListarElementosConRespuestaAsync(
        HttpClient authClient, string? buscar = null, string? categoria = null, string? estado = null, int page = 1, int pageSize = 20)
    {
        var url = $"/api/elementos?page={page}&pageSize={pageSize}";
        if (!string.IsNullOrWhiteSpace(buscar)) url += $"&buscar={Uri.EscapeDataString(buscar)}";
        if (!string.IsNullOrWhiteSpace(categoria)) url += $"&categoria={Uri.EscapeDataString(categoria)}";
        if (!string.IsNullOrWhiteSpace(estado)) url += $"&estado={Uri.EscapeDataString(estado)}";
        return await authClient.GetAsync(url);
    }

    public static async Task<System.Text.Json.JsonElement> ImportarElementosAsync(HttpClient authClient, string csvContent, string contentType = "text/csv")
    {
        using var form = new System.Net.Http.MultipartFormDataContent();
        var bytes = System.Text.Encoding.UTF8.GetBytes(csvContent);
        var fileContent = new System.Net.Http.ByteArrayContent(bytes);
        fileContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
        form.Add(fileContent, "file", "elementos.csv");
        var response = await authClient.PostAsync("/api/elementos/import", form);
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode && response.StatusCode != System.Net.HttpStatusCode.BadRequest)
            throw new InvalidOperationException($"ImportarElementos fallo {(int)response.StatusCode} {body}");
        return System.Text.Json.JsonDocument.Parse(body).RootElement.Clone();
    }

    public static async Task<System.Net.Http.HttpResponseMessage> ImportarElementosConRespuestaAsync(HttpClient authClient, string csvContent, string contentType = "text/csv")
    {
        using var form = new System.Net.Http.MultipartFormDataContent();
        var bytes = System.Text.Encoding.UTF8.GetBytes(csvContent);
        var fileContent = new System.Net.Http.ByteArrayContent(bytes);
        fileContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
        form.Add(fileContent, "file", "elementos.csv");
        return await authClient.PostAsync("/api/elementos/import", form);
    }

    // Delegados catalog público / favoritos / métricas

    public static async Task<System.Text.Json.JsonElement> SeleccionarFavoritosAsync(HttpClient participantClient, List<int> elementoIds)
    {
        var payload = new { elemento_ids = elementoIds };
        var resp = await participantClient.PostAsJsonAsync("/api/participantes/me/favoritos", payload);
        var body = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"SeleccionarFavoritos fallo {(int)resp.StatusCode} {body}");
        return System.Text.Json.JsonDocument.Parse(body).RootElement.Clone();
    }

    public static async Task<System.Net.Http.HttpResponseMessage> SeleccionarFavoritosConRespuestaAsync(HttpClient participantClient, List<int> elementoIds)
    {
        var payload = new { elemento_ids = elementoIds };
        return await participantClient.PostAsJsonAsync("/api/participantes/me/favoritos", payload);
    }

    public static async Task<System.Text.Json.JsonElement> ListarFavoritosAsync(HttpClient participantClient)
    {
        var resp = await participantClient.GetAsync("/api/participantes/me/favoritos");
        resp.EnsureSuccessStatusCode();
        return await TestData.ReadJson(resp);
    }

    public static async Task<System.Net.Http.HttpResponseMessage> ListarFavoritosConRespuestaAsync(HttpClient participantClient)
    {
        return await participantClient.GetAsync("/api/participantes/me/favoritos");
    }

    public static async Task<System.Text.Json.JsonElement> ListarCatalogoPublicoAsync(HttpClient participantClient, int eventoId, string? buscar = null, string? categoria = null, int page = 1, int pageSize = 20)
    {
        var url = $"/api/eventos/{eventoId}/catalogo?page={page}&pageSize={pageSize}";
        if (!string.IsNullOrWhiteSpace(buscar)) url += $"&buscar={Uri.EscapeDataString(buscar)}";
        if (!string.IsNullOrWhiteSpace(categoria)) url += $"&categoria={Uri.EscapeDataString(categoria)}";
        var resp = await participantClient.GetAsync(url);
        resp.EnsureSuccessStatusCode();
        return await TestData.ReadJson(resp);
    }

    public static async Task<System.Net.Http.HttpResponseMessage> ListarCatalogoConRespuestaAsync(HttpClient participantClient, int eventoId, string? buscar = null, string? categoria = null, int page = 1, int pageSize = 20)
    {
        var url = $"/api/eventos/{eventoId}/catalogo?page={page}&pageSize={pageSize}";
        if (!string.IsNullOrWhiteSpace(buscar)) url += $"&buscar={Uri.EscapeDataString(buscar)}";
        if (!string.IsNullOrWhiteSpace(categoria)) url += $"&categoria={Uri.EscapeDataString(categoria)}";
        return await participantClient.GetAsync(url);
    }

    public static async Task<System.Net.Http.HttpResponseMessage> RegistrarImpresionConRespuestaAsync(HttpClient participantClient, int elementoId)
    {
        return await participantClient.PostAsync($"/api/participantes/me/elementos/{elementoId}/impresion", null);
    }

    public static async Task<System.Net.Http.HttpResponseMessage> RegistrarClickConRespuestaAsync(HttpClient participantClient, int elementoId)
    {
        return await participantClient.PostAsync($"/api/participantes/me/elementos/{elementoId}/click", null);
    }

    public static async Task<System.Text.Json.JsonElement> ObtenerMetricasAsync(HttpClient authClient, int eventoId)
    {
        var resp = await authClient.GetAsync($"/api/eventos/{eventoId}/metricas/catalogo");
        resp.EnsureSuccessStatusCode();
        return await TestData.ReadJson(resp);
    }

    public static async Task<System.Net.Http.HttpResponseMessage> ObtenerMetricasConRespuestaAsync(HttpClient authClient, int eventoId)
    {
        return await authClient.GetAsync($"/api/eventos/{eventoId}/metricas/catalogo");
    }

    public static async Task<System.Net.Http.HttpResponseMessage> ExportarMetricasConRespuestaAsync(HttpClient authClient, int eventoId, string format = "csv")
    {
        return await authClient.GetAsync($"/api/eventos/{eventoId}/metricas/catalogo/export?format={format}");
    }

    public static async Task<System.Text.Json.JsonElement> EliminarFavoritosConRespuestaRawAsync(HttpClient participantClient)
    {
        var resp = await participantClient.DeleteAsync("/api/participantes/me/favoritos");
        // not EnsureSuccess, caller checks 204/409
        return await TestData.ReadJson(resp);
    }

    // --- Helpers de media (task 5.1) ---

    public static byte[] GenerarJpegValido(int ancho = 100, int alto = 100)
    {
        ancho = Math.Clamp(ancho, 10, 4000);
        alto = Math.Clamp(alto, 10, 4000);
        using var img = new SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgba32>(ancho, alto);
        img.ProcessPixelRows(accessor =>
        {
            for (int y = 0; y < accessor.Height; y++)
            {
                var row = accessor.GetRowSpan(y);
                for (int x = 0; x < row.Length; x++) row[x] = new SixLabors.ImageSharp.PixelFormats.Rgba32(120, 180, 200, 255);
            }
        });
        using var ms = new MemoryStream();
        img.Save(ms, new SixLabors.ImageSharp.Formats.Jpeg.JpegEncoder { Quality = 80 });
        return ms.ToArray();
    }

    public static byte[] GenerarPngValido(int ancho = 100, int alto = 100)
    {
        ancho = Math.Clamp(ancho, 10, 4000);
        alto = Math.Clamp(alto, 10, 4000);
        using var img = new SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgba32>(ancho, alto);
        img.ProcessPixelRows(accessor =>
        {
            for (int y = 0; y < accessor.Height; y++)
            {
                var row = accessor.GetRowSpan(y);
                for (int x = 0; x < row.Length; x++) row[x] = new SixLabors.ImageSharp.PixelFormats.Rgba32(100, 150, 100, 255);
            }
        });
        using var ms = new MemoryStream();
        img.Save(ms, new SixLabors.ImageSharp.Formats.Png.PngEncoder());
        return ms.ToArray();
    }

    public static byte[] GenerarWebPValido(int ancho = 100, int alto = 100)
    {
        ancho = Math.Clamp(ancho, 10, 4000);
        alto = Math.Clamp(alto, 10, 4000);
        using var img = new SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgba32>(ancho, alto);
        img.ProcessPixelRows(accessor =>
        {
            for (int y = 0; y < accessor.Height; y++)
            {
                var row = accessor.GetRowSpan(y);
                for (int x = 0; x < row.Length; x++) row[x] = new SixLabors.ImageSharp.PixelFormats.Rgba32(180, 120, 120, 255);
            }
        });
        using var ms = new MemoryStream();
        img.Save(ms, new SixLabors.ImageSharp.Formats.Webp.WebpEncoder { Quality = 80 });
        return ms.ToArray();
    }

    public static async Task<System.Net.Http.HttpResponseMessage> SubirMediaConRespuestaAsync(HttpClient authClient, byte[] fileBytes, string fileName, string contentType, string tipo, int? entidadId = null)
    {
        using var form = new System.Net.Http.MultipartFormDataContent();
        var fileContent = new System.Net.Http.ByteArrayContent(fileBytes);
        fileContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
        form.Add(fileContent, "file", fileName);
        form.Add(new System.Net.Http.StringContent(tipo), "tipo");
        if (entidadId.HasValue)
            form.Add(new System.Net.Http.StringContent(entidadId.Value.ToString()), "entidad_id");
        return await authClient.PostAsync("/api/media/upload", form);
    }

    public static async Task<System.Text.Json.JsonElement> SubirMediaAsync(HttpClient authClient, byte[] fileBytes, string fileName, string contentType, string tipo, int? entidadId = null)
    {
        var resp = await SubirMediaConRespuestaAsync(authClient, fileBytes, fileName, contentType, tipo, entidadId);
        var body = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"SubirMedia fallo {(int)resp.StatusCode} {body} file={fileName} tipo={tipo} entidadId={entidadId}");
        return System.Text.Json.JsonDocument.Parse(body).RootElement.Clone();
    }

    public static async Task<System.Net.Http.HttpResponseMessage> ListarMediaConRespuestaAsync(HttpClient authClient, string? tipo = null, int? entidadId = null, string? buscar = null, int page = 1, int pageSize = 20)
    {
        var url = $"/api/media?page={page}&pageSize={pageSize}";
        if (!string.IsNullOrWhiteSpace(tipo)) url += $"&tipo={Uri.EscapeDataString(tipo)}";
        if (entidadId.HasValue) url += $"&entidad_id={entidadId.Value}";
        if (!string.IsNullOrWhiteSpace(buscar)) url += $"&buscar={Uri.EscapeDataString(buscar)}";
        return await authClient.GetAsync(url);
    }

    public static async Task<System.Text.Json.JsonElement> ListarMediaAsync(HttpClient authClient, string? tipo = null, int? entidadId = null, string? buscar = null, int page = 1, int pageSize = 20)
    {
        var resp = await ListarMediaConRespuestaAsync(authClient, tipo, entidadId, buscar, page, pageSize);
        resp.EnsureSuccessStatusCode();
        return await TestData.ReadJson(resp);
    }

    public static async Task<System.Net.Http.HttpResponseMessage> EliminarMediaConRespuestaAsync(HttpClient authClient, int mediaId)
    {
        return await authClient.DeleteAsync($"/api/media/{mediaId}");
    }

    public static async Task EliminarMediaAsync(HttpClient authClient, int mediaId)
    {
        var resp = await EliminarMediaConRespuestaAsync(authClient, mediaId);
        var body = await resp.Content.ReadAsStringAsync();
        if (resp.StatusCode != System.Net.HttpStatusCode.NoContent)
            throw new InvalidOperationException($"EliminarMedia fallo {(int)resp.StatusCode} {body} mediaId={mediaId}");
    }

    // Alias requerido por spec: EliminarMediaAsync ya existe como Task sin retorno; provee wrapper con HttpResponseMessage si se necesita verificar 404
    public static Task<System.Net.Http.HttpResponseMessage> EliminarMediaAsyncConRespuesta(HttpClient authClient, int mediaId)
        => EliminarMediaConRespuestaAsync(authClient, mediaId);

    public static async Task<System.Net.Http.HttpResponseMessage> SubirImagenAElementoConRespuestaAsync(HttpClient authClient, int elementoId, byte[] fileBytes, string fileName, string contentType)
    {
        using var form = new System.Net.Http.MultipartFormDataContent();
        var fileContent = new System.Net.Http.ByteArrayContent(fileBytes);
        fileContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
        form.Add(fileContent, "file", fileName);
        return await authClient.PostAsync($"/api/elementos/{elementoId}/imagenes", form);
    }

    public static async Task<System.Text.Json.JsonElement> SubirImagenAElementoAsync(HttpClient authClient, int elementoId, byte[] fileBytes, string fileName, string contentType)
    {
        var resp = await SubirImagenAElementoConRespuestaAsync(authClient, elementoId, fileBytes, fileName, contentType);
        var body = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"SubirImagenAElemento fallo {(int)resp.StatusCode} {body} elementoId={elementoId}");
        return System.Text.Json.JsonDocument.Parse(body).RootElement.Clone();
    }

    public static async Task<System.Text.Json.JsonElement> CrearElementoConImagenAsync(HttpClient authClient, byte[] fileBytes, string fileName, string contentType, string? nombre = null, string? categoria = null, List<string>? imagenes = null)
    {
        var creado = await CrearElementoAsync(authClient, nombre, categoria: categoria, imagenes: imagenes);
        int elementoId = 0;
        if (creado.TryGetProperty("id", out var idEl)) elementoId = idEl.GetInt32();
        else if (creado.TryGetProperty("Id", out var idEl2)) elementoId = idEl2.GetInt32();
        else throw new InvalidOperationException($"CrearElementoConImagen: no se obtuvo id de {creado}");

        var mediaJson = await SubirImagenAElementoAsync(authClient, elementoId, fileBytes, fileName, contentType);
        // Retorna elemento actualizado (GET) para verificar imagenes resueltas
        var getResp = await authClient.GetAsync($"/api/elementos/{elementoId}");
        getResp.EnsureSuccessStatusCode();
        return await TestData.ReadJson(getResp);
    }

    public static async Task<System.Net.Http.HttpResponseMessage> SubirImagenAPreguntaConRespuestaAsync(HttpClient authClient, int preguntaId, byte[] fileBytes, string fileName, string contentType)
    {
        using var form = new System.Net.Http.MultipartFormDataContent();
        var fileContent = new System.Net.Http.ByteArrayContent(fileBytes);
        fileContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
        form.Add(fileContent, "file", fileName);
        return await authClient.PostAsync($"/api/preguntas/{preguntaId}/imagen", form);
    }

    public static async Task<System.Text.Json.JsonElement> SubirImagenAPreguntaAsync(HttpClient authClient, int preguntaId, byte[] fileBytes, string fileName, string contentType)
    {
        var resp = await SubirImagenAPreguntaConRespuestaAsync(authClient, preguntaId, fileBytes, fileName, contentType);
        var body = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"SubirImagenAPregunta fallo {(int)resp.StatusCode} {body} preguntaId={preguntaId}");
        return System.Text.Json.JsonDocument.Parse(body).RootElement.Clone();
    }

    public static async Task<System.Net.Http.HttpResponseMessage> EliminarImagenPreguntaConRespuestaAsync(HttpClient authClient, int preguntaId)
    {
        return await authClient.DeleteAsync($"/api/preguntas/{preguntaId}/imagen");
    }

    public static async Task<System.Net.Http.HttpResponseMessage> ReordenarImagenesConRespuestaAsync(HttpClient authClient, int elementoId, List<int> mediaIds)
    {
        var payload = new { media_ids = mediaIds };
        return await authClient.PutAsJsonAsync($"/api/elementos/{elementoId}/imagenes/orden", payload);
    }

    public static async Task<System.Text.Json.JsonElement> ReordenarImagenesAsync(HttpClient authClient, int elementoId, List<int> mediaIds)
    {
        var resp = await ReordenarImagenesConRespuestaAsync(authClient, elementoId, mediaIds);
        var body = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"ReordenarImagenes fallo {(int)resp.StatusCode} {body}");
        return System.Text.Json.JsonDocument.Parse(body).RootElement.Clone();
    }

    public static async Task<System.Text.Json.JsonElement> ObtenerMediaAsync(HttpClient authClient, int mediaId)
    {
        var resp = await authClient.GetAsync($"/api/media/{mediaId}");
        resp.EnsureSuccessStatusCode();
        return await TestData.ReadJson(resp);
    }
}
