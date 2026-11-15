using System.Net.Http.Json;
using System.Text.Json;
using LiveContest.Core.DTOs.Organizador;

namespace LiveContest.Tests;

internal static class TestData
{
    public const string OrganizadorHeader = "X-Organizador-Id";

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

    public static HttpClient ConOrganizador(LiveContestFactory factory, int organizadorId)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(OrganizadorHeader, organizadorId.ToString());
        return client;
    }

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
