# Diseño: media-upload

## Context

Ver `proposal.md — Why`. Estado actual relevante:

- `ApplicationDbContext` tiene `Elemento` con `Imagenes List<string>` jsonb (URLs externas), `Categoria`, `Estado`, `HasQueryFilter(x => x.OrganizadorId == CurrentOrganizadorId)`, sin tabla `ElementoImagen` ni `MediaAsset`. `Favorito` guarda `ElementoSnapshot` JSON con `imagen_principal` string (URL al momento de elegir) y `ElementoId` nullable `SET NULL` si se borra elemento. `Pregunta` tiene `ImagenUrl string?` (URL externa opcional) + `ImagenUrl` max 2048, sin `ImagenObjectKey` ni variantes, también con `HasQueryFilter` por organizador. `Evento` tiene `CatalogoHabilitado` y `PreguntasCongeladas` pero no `BannerObjectKey`/`FondoObjectKey`; `Organizador` no tiene `LogoObjectKey`. No existe `IImageStorageService` ni pipeline de procesamiento; `docker-compose.yml` ya levanta MinIO (`minio:9000`) y `ImageStorage__Minio__*` están cableados en `Program.cs` vía env pero sin uso. Tests usan `LiveContestFactory` + `TestAuthHelper` JWT y `ParticipantCode` para favoritos/catálogo; no hay tests de upload. Decisiones ya resueltas: MinIO S3-compatible (`context/open-questions.md:7`), prefijos por organizador, imágenes por URL externa o MinIO (`context/open-questions.md:10`), pipeline WebP/AVIF/thumb y límites 10 MB / 4000x4000 (`context/media.md`), y diferir `ElementoImagen fuente=minio` a este change (`catalog-and-favorites/design.md:1`).

Restricciones: monolito modular .NET 10, EF Core/Npgsql, PostgreSQL 16, Docker Compose, Nginx `/images/*` → MinIO, sin microservicios, Ley 25.326 (aislamiento por organizador, no exponer cross-tenant), latencia móvil 3G/4G Argentina (necesita variantes thumb/webp), `JWT_KEY` obligatoria fuera de Testing, `UseForwardedHeaders`, HSTS/`nosniff`/`DENY`, CORS rechaza `*` en prod.

## Goals / Non-Goals

**Goals:**
- Upload por organizador autenticado JWT a MinIO con estructura `organizadores/{organizador_id}/{tipo}/{entidad_id}/{uuid}_{variante}.webp`, aislado por `organizador_id`, `PlatformAdmin` transversal.
- Validación estricta: mime `image/jpeg|png|webp` (rechazar SVG/GIF por defecto), tamaño ≤10 MB, dimensiones ≤4000x4000 (downsample si mayor), magic bytes + `Image.Identify` (no confiar en extensión ni `Content-Type`), archivo parseable, strip EXIF.
- Procesamiento y optimización: con **ImageSharp** (preferido) generar `original` normalizado (max 1200px lado mayor si >1200), `webp` 80-85%, `avif` si codec disponible (opcional), `thumb` 300x300 WebP crop centrado, fallback `jpeg` si original no es jpeg; registrar `variantes` jsonb y exponer URL pública (presignada o proxied).
- CRUD de media: `POST /api/media/upload` (multipart `file` + `tipo`), `GET /api/media` paginado con filtros, `GET /{id}`, `DELETE /{id}` (borra MinIO + DB), y asociación a elementos/preguntas/eventos (`POST /elementos/{id}/imagenes`, `POST /preguntas/{id}/imagen`, reorden).
- Integración con catálogo y preguntas: `GET /elementos`, `GET /eventos/{id}/catalogo` y `GET /participantes/me/favoritos` resuelven URL a variante `webp`/`thumb` si existe, fallback a `url_externa`; snapshot de favorito permanece inmutable tras upload posterior.
- Tenant isolation 404-no-enumeration y tests de integración con mock MinIO.

**Non-Goals:**
- UI SvelteKit, drag&drop, preview, editor de recorte ( `admin-panel-ui` ).
- Importar y copiar a MinIO masivo desde URLs externas o integración ecommerce (segunda etapa).
- SignalR realtime, scoring, ganador, sorteo consuelo.
- CDN externo, Cloudinary/Imgix, o procesamiento async con Hangfire/Redis (pipeline síncrono en request con timeout 30s es suficiente para 10 MB; si escala migrar a `BackgroundService`).
- SVG para fotos, GIF animado, video, o múltiples buckets por organizador (un bucket `livecontest` con prefijo por organizador es suficiente).

## Decisions

### 1. Modelo: ElementoImagen dedicada + Pregunta.ImagenObjectKey, opcional MediaAsset unificado

**Decision:** Crear entidad `ElementoImagen` como tabla hija de `Elemento` (id, elemento_id FK `Cascade`, organizador_id denormalizado para `HasQueryFilter` y para no hacer join a `Elemento` en cada query de media, posicion int, fuente `externa|minio`, url_externa nullable, object_key nullable, variantes jsonb `Dictionary<string,string>` con `original, webp, avif, thumb`, mime_type, tamaño_bytes, ancho, alto, created_at) con `HasIndex(OrganizadorId)`, `HasIndex(ElementoId)` y `HasIndex(ElementoId, Posicion).IsUnique()` para orden. Mantener `Elemento.Imagenes List<string>` jsonb legacy sin borrar (compatibilidad y rollback); en `Up()` migrar cada elemento existente: por cada URL en `Imagenes` crear una fila `ElementoImagen` con `fuente=externa`, `url_externa=url`, `posicion=index`, sin `object_key`. Futuros uploads crean filas con `fuente=minio` y `object_key` con variantes. `ElementoService.Listar` y `CatalogoController` exponen `imagenes` como lista de URLs resueltas: si hay `ElementoImagen` con `fuente=minio`, usar `variantes["webp"] ?? variantes["original"]` vía `IImageStorageService.GetPublicUrl`; si no, usar `url_externa`. Para `Pregunta`, añadir `ImagenObjectKey string?` (max 512) + `ImagenVariantes jsonb` (mismo shape) y mantener `ImagenUrl` externa como fallback; `PreguntaService` resuelve igual. Para `Evento`/`Organizador` no crear columnas nuevas en este MVP si el tiempo apremia; modelarlos como `tipo=evento_banner|evento_fondo|organizador_logo` con `entidad_id` nullable en `ElementoImagen` renombrada a `MediaAsset` si se quiere unificación — pero para simplicidad inicial mantener `ElementoImagen` dedicada y añadir `MediaAsset` genérica solo si se necesita logo/banner sin `Elemento`. Propuesta: crear `MediaAsset` genérica (id, organizador_id, tipo enum string `elemento|pregunta|evento_banner|evento_fondo|organizador_logo`, entidad_id nullable, object_key, variantes jsonb, mime, tamaño, dimensiones) y que `ElementoImagen` sea una vista/proyección de `MediaAsset` con `tipo=elemento`. Elegir una: implementar `MediaAsset` unificada desde inicio para no duplicar tablas (menos migraciones). En tasks se deja como 1 entidad unificada `MediaAsset` con `ElementoId` nullable FK para no romper FK si tipo no es elemento.

**Alternativas:**
- Solo `Elemento.Imagenes` jsonb con `object_key` string: pierde posición, fuente, variantes tipadas y query de orden; no permite thumb separado.
- `ElementoImagen` con `fuente` pero sin `MediaAsset` genérica: obliga a crear `PreguntaImagen`, `EventoImagen` tablas separadas → proliferación. Unificada es más mantenible.
- Bucket por organizador: `context/open-questions.md:7` dice buckets separados, pero `.env.example` y `docker-compose.yml` usan un bucket `livecontest` único con `MINIO_BUCKET`. Un bucket con prefijo `organizadores/{id}/` es más simple (evita crear 100 buckets, ACL por prefix), y si se quiere aislamiento fuerte se puede migrar a bucket por org sin cambiar `object_key` (solo cambiar bucket name). Elegir prefijo.

Justificación: migración incremental desde jsonb a tabla hija preserva datos y permite rollback (`Down` borra filas minio pero restaura jsonb). `HasQueryFilter` por `OrganizadorId` garantiza deny-by-default y `PlatformAdmin` con `IgnoreQueryFilters`.

### 2. Storage: IImageStorageService sobre MinIO S3-compatible (un bucket + prefijo)

**Decision:** Interfaz `IImageStorageService` con `Task<string> UploadAsync(Stream, objectKey, contentType, CancellationToken)`, `Task DeleteAsync(objectKey)`, `string GetPublicUrl(objectKey)` (si `MINIO_PUBLIC_URL` configurado usa presigned URL 1h via `PresignedGetObjectAsync`, si no retorna `/images/{objectKey}` para Nginx proxy), `Task EnsureBucketExistsAsync()`. Implementación `MinioImageStorageService` usando `Minio` SDK ( `MinioClient` ) o `AWSS3` SDK compatible (S3 endpoint `MINIO_ENDPOINT`). Al arrancar (`Program.cs` tras `Migrate`) llamar `EnsureBucketExistsAsync` (idempotente). ObjectKey: `organizadores/{organizadorId}/{tipo}/{entidadIdOrTemp}/{uuid}_{variante}.webp` (ej `organizadores/12/elementos/45/3f1a_original.webp`). No guardar variantes como objetos separados con mismo uuid base pero sufijo `_webp`, `_thumb`. Política: bucket `livecontest` privado, acceso vía presigned o Nginx auth (Nginx `/images/` proxy a MinIO con `proxy_pass http://minio:9000/livecontest`).

**Alternativas:**
- Filesystem local (`uploads/organizadores/...`): simple pero no escala, no CDN, no S3. Descartado porque MinIO ya está en Compose.
- Cloudinary/Imgix SaaS: sin procesamiento local pero costo y dependencia externa. Descartado.
- `IImageStorageService` con filesystem en Testing y MinIO en prod: sí, para tests mockear con `InMemoryImageStorageService` que guarda en `Dictionary` y retorna `memory://`.

Trade-off: un bucket con prefijo simplifica IAM; si se necesita borrado por organizador basta con `ListObjects(prefix)`. Delete de `MediaAsset` debe borrar todas las variantes (4 deletes).

### 3. Procesamiento: ImageSharp (preferido) con variantes WebP/AVIF/Thumb

**Decision:** `IImageProcessingService` con `Task<ProcessedImage> ProcessAsync(Stream input, string fileName, CancellationToken)` que: 1) valida tamaño ≤10 MB (si `IFormFile.Length > 10*1024*1024` → 400), 2) lee header para magic bytes (`FF D8` JPEG, `89 50 4E 47` PNG, `52 49 46 46` + `WEBP` WebP) y además `Image.Identify(stream)` para confirmar que es imagen parseable (rechazar polyglot), 3) carga con `Image.Load(stream)` (ImageSharp) para obtener `Width/Height`, valida ≤4000x4000 (si >4000, resize proporcional a 4000 con `ResizeMode.Max` y `Sampler` bicúbico), 4) strip metadata (`image.Metadata.ExifProfile = null; image.Metadata.IptcProfile = null`), 5) genera variantes: `original` (si lado mayor >1200, resize a 1200), encode a `webp` calidad 80 via `WebpEncoder{ Quality=80 }` y guardar stream; `thumb` 300x300 con `ResizeMode.Crop` centrado y encode webp; `avif` opcional si `AvifEncoder` disponible (ImageSharp no tiene AVIF nativo; usar `SkiaSharp` o `Magick.NET` para AVIF, pero para MVP si no está disponible solo generar webp y thumb y dejar `avif=null`); 6) retorna diccionario `variante->Stream` + metadata `mime, ancho, alto, tamaño`. Todo con `using` para dispose.

**Alternativas:**
- Sharp (Node.js) / libvips CLI: no aplica en .NET.
- SkiaSharp: maduro, rápido, soporta WebP/AVIF via `SKPixmap` pero requiere `libSkiaSharp.so` nativo (más peso Docker). ImageSharp es pure .NET, sin nativo, más simple para build.
- ImageMagick/Magick.NET: versátil pero más lento y pesado.
- Cloud processing (Lambda): overkill.

Justificación contexto argentino 3G/4G: WebP 80-85% + thumb 300 reduce payload 60-70% vs JPEG original; EXIF strip ahorra 20-50 KB.

### 4. Validación de contenido más allá de extensión

**Decision:** Validar en orden: `IFormFile.FileName` extensión en `{.jpg,.jpeg,.png,.webp}` (rechaza `.svg,.gif` a menos que se habilite luego), `ContentType` debe ser `image/jpeg|image/png|image/webp` (pero no confiar, solo whitelist), `Length` ≤10 MB, magic bytes (leer 12 bytes header y comparar), `Image.Identify` (si lanza `UnknownImageFormatException` → 400 `imagen_no_valida`), dimensiones ≤4000x4000 (si mayor se downsamplea en vez de rechazar, pero si >8000 rechazar por abuso). Rechazar si `Width*Height > 16M` pixeles. Si falla cualquier check → `400` con `ApiError("imagen_invalida", ...)` con detalle `motivo`.

**Alternativa:** Solo validar extensión: vulnerable a polyglot y zip-bomb. Descartado.

### 5. API de media con JWT y aislamiento

**Decision:** `MediaController` con `[Authorize]` (JWT default). `POST /api/media/upload` con `multipart/form-data` (`file` required, `tipo` string enum requerido, `entidad_id` int? opcional para asociar ya). Validar `tipo` en `elemento|pregunta|evento_banner|evento_fondo|organizador_logo`; si `tipo=elemento` y `entidad_id` provisto, verificar que `Elemento.OrganizadorId == CurrentOrganizadorId` (o `PlatformAdmin`), si no → `404`. Si `entidad_id` null, subir como huérfano y retornar `MediaResponse` para luego asociar via `POST /elementos/{id}/imagenes` con `media_id`. `GET /api/media?tipo=&entidad_id=&page=&pageSize=&buscar=` lista solo del organizador (`HasQueryFilter`), paginado 20/100, `AsNoTracking`. `GET /api/media/{id}` y `DELETE /api/media/{id}` validan ownership (404 si no). `DELETE` borra variantes de MinIO (best-effort, log si falla) y fila DB; si era imagen principal de `Pregunta.ImagenObjectKey` limpia campo. `PlatformAdmin` usa `IgnoreQueryFilters` para ver todo (solo soporte). Rate limit `media_upload` 20/min por IP (nuevo policy en `Program.cs`).

**Alternativa:** Endpoint `POST /api/elementos/{id}/imagenes/upload` directo sin `/api/media`: duplica lógica de validación; mejor centralizar upload en `/api/media` y asociar, pero también ofrecer shortcut `POST /elementos/{id}/imagenes` que acepta `file` directo y hace upload+link en una operación (más ergonómico para frontend). Implementar ambos: `MediaController.Upload` + `ElementosController.UploadImagen` que delega a `IMediaService`.

### 6. Asociación a Elemento y Pregunta y resolución de URLs

**Decision:** `IMediaService.AsociarAElementoAsync(organizadorId, elementoId, mediaId, posicion?)` crea/actualiza `ElementoImagen` o `MediaAsset` con `tipo=elemento` y `entidad_id=elementoId`, `posicion` auto-increment si null (max+1). `PUT /api/elementos/{id}/imagenes/orden` con `int[] mediaIds` reordena `posicion`. `POST /api/preguntas/{id}/imagen` hace upload+asociación atómica (reemplaza anterior: borra viejo `MediaAsset` si existe). Lectura: `ElementoResponse` y `CatalogoPublicoResponse` incluyen `imagenes: string[]` (URLs resueltas) y además `imagenes_detalle: MediaResponse[]` opcional con variantes para que frontend use `<picture>` con `srcset` webp/avif/thumb. `Participant` catalog público `GET /eventos/{id}/catalogo` resuelve igual pero solo `url_publica` (variante webp). `Favorito.ElementoSnapshot` no se actualiza al subir nueva imagen (snapshot inmutable, correcto).

**Alternativa:** Mantener `Elemento.Imagenes` jsonb sincronizado con `MediaAsset` (escribir en ambos): facilita rollback pero duplica fuente de verdad. Elegir `MediaAsset` como fuente primaria y mantener jsonb solo para legacy externa; en `GET` combinar ambas.

### 7. Serving y variantes

**Decision:** `MediaResponse` incluye `variantes: { original: url, webp: url, avif: url?, thumb: url }` donde cada `url` es `GetPublicUrl(objectKeyVariante)`. Si `MINIO_PUBLIC_URL` no configurado y Nginx proxy está en `/images/`, `GetPublicUrl` retorna `/images/{objectKey}` y Nginx hace `proxy_pass http://minio:9000/livecontest/{objectKey}`. Para AVIF si no se generó, `avif=null` y frontend usa webp. `thumb` se usa en listados (`GET /elementos` y `GET /catalogo`) para ahorrar ancho de banda móvil.

**Alternativa:** Content-Negotiation server-side (servir WebP o AVIF según `Accept`): más complejo; mejor `<picture>` client-side.

### 8. Tests

**Decision:** `InMemoryImageStorageService` para Testing (diccionario `objectKey -> byte[]`) registrado cuando `Environment.IsEnvironment("Testing")` (override en `LiveContestFactory`). `MediaUploadApiTests` cubre: upload JPEG válido 201, PNG/WebP válidos, SVG/GIF rechazado 400, >10 MB 400, magic bytes mismatch 400, dimensiones >4000 downsample, cross-tenant 404 (B intenta delete media de A), PlatformAdmin ve todo. `MediaListDeleteTests` y `ElementoImagenIntegrationTests` (elemento con 2 imágenes externas → subir 1 a MinIO → listar ve 3 con posiciones, reorden, delete, snapshot favorito sigue con URL vieja). `MediaMultiTenancyTests` con dos organizadores. Factory helpers: `SubirMediaAsync(token, fileBytes, fileName, tipo, entidadId)`, `CrearElementoConImagenAsync`.

## Risks / Trade-offs

- **Migración desde jsonb a tabla**: `Elemento.Imagenes` puede tener 0-5 URLs por elemento; data-migration en `Up()` itera todos los elementos (puede ser 1000s) → hacerlo en SQL o C# loop con batch 500 para no bloquear. Rollback `Down` borra `MediaAsset` con `fuente=externa` (no afecta MinIO).
- **ImageSharp AVIF**: ImageSharp 3.x no encodea AVIF nativo; si se requiere AVIF, añadir `SkiaSharp` o `Magick.NET` con `libavif` pero aumenta Docker layer. MVP puede documentar `avif=null` y solo WebP+thumb, suficiente para 3G.
- **MinIO bucket único vs por organizador**: prefijo evita crear buckets dinámicos; si se exige bucket por org, `EnsureBucketExists` debe crear `livecontest-org-{id}` y `GetPublicUrl` debe incluir bucket. Prefijo es más simple y ya compatible con `.env` `MINIO_BUCKET=livecontest`.
- **Procesamiento síncrono bloquea request** 1-2s para 10 MB → usar `CancellationToken` y timeout 30s; si p99 >3s migrar a `BackgroundService` con `IHostedService` y retornar `202` con `processing` state.
- **Memory**: cargar 10 MB + 3 variantes (original+webp+thumb) puede usar 40 MB por request; limitar concurrencia con `SemaphoreSlim(4)` o `RateLimiter` para media.
- **Cross-tenant enumeration**: `HasQueryFilter` + 404 no 403 previene leak de IDs; test obligatorio.
- **Snapshot inmutable**: favorito guarda `imagen_principal` URL al momento; upload posterior no reescribe snapshot (fairness). Documentar.
- **Nginx /images proxy**: debe configurarse `proxy_pass http://minio:9000/livecontest/` con `proxy_set_header`; si no, presigned URLs expiran en 1h y participante fuera de ventana ve 403. Presigned es más seguro que público.
- **Legislación 25.326**: imágenes no contienen PII, pero si organizador sube foto con participante, queda bajo su responsabilidad; no exponer entre organizadores.

## Migration Plan

1. DTOs `MediaUploadRequest`, `MediaResponse`, `ReordenImagenesRequest`, `ElementoImagenResponse` con snake_case aliases.
2. Entidad `MediaAsset` (o `ElementoImagen`) + actualización `Pregunta.ImagenObjectKey/ImagenVariantes`, `ApplicationDbContext` Fluent (`HasQueryFilter`, índices, `variantes` jsonb), crear `DbSet<MediaAsset>`.
3. Migración `AddMediaUpload` con `CreateTable MediaAssets`, `AddColumn ImagenObjectKey` en `Preguntas`, data-migration: `INSERT INTO MediaAssets (OrganizadorId, Tipo, EntidadId, Posicion, Fuente, UrlExterna) SELECT OrganizadorId, 'elemento', Id, generate_subscripts(Imagenes,1), 'externa', unnest(Imagenes) FROM Elementos WHERE Imagenes IS NOT NULL` (jsonb).
4. `IImageStorageService`/`MinioImageStorageService` + `IImageProcessingService`/`ImageSharpProcessingService`, registro en `Program.cs` (AddScoped), `EnsureBucketExists` al iniciar, policy `media_upload`.
5. `MediaController` + métodos en `ElementosController`/`PreguntasController`, `IMediaService` con upload, associar, reorden, delete, validaciones.
6. Actualizar `ElementoService.Listar/Obtener` y `CatalogoController` para resolver URLs desde `MediaAsset`.
7. Tests helpers + suites, `dotnet build`, `dotnet test`, `docker compose config` y smoke: subir JPEG 201, listar 200, borrar 204, cross-tenant 404, catálogo público ve thumb.

Rollback: `dotnet ef database update <prev>` borra tabla y columnas; `Elemento.Imagenes` jsonb permanece intacto.

## Open Questions

Ninguna bloqueante. AVIF exacto (WebP solo vs AVIF) se itera tras medir CPU en VPS; prefijo vs bucket por organizador se confirma con primer deploy a Ukiyo (prefijo suficiente). Límite 10 MB / 4000x4000 se mantiene salvo feedback de organizador con fotos de catálogo más pesadas.
