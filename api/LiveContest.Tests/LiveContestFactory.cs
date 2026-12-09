using LiveContest.Core.Interfaces;
using LiveContest.Infrastructure.Data;
using LiveContest.Infrastructure.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LiveContest.Tests;

public class LiveContestFactory : WebApplicationFactory<Program>
{
    private readonly string _dbName = $"livecontest-tests-{Guid.NewGuid()}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        // Configurar JWT y demás via UseSetting y ConfigureAppConfiguration para asegurar que Program.cs las lea correctamente
        builder.UseSetting("JWT_KEY", "test-jwt-key-at-least-32-bytes-long-test-key");
        builder.UseSetting("JWT_ISSUER", "LiveContest");
        builder.UseSetting("JWT_AUDIENCE", "LiveContest");
        builder.UseSetting("RATE_LIMIT_LOGIN", "10");
        builder.UseSetting("RATE_LIMIT_REGISTRO", "5");
        builder.UseSetting("RATE_LIMIT_PARTICIPANT_REGISTRO", "20");
        builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] =
                    "Host=localhost;Database=livecontest_tests;Username=test;Password=test",
                ["JWT_KEY"] = "test-jwt-key-at-least-32-bytes-long-test-key",
                ["JWT_ISSUER"] = "LiveContest",
                ["JWT_AUDIENCE"] = "LiveContest",
                ["RATE_LIMIT_LOGIN"] = "10",
                ["RATE_LIMIT_REGISTRO"] = "5",
                ["RATE_LIMIT_PARTICIPANT_REGISTRO"] = "20",
                ["SEED_ORGANIZADOR_EMAIL"] = "organizador@test.com",
                ["SEED_ORGANIZADOR_PASSWORD"] = "Password123!",
                ["SEED_ORGANIZADOR_SLUG"] = "demo",
                ["SEED_ADMIN_EMAIL"] = "admin@livecontest.com",
                ["SEED_ADMIN_PASSWORD"] = "AdminPass123!"
            }));
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<ApplicationDbContext>>();
            services.RemoveAll<ApplicationDbContext>();
            services.AddDbContext<ApplicationDbContext>(options =>
                options.UseInMemoryDatabase(_dbName));
            services.RemoveAll<IImageStorageService>();
            services.AddSingleton<IImageStorageService, InMemoryImageStorageService>();
        });
    }
}
