using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using LiveContest.Core.DTOs.Auth;
using LiveContest.Core.Exceptions;
using LiveContest.Core.Interfaces;
using LiveContest.Infrastructure.Data;
using LiveContest.Infrastructure.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LiveContest.Tests;

public class AuthServiceTests
{
    private const string JwtKey = "test-key-with-at-least-32-bytes-length!!";

    [Theory]
    [InlineData("corta1")]
    [InlineData("solamenteletras")]
    public void Password_invalida_falla_validacion(string password)
    {
        var request = new RegistroOrganizadorRequest
        {
            Nombre = "Ukiyo",
            Slug = "ukiyo",
            Email = "hola@ukiyo.test",
            Password = password
        };

        var resultados = new List<ValidationResult>();
        var valida = Validator.TryValidateObject(
            request, new ValidationContext(request), resultados, validateAllProperties: true);

        Assert.False(valida);
    }

    [Fact]
    public async Task Registro_y_login_emiten_claims_esperados()
    {
        using var provider = await CrearProviderAsync();
        using var scope = provider.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IAuthService>();

        var usuario = await service.RegistroAsync(new RegistroOrganizadorRequest
        {
            Nombre = "Ukiyo",
            Slug = "ukiyo",
            Email = "hola@ukiyo.test",
            Password = "Password1"
        });

        Assert.True(usuario.OrganizadorId > 0);
        Assert.Equal("Organizador", usuario.Role);

        var login = await service.LoginAsync(new LoginRequest
        {
            Email = "hola@ukiyo.test",
            Password = "Password1"
        });

        Assert.NotNull(login);
        Assert.True(login!.ExpiraEn > DateTime.UtcNow);

        var payload = LeerPayload(login.Token);
        Assert.Equal(usuario.Id, payload.GetProperty("sub").GetString());
        Assert.Equal("hola@ukiyo.test", payload.GetProperty("email").GetString());
        Assert.Equal("Organizador", payload.GetProperty("role").GetString());
        Assert.Equal(
            usuario.OrganizadorId!.Value.ToString(),
            payload.GetProperty("organizador_id").GetString());
    }

    [Fact]
    public async Task Registro_rechaza_email_y_slug_duplicados()
    {
        using var provider = await CrearProviderAsync();
        using var scope = provider.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IAuthService>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        await service.RegistroAsync(NuevoRegistro("ukiyo", "hola@ukiyo.test"));

        await Assert.ThrowsAsync<EmailDuplicadoException>(() =>
            service.RegistroAsync(NuevoRegistro("otro", "hola@ukiyo.test")));

        await Assert.ThrowsAsync<SlugDuplicadoException>(() =>
            service.RegistroAsync(NuevoRegistro("ukiyo", "otro@ukiyo.test")));

        Assert.Equal(1, await db.Organizadores.CountAsync());
        Assert.Equal(1, await db.Users.CountAsync());
    }

    [Fact]
    public async Task Registro_hace_rollback_si_falla_despues_de_crear_la_cuenta()
    {
        using var provider = await CrearProviderAsync();
        using var scope = provider.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IAuthService>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();

        await roleManager.DeleteAsync((await roleManager.FindByNameAsync("Organizador"))!);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.RegistroAsync(NuevoRegistro("ukiyo", "hola@ukiyo.test")));

        Assert.Null(await userManager.FindByEmailAsync("hola@ukiyo.test"));
        Assert.Equal(0, await db.Organizadores.CountAsync());
    }

    [Fact]
    public async Task Login_bloquea_la_cuenta_tras_cinco_fallos()
    {
        using var provider = await CrearProviderAsync();
        using var scope = provider.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IAuthService>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();

        await service.RegistroAsync(NuevoRegistro("ukiyo", "hola@ukiyo.test"));

        for (var i = 0; i < 5; i++)
        {
            var fallido = await service.LoginAsync(new LoginRequest
            {
                Email = "hola@ukiyo.test",
                Password = "Password2"
            });
            Assert.Null(fallido);
        }

        var user = await userManager.FindByEmailAsync("hola@ukiyo.test");
        Assert.True(await userManager.IsLockedOutAsync(user!));

        var bloqueado = await service.LoginAsync(new LoginRequest
        {
            Email = "hola@ukiyo.test",
            Password = "Password1"
        });
        Assert.Null(bloqueado);
    }

    [Fact]
    public async Task Login_rechaza_organizador_inactivo()
    {
        using var provider = await CrearProviderAsync();
        using var scope = provider.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IAuthService>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        await service.RegistroAsync(NuevoRegistro("ukiyo", "hola@ukiyo.test"));

        var organizador = await db.Organizadores.SingleAsync();
        organizador.Activo = false;
        await db.SaveChangesAsync();

        var inactivo = await service.LoginAsync(new LoginRequest
        {
            Email = "hola@ukiyo.test",
            Password = "Password1"
        });
        Assert.Null(inactivo);

        organizador.Activo = true;
        await db.SaveChangesAsync();

        var activo = await service.LoginAsync(new LoginRequest
        {
            Email = "hola@ukiyo.test",
            Password = "Password1"
        });
        Assert.NotNull(activo);
    }

    private static RegistroOrganizadorRequest NuevoRegistro(string slug, string email) => new()
    {
        Nombre = $"Organizador {slug}",
        Slug = slug,
        Email = email,
        Password = "Password1"
    };

    private static JsonElement LeerPayload(string token)
    {
        var part = token.Split('.')[1].Replace('-', '+').Replace('_', '/');
        part = part.PadRight(part.Length + (4 - part.Length % 4) % 4, '=');
        return JsonDocument.Parse(Convert.FromBase64String(part)).RootElement.Clone();
    }

    private static async Task<ServiceProvider> CrearProviderAsync()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["JWT_KEY"] = JwtKey,
                ["JWT_ISSUER"] = "LiveContest",
                ["JWT_AUDIENCE"] = "LiveContest"
            })
            .Build();

        var services = new ServiceCollection();
        var dbName = $"auth-tests-{Guid.NewGuid()}";
        services.AddSingleton<IConfiguration>(config);
        services.AddHttpContextAccessor();
        services.AddSingleton<ICurrentOrganizadorAccessor>(new CurrentOrganizadorAccessor(
            new Microsoft.AspNetCore.Http.HttpContextAccessor()));
        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseInMemoryDatabase(dbName));
        services.AddIdentityCore<IdentityUser>(options =>
            {
                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = true;
                options.Password.RequireUppercase = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                options.Lockout.AllowedForNewUsers = true;
            })
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<ApplicationDbContext>()
            .AddSignInManager();
        services.AddAuthentication();
        services.AddScoped<IAuthService, AuthService>();

        var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var role = await roleManager.CreateAsync(new IdentityRole("Organizador"));
        Assert.True(role.Succeeded, string.Join(", ", role.Errors.Select(e => e.Description)));

        return provider;
    }
}
