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
}
