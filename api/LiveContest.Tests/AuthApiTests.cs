using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using LiveContest.Core.DTOs.Auth;
using LiveContest.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LiveContest.Tests;

public class AuthApiTests
{
    [Fact]
    public async Task Registro_login_me_y_401_sin_token()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();

        var registro = await client.PostAsJsonAsync("/api/auth/registro", new
        {
            nombre = "Auth Ukiyo",
            slug = "auth-ukiyo",
            email = "auth@ukiyo.test",
            password = "Password1"
        });
        Assert.True(
            registro.StatusCode == HttpStatusCode.Created,
            await registro.Content.ReadAsStringAsync());
        var usuario = await registro.Content.ReadFromJsonAsync<UsuarioResponse>();
        Assert.NotNull(usuario);
        Assert.True(usuario!.OrganizadorId > 0);

        var token = await Login(client, "auth@ukiyo.test", "Password1");

        using var meRequest = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        meRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var me = await client.SendAsync(meRequest);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        var perfil = await me.Content.ReadFromJsonAsync<UsuarioResponse>();
        Assert.Equal("auth@ukiyo.test", perfil!.Email);
        Assert.Equal("Organizador", perfil.Role);
        Assert.Equal(usuario.OrganizadorId, perfil.OrganizadorId);

        var sinToken = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, sinToken.StatusCode);
    }

    [Fact]
    public async Task Login_con_credenciales_del_seed()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();

        await Login(client, "organizador@test.com", "Password123!");
        await Login(client, "admin@livecontest.com", "AdminPass123!");
    }

    [Fact]
    public async Task Lockout_bloquea_tras_cinco_fallos()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();

        await client.PostAsJsonAsync("/api/auth/registro", new
        {
            nombre = "Lockout",
            slug = "lockout",
            email = "lockout@test.local",
            password = "Password1"
        });

        for (var i = 0; i < 5; i++)
        {
            var fallido = await client.PostAsJsonAsync("/api/auth/login", new
            {
                email = "lockout@test.local",
                password = "Password2"
            });
            Assert.Equal(HttpStatusCode.Unauthorized, fallido.StatusCode);
        }

        var bloqueado = await client.PostAsJsonAsync("/api/auth/login", new
        {
            email = "lockout@test.local",
            password = "Password1"
        });
        Assert.Equal(HttpStatusCode.Unauthorized, bloqueado.StatusCode);
    }

    [Fact]
    public async Task Login_rechaza_organizador_inactivo()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();

        await client.PostAsJsonAsync("/api/auth/registro", new
        {
            nombre = "Inactivo",
            slug = "inactivo",
            email = "inactivo@test.local",
            password = "Password1"
        });

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var organizador = await db.Organizadores.SingleAsync(o => o.ContactoEmail == "inactivo@test.local");
            organizador.Activo = false;
            await db.SaveChangesAsync();
        }

        var inactivo = await client.PostAsJsonAsync("/api/auth/login", new
        {
            email = "inactivo@test.local",
            password = "Password1"
        });
        Assert.Equal(HttpStatusCode.Unauthorized, inactivo.StatusCode);
    }

    [Fact]
    public async Task Login_devuelve_429_al_exceder_el_limite()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();

        HttpResponseMessage response = null!;
        for (var i = 0; i < 11; i++)
        {
            response = await client.PostAsJsonAsync("/api/auth/login", new
            {
                email = "nadie@test.local",
                password = "Password1"
            });
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.NotNull(response.Headers.RetryAfter);
    }

    [Fact]
    public async Task Registro_devuelve_429_al_exceder_el_limite()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();

        HttpResponseMessage response = null!;
        for (var i = 0; i < 6; i++)
        {
            response = await client.PostAsJsonAsync("/api/auth/registro", new
            {
                nombre = $"Rate {i}",
                slug = $"rate-{i}",
                email = $"rate-{i}@test.local",
                password = "Password1"
            });
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.False(await db.Organizadores.AnyAsync(o => o.ContactoEmail == "rate-5@test.local"));
    }

    private static async Task<string> Login(HttpClient client, string email, string password)
    {
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(auth);
        return auth!.Token;
    }
}
