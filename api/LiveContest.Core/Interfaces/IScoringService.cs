namespace LiveContest.Core.Interfaces;

public interface IScoringService
{
    int Calcular(bool correcta, int tiempoRestante, int tiempoTotal);
}
