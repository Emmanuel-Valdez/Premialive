using LiveContest.Core.Interfaces;
using Microsoft.AspNetCore.Http;

namespace LiveContest.Infrastructure.Services;

public class CurrentOrganizadorAccessor : ICurrentOrganizadorAccessor
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public CurrentOrganizadorAccessor(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public int? OrganizadorId
    {
        get
        {
            var claim = _httpContextAccessor.HttpContext?.User.FindFirst("organizador_id")?.Value;
            return int.TryParse(claim, out var id) ? id : null;
        }
    }
}
