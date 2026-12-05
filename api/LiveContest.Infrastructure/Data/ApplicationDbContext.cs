using LiveContest.Core.Entities;
using LiveContest.Core.Interfaces;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace LiveContest.Infrastructure.Data;

public class ApplicationDbContext : IdentityDbContext
{
    private readonly ICurrentOrganizadorAccessor _currentOrganizador;

    public ApplicationDbContext(
        DbContextOptions<ApplicationDbContext> options,
        ICurrentOrganizadorAccessor currentOrganizador)
        : base(options)
    {
        _currentOrganizador = currentOrganizador;
    }

    public int? CurrentOrganizadorId => _currentOrganizador.OrganizadorId;

    public DbSet<Organizador> Organizadores => Set<Organizador>();
    public DbSet<Evento> Eventos => Set<Evento>();
    public DbSet<Participante> Participantes => Set<Participante>();
    public DbSet<Pregunta> Preguntas => Set<Pregunta>();
    public DbSet<Elemento> Elementos => Set<Elemento>();
    public DbSet<Favorito> Favoritos => Set<Favorito>();
    public DbSet<Respuesta> Respuestas => Set<Respuesta>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Organizador>(e =>
        {
            e.Property(x => x.UserId).HasMaxLength(450);
            e.Property(x => x.Activo).HasDefaultValue(true);
            e.HasIndex(x => x.UserId).IsUnique();
            e.HasIndex(x => x.Slug).IsUnique();
            e.HasOne<IdentityUser>()
                .WithOne()
                .HasForeignKey<Organizador>(x => x.UserId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Evento>(e =>
        {
            e.Property(x => x.Estado).HasConversion<string>();
            e.HasIndex(x => new { x.OrganizadorId, x.Slug }).IsUnique();
            e.HasIndex(x => x.Estado);
            e.HasOne(x => x.Organizador)
                .WithMany(o => o.Eventos)
                .HasForeignKey(x => x.OrganizadorId)
                .OnDelete(DeleteBehavior.Restrict);
            // ponytail: deny-by-default tenant filter; null accessor sees nothing.
            e.HasQueryFilter(x => x.OrganizadorId == CurrentOrganizadorId);
        });

        modelBuilder.Entity<Participante>(e =>
        {
            e.HasIndex(x => new { x.EventoId, x.Email }).IsUnique();
            e.HasIndex(x => x.CodigoAcceso).IsUnique();
            e.HasIndex(x => x.OrganizadorId);
            e.HasOne(x => x.Evento)
                .WithMany(v => v.Participantes)
                .HasForeignKey(x => x.EventoId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => x.OrganizadorId == CurrentOrganizadorId);
        });

        modelBuilder.Entity<Pregunta>(e =>
        {
            e.HasIndex(x => x.EventoId);
            e.HasIndex(x => x.OrganizadorId);
            e.HasOne(x => x.Evento)
                .WithMany(v => v.Preguntas)
                .HasForeignKey(x => x.EventoId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => x.OrganizadorId == CurrentOrganizadorId);
        });

        modelBuilder.Entity<Elemento>(e =>
        {
            e.Property(x => x.Precio).HasPrecision(12, 2);
            e.HasIndex(x => x.OrganizadorId);
            e.HasOne(x => x.Organizador)
                .WithMany(o => o.Elementos)
                .HasForeignKey(x => x.OrganizadorId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => x.OrganizadorId == CurrentOrganizadorId);
        });

        modelBuilder.Entity<Favorito>(e =>
        {
            e.HasIndex(x => new { x.ParticipanteId, x.Posicion }).IsUnique();
            e.HasIndex(x => x.EventoId);
            e.HasOne(x => x.Participante)
                .WithMany(p => p.Favoritos)
                .HasForeignKey(x => x.ParticipanteId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Evento)
                .WithMany()
                .HasForeignKey(x => x.EventoId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Elemento)
                .WithMany(el => el.Favoritos)
                .HasForeignKey(x => x.ElementoId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Respuesta>(e =>
        {
            e.HasIndex(x => new { x.ParticipanteId, x.PreguntaId }).IsUnique();
            e.HasOne(x => x.Participante)
                .WithMany(p => p.Respuestas)
                .HasForeignKey(x => x.ParticipanteId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Pregunta)
                .WithMany(p => p.Respuestas)
                .HasForeignKey(x => x.PreguntaId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
