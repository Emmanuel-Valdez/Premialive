using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using LiveContest.Core.DTOs.Auth;
using LiveContest.Core.DTOs.Organizador;

namespace LiveContest.Tests;

internal static class TestData
{
    // Legacy header - ya no se usa; los tests deben usar JWT via TestAuthHelper.
    public const string OrganizadorHeader = "X-Organizador-Id";

    [Obsolete("Usar TestAuthHelper.RegistrarYLoginAsync en su lugar. POST /api/organizadores ahora es 405.")]
    public static async Task<int> CrearOrganizador(HttpClient client, string slug)
    {
        var response = await client.PostAsJsonAsync("/api/organizadores", new
        {
            nombre = $"Organizador {slug}",
            slug,
            contactoEmail = $"{slug}@test.local"
        });
        response.EnsureSuccessStatusCode();
        var creado = await response.Content.ReadFromJsonAsync<OrganizadorResponse>();
        return creado!.Id;
    }

    [Obsolete("Usar TestAuthHelper con JWT. Este helper ya no otorga acceso.")]
    public static HttpClient ConOrganizador(LiveContestFactory factory, int organizadorId)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(OrganizadorHeader, organizadorId.ToString());
        return client;
    }

    // Helpers JWT - delegan a TestAuthHelper para compatibilidad
    public static Task<HttpClient> CrearClienteAutenticadoAsync(HttpClient client, string email, string password)
        => TestAuthHelper.CrearClienteAutenticadoAsync(client, email, password);

    public static Task<(HttpClient Client, int OrganizadorId, string Email, string Slug)> RegistrarYLoginAsync(HttpClient client, string? slug = null, string? email = null, string? password = null)
        => TestAuthHelper.RegistrarYLoginAsync(client, slug, email, password);

    // Helpers de participante - delegan a TestAuthHelper (usados por ParticipantesApiTests y FlujoCompleto)
    public static Task<(string CodigoAcceso, int Id, JsonElement Raw)> RegistrarParticipanteAsync(HttpClient client, int eventoId, string? email = null, string? nombre = null, bool basesAceptadas = true, string? basesVersion = "v1", bool consentimientoComercial = false, string? consentimientoVersion = null, string? telefono = null)
        => TestAuthHelper.RegistrarParticipanteAsync(client, eventoId, email, nombre, basesAceptadas, basesVersion, consentimientoComercial, consentimientoVersion, telefono);

    public static HttpClient CrearClienteParticipante(LiveContestFactory factory, string codigo)
        => TestAuthHelper.CrearClienteParticipante(factory, codigo);

    public static HttpClient CrearClienteParticipante(HttpClient client, string codigo)
        => TestAuthHelper.CrearClienteParticipante(client, codigo);

    public static Task<JsonElement> ListarParticipantesComoOrganizadorAsync(HttpClient authClient, int eventoId, string? buscar = null, bool? consentimientoComercial = null, int page = 1, int pageSize = 20)
        => TestAuthHelper.ListarParticipantesComoOrganizadorAsync(authClient, eventoId, buscar, consentimientoComercial, page, pageSize);

    public static object EventoCercano(int organizadorId, string slug, int minutosDesdeAhora = 20) => new
    {
        organizadorId,
        nombre = $"Concurso {slug}",
        slug,
        fechaHora = DateTime.UtcNow.AddMinutes(minutosDesdeAhora),
        duracionSegundos = 600,
        cantidadPreguntas = 15,
        consueloHabilitado = false,
        consueloMinRespuestas = 0
    };

    public static object Evento(int organizadorId, string slug) => new
    {
        organizadorId,
        nombre = $"Concurso {slug}",
        slug,
        fechaHora = DateTime.UtcNow.AddHours(2),
        duracionSegundos = 600,
        cantidadPreguntas = 15,
        consueloHabilitado = false,
        consueloMinRespuestas = 0
    };

    public static async Task<JsonElement> ReadJson(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    // Delegados banco de preguntas (para compatibilidad, usan TestAuthHelper)
    public static Task<JsonElement> CrearPreguntaAsync(HttpClient authClient, string? enunciado = null, List<string>? opciones = null, int? correctaIdx = null, string? categoria = null, string? dificultad = null, string? estado = null, string? explicacion = null, string? imagenUrl = null)
        => TestAuthHelper.CrearPreguntaAsync(authClient, enunciado, opciones, correctaIdx, categoria, dificultad, estado, explicacion, imagenUrl);

    public static Task<JsonElement> ImportarPreguntasAsync(HttpClient authClient, string csvContent, string contentType = "text/csv")
        => TestAuthHelper.ImportarPreguntasAsync(authClient, csvContent, contentType);

    public static Task<HttpResponseMessage> ImportarPreguntasConRespuestaAsync(HttpClient authClient, string csvContent, string contentType = "text/csv")
        => TestAuthHelper.ImportarPreguntasConRespuestaAsync(authClient, csvContent, contentType);

    public static Task<JsonElement> SeleccionarPreguntasAsync(HttpClient authClient, int eventoId, int cantidad, string? categoria = null, string? dificultad = null)
        => TestAuthHelper.SeleccionarPreguntasAsync(authClient, eventoId, cantidad, categoria, dificultad);

    public static Task<HttpResponseMessage> SeleccionarPreguntasConRespuestaAsync(HttpClient authClient, int eventoId, int cantidad, string? categoria = null, string? dificultad = null)
        => TestAuthHelper.SeleccionarPreguntasConRespuestaAsync(authClient, eventoId, cantidad, categoria, dificultad);

    public static Task<JsonElement> ListarPreguntasPorEventoAsync(HttpClient authClient, int eventoId)
        => TestAuthHelper.ListarPreguntasPorEventoAsync(authClient, eventoId);

    public static Task<JsonElement> ListarPreguntasAsync(HttpClient authClient, string? buscar = null, string? categoria = null, string? dificultad = null, string? estado = null, int page = 1, int pageSize = 20)
        => TestAuthHelper.ListarPreguntasAsync(authClient, buscar, categoria, dificultad, estado, page, pageSize);
}
