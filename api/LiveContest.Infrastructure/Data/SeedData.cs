using LiveContest.Core.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LiveContest.Infrastructure.Data;

public static class SeedData
{
    public static async Task InicializarAsync(
        IServiceProvider services, IConfiguration configuration, CancellationToken ct = default)
    {
        var db = services.GetRequiredService<ApplicationDbContext>();
        var userManager = services.GetRequiredService<UserManager<IdentityUser>>();
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();

        foreach (var role in new[] { "Organizador", "PlatformAdmin" })
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                Ensure(await roleManager.CreateAsync(new IdentityRole(role)), $"crear rol {role}");
            }
        }

        if (await userManager.Users.AnyAsync(ct))
        {
            return;
        }

        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(ct)
            : null;

        var organizadorEmail = Config(configuration, "SEED_ORGANIZADOR_EMAIL", "organizador@test.com")
            .Trim().ToLowerInvariant();
        var organizadorPassword = configuration["SEED_ORGANIZADOR_PASSWORD"];
if (string.IsNullOrWhiteSpace(organizadorPassword))
{
    throw new InvalidOperationException("SEED_ORGANIZADOR_PASSWORD no esta configurada. Definirla en .env antes de iniciar.");
}
        var organizadorNombre = Config(configuration, "SEED_ORGANIZADOR_NOMBRE", "Organizador Demo");
        var organizadorSlug = Config(configuration, "SEED_ORGANIZADOR_SLUG", "demo").Trim();

        var organizadorUser = await CrearUsuarioAsync(
            userManager, organizadorEmail, organizadorPassword, "Organizador");

        var now = DateTime.UtcNow;
        db.Organizadores.Add(new Organizador
        {
            UserId = organizadorUser.Id,
            Activo = true,
            Nombre = organizadorNombre.Trim(),
            Slug = organizadorSlug,
            ContactoEmail = organizadorEmail,
            CreatedAt = now,
            UpdatedAt = now
        });
        await db.SaveChangesAsync(ct);

        var adminEmail = Config(configuration, "SEED_ADMIN_EMAIL", "admin@livecontest.com")
            .Trim().ToLowerInvariant();
        var adminPassword = configuration["SEED_ADMIN_PASSWORD"];
if (string.IsNullOrWhiteSpace(adminPassword))
{
    throw new InvalidOperationException("SEED_ADMIN_PASSWORD no esta configurada. Definirla en .env antes de iniciar.");
}
        await CrearUsuarioAsync(userManager, adminEmail, adminPassword, "PlatformAdmin");

        if (transaction is not null)
        {
            await transaction.CommitAsync(ct);
        }
    }

    private static async Task<IdentityUser> CrearUsuarioAsync(
        UserManager<IdentityUser> userManager, string email, string password, string role)
    {
        var user = new IdentityUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            LockoutEnabled = true
        };

        Ensure(await userManager.CreateAsync(user, password), $"crear usuario {email}");
        Ensure(await userManager.AddToRoleAsync(user, role), $"asignar rol {role} a {email}");
        return user;
    }

    private static void Ensure(IdentityResult result, string accion)
    {
        if (!result.Succeeded)
        {
            var errores = string.Join("; ", result.Errors.Select(e => e.Description));
            throw new InvalidOperationException($"Seed fallido al {accion}: {errores}");
        }
    }

    private static string Config(IConfiguration configuration, string key, string fallback)
    {
        var value = configuration[key];
        return string.IsNullOrWhiteSpace(value) ? fallback : value;
    }
}
