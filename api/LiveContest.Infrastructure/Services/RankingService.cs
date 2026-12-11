using System.Collections.Concurrent;
using LiveContest.Core.DTOs.Ranking;
using LiveContest.Core.Entities;
using LiveContest.Core.Interfaces;
using LiveContest.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace LiveContest.Infrastructure.Services;

public class RankingService : IRankingService
{
    // Aislamiento por evento: eventoId -> (participanteId -> Acumulado)
    private static readonly ConcurrentDictionary<int, ConcurrentDictionary<int, Acumulado>> Store = new();

    private readonly ApplicationDbContext _db;

    public RankingService(ApplicationDbContext db)
    {
        _db = db;
    }

    public void Acumular(int eventoId, int participanteId, int puntosObtenidos)
    {
        // Congelar ranking tras finalizado/archivado: no acumular si evento está finalizado
        try
        {
            var estado = _db.Eventos.IgnoreQueryFilters()
                .AsNoTracking()
                .Where(e => e.Id == eventoId)
                .Select(e => (EstadoEvento?)e.Estado)
                .FirstOrDefault();
            if (estado == EstadoEvento.Finalizado || estado == EstadoEvento.Archivado)
                return;
        }
        catch
        {
            // Si falla la consulta (ej. InMemory sin datos), continuar sin congelar
        }

        var porEvento = Store.GetOrAdd(eventoId, _ => new ConcurrentDictionary<int, Acumulado>());
        porEvento.AddOrUpdate(
            participanteId,
            _ => new Acumulado
            {
                PuntajeTotal = puntosObtenidos,
                BonusTotal = puntosObtenidos > 100 ? puntosObtenidos - 100 : 0,
                Perfectas = puntosObtenidos == 150 ? 1 : 0
            },
            (_, existente) =>
            {
                existente.PuntajeTotal += puntosObtenidos;
                existente.BonusTotal += puntosObtenidos > 100 ? puntosObtenidos - 100 : 0;
                if (puntosObtenidos == 150) existente.Perfectas++;
                return existente;
            });
    }

    public void LimpiarEvento(int eventoId)
    {
        Store.TryRemove(eventoId, out _);
    }

    public void LimpiarTodo()
    {
        Store.Clear();
    }

    public IReadOnlyList<RankingEntry> GetRankingInMemory(int eventoId)
    {
        if (!Store.TryGetValue(eventoId, out var porEvento) || porEvento.IsEmpty)
        {
            return Array.Empty<RankingEntry>();
        }

        var ordenado = porEvento
            .Select(kv => new { ParticipanteId = kv.Key, kv.Value.PuntajeTotal, kv.Value.BonusTotal, kv.Value.Perfectas })
            .OrderByDescending(x => x.PuntajeTotal)
            .ThenByDescending(x => x.BonusTotal)
            .ThenByDescending(x => x.Perfectas)
            .ThenBy(x => x.ParticipanteId)
            .ToList();

        return AsignarPosiciones(ordenado.Select(x => (x.ParticipanteId, (string?)null, x.PuntajeTotal, x.BonusTotal, x.Perfectas)));
    }

    public async Task<IReadOnlyList<RankingEntry>> GetRankingAsync(int eventoId, CancellationToken ct = default)
    {
        // Aislamiento por evento: solo participantes del eventoId
        // Cargar participantes del evento para nombres y para filtrar respuestas
        var participantes = await _db.Participantes
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(p => p.EventoId == eventoId)
            .ToListAsync(ct);

        if (participantes.Count == 0)
        {
            return Array.Empty<RankingEntry>();
        }

        var ids = new HashSet<int>(participantes.Select(p => p.Id));
        var nombrePorId = participantes.ToDictionary(p => p.Id, p => p.Nombre);

        // Cargar respuestas de esos participantes (GROUP BY participante_id SUM(puntos) vía EF luego agregado en memoria para compat InMemory/Npgsql)
        var respuestas = await _db.Respuestas
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(r => ids.Contains(r.ParticipanteId))
            .ToListAsync(ct);

        if (respuestas.Count == 0)
        {
            // Sin respuestas, ranking vacío o con ceros? Retornar vacío manteniendo aislamiento
            return Array.Empty<RankingEntry>();
        }

        var agrupado = respuestas
            .GroupBy(r => r.ParticipanteId)
            .Select(g =>
            {
                var pid = g.Key;
                var puntaje = g.Sum(r => r.PuntosObtenidos);
                var bonus = g.Sum(r => r.PuntosObtenidos > 100 ? r.PuntosObtenidos - 100 : 0);
                var perfectas = g.Count(r => r.PuntosObtenidos == 150);
                return new { ParticipanteId = pid, PuntajeTotal = puntaje, BonusTotal = bonus, Perfectas = perfectas };
            })
            .OrderByDescending(x => x.PuntajeTotal)
            .ThenByDescending(x => x.BonusTotal)
            .ThenByDescending(x => x.Perfectas)
            .ThenBy(x => x.ParticipanteId)
            .ToList();

        return AsignarPosiciones(agrupado.Select(x =>
            (x.ParticipanteId, nombrePorId.TryGetValue(x.ParticipanteId, out var n) ? n : null, x.PuntajeTotal, x.BonusTotal, x.Perfectas)));
    }

    private static IReadOnlyList<RankingEntry> AsignarPosiciones(IEnumerable<(int ParticipanteId, string? Nombre, int PuntajeTotal, int BonusTotal, int Perfectas)> ordenado)
    {
        var lista = ordenado.ToList();
        var resultado = new List<RankingEntry>(lista.Count);
        int indice = 0;
        int? prevPuntaje = null;
        int? prevBonus = null;
        int? prevPerfectas = null;
        int posActual = 0;

        foreach (var item in lista)
        {
            indice++;
            if (prevPuntaje == null || item.PuntajeTotal != prevPuntaje || item.BonusTotal != prevBonus || item.Perfectas != prevPerfectas)
            {
                posActual = indice;
                prevPuntaje = item.PuntajeTotal;
                prevBonus = item.BonusTotal;
                prevPerfectas = item.Perfectas;
            }
            resultado.Add(new RankingEntry(item.ParticipanteId, item.Nombre, item.PuntajeTotal, item.BonusTotal, item.Perfectas, posActual));
        }

        return resultado;
    }
}
