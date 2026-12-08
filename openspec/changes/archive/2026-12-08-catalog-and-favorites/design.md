# Diseño: catalog-and-favorites

## Context

Ver `proposal.md` — Why. Estado actual relevante:

- `ApplicationDbContext` ya tiene `DbSet<Elemento>` con `OrganizadorId`, `Nombre`, `Descripcion`, `Imagenes List<string>` jsonb, `Precio`, `Moneda`, `EnlaceExt`, `Categoria`, `Posicion`, `Estado`, navegación a `Organizador`, `Favoritos`, índice `OrganizadorId`, `HasQueryFilter(x => x.OrganizadorId == CurrentOrganizadorId)`. `Imagenes` es `List<string>` mapeada a `jsonb` (URLs externas). No hay entidad `ElementoImagen` separada ni `ElementoImpresion`/`Click`. `Favorito` tiene `ParticipanteId`, `ElementoId nullable`, `Posicion 1..3`, `EventoId`, `ElementoSnapshot string?`, FKs a `Participante`/`Elemento`/`Evento`, índices `ParticipanteId+Posicion unique`, `EventoId`, `OnDelete SetNull` para Elemento.
- `Evento` tiene `OrganizadorId`, `Estado` (Borrador→Programado→EnPreparacion→EnVivo→Finalizado→Archivado/Cancelado), `CantidadPreguntas`, `PreguntasCongeladas`, pero **no** tiene `CatalogoHabilitado` (se añade aquí). `GaleriaId` legacy nullable sin uso.
- `Participante` tiene `EventoId`, `OrganizadorId`, `CodigoAcceso` unique, `HasQueryFilter` por organizador, auth `ParticipantCode` ya funciona (`ParticipantesController` con `X-Participant-Code` / `?codigo=`).
- `question-bank` cerró banco por organizador, selección aleatoria y congelación (`EventoPregunta` snapshot). Patrón de validación de `quiz`/`favoritos` bloqueados por `PreguntasCongeladas` y por `Estado`.
- Tests usan `LiveContestFactory` + `TestAuthHelper` (JWT organizador) y `TestData` con helpers de pregunta/participante. No hay helpers de elemento/favorito.
- Decisiones ya resueltas en `context/catalog.md` (galería por organizador, imágenes por URL externa o MinIO, importación CSV, favoritos 3 ordenados con snapshot, métricas 3/2/1), `context/domain-model.md` (Elemento pertenece a Organizador, Favorito 1:3), `context/contest.md` (entrada cerrada, countdown 1 min bloquea registro y favoritos).

Restricciones: monolito modular, .NET 10, PostgreSQL 16, EF Core/Npgsql, Docker Compose, sin microservicios, Ley 25.326 aplica a datos de participante (no exponer entre organizadores), latencia móvil Argentina (3G/4G), sin Identity para participantes.

## Goals / Non-Goals

**Goals:**
- CRUD completo de elementos por organizador con JWT, aislado, paginado, filtrable y con validaciones estrictas (precio/moneda acoplados, URL, categoría libre).
- Importación CSV masiva con reporte parcial (no all-or-nothing) de elementos.
- Flag `catalogo_habilitado` por evento que habilita/omite el paso de favoritos en el flujo participante.
- Selección de exactamente 3 favoritos ordenados por participante vía `CodigoAcceso`, con snapshot inmutable (nombre + imagen principal) y bloqueo server-authoritative al pasar a `en_preparacion`/`en_vivo`.
- Tracking de impresiones (ficha) y clics (enlace externo) por participante/elemento/evento, y métricas agregadas ponderadas `score = votos_1ra*3 + votos_2da*2 + votos_3ra*1` con tasa de completitud y export CSV.
- Tenant isolation 404-no-enumeration y `PlatformAdmin` transversal.

**Non-Goals:**
- UI, upload MinIO, optimización WebP/AVIF, validación magic bytes, buckets por organizador (change `media-upload`).
- Integración ecommerce (Shopify/Tiendanube), “importar y copiar a MinIO”, segunda etapa scraping.
- SignalR realtime, scoring, ranking, ganador, sorteo consuelo.
- Export general de participantes/resultados y email marketing.

## Decisions

### 1. Elemento sigue como `List<string>` jsonb para MVP; ElementoImagen separado se difiere a `media-upload`

**Decision:** Mantener `Elemento.Imagenes List<string>` mapeada a `jsonb` ( URLs externas ) en este change. No crear tabla `ElementoImagen` con `fuente`/`object_key` ahora. Validar cada URL con `Uri.TryCreate` y `http/https` y longitud max 2048. `Precio` y `Moneda` se validan acoplados: si `Precio` tiene valor, `Moneda` requerida y debe ser ISO 4217 alpha-3 (validar contra lista `ARS,USD,EUR,BRL` + genérico 3 letras mayúsculas); si `Precio` es null, `Moneda` debe ser null (normalizar). `Estado` enum string `activo|inactivo` (default `activo`), `Categoria` string libre max 100 normalizada a null si vacía, `Posicion` int nullable `>=0` para orden manual.

**Alternativas:**
- Crear `ElementoImagen` con `fuente=externa|minio`, `url_externa`, `object_key`, `url_publica` ya en este change: rompe compatibilidad con `List<string>` existente y duplica trabajo de `media-upload` (que debe introducir MinIO, `IImageStorageService`, variantes). Mejor incremental: este change deja `Imagenes` como URLs y `media-upload` migra a `ElementoImagen` con data-migration (copiar primera URL a `url_externa`).
- Guardar imágenes como tabla separada sin jsonb: más normalizado pero YAGNI para MVP con 1-5 URLs por elemento; jsonb es suficiente y ya está en `Pregunta.Opciones`.

Justificación: minimiza migración, reusa pipeline de `Pregunta`, y deja la decisión de storage abstracta para `media-upload` sin bloquear catálogo.

### 2. Evento.CatalogoHabilitado bool y validación de transición

**Decision:** Añadir `Evento.CatalogoHabilitado bool` con `HasDefaultValue(false)`. DTOs `CrearEventoRequest` y `ActualizarEventoRequest` exponen `catalogo_habilitado bool?` (o `bool` con default false). `EventoResponse` expone `catalogo_habilitado` snake. Regla: toggle solo permitido en `Borrador`/`Programado`; si evento en `EnPreparacion`/`EnVivo`/`Finalizado`/`Archivado`/`Cancelado`, `PUT /eventos/{id}` o `PATCH /estado` que intente cambiar el flag retorna `409 evento_no_disponible`. `HasQueryFilter` sigue igual. Si `CatalogoHabilitado=false`, el flujo de favoritos se omite y el participante pasa directo a sala de espera.

**Alternativas:**
- Usar `GaleriaId` existente para indicar habilitación (null = deshabilitado): confunde galería específica vs flag booleano y no permite reutilizar la misma galería del organizador entre eventos. Flag booleano es explícito y agnóstico.
- Flag por `EventoPregunta` vs `Evento`: no, catálogo no es por evento sino por organizador, el evento solo decide si lo usa.

### 3. CRUD de elementos con JWT y HasQueryFilter (patrón Pregunta)

**Decision:** `ElementosController` con `[Authorize]` JWT. `POST /api/elementos` crea con `OrganizadorId` del claim (ignora body si trae otro). `GET /api/elementos` con `?buscar` (nombre/descripcion/categoria), `?categoria`, `?estado` (`activo`/`inactivo`), `?page`/`pageSize` (default 20, max 100), orden por `Posicion ASC, Id DESC`, `AsNoTracking()`. `GET /api/elementos/{id}`, `PUT`, `DELETE` validan ownership y retornan `404` cross-tenant (no `403`). `PlatformAdmin` usa `IgnoreQueryFilters()` y ve todo. Validaciones via DataAnnotations + servicio (precio/moneda, URL).

**Alternativa:** Endpoint `GET /api/eventos/{id}/elementos` para elementos por evento: incorrecto porque elementos son por organizador, no por evento. Mantener `/api/elementos` global y `/api/eventos/{eventoId}/catalogo` para participante (filtrado por organizador del evento) es más RESTful y respeta multi-tenancy.

### 4. Importación CSV de elementos

**Decision:** `POST /api/elementos/import` con `multipart/form-data` (`file`), `text/csv` max 2MB, 1000 filas max, 1 request por organizador. Parsing server-side sin dependencia pesada si es simple (split + `TextFieldParser` o `CsvHelper` ligero). Columnas esperadas `nombre,descripcion,precio,moneda,enlace_externo,categoria,posicion,estado,imagenes` donde `imagenes` es pipe-separated `url1|url2|url3`. Cabecera case-insensitive, trim. Fila válida → crea `Elemento`; fila inválida → acumula `{ fila, motivo }` sin abortar lote, todo en transacción (una por lote, rollback solo de inválidas). Respuesta `200 { total, creados, errores }`. Limitar tamaño y validar MIME.

**Alternativas:**
- JSON bulk import: más técnico para organizador no técnico; CSV es amigable para Excel/Sheets y es el que pide `context/catalog.md`.
- Transacción all-or-nothing: frustrante si 1 fila mala rechaza 500 buenas. Mejor partial success documentado.

### 5. Favoritos: autenticación por CodigoAcceso, exactamente 3 ordenados, snapshot inmutable

**Decision:** Nuevo `FavoritosController` o métodos en `ParticipantesController`: `POST /api/participantes/me/favoritos` con `Authorization: ParticipantCode` (handler ya existente), body `{ elemento_ids: [int,int,int] }` validado: length 3, distintos, todos existen y pertenecen al `OrganizadorId` del `Evento` del participante (via `participante.OrganizadorId`), estado `activo` (se puede permitir `inactivo` pero se advierte; para MVP se rechaza `inactivo` con `400 elemento_no_disponible`). Servicio hace `DELETE` previos de ese participante+evento y crea 3 nuevos `Favorito` con `Posicion 1..3`, `EventoId = participante.EventoId`, `ElementoSnapshot = JsonSerializer.Serialize(new { nombre, descripcion, imagen_principal = imagenes.FirstOrDefault(), precio, moneda, categoria })` al momento. `ElementoId` FK nullable `SetNull` si luego se borra el elemento, snapshot permanece. `GET /api/participantes/me/favoritos` retorna lista ordenada con snapshot deserializado. `Idempotente`: re-POST antes de bloqueo reemplaza.

**Alternativas:**
- Permitir `PUT` con posiciones individuales `{ posicion:1, elemento_id: X }`: más requests y más estados intermedios inválidos (menos de 3). Bulk POST de 3 es atómico y simple.
- Guardar snapshot como columnas separadas (`SnapshotNombre`, `SnapshotImagen`): más tipado pero snapshot JSON es flexible para `media-upload` futuro (cuando imagen pase a MinIO, snapshot conserva URL original sin migración de columnas).

Validación `CatalogoHabilitado` y bloqueo por estado: si `Evento.CatalogoHabilitado==false` → `409 catalogo_no_habilitado`; si `Evento.Estado` en `EnPreparacion`/`EnVivo`/`Finalizado`/`Archivado`/`Cancelado` → `409 favoritos_bloqueados`. También si evento no encontrado → `404`.

### 6. Bloqueo server-authoritative alineado con PreguntasCongeladas

**Decision:** Reusar la misma transición que congela preguntas: cuando `Evento.Estado` pasa a `EnPreparacion`/`EnVivo` (via `PATCH /estado`), se setea `PreguntasCongeladas=true` ya existente y además se considera que favoritos están bloqueados (no necesita flag extra `FavoritosBloqueados`; se deriva de `Estado` + `CatalogoHabilitado`). Servicio `FavoritoService` chequea `evento.Estado` antes de cualquier `POST`/`DELETE`/`Reorden`. Si vuelve a `Borrador`/`Programado` (transición permitida), se permite re-editar favoritos (desbloqueo). Documentar que el countdown de 1 min inicia con `en_preparacion`; a partir de ahí nadie puede cambiar favoritos.

**Alternativa:** Añadir `Evento.FavoritosBloqueados bool` separado: duplica estado ya expresado por `Estado`; derivar de `Estado` es suficiente y evita flag inconsistente.

### 7. Métricas: agregación por Favorito + tablas ligeras para impresiones/clics

**Decision:** Para MVP, métricas se componen de:
- **Votos por posición**: `SELECT elemento_id, posicion, COUNT(*) FROM Favoritos WHERE evento_id = @eventoId GROUP BY elemento_id, posicion`. Servicio calcula `votos_1ra`, `votos_2da`, `votos_3ra`, `popularidad = votos_1ra*3 + votos_2da*2 + votos_3ra*1` en memoria (C#) tras query agrupada. Evita N+1.
- **Tasa completitud**: `participantes_con_favoritos = COUNT(DISTINCT participante_id) FROM Favoritos WHERE evento_id = X` (los que tienen 3) / `total_participantes` del evento.
- **Impresiones/clics**: crear entidades ligeras `ElementoImpresion` (`Id, ElementoId, EventoId, ParticipanteId, CreatedAt`) y `ElementoClick` igual, con índice `EventoId+ElementoId` y `ParticipanteId`. Endpoints `POST /api/participantes/me/elementos/{elementoId}/impresion` y `/click` (ParticipantCode) hacen `INSERT` idempotente por participante+elemento+evento+dia opcional, o simplemente insertan y cuentan. `GET /metricas/catalogo` hace `COUNT` por `evento_id, elemento_id`. Si no hay filas, retorna 0. Para 2.000 participantes × 20 elementos = 40k impresiones posibles, OK para Postgres.
- **Ranking**: ordenar elementos por `popularidad DESC` en servicio tras agregación.
- **Export CSV**: `GET /api/eventos/{eventoId}/metricas/catalogo/export?format=csv` retorna CSV con columnas `elemento_id,nombre,impresiones,clics,votos_1ra,votos_2da,votos_3ra,popularidad` con `Content-Type text/csv`.

**Alternativas:**
- Contadores en `Elemento` (`Impresiones int, Clicks int`): no permite granularidad por evento (elemento reutilizable entre eventos necesita por-evento). Descartado.
- Redis counters + batch flush: overkill para MVP; Postgres `COUNT` agrupado es suficiente (<100ms para 6k favoritos). Si escala, migrar a Redis en `contest-realtime`.

Trade-off: inserts por impresión pueden ser altos (2k × 20 = 40k inserts). Mitigación: endpoint de impresión es opcional; si el cliente no lo llama, métrica queda en 0 pero no rompe flujo. Documentar que impresión es best-effort y se puede samplear.

### 8. Catálogo público para participante y tracking

**Decision:** `GET /api/eventos/{eventoId}/catalogo` con `ParticipantCode` (o `AllowAnonymous` + `?codigo=` validado manualmente) lista elementos `activos` del `OrganizadorId` del evento, paginado, filtros `buscar`/`categoria`, orden `posicion`. Aislado: participante solo ve catálogo del organizador de su evento; si intenta con evento de otro organizador y código de otro participante → `401/404`. Este endpoint es el que usa la UI móvil para “explorar galería” antes de seleccionar favoritos.

**Alternativa:** Reusar `GET /api/elementos` con JWT para participante: no, participante no tiene JWT sino `CodigoAcceso`; necesita su propio scope. Mantener dos superficies: `/api/elementos` (JWT organizador, admin) y `/api/eventos/{id}/catalogo` (ParticipantCode, lectura).

### 9. Validaciones argentinas y seguridad

**Decision:** Validar `precio` como `decimal(12,2)` con `>=0`, `moneda` si hay precio, longitud `nombre` 1..200, `descripcion` 0..2000, URLs con `Uri.TryCreate` y `http/https`, `categoria` max 100. Sanitizar `nombre`/`descripcion` (trim, no HTML). Rate limiting para `POST /elementos/import` (10/min por IP) y para `POST /favoritos` (20/min por IP) opcional, pero MVP puede no rate-limitar favoritos porque ya hay limit para `registro` y el volumen es menor. `HasQueryFilter` deny-by-default; `PlatformAdmin` con `IgnoreQueryFilters` solo para soporte, nunca exponer entre organizadores.

**Justificación contexto argentino:** moneda default `ARS` si organizador no especifica, pero permitir `USD`/`ARS`/`BRL`; textos legales de catálogo no auto-generados; latencia 3G/4G → paginación 20 y `AsNoTracking` para catálogo público.

### 10. Tests

**Decision:** Helpers `TestData.CrearElementoAsync(token, categoria, estado)` via `POST /api/elementos`, `RegistrarParticipanteAsync(eventoId)` que retorna `codigo`, `SeleccionarFavoritosAsync(codigo, [ids])`, `RegistrarImpresionAsync(codigo, elementoId)`. Factory expone escenarios de tenant (A/B), import CSV, snapshot, bloqueo. Tests usan `WebApplicationFactory` + `TestAuthHelper` JWT y `ParticipantCode` handler. InMemory para lógica, Postgres real en CI si disponible; jsonb se mockea con `List<string>` serializada.

## Risks / Trade-offs

- **Migración de Evento.CatalogoHabilitado** → default false no rompe datos existentes; eventos ya creados quedan sin catálogo hasta que organizador lo habilite explícitamente (correcto).
- **Elemento.Imagenes jsonb vs ElementoImagen futuro** → snapshot de favorito guarda `imagen_principal` string; cuando `media-upload` migre a `ElementoImagen`, el snapshot seguirá siendo válido (URL histórica) sin necesidad de re-escribir favoritos.
- **Snapshot inmutable vs live edit** → si organizador edita elemento tras selección, el evento no cambia (correcto para fairness y para premio). Documentar en spec.
- **Cross-tenant enumeration** → `HasQueryFilter` + `404` no `403` previene enumeración de IDs; test cross-tenant obligatorio para elementos y favoritos.
- **Impresiones flood** → 40k inserts por evento pueden presionar DB; mitigación: `POST /impresion` es idempotente por participante+elemento (unique index `participante_id, elemento_id, evento_id` con `ON CONFLICT DO NOTHING`) y cliente debe llamar solo al abrir detalle, no al listar.
- **CSV inyección** → validar `precio` numérico, `posicion` int, `estado` enum, longitud de URLs, limitar 2MB/1000 filas; rechazar filas con `nombre` vacío.
- **Concurrencia 2.000 participantes seleccionando favoritos simultáneamente** → cada `POST` es `DELETE + INSERT` 3 filas en transacción por participante (row-level lock por `participante_id`); no hay contención global, solo por participante.
- **InMemory no soporta jsonb/ORDER BY RANDOM** → tests de agregación de métricas se validan en servicio con `ToList()` previo; no se depende de SQL específico.
- **Legislación 25.326** → favoritos no contienen datos personales sensibles, pero métricas agregadas por elemento no exponen PII; export de métricas solo accesible con JWT organizador propietario.

## Migration Plan

1. DTOs `CrearElementoRequest`, `ActualizarElementoRequest`, `ElementoResponse`, `ImportarElementosResponse`, `SeleccionFavoritosRequest`, `FavoritoResponse`, `MetricaCatalogoResponse`, `CatalogoPublicoResponse` con DataAnnotations y validación de URL/moneda.
2. Entidad `Evento.CatalogoHabilitado bool` (default false), índices `Elemento(Categoria, Estado)`, entidades `ElementoImpresion`/`ElementoClick` (si se opta por tabla) con `HasIndex(EventoId, ElementoId)` y `HasIndex(ParticipanteId)`, `Favorito.OrganizadorId` implícito via `Participante` (no hace falta denormalizar).
3. Migración `AddCatalogAndFavorites` con `AddColumn CatalogoHabilitado`, `CreateTable ElementoImpresion/Click` (si aplica), `AlterColumn` si se ajusta `Elemento.Imagenes` (no necesario), índices.
4. `IElementoService`/`ElementoService` (CRUD, Listar con filtros, Import, Validaciones), `IFavoritoService`/`FavoritoService` (Seleccionar, Listar, Bloqueo por Estado, Snapshot), `IMetricaCatalogoService` (Agregación votos, impressions, clicks, popularidad, tasa completitud, export CSV).
5. Controllers: `ElementosController` (CRUD + import), `FavoritosController` o métodos en `ParticipantesController` (Seleccionar/Listar por `ParticipantCode`), `MetricasCatalogoController` o endpoints en `EventosController` (`GET /eventos/{id}/metricas/catalogo` y `/export` con JWT), `GET /api/eventos/{id}/catalogo` público participante.
6. `EventoService.CambiarEstadoAsync` y `ActualizarAsync` validan `CatalogoHabilitado` y bloqueo de favoritos; `Program.cs` registra servicios (`AddScoped`), mantiene `UseForwardedHeaders`, JWT y `ParticipantCode` schemes, aliases snake_case.
7. Tests helpers + suites, `dotnet build`, `dotnet test`, `docker compose config`.

Rollback: `dotnet ef database update <prev>` revierte columna y tablas; borrar controllers/servicios no afecta `Pregunta`/`Participante`.

## Open Questions

Ninguna bloqueante. Imagen por MinIO y variantes WebP/AVIF quedan para `media-upload`; aquí `imagenes` es solo URL externa. Peso exacto de popularidad `3/2/1` ya resuelto en `context/open-questions.md:6` (no 5/3/1). Tasa de completitud exacta y export de métricas se iteran tras feedback de primer concurso real con Ukiyo.
