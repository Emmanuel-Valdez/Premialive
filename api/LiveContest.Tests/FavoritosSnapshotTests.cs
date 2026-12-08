using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace LiveContest.Tests;

public class FavoritosSnapshotTests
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
                if (i > 0 && !char.IsDigit(name[i - 1]) && sb.Length > 0 && sb[^1] != '_') sb.Append('_');
                sb.Append(c);
            }
            else sb.Append(c);
        }
        return sb.ToString();
    }

    private static JsonElement GetSnapshot(JsonElement fav)
    {
        if (fav.TryGetProperty("elementoSnapshot", out var a)) return a;
        if (fav.TryGetProperty("elemento_snapshot", out var b)) return b;
        if (fav.TryGetProperty("ElementoSnapshot", out var c)) return c;
        return default;
    }

    [Fact]
    public async Task Editar_elemento_no_cambia_snapshot()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var reg = await TestAuthHelper.RegistrarYLoginAsync(client);
        var auth = reg.Client;
        var orgId = reg.OrganizadorId;
        var crearEv = await auth.PostAsJsonAsync("/api/eventos", TestData.EventoConCatalogo(orgId, $"evt-{Guid.NewGuid():N}"[..6], true, 20));
        var eventoId = (await TestData.ReadJson(crearEv)).GetProperty("id").GetInt32();
        var el1 = await TestAuthHelper.CrearElementoAsync(auth, nombre: "Remera A", descripcion: "Desc A", precio: 100, moneda: "ARS", categoria: "remeras", imagenes: new List<string> { "https://cdn.com/a.webp" });
        var el2 = await TestAuthHelper.CrearElementoAsync(auth, nombre: "Remera B");
        var el3 = await TestAuthHelper.CrearElementoAsync(auth, nombre: "Remera C");
        var id1 = GetInt(el1, "id");
        var id2 = GetInt(el2, "id");
        var id3 = GetInt(el3, "id");

        var anon = factory.CreateClient();
        var r = await TestAuthHelper.RegistrarParticipanteAsync(anon, eventoId, email: $"snap-{Guid.NewGuid():N}"[..6]+"@test.local");
        var part = TestAuthHelper.CrearClienteParticipante(factory, r.CodigoAcceso);
        await TestAuthHelper.SeleccionarFavoritosAsync(part, new List<int> { id1, id2, id3 });

        var put = await auth.PutAsJsonAsync($"/api/elementos/{id1}", new { nombre = "Remera B", descripcion = "Desc B", precio = 999, moneda = "USD" });
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);

        var lista = await TestAuthHelper.ListarFavoritosAsync(part);
        Assert.Equal(3, lista.GetArrayLength());
        var fav1 = lista.EnumerateArray().First(f => {
            var eid = f.TryGetProperty("elementoId", out var a) ? a.GetInt32() : f.TryGetProperty("elemento_id", out var b) ? b.GetInt32() : f.GetProperty("ElementoId").GetInt32();
            return eid == id1;
        });
        var snap = GetSnapshot(fav1);
        Assert.Equal("Remera A", snap.TryGetProperty("nombre", out var n) ? n.GetString() : snap.GetProperty("Nombre").GetString());
        var desc = snap.TryGetProperty("descripcion", out var d) ? d.GetString() : snap.TryGetProperty("Descripcion", out var d2) ? d2.GetString() : null;
        Assert.Equal("Desc A", desc);
        var precio = snap.TryGetProperty("precio", out var p) ? (p.ValueKind == JsonValueKind.Number ? p.GetDecimal() : 0) : snap.TryGetProperty("Precio", out var p2) ? p2.GetDecimal() : 0;
        Assert.Equal(100, precio);
        var moneda = snap.TryGetProperty("moneda", out var m) ? m.GetString() : snap.TryGetProperty("Moneda", out var m2) ? m2.GetString() : null;
        Assert.Equal("ARS", moneda);
        var img = snap.TryGetProperty("imagen_principal", out var ip) ? ip.GetString() : snap.TryGetProperty("imagenPrincipal", out var ip2) ? ip2.GetString() : snap.TryGetProperty("ImagenPrincipal", out var ip3) ? ip3.GetString() : null;
        Assert.Equal("https://cdn.com/a.webp", img);
    }

    [Fact]
    public async Task Eliminar_elemento_deja_snapshot_con_elemento_id_null_o_original()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var reg = await TestAuthHelper.RegistrarYLoginAsync(client);
        var auth = reg.Client;
        var orgId = reg.OrganizadorId;
        var crearEv = await auth.PostAsJsonAsync("/api/eventos", TestData.EventoConCatalogo(orgId, $"evt-{Guid.NewGuid():N}"[..6], true, 20));
        var eventoId = (await TestData.ReadJson(crearEv)).GetProperty("id").GetInt32();
        var el1 = await TestAuthHelper.CrearElementoAsync(auth, nombre: "ParaEliminar", descripcion: "DescElim", imagenes: new List<string> { "https://cdn.com/elim.webp" });
        var el2 = await TestAuthHelper.CrearElementoAsync(auth, nombre: "El2");
        var el3 = await TestAuthHelper.CrearElementoAsync(auth, nombre: "El3");
        var id1 = GetInt(el1, "id");
        var id2 = GetInt(el2, "id");
        var id3 = GetInt(el3, "id");

        var anon = factory.CreateClient();
        var r = await TestAuthHelper.RegistrarParticipanteAsync(anon, eventoId, email: $"del-{Guid.NewGuid():N}"[..6]+"@test.local");
        var part = TestAuthHelper.CrearClienteParticipante(factory, r.CodigoAcceso);
        await TestAuthHelper.SeleccionarFavoritosAsync(part, new List<int> { id1, id2, id3 });

        var del = await auth.DeleteAsync($"/api/elementos/{id1}");
        Assert.Equal(HttpStatusCode.NoContent, del.StatusCode);

        var lista = await TestAuthHelper.ListarFavoritosAsync(part);
        Assert.Equal(3, lista.GetArrayLength());
        var favs = lista.EnumerateArray().ToList();
        var matches = favs.Where(f => {
            var eid = f.TryGetProperty("elementoId", out var a) ? (a.ValueKind == JsonValueKind.Null ? (int?)null : a.GetInt32()) : f.TryGetProperty("elemento_id", out var b) ? (b.ValueKind == JsonValueKind.Null ? (int?)null : b.GetInt32()) : f.TryGetProperty("ElementoId", out var c) ? (c.ValueKind == JsonValueKind.Null ? (int?)null : c.GetInt32()) : null;
            return eid == null || eid == id1;
        }).ToList();
        Assert.Single(matches);
        var favElim = matches[0];
        var snap = GetSnapshot(favElim);
        Assert.Equal("ParaEliminar", snap.TryGetProperty("nombre", out var n) ? n.GetString() : snap.GetProperty("Nombre").GetString());
        Assert.Equal(1, GetInt(favElim, "posicion"));
    }

    [Fact]
    public async Task Snapshot_contiene_campos_esperados()
    {
        using var factory = new LiveContestFactory();
        var client = factory.CreateClient();
        var reg = await TestAuthHelper.RegistrarYLoginAsync(client);
        var auth = reg.Client;
        var orgId = reg.OrganizadorId;
        var crearEv = await auth.PostAsJsonAsync("/api/eventos", TestData.EventoConCatalogo(orgId, $"evt-{Guid.NewGuid():N}"[..6], true, 20));
        var eventoId = (await TestData.ReadJson(crearEv)).GetProperty("id").GetInt32();
        var el = await TestAuthHelper.CrearElementoAsync(auth, nombre: "SnapTest", descripcion: "DescSnap", precio: 123, moneda: "ARS", categoria: "catSnap", imagenes: new List<string> { "https://cdn.com/snap1.webp", "https://cdn.com/snap2.webp" });
        var id = GetInt(el, "id");
        var el2 = await TestAuthHelper.CrearElementoAsync(auth, nombre: "E2");
        var el3 = await TestAuthHelper.CrearElementoAsync(auth, nombre: "E3");
        var anon = factory.CreateClient();
        var r = await TestAuthHelper.RegistrarParticipanteAsync(anon, eventoId, email: $"snap2-{Guid.NewGuid():N}"[..6]+"@test.local");
        var part = TestAuthHelper.CrearClienteParticipante(factory, r.CodigoAcceso);
        await TestAuthHelper.SeleccionarFavoritosAsync(part, new List<int> { id, GetInt(el2,"id"), GetInt(el3,"id") });
        var lista = await TestAuthHelper.ListarFavoritosAsync(part);
        var fav = lista.EnumerateArray().First(f => GetInt(f, "posicion") == 1);
        var snap = GetSnapshot(fav);
        Assert.True(snap.TryGetProperty("nombre", out _) || snap.TryGetProperty("Nombre", out _));
        Assert.True(snap.TryGetProperty("descripcion", out _) || snap.TryGetProperty("Descripcion", out _));
        Assert.True(snap.TryGetProperty("imagen_principal", out _) || snap.TryGetProperty("imagenPrincipal", out _) || snap.TryGetProperty("ImagenPrincipal", out _));
        Assert.True(snap.TryGetProperty("precio", out _) || snap.TryGetProperty("Precio", out _));
        Assert.True(snap.TryGetProperty("moneda", out _) || snap.TryGetProperty("Moneda", out _));
        Assert.True(snap.TryGetProperty("categoria", out _) || snap.TryGetProperty("Categoria", out _));
    }
}
