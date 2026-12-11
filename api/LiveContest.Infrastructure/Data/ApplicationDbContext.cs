using System.Text.Json;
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
    public DbSet<EventoPregunta> EventoPreguntas => Set<EventoPregunta>();
    public DbSet<Elemento> Elementos => Set<Elemento>();
    public DbSet<Favorito> Favoritos => Set<Favorito>();
    public DbSet<ElementoImpresion> ElementoImpresiones => Set<ElementoImpresion>();
    public DbSet<ElementoClick> ElementoClicks => Set<ElementoClick>();
    public DbSet<Respuesta> Respuestas => Set<Respuesta>();
    public DbSet<MediaAsset> MediaAssets => Set<MediaAsset>();
    public DbSet<PremioEntrega> PremioEntregas => Set<PremioEntrega>();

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
            e.Property(x => x.PreguntasCongeladas).HasDefaultValue(false);
            e.Property(x => x.CatalogoHabilitado).HasDefaultValue(false);
            e.Property(x => x.ContestPausado).HasDefaultValue(false);
            e.Property(x => x.TiempoPorPreguntaSec).HasDefaultValue(35);
            e.Property(x => x.TiempoTransicionSec).HasDefaultValue(4);
            e.HasIndex(x => new { x.OrganizadorId, x.Slug }).IsUnique();
            e.HasIndex(x => x.Estado);
            e.HasIndex(x => x.GanadorParticipanteId);
            e.HasIndex(x => x.ConsueloGanadorId);
            e.Property(x => x.GanadorConfirmadoPor).HasMaxLength(450);
            e.Property(x => x.ConsueloSorteoSeed).HasMaxLength(100);
            if (Database.ProviderName == "Microsoft.EntityFrameworkCore.InMemory")
            {
                e.Property(x => x.ConsueloSnapshotJson);
            }
            else
            {
                e.Property(x => x.ConsueloSnapshotJson).HasColumnType("jsonb");
            }
            e.HasOne(x => x.Organizador)
                .WithMany(o => o.Eventos)
                .HasForeignKey(x => x.OrganizadorId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.GanadorParticipante)
                .WithMany()
                .HasForeignKey(x => x.GanadorParticipanteId)
                .OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.ConsueloGanador)
                .WithMany()
                .HasForeignKey(x => x.ConsueloGanadorId)
                .OnDelete(DeleteBehavior.SetNull);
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
            e.HasIndex(x => x.Categoria);
            e.HasIndex(x => x.Dificultad);
            e.HasIndex(x => x.Estado);
            e.Property(x => x.ImagenUrl).HasMaxLength(2048);
            e.Property(x => x.ImagenObjectKey).HasMaxLength(512);
            if (Database.ProviderName == "Microsoft.EntityFrameworkCore.InMemory")
            {
                e.Property(x => x.ImagenVariantes)
                    .HasConversion(
                        v => v == null ? null : JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                        v => string.IsNullOrEmpty(v) ? null : JsonSerializer.Deserialize<Dictionary<string, string>>(v, (JsonSerializerOptions?)null));
            }
            else
            {
                e.Property(x => x.ImagenVariantes).HasColumnType("jsonb");
            }
            e.HasOne(x => x.Evento)
                .WithMany(v => v.Preguntas)
                .HasForeignKey(x => x.EventoId)
                .OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Organizador)
                .WithMany()
                .HasForeignKey(x => x.OrganizadorId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => x.OrganizadorId == CurrentOrganizadorId);
        });

        modelBuilder.Entity<EventoPregunta>(e =>
        {
            e.HasKey(x => new { x.EventoId, x.PreguntaId });
            e.HasIndex(x => x.EventoId);
            e.HasIndex(x => x.PreguntaId);
            e.Property(x => x.SnapshotEnunciado).IsRequired();
            e.PrimitiveCollection(x => x.SnapshotOpciones).HasColumnType("jsonb");
            e.HasOne(x => x.Evento)
                .WithMany(v => v.EventoPreguntas)
                .HasForeignKey(x => x.EventoId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Pregunta)
                .WithMany(p => p.EventoPreguntas)
                .HasForeignKey(x => x.PreguntaId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Elemento>(e =>
        {
            e.Property(x => x.Precio).HasPrecision(12, 2);
            e.PrimitiveCollection(x => x.Imagenes).HasColumnType("jsonb");
            e.HasIndex(x => x.OrganizadorId);
            e.HasIndex(x => x.Categoria);
            e.HasIndex(x => x.Estado);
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
            e.HasIndex(x => x.ParticipanteId);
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

        modelBuilder.Entity<ElementoImpresion>(e =>
        {
            e.HasIndex(x => new { x.EventoId, x.ElementoId });
            e.HasIndex(x => x.ParticipanteId);
            e.HasIndex(x => new { x.ParticipanteId, x.ElementoId, x.EventoId }).IsUnique();
            e.HasOne(x => x.Elemento)
                .WithMany()
                .HasForeignKey(x => x.ElementoId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Evento)
                .WithMany()
                .HasForeignKey(x => x.EventoId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Participante)
                .WithMany()
                .HasForeignKey(x => x.ParticipanteId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ElementoClick>(e =>
        {
            e.HasIndex(x => new { x.EventoId, x.ElementoId });
            e.HasIndex(x => x.ParticipanteId);
            e.HasIndex(x => new { x.ParticipanteId, x.ElementoId, x.EventoId }).IsUnique();
            e.HasOne(x => x.Elemento)
                .WithMany()
                .HasForeignKey(x => x.ElementoId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Evento)
                .WithMany()
                .HasForeignKey(x => x.EventoId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Participante)
                .WithMany()
                .HasForeignKey(x => x.ParticipanteId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Respuesta>(e =>
        {
            e.HasIndex(x => new { x.ParticipanteId, x.PreguntaId }).IsUnique().HasDatabaseName("ux_respuesta_participante_pregunta");
            e.HasIndex(x => x.PreguntaId).HasDatabaseName("idx_respuestas_evento");
            e.Property(x => x.PuntosObtenidos).IsRequired();
            e.Property(x => x.TiempoRestante).IsRequired();
            e.Property(x => x.TimestampRespuesta).IsRequired();
            e.HasOne(x => x.Participante)
                .WithMany(p => p.Respuestas)
                .HasForeignKey(x => x.ParticipanteId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Pregunta)
                .WithMany(p => p.Respuestas)
                .HasForeignKey(x => x.PreguntaId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<MediaAsset>(e =>
        {
            e.Property(x => x.Tipo).IsRequired().HasMaxLength(50);
            e.Property(x => x.Fuente).IsRequired().HasMaxLength(20);
            e.Property(x => x.UrlExterna).HasMaxLength(2048);
            e.Property(x => x.ObjectKey).HasMaxLength(512);
            e.Property(x => x.MimeType).HasMaxLength(100);
            if (Database.ProviderName == "Microsoft.EntityFrameworkCore.InMemory")
            {
                e.Property(x => x.Variantes)
                    .HasConversion(
                        v => v == null ? null : JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                        v => string.IsNullOrEmpty(v) ? null : JsonSerializer.Deserialize<Dictionary<string, string>>(v, (JsonSerializerOptions?)null));
            }
            else
            {
                e.Property(x => x.Variantes).HasColumnType("jsonb");
            }
            e.HasIndex(x => x.OrganizadorId);
            e.HasIndex(x => new { x.Tipo, x.EntidadId });
            e.HasIndex(x => new { x.OrganizadorId, x.Tipo });
            e.HasOne(x => x.Organizador)
                .WithMany()
                .HasForeignKey(x => x.OrganizadorId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => x.OrganizadorId == CurrentOrganizadorId);
        });

        modelBuilder.Entity<PremioEntrega>(e =>
        {
            e.Property(x => x.Tipo).HasConversion<string>();
            e.Property(x => x.Estado).HasConversion<string>();
            e.Property(x => x.DescripcionPremio).HasMaxLength(500);
            e.Property(x => x.Notas).HasMaxLength(2000);
            if (Database.ProviderName == "Microsoft.EntityFrameworkCore.InMemory")
            {
                e.Property(x => x.FavoritoSnapshotJson);
            }
            else
            {
                e.Property(x => x.FavoritoSnapshotJson).HasColumnType("jsonb");
            }
            e.HasIndex(x => x.EventoId);
            e.HasIndex(x => x.ParticipanteId);
            e.HasIndex(x => x.OrganizadorId);
            e.HasIndex(x => new { x.EventoId, x.Tipo }).IsUnique().HasDatabaseName("ux_premio_evento_tipo");
            e.HasOne(x => x.Evento)
                .WithMany(ev => ev.PremioEntregas)
                .HasForeignKey(x => x.EventoId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Participante)
                .WithMany()
                .HasForeignKey(x => x.ParticipanteId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasQueryFilter(x => x.OrganizadorId == CurrentOrganizadorId);
        });
    }
}
