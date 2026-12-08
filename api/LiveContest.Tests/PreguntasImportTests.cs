using System.Net;
using System.Net.Http.Json;

namespace LiveContest.Tests;

public class PreguntasImportTests
{
    private static string CsvValido2Filas => "enunciado,opciones,correcta_idx,categoria,dificultad,explicacion\n" +
        "\"¿Capital de Argentina?\",\"Buenos Aires|Córdoba|Rosario\",0,Geografia,facil,\"Es BA\"\n" +
        "\"¿2+2?\",\"3|4|5\",1,Matematica,medio,\"Simple\"";

    private static string CsvConFilaInvalida => "enunciado,opciones,correcta_idx,categoria,dificultad,explicacion\n" +
        "\"Pregunta buena\",\"A|B|C\",1,Cat1,facil,\"ok\"\n" +
        "\"Mala sin opciones\",\"SoloUna\",0,Cat1,facil,\"mala\"\n" +
        "\"Otra buena\",\"X|Y\",0,Cat2,medio,\"ok2\"";

    [Fact]
    public async Task Import_csv_valido_2_filas_crea_2()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);

        var resp = await TestAuthHelper.ImportarPreguntasConRespuestaAsync(authClient, CsvValido2Filas, "text/csv");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var json = await TestData.ReadJson(resp);
        Assert.Equal(2, json.GetProperty("total").GetInt32());
        Assert.Equal(2, json.GetProperty("creadas").GetInt32());
        Assert.Equal(0, json.GetProperty("errores").GetArrayLength());

        // Verificar que se persisten y listan
        var lista = await TestAuthHelper.ListarPreguntasAsync(authClient);
        Assert.True(lista.GetProperty("total").GetInt32() >= 2);
    }

    [Fact]
    public async Task Import_csv_con_fila_invalida_reporta_errores_y_crea_validas()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);

        var resp = await TestAuthHelper.ImportarPreguntasConRespuestaAsync(authClient, CsvConFilaInvalida, "text/csv");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var json = await TestData.ReadJson(resp);
        Assert.Equal(3, json.GetProperty("total").GetInt32());
        Assert.Equal(2, json.GetProperty("creadas").GetInt32());
        var errores = json.GetProperty("errores").EnumerateArray().ToList();
        Assert.Single(errores);
        var err = errores[0];
        // fila 3 (cabecera es 1, primera data 2, mala es 3)
        Assert.Equal(3, err.GetProperty("fila").GetInt32());
        // motivo debe contener opciones_invalidas o similar
        var motivo = err.GetProperty("motivo").GetString() ?? "";
        Assert.Contains("opciones", motivo, StringComparison.OrdinalIgnoreCase);

        // Solo 2 deben estar en listado
        var lista = await TestAuthHelper.ListarPreguntasAsync(authClient);
        Assert.Equal(2, lista.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Import_mime_invalido_400()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);

        var resp = await TestAuthHelper.ImportarPreguntasConRespuestaAsync(authClient, CsvValido2Filas, "application/json");
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        var body = await resp.Content.ReadAsStringAsync();
        Assert.Contains("formato", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Import_sin_archivo_400()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);

        // Enviar form sin file
        using var form = new System.Net.Http.MultipartFormDataContent();
        var resp = await authClient.PostAsync("/api/preguntas/import", form);
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    [Fact]
    public async Task Import_cabecera_invalida_400()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var csvBadHeader = "enunciado,opciones\n\"Solo\",\"A|B\",0\n";
        var resp = await TestAuthHelper.ImportarPreguntasConRespuestaAsync(authClient, csvBadHeader, "text/csv");
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        var body = await resp.Content.ReadAsStringAsync();
        Assert.Contains("cabecera", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Import_con_dificultad_invalida_reporta_error()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var csv = "enunciado,opciones,correcta_idx,categoria,dificultad,explicacion\n\"Q\",\"A|B\",0,Cat,extrema,\"\"";
        var resp = await TestAuthHelper.ImportarPreguntasConRespuestaAsync(authClient, csv, "text/csv");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var json = await TestData.ReadJson(resp);
        Assert.Equal(1, json.GetProperty("total").GetInt32());
        Assert.Equal(0, json.GetProperty("creadas").GetInt32());
        Assert.Equal(1, json.GetProperty("errores").GetArrayLength());
    }

    [Fact]
    public async Task Import_requiere_autenticacion_401()
    {
        using var factory = new LiveContestFactory();
        var anon = factory.CreateClient();
        using var form = new System.Net.Http.MultipartFormDataContent();
        var bytes = System.Text.Encoding.UTF8.GetBytes(CsvValido2Filas);
        var fileContent = new System.Net.Http.ByteArrayContent(bytes);
        fileContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/csv");
        form.Add(fileContent, "file", "preguntas.csv");
        var resp = await anon.PostAsync("/api/preguntas/import", form);
        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
    }

    [Fact]
    public async Task Import_correcta_idx_fuera_de_rango_reporta_error()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (authClient, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var csv = "enunciado,opciones,correcta_idx,categoria,dificultad,explicacion\n\"Q\",\"A|B\",5,Cat,facil,\"\"";
        var resp = await TestAuthHelper.ImportarPreguntasConRespuestaAsync(authClient, csv, "text/csv");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var json = await TestData.ReadJson(resp);
        Assert.Equal(0, json.GetProperty("creadas").GetInt32());
        Assert.Equal(1, json.GetProperty("errores").GetArrayLength());
        var motivo = json.GetProperty("errores")[0].GetProperty("motivo").GetString() ?? "";
        Assert.Contains("correcta", motivo, StringComparison.OrdinalIgnoreCase);
    }
}
