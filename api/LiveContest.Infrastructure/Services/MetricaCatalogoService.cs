using System.Text;
using LiveContest.Core.DTOs.Catalogo;
using LiveContest.Core.Entities;
using LiveContest.Core.Exceptions;
using LiveContest.Core.Interfaces;
using LiveContest.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace LiveContest.Infrastructure.Services;

public class MetricaCatalogoService : IMetricaCatalogoService
{
    private readonly ApplicationDbContext _db;

    public MetricaCatalogoService(ApplicationDbContext db)
    {
        _db = db;
    }

    private async Task<(Participante participante, Evento evento)> ResolverParticipanteYEventoAsync(string codigo, CancellationToken ct)
    {
        var participante = await _db.Participantes.IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.CodigoAcceso == codigo, ct);
        if (participante == null)
            throw new ParticipanteNoEncontradoException(codigo);
        var evento = await _db.Eventos.IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == participante.EventoId, ct);
        if (evento == null)
            throw new EventoNoEncontradoException(participante.EventoId);
        return (participante, evento);
    }

    private async Task ValidarElementoPerteneceAsync(int elementoId, int organizadorId, CancellationToken ct)
    {
        var elemento = await _db.Elementos.IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == elementoId, ct);
        if (elemento == null || elemento.OrganizadorId != organizadorId)
            throw new ElementoNoEncontradoException(elementoId);
    }

    public async Task RegistrarImpresionAsync(string codigo, int elementoId, CancellationToken ct = default)
    {
        var (participante, evento) = await ResolverParticipanteYEventoAsync(codigo, ct);
        if (!evento.CatalogoHabilitado)
            throw new CatalogoNoHabilitadoException(evento.Id);
        await ValidarElementoPerteneceAsync(elementoId, evento.OrganizadorId, ct);

        // idempotente
        var exists = await _db.ElementoImpresiones.IgnoreQueryFilters()
            .AnyAsync(x => x.ParticipanteId == participante.Id && x.ElementoId == elementoId && x.EventoId == evento.Id, ct);
        if (exists) return;

        var impresion = new Core.Entities.ElementoImpresion
        {
            ElementoId = elementoId,
            EventoId = evento.Id,
            ParticipanteId = participante.Id,
            CreatedAt = DateTime.UtcNow
        };
        _db.ElementoImpresiones.Add(impresion);
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException?.Message.Contains("unique", StringComparison.OrdinalIgnoreCase) == true || ex.Message.Contains("unique", StringComparison.OrdinalIgnoreCase))
        {
            // idempotente conflicto, ignorar
        }
    }

    public async Task RegistrarClickAsync(string codigo, int elementoId, CancellationToken ct = default)
    {
        var (participante, evento) = await ResolverParticipanteYEventoAsync(codigo, ct);
        if (!evento.CatalogoHabilitado)
            throw new CatalogoNoHabilitadoException(evento.Id);
        await ValidarElementoPerteneceAsync(elementoId, evento.OrganizadorId, ct);

        var exists = await _db.ElementoClicks.IgnoreQueryFilters()
            .AnyAsync(x => x.ParticipanteId == participante.Id && x.ElementoId == elementoId && x.EventoId == evento.Id, ct);
        if (exists) return;

        var click = new Core.Entities.ElementoClick
        {
            ElementoId = elementoId,
            EventoId = evento.Id,
            ParticipanteId = participante.Id,
            CreatedAt = DateTime.UtcNow
        };
        _db.ElementoClicks.Add(click);
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException?.Message.Contains("unique", StringComparison.OrdinalIgnoreCase) == true || ex.Message.Contains("unique", StringComparison.OrdinalIgnoreCase))
        {
        }
    }

    public async Task<MetricaCatalogoResponse> ObtenerMetricasAsync(int eventoId, int? organizadorIdClaim, bool esPlatformAdmin, CancellationToken ct = default)
    {
        var evento = await _db.Eventos.IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == eventoId, ct);
        if (evento == null)
            throw new EventoNoEncontradoException(eventoId);
        if (!esPlatformAdmin)
        {
            if (organizadorIdClaim == null || evento.OrganizadorId != organizadorIdClaim.Value)
                throw new EventoNoEncontradoException(eventoId);
        }

        var totalParticipantes = await _db.Participantes.IgnoreQueryFilters()
            .Where(p => p.EventoId == eventoId)
            .CountAsync(ct);

        var participantesConFavoritos = await _db.Favoritos.IgnoreQueryFilters()
            .Where(f => f.EventoId == eventoId)
            .Select(f => f.ParticipanteId)
            .Distinct()
            .CountAsync(ct);

        double tasa = totalParticipantes > 0 ? (double)participantesConFavoritos / totalParticipantes : 0;

        // obtener elementos del organizador (todos) para ranking
        var elementos = await _db.Elementos.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(e => e.OrganizadorId == evento.OrganizadorId)
            .ToListAsync(ct);

        // agregaciones
        var favoritos = await _db.Favoritos.IgnoreQueryFilters()
            .Where(f => f.EventoId == eventoId && f.ElementoId != null)
            .ToListAsync(ct);

        var impresionesList = await _db.ElementoImpresiones.IgnoreQueryFilters()
            .Where(i => i.EventoId == eventoId)
            .ToListAsync(ct);
        var impresiones = impresionesList.GroupBy(i => i.ElementoId).ToDictionary(g => g.Key, g => g.Count());

        var clicsList = await _db.ElementoClicks.IgnoreQueryFilters()
            .Where(c => c.EventoId == eventoId)
            .ToListAsync(ct);
        var clics = clicsList.GroupBy(c => c.ElementoId).ToDictionary(g => g.Key, g => g.Count());

        var metrics = new List<MetricaElementoResponse>();
        foreach (var el in elementos)
        {
            var votos1 = favoritos.Count(f => f.ElementoId == el.Id && f.Posicion == 1);
            var votos2 = favoritos.Count(f => f.ElementoId == el.Id && f.Posicion == 2);
            var votos3 = favoritos.Count(f => f.ElementoId == el.Id && f.Posicion == 3);
            var popularidad = votos1 * 3 + votos2 * 2 + votos3 * 1;
            var imp = impresiones.TryGetValue(el.Id, out var c1) ? c1 : 0;
            var clk = clics.TryGetValue(el.Id, out var c2) ? c2 : 0;
            metrics.Add(new MetricaElementoResponse(el.Id, el.Nombre, imp, clk, votos1, votos2, votos3, popularidad));
        }

        // ordenar por popularidad DESC, luego por elemento Id o nombre
        var ranking = metrics.OrderByDescending(m => m.Popularidad).ThenBy(m => m.ElementoId).ToList();

        return new MetricaCatalogoResponse(eventoId, totalParticipantes, participantesConFavoritos, tasa, ranking);
    }

    public async Task<string> ExportarCsvAsync(int eventoId, int? organizadorIdClaim, bool esPlatformAdmin, CancellationToken ct = default)
    {
        var metricas = await ObtenerMetricasAsync(eventoId, organizadorIdClaim, esPlatformAdmin, ct);
        var sb = new StringBuilder();
        sb.AppendLine("elemento_id,nombre,impresiones,clics,votos_1ra,votos_2da,votos_3ra,popularidad");
        foreach (var r in metricas.Ranking)
        {
            // escapar nombre con comillas si contiene coma o comillas
            var nombre = r.Nombre.Contains(',') || r.Nombre.Contains('"') || r.Nombre.Contains('\n')
                ? $"\"{r.Nombre.Replace("\"", "\"\"")}\""
                : r.Nombre;
            sb.AppendLine($"{r.ElementoId},{nombre},{r.Impresiones},{r.ClicsExternos},{r.Votos1ra},{r.Votos2da},{r.Votos3ra},{r.Popularidad}");
        }
        return sb.ToString();
    }
}
