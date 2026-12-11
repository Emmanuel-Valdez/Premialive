using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Threading.RateLimiting;
using LiveContest.Api;
using LiveContest.Api.Auth;
using LiveContest.Api.HealthChecks;
using LiveContest.Api.Hubs;
using LiveContest.Core.Interfaces;
using LiveContest.Infrastructure.Data;
using LiveContest.Infrastructure.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");

var jwtKey = builder.Configuration["JWT_KEY"];
if (string.IsNullOrWhiteSpace(jwtKey))
{
    if (builder.Environment.IsEnvironment("Testing"))
    {
        jwtKey = "dev-only-livecontest-jwt-key-change-me";
    }
    else
    {
        throw new InvalidOperationException("JWT_KEY no esta configurada.");
    }
}

if (Encoding.UTF8.GetByteCount(jwtKey) < 32)
{
    throw new InvalidOperationException("JWT_KEY debe tener al menos 32 bytes.");
}

builder.Configuration["JWT_KEY"] = jwtKey;

var jwtIssuer = builder.Configuration["JWT_ISSUER"] ?? "LiveContest";
var jwtAudience = builder.Configuration["JWT_AUDIENCE"] ?? "LiveContest";
var loginLimit = LeerLimite(builder.Configuration["RATE_LIMIT_LOGIN"], 10);
var registroLimit = LeerLimite(builder.Configuration["RATE_LIMIT_REGISTRO"], 5);
var participanteRegistroLimit = LeerLimite(builder.Configuration["RATE_LIMIT_PARTICIPANT_REGISTRO"], 20);
var mediaUploadLimit = LeerLimite(builder.Configuration["RATE_LIMIT_MEDIA_UPLOAD"], 20);

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentOrganizadorAccessor, CurrentOrganizadorAccessor>();

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseNpgsql(connectionString));

builder.Services
    .AddIdentityCore<IdentityUser>(options =>
    {
        options.Password.RequiredLength = 8;
        options.Password.RequireDigit = true;
        options.Password.RequireUppercase = false;
        options.Password.RequireLowercase = false;
        options.Password.RequireNonAlphanumeric = false;
        options.User.RequireUniqueEmail = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        options.Lockout.AllowedForNewUsers = true;
    })
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddSignInManager();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtIssuer,
            ValidateAudience = true,
            ValidAudience = jwtAudience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero,
            RoleClaimType = "role"
        };
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"].FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(accessToken)
                    && context.HttpContext.Request.Path.StartsWithSegments("/hub"))
                {
                    context.Token = accessToken;
                }
                return Task.CompletedTask;
            },
            OnTokenValidated = async context =>
            {
                var organizadorIdClaim = context.Principal?.FindFirst("organizador_id")?.Value;
                if (organizadorIdClaim == null)
                {
                    return;
                }

                if (!int.TryParse(organizadorIdClaim, out var organizadorId))
                {
                    return;
                }

                using var scope = context.HttpContext.RequestServices.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var org = await db.Organizadores.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(o => o.Id == organizadorId);
                if (org == null || !org.Activo)
                {
                    context.Fail("Organizador inactivo");
                }
            }
        };
    })
    // Coexistencia JWT (organizador, Bearer, Identity) + código opaco (participante, X-Participant-Code / ?codigo=)
    // ParticipantCode es esquema secundario sin interferir con CurrentOrganizadorAccessor ni con el JWT default.
    // Endpoints de participante usan [Authorize(AuthenticationSchemes = "ParticipantCode")]; organizadores usan JWT default.
    .AddScheme<AuthenticationSchemeOptions, ParticipantCodeAuthenticationHandler>(
        ParticipantCodeAuthenticationDefaults.AuthenticationScheme, null);
builder.Services.AddAuthorization();

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.AddPolicy(RateLimitPolicies.Login, context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "sin-ip",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = loginLimit,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));

    options.AddPolicy(RateLimitPolicies.Registro, context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "sin-ip",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = registroLimit,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));

    options.AddPolicy(RateLimitPolicies.ParticipanteRegistro, context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "sin-ip",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = participanteRegistroLimit,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));

    options.AddPolicy(RateLimitPolicies.MediaUpload, context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "sin-ip",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = mediaUploadLimit,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));

    options.AddPolicy(RateLimitPolicies.ContestAnswer, context =>
    {
        var ip = context.Connection.RemoteIpAddress?.ToString() ?? "sin-ip";
        var participanteIdClaim = context.User?.FindFirst("participante_id")?.Value;
        string participanteId;
        if (!string.IsNullOrWhiteSpace(participanteIdClaim))
            participanteId = participanteIdClaim;
        else if (context.Request.Query.TryGetValue("codigo", out var qv) && !string.IsNullOrWhiteSpace(qv.ToString()))
            participanteId = qv.ToString()!;
        else if (context.Request.Query.TryGetValue("access_token", out var qv2) && !string.IsNullOrWhiteSpace(qv2.ToString()))
            participanteId = qv2.ToString()!;
        else if (context.Request.Headers.TryGetValue(ParticipantCodeAuthenticationDefaults.HeaderName, out var hv) && !string.IsNullOrWhiteSpace(hv.ToString()))
            participanteId = hv.ToString()!;
        else if (context.Request.Headers.TryGetValue("X-Participant-Code", out var hv2) && !string.IsNullOrWhiteSpace(hv2.ToString()))
            participanteId = hv2.ToString()!;
        else
            participanteId = "anon";
        var key = $"{ip}:{participanteId}";
        return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 30,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        });
    });

    options.OnRejected = (context, _) =>
    {
        var retryAfter = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var value)
            ? value
            : TimeSpan.FromMinutes(1);
        context.HttpContext.Response.Headers.RetryAfter =
            Math.Ceiling(retryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
        return ValueTask.CompletedTask;
    };
});

builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownNetworks.Clear();
    o.KnownProxies.Clear();
});

builder.Services.AddScoped<IOrganizadorService, OrganizadorService>();
builder.Services.AddScoped<IEventoService, EventoService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IParticipanteService, ParticipanteService>();
builder.Services.AddScoped<IPreguntaService, PreguntaService>();
builder.Services.AddScoped<IElementoService, ElementoService>();
builder.Services.AddScoped<IFavoritoService, FavoritoService>();
builder.Services.AddScoped<IMetricaCatalogoService, MetricaCatalogoService>();
builder.Services.AddScoped<IScoringService, ScoringService>();
builder.Services.AddScoped<IRankingService, RankingService>();
builder.Services.AddScoped<IWinnerService, WinnerService>();
builder.Services.AddScoped<IConsueloService, ConsueloService>();
builder.Services.AddScoped<IPremioEntregaService, PremioEntregaService>();
builder.Services.AddSingleton<IContestStateStore, ContestStateStore>();
builder.Services.AddScoped<IContestService, ContestService>();
builder.Services.AddSignalR();
builder.Services.AddHostedService<ContestHostedService>();
if (builder.Environment.IsEnvironment("Testing"))
{
    builder.Services.AddSingleton<IImageStorageService, InMemoryImageStorageService>();
    // Para tests: notifier no-op si no hay HubContext registrado; fallback
    builder.Services.AddSingleton<IContestNotifier, LiveContest.Api.Hubs.NoOpContestNotifier>();
}
else
{
    builder.Services.AddScoped<IImageStorageService, MinioImageStorageService>();
    builder.Services.AddScoped<IContestNotifier, LiveContest.Api.Hubs.ContestHubNotifier>();
}
builder.Services.AddScoped<IImageProcessingService, ImageSharpProcessingService>();
builder.Services.AddScoped<IMediaService, MediaService>();

var frontendUrl = builder.Configuration["FRONTEND_URL"] ?? "http://localhost:3000";
if (frontendUrl == "*" && !builder.Environment.IsDevelopment())
{
    throw new InvalidOperationException("FRONTEND_URL no puede ser \"*\" en produccion.");
}
builder.Services.AddCors(options =>
    options.AddDefaultPolicy(policy =>
        policy.WithOrigins(frontendUrl)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials()));

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(
            new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower));
        options.JsonSerializerOptions.PropertyNameCaseInsensitive = true;
        var defaultResolver = options.JsonSerializerOptions.TypeInfoResolver;
        options.JsonSerializerOptions.TypeInfoResolver = new DefaultJsonTypeInfoResolver
        {
            Modifiers =
            {
                info =>
                {
                    if (info.Kind != JsonTypeInfoKind.Object) return;
                    // Collect snake aliases for camel properties
                    var aliases = new List<JsonPropertyInfo>();
                    foreach (var prop in info.Properties)
                    {
                        var snake = ToSnakeCase(prop.Name);
                        if (snake == prop.Name) continue;
                        // Skip if already has explicit snake property (e.g., preguntas_congeladas alias)
                        if (info.Properties.Any(p => p.Name == snake)) continue;
                        var alias = info.CreateJsonPropertyInfo(prop.PropertyType, snake);
                        alias.Get = prop.Get;
                        alias.Set = prop.Set;
                        // Ensure alias is not required and has same null handling
                        alias.IsRequired = false;
                        aliases.Add(alias);
                    }
                    foreach (var a in aliases) info.Properties.Add(a);
                }
            }
        };
        // Preserve any default resolver? The above replaces it, but we included snake alias logic.
        // If there was a default resolver with other modifiers, we could chain, but for now this is sufficient.
    });

static string ToSnakeCase(string name)
{
    if (string.IsNullOrEmpty(name)) return name;
    var sb = new StringBuilder();
    for (int i = 0; i < name.Length; i++)
    {
        char c = name[i];
        if (char.IsUpper(c))
        {
            if (i > 0) sb.Append('_');
            sb.Append(char.ToLowerInvariant(c));
        }
        else if (char.IsDigit(c))
        {
            if (i > 0 && !char.IsDigit(name[i - 1]) && sb.Length > 0 && sb[^1] != '_')
                sb.Append('_');
            sb.Append(c);
        }
        else
        {
            sb.Append(c);
        }
    }
    return sb.ToString();
}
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

    await SeedData.InicializarAsync(scope.ServiceProvider, app.Configuration);

    try
    {
        var storage = scope.ServiceProvider.GetRequiredService<IImageStorageService>();
        await storage.EnsureBucketExistsAsync();
    }
    catch (Exception ex)
    {
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
        logger.LogWarning(ex, "No se pudo asegurar bucket de imagenes");
    }
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseForwardedHeaders();
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}
app.Use(async (ctx, next) =>
{
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    ctx.Response.Headers["X-Frame-Options"] = "DENY";
    ctx.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    await next();
});

app.UseHttpsRedirection();
app.UseRouting();
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = _ => true });

app.MapHub<ContestHub>("/hub/contest");
app.MapControllers();

app.Run();

static int LeerLimite(string? valor, int porDefecto) =>
    int.TryParse(valor, out var limite) && limite > 0 ? limite : porDefecto;

public partial class Program;
