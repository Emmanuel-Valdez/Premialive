using LiveContest.Core.Interfaces;

namespace LiveContest.Infrastructure.Services;

public class CurrentOrganizadorAccessor : ICurrentOrganizadorAccessor
{
    public int? OrganizadorId { get; set; }
}
