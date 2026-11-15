using System.Text.Json;
using System.Text.Json.Serialization;
using LiveContest.Api;
using LiveContest.Api.HealthChecks;
using LiveContest.Core.Interfaces;
using LiveContest.Infrastructure.Data;
using LiveContest.Infrastructure.Services;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");

builder.Services.AddScoped<ICurrentOrganizadorAccessor, CurrentOrganizadorAccessor>();

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseNpgsql(connectionString));

builder.Services.AddScoped<IOrganizadorService, OrganizadorService>();
builder.Services.AddScoped<IEventoService, EventoService>();

var frontendUrl = builder.Configuration["FRONTEND_URL"] ?? "http://localhost:3000";
builder.Services.AddCors(options =>
    options.AddDefaultPolicy(policy =>
        policy.WithOrigins(frontendUrl)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials()));

builder.Services.AddControllers()
    .AddJsonOptions(options =>
        options.JsonSerializerOptions.Converters.Add(
            new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower)));
builder.Services.Configure<ApiBehaviorOptions>(options =>
{
    options.InvalidModelStateResponseFactory = context =>
    {
        var details = context.ModelState
            .Where(kv => kv.Value?.Errors.Count > 0)
            .ToDictionary(
                kv => kv.Key,
                kv => kv.Value!.Errors.Select(e => e.ErrorMessage).ToArray());

        return new BadRequestObjectResult(
            new ApiError("datos_invalidos", "Datos invalidos", details));
    };
});
builder.Services.AddOpenApi();

builder.Services.AddHealthChecks()
    .AddCheck<DbHealthCheck>("postgres");

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    if (db.Database.IsRelational())
    {
        db.Database.Migrate();
    }
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();
app.UseRouting();

// ponytail: tenant context via header until real auth lands.
app.Use(async (context, next) =>
{
    if (int.TryParse(context.Request.Headers["X-Organizador-Id"], out var organizadorId))
    {
        context.RequestServices.GetRequiredService<ICurrentOrganizadorAccessor>().OrganizadorId =
            organizadorId;
    }

    await next();
});

app.UseCors();
app.UseAuthorization();

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = _ => true });

app.MapControllers();

app.Run();

public partial class Program;
