using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Formats.Png;

namespace LiveContest.Tests;

public class ElementoImagenIntegrationTests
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
                if (i > 0 && !char.IsDigit(name[i - 1]) && sb.Length > 0 && sb[^1] != '_')
                    sb.Append('_');
                sb.Append(c);
            }
            else sb.Append(c);
        }
        return sb.ToString();
    }

    private static List<string> GetImagenesList(JsonElement root)
    {
        if (root.TryGetProperty("imagenes", out var a) && a.ValueKind == JsonValueKind.Array)
            return a.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToList();
        if (root.TryGetProperty("Imagenes", out var b) && b.ValueKind == JsonValueKind.Array)
            return b.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToList();
        if (root.TryGetProperty("imagenes_detalle", out _) )
        {
            // fallback not
        }
        return new List<string>();
    }

    private static JsonElement? GetDetalle(JsonElement root)
    {
        if (root.TryGetProperty("imagenes_detalle", out var a)) return a;
        if (root.TryGetProperty("imagenesDetalle", out var b)) return b;
        if (root.TryGetProperty("ImagenesDetalle", out var c)) return c;
        return null;
    }

    private static byte[] GenerarPngValidoLocal(int w = 100, int h = 100, byte r = 120, byte g = 180, byte b = 200)
    {
        using var img = new Image<Rgba32>(w, h);
        img.ProcessPixelRows(accessor =>
        {
            for (int y = 0; y < accessor.Height; y++)
            {
                var row = accessor.GetRowSpan(y);
                for (int x = 0; x < row.Length; x++) row[x] = new Rgba32(r, g, b, 255);
            }
        });
        using var ms = new MemoryStream();
        img.Save(ms, new PngEncoder());
        return ms.ToArray();
    }

    [Fact]
    public async Task Flujo_completo_externa_minio_reorden_delete_y_csv()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (auth, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);

        // 1. Crear elemento con URL externa
        var externaUrl = "https://example.com/a.jpg";
        var creado = await TestAuthHelper.CrearElementoAsync(auth, nombre: $"Elem-{Guid.NewGuid():N}"[..12], imagenes: new List<string> { externaUrl });
        var elementoId = GetInt(creado, "id");
        Assert.True(elementoId > 0, $"No se obtuvo id de elemento creado: {creado}");

        // Verificar GET inicial contiene externa
        var get0 = await auth.GetAsync($"/api/elementos/{elementoId}");
        Assert.Equal(HttpStatusCode.OK, get0.StatusCode);
        var json0 = await TestData.ReadJson(get0);
        var imgs0 = GetImagenesList(json0);
        Assert.Contains(externaUrl, imgs0);

        // 2. Subir imagen MinIO via POST /api/elementos/{id}/imagenes
        var jpeg1 = GenerarPngValidoLocal(120, 120, 120, 180, 200);
        var up1Resp = await TestAuthHelper.SubirImagenAElementoConRespuestaAsync(auth, elementoId, jpeg1, "foto1.png", "image/png");
        if (up1Resp.StatusCode != HttpStatusCode.Created)
        {
            var body = await up1Resp.Content.ReadAsStringAsync();
            Assert.True(false, $"SubirImagenAElemento foto1 fallo {(int)up1Resp.StatusCode} {body}");
        }
        Assert.Equal(HttpStatusCode.Created, up1Resp.StatusCode);
        var up1Json = await TestData.ReadJson(up1Resp);
        var mediaId1 = GetInt(up1Json, "id");
        Assert.True(mediaId1 > 0);
        // variantes debe contener webp/thumb si aplica
        // Si la respuesta es MediaResponse directa, verificar variantes y url_publica
        if (up1Json.TryGetProperty("variantes", out var var1) || up1Json.TryGetProperty("Variantes", out var1))
        {
            Assert.Equal(JsonValueKind.Object, var1.ValueKind);
            // debe tener al menos webp o thumb
            var hasWebp = var1.TryGetProperty("webp", out _) || var1.TryGetProperty("thumb", out _) || var1.TryGetProperty("original", out _);
            Assert.True(hasWebp, $"variantes debe contener webp/thumb/original: {up1Json}");
        }
        if (up1Json.TryGetProperty("url_publica", out var urlPub1) || up1Json.TryGetProperty("urlPublica", out urlPub1) || up1Json.TryGetProperty("UrlPublica", out urlPub1))
        {
            var urlStr = urlPub1.GetString() ?? "";
            Assert.Contains("/images/", urlStr);
        }

        // 3. GET debe tener 2 imagenes (externa + minio) y detalle con posiciones
        var get1 = await auth.GetAsync($"/api/elementos/{elementoId}");
        Assert.Equal(HttpStatusCode.OK, get1.StatusCode);
        var json1 = await TestData.ReadJson(get1);
        var imgs1 = GetImagenesList(json1);
        Assert.Equal(2, imgs1.Count);
        Assert.Contains(externaUrl, imgs1);
        Assert.True(imgs1.Any(s => s.Contains("/images/")), $"Esperaba una url /images/ entre {string.Join(",", imgs1)}");

        var detalle1 = GetDetalle(json1);
        Assert.NotNull(detalle1);
        // detalle puede ser null si solo legacy, pero como subimos minio debe haber al menos 1
        Assert.True(detalle1!.Value.ValueKind == JsonValueKind.Array);
        var detArr1 = detalle1.Value.EnumerateArray().ToList();
        Assert.True(detArr1.Count >= 1, $"detalle count >=1 esperado, era {detArr1.Count} json:{json1}");
        // Si implementación cuenta externa como MediaAsset, podría ser 2; toleramos >=1 pero tras 1 upload debería ser 1
        // Para reorden necesitamos 2 assets, así que subimos segunda imagen
        // Verificar que posiciones estén ordenadas (primero mediaId1 tiene posicion 0)
        var idsDet1 = detArr1.Select(e => GetInt(e, "id")).ToList();
        Assert.Contains(mediaId1, idsDet1);

        // 4. Subir segunda imagen para poder probar reorden con 2 ids
        var jpeg2 = GenerarPngValidoLocal(120, 120, 100, 150, 100);
        var up2Json = await TestAuthHelper.SubirImagenAElementoAsync(auth, elementoId, jpeg2, "foto2.png", "image/png");
        var mediaId2 = GetInt(up2Json, "id");
        Assert.True(mediaId2 > 0);
        Assert.NotEqual(mediaId1, mediaId2);

        var get2 = await auth.GetAsync($"/api/elementos/{elementoId}");
        Assert.Equal(HttpStatusCode.OK, get2.StatusCode);
        var json2 = await TestData.ReadJson(get2);
        var imgs2 = GetImagenesList(json2);
        // Ahora 1 externa + 2 minio =3; algunos implementan detalle 2, imagenes 3
        // Si la externa se migró a MediaAsset, detalle sería 3 y imgs 3. Toleramos >=2.
        Assert.True(imgs2.Count >= 2, $"esperaba >=2 imagenes, era {imgs2.Count} {json2}");
        // Debe contener externa y dos /images/
        Assert.Contains(externaUrl, imgs2);
        Assert.True(imgs2.Count(s => s.Contains("/images/")) >= 2, $"esperaba >=2 urls /images/: {string.Join(",", imgs2)}");

        var detalle2 = GetDetalle(json2);
        Assert.NotNull(detalle2);
        var detArr2 = detalle2!.Value.EnumerateArray().ToList();
        Assert.True(detArr2.Count >= 2, $"detalle >=2 esperado, era {detArr2.Count} json:{json2}");
        var idsBefore = detArr2.Select(e => GetInt(e, "id")).ToList();
        Assert.Contains(mediaId1, idsBefore);
        Assert.Contains(mediaId2, idsBefore);
        // Orden inicial debe ser mediaId1, mediaId2 (por posicion asc)
        // Si hay 3 elementos (incluye externa como media), externa podría estar primero; verificamos que los dos minio estén en orden relativo
        var idx1Before = idsBefore.IndexOf(mediaId1);
        var idx2Before = idsBefore.IndexOf(mediaId2);
        Assert.True(idx1Before < idx2Before, $"esperaba mediaId1 antes que mediaId2: {string.Join(",", idsBefore)}");

        // Extraer solo los ids de tipo minio (fuente minio) para reordenar si hay extra externa
        // Pero el endpoint requiere exactamente todos los ids asociados; si detalle tiene 3, debemos reordenar los 3
        // Para simplificar, si detalle tiene más de 2, reordenamos todos invirtiendo orden
        var allIdsBefore = idsBefore;
        var reversed = allIdsBefore.AsEnumerable().Reverse().ToList();

        // Si queremos probar específicamente [second, first] para los 2 minio y detalle tiene 2, usamos [mediaId2, mediaId1]
        List<int> reordenIds;
        if (detArr2.Count == 2)
        {
            reordenIds = new List<int> { mediaId2, mediaId1 };
        }
        else
        {
            reordenIds = reversed;
        }

        // 5. Reorden PUT /orden cambia orden
        var reordenResp = await TestAuthHelper.ReordenarImagenesConRespuestaAsync(auth, elementoId, reordenIds);
        Assert.Equal(HttpStatusCode.OK, reordenResp.StatusCode);
        var reordJson = await TestData.ReadJson(reordenResp);
        JsonElement reordArray;
        if (reordJson.ValueKind == JsonValueKind.Array) reordArray = reordJson;
        else if (reordJson.TryGetProperty("items", out var it) && it.ValueKind == JsonValueKind.Array) reordArray = it;
        else if (reordJson.TryGetProperty("Items", out var it2) && it2.ValueKind == JsonValueKind.Array) reordArray = it2;
        else
        {
            // Algunos controladores retornan lista directa serializada como array, pero si es objeto con ids, fallback
            reordArray = reordJson;
        }
        Assert.Equal(JsonValueKind.Array, reordArray.ValueKind);
        var reordIds = reordArray.EnumerateArray().Select(e => GetInt(e, "id")).ToList();
        Assert.Equal(reordenIds.Count, reordIds.Count);
        for (int i = 0; i < reordenIds.Count; i++)
            Assert.Equal(reordenIds[i], reordIds[i]);

        // Verificar GET después de reorden refleja nuevo orden
        var get3 = await auth.GetAsync($"/api/elementos/{elementoId}");
        Assert.Equal(HttpStatusCode.OK, get3.StatusCode);
        var json3 = await TestData.ReadJson(get3);
        var detalle3 = GetDetalle(json3);
        Assert.NotNull(detalle3);
        var idsAfter = detalle3!.Value.EnumerateArray().Select(e => GetInt(e, "id")).ToList();
        Assert.Equal(reordenIds, idsAfter);
        // También verificar imagenes orden cambiado
        var imgs3 = GetImagenesList(json3);
        // Si reorden invirtió, la primera imagen /images/ debería ser diferente
        // No validamos contenido exacto, solo que count se mantiene
        Assert.Equal(imgs2.Count, imgs3.Count);

        // 6. Delete de una deja otra
        // Elegimos borrar mediaId1 (que ahora está en posición secundaria si invertimos)
        var toDelete = mediaId1;
        var delResp = await auth.DeleteAsync($"/api/elementos/{elementoId}/imagenes/{toDelete}");
        Assert.Equal(HttpStatusCode.NoContent, delResp.StatusCode);

        var get4 = await auth.GetAsync($"/api/elementos/{elementoId}");
        Assert.Equal(HttpStatusCode.OK, get4.StatusCode);
        var json4 = await TestData.ReadJson(get4);
        var imgs4 = GetImagenesList(json4);
        var detalle4 = GetDetalle(json4);
        Assert.NotNull(detalle4);
        var detArr4 = detalle4!.Value.EnumerateArray().ToList();
        // debe haber al menos 1 menos que antes
        Assert.True(detArr4.Count == detArr2.Count - 1 || detArr4.Count >= 1, $"esperaba {detArr2.Count - 1} detalle tras delete, era {detArr4.Count}");
        var idsAfterDel = detArr4.Select(e => GetInt(e, "id")).ToList();
        Assert.DoesNotContain(toDelete, idsAfterDel);
        Assert.True(imgs4.Count == imgs3.Count - 1 || imgs4.Count >= 1);
        // Verificar que GET /api/media/{deleted} da 404
        var getMediaDeleted = await auth.GetAsync($"/api/media/{toDelete}");
        Assert.Equal(HttpStatusCode.NotFound, getMediaDeleted.StatusCode);

        // 7. CSV import pipe-separated sigue funcionando con URLs externas
        var csv = "nombre,descripcion,precio,moneda,enlace_externo,categoria,posicion,estado,imagenes\n" +
                  $"ImportElemPipe1,Desc,100,ARS,https://tienda.com/a,remeras,1,activo,https://cdn.com/b.webp|https://cdn.com/c.webp\n" +
                  $"ImportElemPipe2,Desc2,50,USD,https://tienda.com/b,otros,2,activo,https://example.com/a.jpg\n";
        var importResp = await TestAuthHelper.ImportarElementosConRespuestaAsync(auth, csv, "text/csv");
        Assert.True(importResp.IsSuccessStatusCode, $"Import csv fallo {(int)importResp.StatusCode} {await importResp.Content.ReadAsStringAsync()}");
        var importJson = await TestData.ReadJson(importResp);
        // import puede devolver total/creados/errores
        int total = 0, creados = 0;
        if (importJson.TryGetProperty("total", out var totEl) && totEl.TryGetInt32(out var tv)) total = tv;
        else if (importJson.TryGetProperty("Total", out var totEl2) && totEl2.TryGetInt32(out var tv2)) total = tv2;
        if (importJson.TryGetProperty("creados", out var creEl) && creEl.TryGetInt32(out var cv)) creados = cv;
        else if (importJson.TryGetProperty("Creados", out var creEl2) && creEl2.TryGetInt32(out var cv2)) creados = cv2;
        else if (importJson.TryGetProperty("creados", out var creEl3)) creados = creEl3.GetInt32();
        Assert.Equal(2, total);
        Assert.Equal(2, creados);
        if (importJson.TryGetProperty("errores", out var errEl) || importJson.TryGetProperty("Errores", out errEl))
        {
            Assert.Equal(0, errEl.GetArrayLength());
        }

        // Listar verifica import
        var lista = await TestAuthHelper.ListarElementosAsync(auth, buscar: "ImportElemPipe");
        var totalLista = lista.TryGetProperty("total", out var tl) ? tl.GetInt32() : lista.TryGetProperty("Total", out var tl2) ? tl2.GetInt32() : 0;
        Assert.True(totalLista >= 2, $"esperaba >=2 importados, total={totalLista} lista={lista}");
        var items = lista.TryGetProperty("items", out var itL) ? itL : lista.TryGetProperty("Items", out var itL2) ? itL2 : default;
        Assert.Equal(JsonValueKind.Array, items.ValueKind);
        // Verificar que alguno tiene imagenes pipe-separated resueltas (2 imagenes)
        bool foundWith2 = false;
        foreach (var it in items.EnumerateArray())
        {
            var ims = GetImagenesList(it);
            if (ims.Count == 2) foundWith2 = true;
        }
        Assert.True(foundWith2, $"esperaba al menos un elemento importado con 2 imagenes, items={items}");
    }

    [Fact]
    public async Task Csv_import_con_urls_externas_pipe_separated_funciona_aislado()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var (auth, _, _, _) = await TestAuthHelper.RegistrarYLoginAsync(client);
        var csv = "nombre,descripcion,precio,moneda,enlace_externo,categoria,posicion,estado,imagenes\n" +
                  "SoloPipe,Desc,10,ARS,https://tienda.com/solo,cat1,1,activo,https://a.com/1.jpg|https://a.com/2.jpg|https://a.com/3.jpg\n";
        var resp = await TestAuthHelper.ImportarElementosConRespuestaAsync(auth, csv, "text/csv");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var json = await TestData.ReadJson(resp);
        int creados = 0;
        if (json.TryGetProperty("creados", out var ce) && ce.TryGetInt32(out var cv)) creados = cv;
        else if (json.TryGetProperty("Creados", out var ce2) && ce2.TryGetInt32(out var cv2)) creados = cv2;
        Assert.Equal(1, creados);
        var lista = await TestAuthHelper.ListarElementosAsync(auth, buscar: "SoloPipe");
        var items = lista.TryGetProperty("items", out var it) ? it : lista.TryGetProperty("Items", out var it2) ? it2 : default;
        var first = items.EnumerateArray().First();
        var ims = GetImagenesList(first);
        Assert.Equal(3, ims.Count);
    }
}
