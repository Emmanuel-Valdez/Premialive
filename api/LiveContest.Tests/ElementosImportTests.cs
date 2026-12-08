using System.Net;
using System.Text.Json;

namespace LiveContest.Tests;

public class ElementosImportTests
{
    private static string CsvValido2Filas => "nombre,descripcion,precio,moneda,enlace_externo,categoria,posicion,estado,imagenes\n" +
        "Remera1,Desc,100,ARS,https://tienda.com/a,remeras,10,activo,https://cdn.com/a.webp\n" +
        "Remera2,Desc2,200,USD,https://tienda.com/b,remeras,11,activo,https://cdn.com/b.webp|https://cdn.com/c.webp";

    [Fact]
    public async Task Import_csv_valido_2_filas_crea_2()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (auth, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var resp = await TestAuthHelper.ImportarElementosConRespuestaAsync(auth, CsvValido2Filas, "text/csv");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var json = await TestData.ReadJson(resp);
        Assert.Equal(2, json.GetProperty("total").GetInt32());
        Assert.Equal(2, json.GetProperty("creados").GetInt32());
        Assert.Equal(0, json.GetProperty("errores").GetArrayLength());
        var lista = await TestAuthHelper.ListarElementosAsync(auth);
        Assert.True(lista.GetProperty("total").GetInt32() >= 2);
    }

    [Fact]
    public async Task Import_csv_con_fila_invalida_reporta_errores_y_crea_validas()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (auth, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var csv = "nombre,descripcion,precio,moneda,enlace_externo,categoria,posicion,estado,imagenes\n" +
            "Buena,Desc,100,ARS,https://tienda.com/a,remeras,1,activo,https://cdn.com/a.webp\n" +
            ",Desc,100,ARS,https://tienda.com/b,remeras,2,activo,https://cdn.com/b.webp\n" + // fila 3 sin nombre
            "OtraBuena,Desc2,50,USD,https://tienda.com/c,otros,3,activo,\n";
        var resp = await TestAuthHelper.ImportarElementosConRespuestaAsync(auth, csv, "text/csv");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var json = await TestData.ReadJson(resp);
        Assert.Equal(3, json.GetProperty("total").GetInt32());
        Assert.Equal(2, json.GetProperty("creados").GetInt32());
        var errores = json.GetProperty("errores").EnumerateArray().ToList();
        Assert.Single(errores);
        Assert.Equal(3, errores[0].GetProperty("fila").GetInt32());
        var motivo = errores[0].GetProperty("motivo").GetString() ?? "";
        Assert.Contains("nombre", motivo, StringComparison.OrdinalIgnoreCase);
        var lista = await TestAuthHelper.ListarElementosAsync(auth);
        Assert.Equal(2, lista.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Import_fila_precio_no_numerico_reporta_error()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (auth, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var csv = "nombre,descripcion,precio,moneda,enlace_externo,categoria,posicion,estado,imagenes\n" +
            "MalaPrecio,Desc,abc,ARS,https://tienda.com/a,remeras,1,activo,\n";
        var resp = await TestAuthHelper.ImportarElementosConRespuestaAsync(auth, csv, "text/csv");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var json = await TestData.ReadJson(resp);
        Assert.Equal(1, json.GetProperty("total").GetInt32());
        Assert.Equal(0, json.GetProperty("creados").GetInt32());
        Assert.Equal(1, json.GetProperty("errores").GetArrayLength());
        var motivo = json.GetProperty("errores")[0].GetProperty("motivo").GetString() ?? "";
        Assert.Contains("precio", motivo, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Import_mime_invalido_400()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (auth, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var resp = await TestAuthHelper.ImportarElementosConRespuestaAsync(auth, CsvValido2Filas, "application/json");
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        Assert.Contains("formato", await resp.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Import_sin_archivo_400()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (auth, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        using var form = new System.Net.Http.MultipartFormDataContent();
        var resp = await auth.PostAsync("/api/elementos/import", form);
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    [Fact]
    public async Task Import_cabecera_invalida_falta_nombre_400()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (auth, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var csvBad = "descripcion,precio\n\"Desc\",100\n";
        var resp = await TestAuthHelper.ImportarElementosConRespuestaAsync(auth, csvBad, "text/csv");
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        Assert.Contains("cabecera", await resp.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Import_filas_excede_1000_400()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (auth, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("nombre,descripcion,precio,moneda,enlace_externo,categoria,posicion,estado,imagenes");
        for (int i = 0; i < 1001; i++)
            sb.AppendLine($"Elem{i},Desc,10,ARS,https://tienda.com/{i},remeras,{i},activo,");
        var resp = await TestAuthHelper.ImportarElementosConRespuestaAsync(auth, sb.ToString(), "text/csv");
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        Assert.Contains("archivo", await resp.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Import_estado_invalido_reporta_error()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (auth, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var csv = "nombre,descripcion,precio,moneda,enlace_externo,categoria,posicion,estado,imagenes\n" +
            "MalaEstado,Desc,10,ARS,https://tienda.com/a,remeras,1,desconocido,\n";
        var resp = await TestAuthHelper.ImportarElementosConRespuestaAsync(auth, csv, "text/csv");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var json = await TestData.ReadJson(resp);
        Assert.Equal(0, json.GetProperty("creados").GetInt32());
        Assert.Equal(1, json.GetProperty("errores").GetArrayLength());
    }

    [Fact]
    public async Task Import_imagen_url_invalida_reporta_error()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (auth, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var csv = "nombre,descripcion,precio,moneda,enlace_externo,categoria,posicion,estado,imagenes\n" +
            "MalaImg,Desc,10,ARS,https://tienda.com/a,remeras,1,activo,ftp://bad.com/img.jpg\n";
        var resp = await TestAuthHelper.ImportarElementosConRespuestaAsync(auth, csv, "text/csv");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var json = await TestData.ReadJson(resp);
        Assert.Equal(0, json.GetProperty("creados").GetInt32());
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
        form.Add(fileContent, "file", "elementos.csv");
        var resp = await anon.PostAsync("/api/elementos/import", form);
        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
    }
}
