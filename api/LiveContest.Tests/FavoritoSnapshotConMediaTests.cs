using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.PixelFormats;

namespace LiveContest.Tests;

public class FavoritoSnapshotConMediaTests
{
    private static int GetInt(JsonElement el, string name)
    {
        if (el.TryGetProperty(name, out var a) && a.TryGetInt32(out var va)) return va;
        var snake = ToSnake(name);
        if (el.TryGetProperty(snake, out var b) && b.TryGetInt32(out var vb)) return vb;
        var pascal = char.ToUpper(name[0]) + name[1..];
        if (el.TryGetProperty(pascal, out var c) && c.TryGetInt32(out var vc)) return vc;
        var camel = char.ToLower(name[0]) + name[1..];
        if (el.TryGetProperty(camel, out var d) && d.TryGetInt32(out var vd)) return vd;
        return 0;
    }

    private static string ToSnake(string name)
    {
        if (string.IsNullOrEmpty(name)) return name;
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            if (char.IsUpper(c))
            {
                if (i > 0) sb.Append('_');
                sb.Append(char.ToLowerInvariant(c));
            }
            else if (char.IsDigit(c))
            {
                if (i > 0 && !char.IsDigit(name[i - 1]) && sb.Length > 0 && sb[^1] != '_') sb.Append(c);
                else sb.Append(c);
            }
            else sb.Append(c);
        }
        return sb.ToString();
    }

    private static byte[] GenerarImagenValida(int w = 200, int h = 200)
    {
        using var img = new Image<Rgba32>(w, h);
        // Fill with solid color to generate valid JPEG
        img.ProcessPixelRows(accessor =>
        {
            for (int y = 0; y < accessor.Height; y++)
            {
                var row = accessor.GetRowSpan(y);
                for (int x = 0; x < row.Length; x++) row[x] = new Rgba32(120, 180, 220);
            }
        });
        using var ms = new MemoryStream();
        img.Save(ms, new JpegEncoder { Quality = 80 });
        return ms.ToArray();
    }

    private static string? GetSnapshotImagenPrincipal(JsonElement fav)
    {
        JsonElement snap;
        if (fav.TryGetProperty("elementoSnapshot", out var a)) snap = a;
        else if (fav.TryGetProperty("elemento_snapshot", out var b)) snap = b;
        else if (fav.TryGetProperty("ElementoSnapshot", out var c)) snap = c;
        else return null;
        if (snap.ValueKind == JsonValueKind.Null) return null;
        if (snap.TryGetProperty("imagen_principal", out var ip)) return ip.GetString();
        if (snap.TryGetProperty("imagenPrincipal", out var ip2)) return ip2.GetString();
        if (snap.TryGetProperty("ImagenPrincipal", out var ip3)) return ip3.GetString();
        return null;
    }

    [Fact]
    public async Task FavoritoSnapshot_permanece_con_url_externa_tras_subir_nueva_imagen_Minio()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var reg = await TestAuthHelper.RegistrarYLoginAsync(client);
        var auth = reg.Client;
        var orgId = reg.OrganizadorId;

        var crearEv = await auth.PostAsJsonAsync("/api/eventos", TestData.EventoConCatalogo(orgId, $"evt-favsnap-{Guid.NewGuid():N}"[..6], true, 20));
        Assert.Equal(HttpStatusCode.Created, crearEv.StatusCode);
        var eventoJson = await TestData.ReadJson(crearEv);
        var eventoId = GetInt(eventoJson, "id");

        var externa1 = $"https://cdn.example.com/ext-{Guid.NewGuid():N}.webp";
        var externa2 = $"https://cdn.example.com/ext-{Guid.NewGuid():N}.webp";
        var externa3 = $"https://cdn.example.com/ext-{Guid.NewGuid():N}.webp";

        var el1 = await TestAuthHelper.CrearElementoAsync(auth, nombre: $"Elem FavSnap 1 {Guid.NewGuid():N}"[..8], categoria: "remeras", estado: "activo", posicion: 0, imagenes: new List<string> { externa1 });
        var el2 = await TestAuthHelper.CrearElementoAsync(auth, nombre: $"Elem FavSnap 2 {Guid.NewGuid():N}"[..8], categoria: "remeras", estado: "activo", posicion: 1, imagenes: new List<string> { externa2 });
        var el3 = await TestAuthHelper.CrearElementoAsync(auth, nombre: $"Elem FavSnap 3 {Guid.NewGuid():N}"[..8], categoria: "remeras", estado: "activo", posicion: 2, imagenes: new List<string> { externa3 });
        var id1 = GetInt(el1, "id");
        var id2 = GetInt(el2, "id");
        var id3 = GetInt(el3, "id");

        var anon = factory.CreateClient();
        var participanteReg = await TestAuthHelper.RegistrarParticipanteAsync(anon, eventoId, email: $"favsnap-{Guid.NewGuid():N}"[..6] + "@test.local");
        var codigo = participanteReg.CodigoAcceso;
        Assert.False(string.IsNullOrWhiteSpace(codigo));
        var part = TestAuthHelper.CrearClienteParticipante(factory, codigo);

        var seleccion = new List<int> { id1, id2, id3 };
        var respSel = await TestAuthHelper.SeleccionarFavoritosConRespuestaAsync(part, seleccion);
        Assert.Equal(HttpStatusCode.Created, respSel.StatusCode);

        var listaAntes = await TestAuthHelper.ListarFavoritosAsync(part);
        Assert.Equal(3, listaAntes.GetArrayLength());

        // Verificar snapshot inicial usa externa URL
        var fav1Antes = listaAntes.EnumerateArray().First(f =>
        {
            var eid = f.TryGetProperty("elementoId", out var a) ? a.GetInt32() : f.TryGetProperty("elemento_id", out var b) ? b.GetInt32() : f.GetProperty("ElementoId").GetInt32();
            return eid == id1;
        });
        var imgAntes = GetSnapshotImagenPrincipal(fav1Antes);
        Assert.Equal(externa1, imgAntes);

        var fav2Antes = listaAntes.EnumerateArray().First(f =>
        {
            var eid = f.TryGetProperty("elementoId", out var a) ? a.GetInt32() : f.TryGetProperty("elemento_id", out var b) ? b.GetInt32() : f.GetProperty("ElementoId").GetInt32();
            return eid == id2;
        });
        Assert.Equal(externa2, GetSnapshotImagenPrincipal(fav2Antes));

        // Organizador sube nueva imagen MinIO al elemento 1
        var jpeg = GenerarImagenValida(200, 200);
        var uploadResp = await TestAuthHelper.SubirImagenAElementoConRespuestaAsync(auth, id1, jpeg, "nueva-foto.jpg", "image/jpeg");
        Assert.Equal(HttpStatusCode.Created, uploadResp.StatusCode);
        var uploadJson = JsonDocument.Parse(await uploadResp.Content.ReadAsStringAsync()).RootElement;
        // upload debe tener variantes o url_publica con /images/
        var hasMinioUrl = false;
        if (uploadJson.TryGetProperty("url_publica", out var up) && up.GetString() != null && up.GetString()!.Contains("/images/")) hasMinioUrl = true;
        if (uploadJson.TryGetProperty("urlPublica", out var up2) && up2.GetString() != null && up2.GetString()!.Contains("/images/")) hasMinioUrl = true;
        if (uploadJson.TryGetProperty("variantes", out var vars) && vars.ValueKind == JsonValueKind.Object)
        {
            foreach (var kv in vars.EnumerateObject())
            {
                if (kv.Value.GetString() != null && kv.Value.GetString()!.Contains("/images/")) hasMinioUrl = true;
            }
        }
        Assert.True(hasMinioUrl, "Upload debe retornar url publica con /images/");

        // GET favoritos de nuevo debe mantener snapshot viejo
        var listaDespues = await TestAuthHelper.ListarFavoritosAsync(part);
        Assert.Equal(3, listaDespues.GetArrayLength());
        var fav1Despues = listaDespues.EnumerateArray().First(f =>
        {
            var eid = f.TryGetProperty("elementoId", out var a) ? a.GetInt32() : f.TryGetProperty("elemento_id", out var b) ? b.GetInt32() : f.GetProperty("ElementoId").GetInt32();
            return eid == id1;
        });
        var imgDespues = GetSnapshotImagenPrincipal(fav1Despues);
        Assert.Equal(externa1, imgDespues);
        Assert.DoesNotContain("/images/", imgDespues ?? "");

        var fav2Despues = listaDespues.EnumerateArray().First(f =>
        {
            var eid = f.TryGetProperty("elementoId", out var a) ? a.GetInt32() : f.TryGetProperty("elemento_id", out var b) ? b.GetInt32() : f.GetProperty("ElementoId").GetInt32();
            return eid == id2;
        });
        Assert.Equal(externa2, GetSnapshotImagenPrincipal(fav2Despues));
    }
}
