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
}
