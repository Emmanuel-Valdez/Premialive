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

    public static object EventoConCatalogo(int organizadorId, string slug, bool catalogoHabilitado = true, int minutosDesdeAhora = 20) => new
    {
        organizadorId,
        nombre = $"Concurso {slug}",
        slug,
        fechaHora = DateTime.UtcNow.AddMinutes(minutosDesdeAhora),
        duracionSegundos = 600,
        cantidadPreguntas = 15,
        consueloHabilitado = false,
        consueloMinRespuestas = 0,
        catalogo_habilitado = catalogoHabilitado
    };

    public static object EventoCercanoConCatalogo(int organizadorId, string slug, bool catalogoHabilitado = true, int minutosDesdeAhora = 20) => new
    {
        organizadorId,
        nombre = $"Concurso {slug}",
        slug,
        fechaHora = DateTime.UtcNow.AddMinutes(minutosDesdeAhora),
        duracionSegundos = 600,
        cantidadPreguntas = 15,
        consueloHabilitado = false,
        consueloMinRespuestas = 0,
        catalogo_habilitado = catalogoHabilitado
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

    // Delegados de catálogo y favoritos (task 5.1)
    public static Task<JsonElement> CrearElementoAsync(HttpClient authClient, string? nombre = null, string? descripcion = null, decimal? precio = null, string? moneda = null, string? enlaceExterno = null, string? categoria = null, int? posicion = null, string? estado = null, List<string>? imagenes = null)
        => TestAuthHelper.CrearElementoAsync(authClient, nombre, descripcion, precio, moneda, enlaceExterno, categoria, posicion, estado, imagenes);

    public static Task<HttpResponseMessage> CrearElementoConRespuestaAsync(HttpClient authClient, object payload)
        => TestAuthHelper.CrearElementoConRespuestaAsync(authClient, payload);

    public static Task<JsonElement> ListarElementosAsync(HttpClient authClient, string? buscar = null, string? categoria = null, string? estado = null, int page = 1, int pageSize = 20)
        => TestAuthHelper.ListarElementosAsync(authClient, buscar, categoria, estado, page, pageSize);

    public static Task<HttpResponseMessage> ListarElementosConRespuestaAsync(HttpClient authClient, string? buscar = null, string? categoria = null, string? estado = null, int page = 1, int pageSize = 20)
        => TestAuthHelper.ListarElementosConRespuestaAsync(authClient, buscar, categoria, estado, page, pageSize);

    public static Task<JsonElement> ImportarElementosAsync(HttpClient authClient, string csvContent, string contentType = "text/csv")
        => TestAuthHelper.ImportarElementosAsync(authClient, csvContent, contentType);

    public static Task<HttpResponseMessage> ImportarElementosConRespuestaAsync(HttpClient authClient, string csvContent, string contentType = "text/csv")
        => TestAuthHelper.ImportarElementosConRespuestaAsync(authClient, csvContent, contentType);

    public static Task<JsonElement> SeleccionarFavoritosAsync(HttpClient participantClient, List<int> elementoIds)
        => TestAuthHelper.SeleccionarFavoritosAsync(participantClient, elementoIds);

    public static Task<HttpResponseMessage> SeleccionarFavoritosConRespuestaAsync(HttpClient participantClient, List<int> elementoIds)
        => TestAuthHelper.SeleccionarFavoritosConRespuestaAsync(participantClient, elementoIds);

    public static Task<JsonElement> ListarFavoritosAsync(HttpClient participantClient)
        => TestAuthHelper.ListarFavoritosAsync(participantClient);

    public static Task<HttpResponseMessage> ListarFavoritosConRespuestaAsync(HttpClient participantClient)
        => TestAuthHelper.ListarFavoritosConRespuestaAsync(participantClient);

    public static Task<JsonElement> ListarCatalogoPublicoAsync(HttpClient participantClient, int eventoId, string? buscar = null, string? categoria = null, int page = 1, int pageSize = 20)
        => TestAuthHelper.ListarCatalogoPublicoAsync(participantClient, eventoId, buscar, categoria, page, pageSize);

    public static Task<HttpResponseMessage> ListarCatalogoConRespuestaAsync(HttpClient participantClient, int eventoId, string? buscar = null, string? categoria = null, int page = 1, int pageSize = 20)
        => TestAuthHelper.ListarCatalogoConRespuestaAsync(participantClient, eventoId, buscar, categoria, page, pageSize);

    public static Task<HttpResponseMessage> RegistrarImpresionConRespuestaAsync(HttpClient participantClient, int elementoId)
        => TestAuthHelper.RegistrarImpresionConRespuestaAsync(participantClient, elementoId);

    public static Task<HttpResponseMessage> RegistrarClickConRespuestaAsync(HttpClient participantClient, int elementoId)
        => TestAuthHelper.RegistrarClickConRespuestaAsync(participantClient, elementoId);

    public static Task<JsonElement> ObtenerMetricasAsync(HttpClient authClient, int eventoId)
        => TestAuthHelper.ObtenerMetricasAsync(authClient, eventoId);

    public static Task<HttpResponseMessage> ObtenerMetricasConRespuestaAsync(HttpClient authClient, int eventoId)
        => TestAuthHelper.ObtenerMetricasConRespuestaAsync(authClient, eventoId);

    public static Task<HttpResponseMessage> ExportarMetricasConRespuestaAsync(HttpClient authClient, int eventoId, string format = "csv")
        => TestAuthHelper.ExportarMetricasConRespuestaAsync(authClient, eventoId, format);

    // --- Delegados media (task 5.1) ---
    public static byte[] GenerarJpegValido(int ancho = 100, int alto = 100) => TestAuthHelper.GenerarJpegValido(ancho, alto);
    public static byte[] GenerarPngValido() => TestAuthHelper.GenerarPngValido();
    public static byte[] GenerarWebPValido() => TestAuthHelper.GenerarWebPValido();

    public static Task<HttpResponseMessage> SubirMediaConRespuestaAsync(HttpClient authClient, byte[] fileBytes, string fileName, string contentType, string tipo, int? entidadId = null)
        => TestAuthHelper.SubirMediaConRespuestaAsync(authClient, fileBytes, fileName, contentType, tipo, entidadId);
    public static Task<JsonElement> SubirMediaAsync(HttpClient authClient, byte[] fileBytes, string fileName, string contentType, string tipo, int? entidadId = null)
        => TestAuthHelper.SubirMediaAsync(authClient, fileBytes, fileName, contentType, tipo, entidadId);

    public static Task<HttpResponseMessage> ListarMediaConRespuestaAsync(HttpClient authClient, string? tipo = null, int? entidadId = null, string? buscar = null, int page = 1, int pageSize = 20)
        => TestAuthHelper.ListarMediaConRespuestaAsync(authClient, tipo, entidadId, buscar, page, pageSize);
    public static Task<JsonElement> ListarMediaAsync(HttpClient authClient, string? tipo = null, int? entidadId = null, string? buscar = null, int page = 1, int pageSize = 20)
        => TestAuthHelper.ListarMediaAsync(authClient, tipo, entidadId, buscar, page, pageSize);

    public static Task<HttpResponseMessage> EliminarMediaConRespuestaAsync(HttpClient authClient, int mediaId)
        => TestAuthHelper.EliminarMediaConRespuestaAsync(authClient, mediaId);
    public static Task EliminarMediaAsync(HttpClient authClient, int mediaId)
        => TestAuthHelper.EliminarMediaAsync(authClient, mediaId);

    public static Task<HttpResponseMessage> SubirImagenAElementoConRespuestaAsync(HttpClient authClient, int elementoId, byte[] fileBytes, string fileName, string contentType)
        => TestAuthHelper.SubirImagenAElementoConRespuestaAsync(authClient, elementoId, fileBytes, fileName, contentType);
    public static Task<JsonElement> SubirImagenAElementoAsync(HttpClient authClient, int elementoId, byte[] fileBytes, string fileName, string contentType)
        => TestAuthHelper.SubirImagenAElementoAsync(authClient, elementoId, fileBytes, fileName, contentType);

    public static Task<JsonElement> CrearElementoConImagenAsync(HttpClient authClient, byte[] fileBytes, string fileName, string contentType, string? nombre = null, string? categoria = null, List<string>? imagenes = null)
        => TestAuthHelper.CrearElementoConImagenAsync(authClient, fileBytes, fileName, contentType, nombre, categoria, imagenes);

    public static Task<HttpResponseMessage> SubirImagenAPreguntaConRespuestaAsync(HttpClient authClient, int preguntaId, byte[] fileBytes, string fileName, string contentType)
        => TestAuthHelper.SubirImagenAPreguntaConRespuestaAsync(authClient, preguntaId, fileBytes, fileName, contentType);
    public static Task<JsonElement> SubirImagenAPreguntaAsync(HttpClient authClient, int preguntaId, byte[] fileBytes, string fileName, string contentType)
        => TestAuthHelper.SubirImagenAPreguntaAsync(authClient, preguntaId, fileBytes, fileName, contentType);

    public static Task<HttpResponseMessage> EliminarImagenPreguntaConRespuestaAsync(HttpClient authClient, int preguntaId)
        => TestAuthHelper.EliminarImagenPreguntaConRespuestaAsync(authClient, preguntaId);
    public static Task<HttpResponseMessage> ReordenarImagenesConRespuestaAsync(HttpClient authClient, int elementoId, List<int> mediaIds)
        => TestAuthHelper.ReordenarImagenesConRespuestaAsync(authClient, elementoId, mediaIds);
    public static Task<JsonElement> ReordenarImagenesAsync(HttpClient authClient, int elementoId, List<int> mediaIds)
        => TestAuthHelper.ReordenarImagenesAsync(authClient, elementoId, mediaIds);
    public static Task<JsonElement> ObtenerMediaAsync(HttpClient authClient, int mediaId)
        => TestAuthHelper.ObtenerMediaAsync(authClient, mediaId);
}
