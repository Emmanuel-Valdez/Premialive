using LiveContest.Core.Interfaces;

namespace LiveContest.Infrastructure.Services;

public class ScoringService : IScoringService
{
    public int Calcular(bool correcta, int tiempoRestante, int tiempoTotal)
    {
        if (!correcta) return 0;
        if (tiempoTotal <= 0) return 100;

        var rest = Math.Clamp(tiempoRestante, 0, tiempoTotal);
        var bonus = Math.Floor(100.0 * (rest / (double)tiempoTotal) * 0.5);
        return 100 + (int)bonus;
    }
}
