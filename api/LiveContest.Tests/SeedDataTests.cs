using LiveContest.Core.DTOs.Auth;
using LiveContest.Core.Interfaces;
using LiveContest.Infrastructure.Data;
using LiveContest.Infrastructure.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LiveContest.Tests;

public class SeedDataTests
{
    [Fact]
    public async Task Seed_crea_roles_usuarios_y_es_idempotente()
    {
        using var provider = CrearProvider();
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;
        var config = services.GetRequiredService<IConfiguration>();

        await SeedData.InicializarAsync(services, config);
        await SeedData.InicializarAsync(services, config);

        var db = services.GetRequiredService<ApplicationDbContext>();
        var userManager = services.GetRequiredService<UserManager<IdentityUser>>();
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();

        Assert.Equal(2, await userManager.Users.CountAsync());
        Assert.Equal(1, await db.Organizadores.CountAsync());
        Assert.True(await roleManager.RoleExistsAsync("Organizador"));
        Assert.True(await roleManager.RoleExistsAsync("PlatformAdmin"));

        var auth = services.GetRequiredService<IAuthService>();
        Assert.NotNull(await auth.LoginAsync(new LoginRequest
        {
            Email = "organizador@test.com",
            Password = "Password123!"
        }));
        Assert.NotNull(await auth.LoginAsync(new LoginRequest
        {
            Email = "admin@livecontest.com",
            Password = "AdminPass123!"
        }));
    }

    private static ServiceProvider CrearProvider()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["JWT_KEY"] = "test-key-with-at-least-32-bytes-length!!",
                ["JWT_ISSUER"] = "LiveContest",
                ["JWT_AUDIENCE"] = "LiveContest",
                ["SEED_ORGANIZADOR_EMAIL"] = "organizador@test.com",
                ["SEED_ORGANIZADOR_PASSWORD"] = "Password123!",
                ["SEED_ORGANIZADOR_NOMBRE"] = "Organizador Demo",
                ["SEED_ORGANIZADOR_SLUG"] = "demo",
                ["SEED_ADMIN_EMAIL"] = "admin@livecontest.com",
                ["SEED_ADMIN_PASSWORD"] = "AdminPass123!"
            })
            .Build();

        var services = new ServiceCollection();
        var dbName = $"seed-tests-{Guid.NewGuid()}";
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

        return services.BuildServiceProvider();
    }
}
