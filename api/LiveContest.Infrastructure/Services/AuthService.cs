using System.Globalization;
using System.Security.Claims;
using System.Text;
using LiveContest.Core.DTOs.Auth;
using LiveContest.Core.Exceptions;
using LiveContest.Core.Interfaces;
using LiveContest.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using OrganizadorEntity = LiveContest.Core.Entities.Organizador;

namespace LiveContest.Infrastructure.Services;

public class AuthService : IAuthService
{
    private const string RolOrganizador = "Organizador";
    private const string RolPlatformAdmin = "PlatformAdmin";

    private readonly ApplicationDbContext _db;
    private readonly UserManager<IdentityUser> _userManager;
    private readonly SignInManager<IdentityUser> _signInManager;
    private readonly IConfiguration _configuration;

    public AuthService(
        ApplicationDbContext db,
        UserManager<IdentityUser> userManager,
        SignInManager<IdentityUser> signInManager,
        IConfiguration configuration)
    {
        _db = db;
        _userManager = userManager;
        _signInManager = signInManager;
        _configuration = configuration;
    }

    public async Task<UsuarioResponse> RegistroAsync(
        RegistroOrganizadorRequest request, CancellationToken ct = default)
    {
        var slug = request.Slug.Trim();
        var email = request.Email.Trim().ToLowerInvariant();

        if (await _userManager.FindByEmailAsync(email) is not null)
        {
            throw new EmailDuplicadoException(email);
        }

        if (await _db.Organizadores.AnyAsync(o => o.Slug == slug, ct))
        {
            throw new SlugDuplicadoException(slug);
        }

        // ponytail: InMemory no soporta transacciones; contra PostgreSQL la cuenta y el
        // organizador se confirman o revierten juntos.
        await using var transaction = _db.Database.IsRelational()
            ? await _db.Database.BeginTransactionAsync(ct)
            : null;

        var user = new IdentityUser
        {
            UserName = email,
            Email = email,
            LockoutEnabled = true
        };

        try
        {
            var create = await _userManager.CreateAsync(user, request.Password);
            if (!create.Succeeded)
            {
                throw new RegistroFallidoException(create.Errors.Select(e => e.Description).ToList());
            }

            var role = await _userManager.AddToRoleAsync(user, RolOrganizador);
            if (!role.Succeeded)
            {
                throw new RegistroFallidoException(role.Errors.Select(e => e.Description).ToList());
            }

            var now = DateTime.UtcNow;
            var organizador = new OrganizadorEntity
            {
                UserId = user.Id,
                Activo = true,
                Nombre = request.Nombre.Trim(),
                Slug = slug,
                ContactoEmail = email,
                ContactoTelefono = request.ContactoTelefono,
                DatosFiscales = request.DatosFiscales,
                ConfigVisual = request.ConfigVisual,
                CreatedAt = now,
                UpdatedAt = now
            };

            _db.Organizadores.Add(organizador);
            await _db.SaveChangesAsync(ct);

            if (transaction is not null)
            {
                await transaction.CommitAsync(ct);
            }

            return new UsuarioResponse(user.Id, email, RolOrganizador, organizador.Id, organizador.Nombre);
        }
        catch
        {
            // ponytail: best-effort cleanup for providers without transactions (InMemory);
            // en PostgreSQL la transaccion ya revierte todo.
            if (transaction is null)
            {
                await _userManager.DeleteAsync(user);
            }

            throw;
        }
    }

    public async Task<AuthResponse?> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var user = await _userManager.FindByEmailAsync(email);
        if (user is null)
        {
            return null;
        }

        var password = await _signInManager.CheckPasswordSignInAsync(
            user, request.Password, lockoutOnFailure: true);
        if (!password.Succeeded)
        {
            return null;
        }

        var roles = await _userManager.GetRolesAsync(user);
        var role = roles.Contains(RolPlatformAdmin) ? RolPlatformAdmin : RolOrganizador;

        var organizador = await _db.Organizadores
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.UserId == user.Id, ct);

        if (role == RolOrganizador && (organizador is null || !organizador.Activo))
        {
            return null;
        }

        var (token, expiraEn) = CrearToken(user, role, organizador?.Id);
        return new AuthResponse(token, expiraEn);
    }

    public async Task<UsuarioResponse?> ObtenerActualAsync(
        ClaimsPrincipal principal, CancellationToken ct = default)
    {
        var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? principal.FindFirstValue("sub");
        if (string.IsNullOrEmpty(userId))
        {
            return null;
        }

        var user = await _userManager.FindByIdAsync(userId);
        if (user is null)
        {
            return null;
        }

        var roles = await _userManager.GetRolesAsync(user);
        var role = roles.Contains(RolPlatformAdmin) ? RolPlatformAdmin : RolOrganizador;

        var organizador = await _db.Organizadores
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.UserId == user.Id, ct);

        return new UsuarioResponse(
            user.Id,
            user.Email ?? string.Empty,
            role,
            organizador?.Id,
            organizador?.Nombre);
    }

    private (string Token, DateTime ExpiraEn) CrearToken(
        IdentityUser user, string role, int? organizadorId)
    {
        var key = _configuration["JWT_KEY"]
            ?? throw new InvalidOperationException("JWT_KEY no esta configurada.");
        var issuer = _configuration["JWT_ISSUER"] ?? "LiveContest";
        var audience = _configuration["JWT_AUDIENCE"] ?? "LiveContest";
        var expiraEn = DateTime.UtcNow.AddHours(1);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id),
            new(JwtRegisteredClaimNames.Email, user.Email ?? string.Empty),
            new("role", role)
        };

        if (organizadorId is int id)
        {
            claims.Add(new Claim("organizador_id", id.ToString(CultureInfo.InvariantCulture)));
        }

        var descriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Issuer = issuer,
            Audience = audience,
            Expires = expiraEn,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
                SecurityAlgorithms.HmacSha256)
        };

        var token = new JsonWebTokenHandler().CreateToken(descriptor);
        return (token, expiraEn);
    }
}
