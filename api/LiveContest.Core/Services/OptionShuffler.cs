namespace LiveContest.Core.Services;

public static class OptionShuffler
{
    /// <summary>
    /// Baraja opciones determinísticamente por participante/pregunta/evento.
    /// Retorna opciones barajadas y mapeo barajado-&gt;real para validar respuestas.
    /// </summary>
    public static (string[] OpcionesBarajadas, Dictionary<int, int> MapeoBarajadoAReal) Barajar(
        IReadOnlyList<string> opciones,
        int participanteId,
        int preguntaId,
        int eventoId)
    {
        if (opciones == null) throw new ArgumentNullException(nameof(opciones));

        var n = opciones.Count;
        if (n == 0) return (Array.Empty<string>(), new Dictionary<int, int>());

        var indices = new int[n];
        for (int i = 0; i < n; i++) indices[i] = i;

        var seed = HashCode.Combine(participanteId, preguntaId, eventoId);
        var rnd = new Random(seed);

        // Fisher-Yates
        for (int i = n - 1; i > 0; i--)
        {
            int j = rnd.Next(i + 1);
            (indices[i], indices[j]) = (indices[j], indices[i]);
        }

        var barajadas = new string[n];
        var mapeo = new Dictionary<int, int>(n);
        for (int barajado = 0; barajado < n; barajado++)
        {
            var real = indices[barajado];
            barajadas[barajado] = opciones[real];
            mapeo[barajado] = real;
        }

        return (barajadas, mapeo);
    }

    /// <summary>
    /// Variante que retorna mapeo como array donde mapeo[barajadoIdx] = realIdx.
    /// </summary>
    public static (string[] OpcionesBarajadas, int[] Mapeo) BarajarConArray(
        IReadOnlyList<string> opciones,
        int participanteId,
        int preguntaId,
        int eventoId)
    {
        var (barajadas, dict) = Barajar(opciones, participanteId, preguntaId, eventoId);
        var arr = new int[barajadas.Length];
        for (int i = 0; i < arr.Length; i++) arr[i] = dict[i];
        return (barajadas, arr);
    }
}
