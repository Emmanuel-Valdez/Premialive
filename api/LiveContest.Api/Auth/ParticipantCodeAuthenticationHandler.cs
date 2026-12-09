using System.Security.Claims;
using System.Text.Encodings.Web;
using LiveContest.Infrastructure.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LiveContest.Api.Auth;

public static class ParticipantCodeAuthenticationDefaults
{
    public const string AuthenticationScheme = "ParticipantCode";
    public const string HeaderName = "X-Participant-Code";
    public const string QueryParam = "codigo";
    public const string ClaimParticipanteId = "participante_id";
    public const string ClaimEventoId = "evento_id";
    public const string ClaimOrganizadorId = "organizador_id";
    public const string ClaimCodigo = "codigo_acceso";
}

public class ParticipantCodeAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public ParticipantCodeAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : base(options, logger, encoder)
    {
    }

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        string? codigo = null;

        if (Request.Headers.TryGetValue(ParticipantCodeAuthenticationDefaults.HeaderName, out var headerValues))
        {
            codigo = headerValues.FirstOrDefault();
        }

        if (string.IsNullOrWhiteSpace(codigo) && Request.Query.TryGetValue(ParticipantCodeAuthenticationDefaults.QueryParam, out var queryValues))
        {
            codigo = queryValues.FirstOrDefault();
        }

        if (string.IsNullOrWhiteSpace(codigo) && Request.Query.TryGetValue("access_token", out var tokenValues))
        {
            codigo = tokenValues.FirstOrDefault();
        }

        if (string.IsNullOrWhiteSpace(codigo))
        {
            Context.Items["ParticipantCodeFailure"] = "codigo_requerido";
            return AuthenticateResult.NoResult();
        }

        codigo = codigo.Trim();

        if (codigo.Length == 0)
        {
            Context.Items["ParticipantCodeFailure"] = "codigo_requerido";
            return AuthenticateResult.NoResult();
        }

        try
        {
            var db = Context.RequestServices.GetRequiredService<ApplicationDbContext>();

            var participante = await db.Participantes
                .IgnoreQueryFilters()
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.CodigoAcceso == codigo);

            if (participante is null)
            {
                Context.Items["ParticipantCodeFailure"] = "codigo_invalido";
                return AuthenticateResult.Fail("codigo_invalido");
            }

            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, participante.Id.ToString()),
                new(ParticipantCodeAuthenticationDefaults.ClaimParticipanteId, participante.Id.ToString()),
                new(ParticipantCodeAuthenticationDefaults.ClaimEventoId, participante.EventoId.ToString()),
                new(ParticipantCodeAuthenticationDefaults.ClaimOrganizadorId, participante.OrganizadorId.ToString()),
                new(ParticipantCodeAuthenticationDefaults.ClaimCodigo, participante.CodigoAcceso),
                new(ClaimTypes.Name, participante.Nombre),
                new(ClaimTypes.Email, participante.Email)
            };

            var identity = new ClaimsIdentity(claims, Scheme.Name);
            var principal = new ClaimsPrincipal(identity);
            var ticket = new AuthenticationTicket(principal, Scheme.Name);
            return AuthenticateResult.Success(ticket);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Error al autenticar participante por codigo");
            Context.Items["ParticipantCodeFailure"] = "codigo_invalido";
            return AuthenticateResult.Fail("codigo_invalido");
        }
    }

    protected override async Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        Response.ContentType = "application/json";

        var failure = Context.Items["ParticipantCodeFailure"] as string;
        var error = failure == "codigo_invalido"
            ? new ApiError("codigo_invalido", "Codigo de participante invalido")
            : new ApiError("codigo_requerido", "Codigo de participante requerido");

        await Response.WriteAsJsonAsync(error);
    }

    protected override async Task HandleForbiddenAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status403Forbidden;
        Response.ContentType = "application/json";
        var error = new ApiError("forbidden", "Acceso denegado");
        await Response.WriteAsJsonAsync(error);
    }
}
