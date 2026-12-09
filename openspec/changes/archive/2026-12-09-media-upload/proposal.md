# Propuesta: media-upload

## Why

Sin gestión de imágenes propias la plataforma depende 100% de URLs externas: `catalog-and-favorites` dejó `Elemento.Imagenes` como `List<string>` jsonb de URLs externas (`https` pipe-separated en CSV) y `Pregunta.ImagenUrl` como string externa opcional, ambos sin validación de contenido, sin almacenamiento en MinIO y sin optimización. `context/media.md` ya resolvió que el MVP debe soportar upload a MinIO con procesamiento (WebP, AVIF, miniatura 300x300), validación por tipo/tamaño/magic bytes y estructura por organizador, y `context/catalog.md` explícitamente difirió `ElementoImagen` con `fuente=minio` a este change (ver `catalog.md:166` y `catalog-and-favorites/design.md:1`). `context/technical.md` y `context/open-questions.md:7` fijaron MinIO S3-compatible como storage, con buckets/prefijos por organizador y deploy en Docker Compose.

El organizador aún no puede subir logos, banners de evento, imágenes de elementos de galería ni imágenes de preguntas sin depender de que la URL externa siga viva; no hay variantes optimizadas para mobile 3G/4G argentino, no hay thumbnails, no hay strip de EXIF, no hay control de 10 MB / 4000x4000, y `contest-realtime` necesitará imágenes optimizadas para la sincronización en vivo. Este change cierra el pipeline `catalog-and-favorites → media-upload → contest-realtime` (ver `roadmap.md: Change 6`) introduciendo `ElementoImagen`/`MediaAsset`, `IImageStorageService` (MinIO), pipeline de procesamiento con ImageSharp/SkiaSharp y APIs de gestión aisladas por `organizador_id`.

## What Changes

- **Modelo de datos**: crear entidad `ElementoImagen` (id, elemento_id FK, organizador_id denormalizado para query filter, posicion int, fuente `externa|minio`, url_externa nullable, object_key nullable, variantes jsonb `{ original, webp, avif, thumb }`, mime_type, tamaño_bytes, ancho, alto, created_at) con índices `(organizador_id)`, `(elemento_id, posicion)` unique y `HasQueryFilter` por organizador. Mantener `Elemento.Imagenes List<string>` jsonb como legacy de URLs externas y migrar en `Up()` cada URL existente a una fila `ElementoImagen` con `fuente=externa` y `posicion` según orden del array (data-migration, sin borrar jsonb para rollback fácil). Añadir `Pregunta.ImagenObjectKey` nullable + `ImagenVariantes` jsonb para soportar imagen de pregunta en MinIO (mantener `ImagenUrl` externa como fallback). Opcional: `Evento.BannerObjectKey`/`FondoObjectKey` y `Organizador.LogoObjectKey` como campos nullable si el alcance lo permite, o modelarlos como `MediaAsset` polimórfico con `tipo` + `entidad_id` para no proliferar columnas (decisión en design). Crear entidad genérica `MediaAsset` alternativa si se prefiere unificación (ver design Decision 1).

- **Storage**: implementar `IImageStorageService` con backend MinIO (Minio SDK / Awss3 SDK compatible) usando `ImageStorage__Minio__Endpoint/AccessKey/SecretKey/Bucket` ya presentes en `docker-compose.yml` y `.env.example`. Estructura de objetos `organizadores/{organizador_id}/{tipo}/{entidad_id}/{uuid}_{variante}.webp` (ej `organizadores/12/elementos/45/a1b2_original.webp`, `.../webp/a1b2.webp`, `.../thumb/a1b2_thumb.webp`). Crear bucket si no existe al arrancar (`EnsureBucketExistsAsync`) y exponer `GetPublicUrl(objectKey)` (url presignada o path proxied `/images/...` via Nginx) y `DeleteAsync(objectKey)`. Health check de MinIO ya existe en `/health/ready`.

- **Procesamiento**: pipeline síncrono en request (o `BackgroundService` si >2s) con **SixLabors.ImageSharp** (preferido pure-.NET, sin nativo) o **SkiaSharp** como alternativa: validar magic bytes + `Image.Identify` (no solo extensión), rechazar SVG, validar `mime` en `image/jpeg|png|webp`, tamaño ≤10 MB, dimensiones ≤4000x4000 (downsample si >4000), strip EXIF, redimensionar si excede límites, generar variantes: `original` (normalizado a 1200px lado mayor si >1200), `webp` calidad 80-85%, `avif` si codec disponible (opcional, fallback a solo webp), `thumb` 300x300 WebP recortado centrado, y opcional `jpeg` fallback. Guardar cada variante en MinIO y registrar paths en `variantes` jsonb.

- **Validación**: en `POST /api/media/upload` y `POST /api/elementos/{id}/imagenes` validar extensión + magic bytes (JPEG `FF D8`, PNG `89 50 4E`, WebP `RIFF....WEBP`), tamaño, dimensiones, que el archivo sea parseable por ImageSharp, y rechazar polyglot/zip-bomb. Validar `organizador_id` del token es owner del `elemento_id`/`pregunta_id`/`evento_id`.

- **APIs con JWT organizador** (aislado por `organizador_id`, `PlatformAdmin` transversal con `IgnoreQueryFilters`, cross-tenant → `404`):
  - `POST /api/media/upload` (`multipart/form-data` con `file` + `tipo` enum `elemento|pregunta|evento_banner|evento_fondo|organizador_logo` + `entidad_id` opcional) → `201` con `MediaResponse` (id, organizador_id, tipo, entidad_id, fuente=minio, object_key, variantes URLs, mime, tamaño, dimensiones).
  - `GET /api/media?tipo=&entidad_id=&page=&pageSize=` (lista paginada del organizador, `AsNoTracking`, filtros combinables) → `200`.
  - `GET /api/media/{id}` y `DELETE /api/media/{id}` (borra variantes de MinIO + fila DB, si era imagen principal de elemento/pregunta limpia referencia) → `200`/`204` o `404` cross-tenant.
  - `POST /api/elementos/{elementoId}/imagenes` (asociar ya subido o subir directo con `file`) con `posicion` opcional, crea `ElementoImagen` link y mantiene `Elemento.Imagenes` sincronizado para compatibilidad; `DELETE /api/elementos/{elementoId}/imagenes/{imagenId}` y `PUT /api/elementos/{elementoId}/imagenes/orden` para reordenar.
  - `POST /api/preguntas/{preguntaId}/imagen` (subir/reemplazar imagen de pregunta) → actualiza `Pregunta.ImagenObjectKey` + variantes.
  - `GET /api/eventos/{eventoId}/catalogo` y `GET /api/participantes/me/favoritos` deben exponer `imagenes` resueltas a URLs públicas (preferir variante `webp`/`thumb` si existe, fallback a `url_externa`).

- **Integración con catálogo y preguntas**: `ElementoService`/`PreguntaService` leen `ElementoImagen` (fuente minio → construir URL via `IImageStorageService`) y `Favorito.ElementoSnapshot` sigue guardando `imagen_principal` como URL resuelta al momento de seleccionar (snapshot no se reescribe si luego se sube nueva imagen a MinIO). Import CSV de elementos mantiene `imagenes` pipe-separated como URLs externas (no descarga), pero organizador puede luego reemplazar por uploads a MinIO via API.

- **Seguridad y performance**: `HasQueryFilter` deny-by-default, `Authorize` JWT, validar `JWT_KEY` y `UseForwardedHeaders` ya existentes, `nosniff`/`DENY`. Rate-limit `media_upload` 20/min por IP (nuevo policy). Paginación default 20 max 100, `AsNoTracking` para listados públicos. Procesamiento con límite de memoria (stream, no cargar >10 MB + variantes en RAM sin dispose).

- **Tests**: integración con `LiveContestFactory` + `TestAuthHelper` (mock `IImageStorageService` con in-memory o MinIO Testcontainers), cubriendo upload válido, validación tipo/tamaño/magic bytes, cross-tenant 404, variantes generadas, delete, reorden y snapshot inmutable.

## Capabilities

### New Capabilities

- `media-upload`: upload de imágenes a MinIO por organizador con validación (tipo, tamaño 10 MB, dimensiones 4000x4000, magic bytes), pipeline de optimización (WebP 80-85%, AVIF opcional, thumb 300x300, strip EXIF, resize), almacenamiento con estructura `organizadores/{id}/...`, gestión vía `/api/media` (upload/listar/borrar) y asociación a elementos/preguntas/eventos, variantes resueltas a URL pública, aislado por `organizador_id`.

### Modified Capabilities

- `data-model`: añade `ElementoImagen` (y/o `MediaAsset` unificado) con `fuente`, `object_key`, `variantes` jsonb; `Pregunta` añade `ImagenObjectKey`/`ImagenVariantes`; `Evento`/`Organizador` opcionalmente añaden `*ObjectKey` para banner/fondo/logo; migración `AddMediaUpload` con data-migration desde `Elemento.Imagenes` jsonb.
- `catalog-and-favorites`: `Elemento` pasa de solo `List<string>` jsonb a soportar `ElementoImagen` con `fuente=minio`; `GET /elementos`, `GET /eventos/{id}/catalogo` y `Favorito` snapshot resuelven URL desde MinIO si existe.
- `question-bank`: `Pregunta` soporta imagen en MinIO además de `ImagenUrl` externa; `GET /preguntas` expone `imagen_url` resuelta.
- `event-management` / `organizer-management`: opcionalmente exponen logo/banner/fondo desde MinIO.

## No-objetivos

- UI en SvelteKit para galería, uploader drag&drop o preview de variantes (change `admin-panel-ui`).
- Integración con APIs de ecommerce (Shopify/Tiendanube/WooCommerce) o “importar y copiar a MinIO” masivo desde URLs externas — segunda etapa (`catalog.md: Segunda etapa`), aquí solo upload directo.
- Lógica de concurso en tiempo real, SignalR `ContestHub`, scoring, ranking, countdown, reconexión — change `contest-realtime`.
- Regla de premio configurable más allá de 1ra preferencia, sorteo de consuelo — change `winner-and-prizes`.
- CDN externo (Cloudinary/Imgix) o SaaS de optimización; se usa MinIO + ImageSharp local.
- Procesamiento async con Hangfire/Quartz o cola Redis para imágenes (overkill MVP; pipeline síncrono con timeout, si escala migrar a `BackgroundService`).
- Soporte SVG para fotos, GIF animado, o video; solo `jpg|png|webp` (GIF solo si se decide, pero no prioritario).
- Auditoría de quién subió qué más allá de `CreatedAt` + `OrganizadorId`.
- Rate limiting por organizador más allá de IP global para media.

## Impact

- **API**: nuevo `MediaController` (`/api/media` upload `POST`, list `GET`, get `GET/{id}`, delete `DELETE/{id}`) con `[Authorize]` JWT y `IFormFile`; endpoints en `ElementosController` (`POST /{id}/imagenes`, `DELETE /{id}/imagenes/{imagenId}`, `PUT /{id}/imagenes/orden`) y en `PreguntasController` (`POST /{id}/imagen`); opcional `OrganizadoresController`/`EventosController` para logo/banner. Registro en `Program.cs` de `IImageStorageService`/`ImageProcessingService` y policy `media_upload`.
- **Core**: DTOs `MediaUploadRequest`, `MediaResponse` (id, organizador_id, tipo, entidad_id, fuente, object_key, variantes `{original, webp, avif, thumb}`, mime, tamaño, ancho, alto, url_publica), `ReordenImagenesRequest`; interfaces `IImageStorageService`, `IImageProcessingService`, `IMediaService`; entidades `ElementoImagen` (y/o `MediaAsset`), actualización de `Pregunta`/`Evento`/`Organizador`.
- **Infrastructure**: `ApplicationDbContext` (DbSet `ElementoImagenes`/`MediaAssets`, `HasQueryFilter` por organizador, índices, `variantes` jsonb), migración `AddMediaUpload` con `CreateTable` y data-migration desde `Elementos.Imagenes`; `MinioImageStorageService` (Minio SDK), `ImageSharpProcessingService` (resize, encode webp/avif/thumb), `EnsureBucketExists` al iniciar; `Storage` folder.
- **Tests**: `MediaUploadApiTests` (upload 201, validación tipo/tamaño/magic bytes 400, cross-tenant 404, variantes), `MediaListDeleteTests`, `ElementoImagenIntegrationTests` (asociar a elemento, reorden, snapshot favorito no cambia), `MediaMultiTenancyTests`; actualización de `FlujoCompletoTests` (crear elemento → subir imagen MinIO → asociar → listar catálogo público ve variante).
- **Configuración**: reutiliza `ImageStorage__Minio__*` existentes (`Endpoint`, `AccessKey`, `SecretKey`, `Bucket`); sin variables nuevas obligatorias, opcional `ImageProcessing__MaxSizeMB=10` y `ImageProcessing__MaxDimension=4000`; `docker-compose.yml` sin cambios (MinIO ya existe).
- **Reuso**: patrón de `ElementoService`/`PreguntaService` (ownership por `organizador_id`, `404` cross-tenant, `PlatformAdmin` con `IgnoreQueryFilters`), `HasQueryFilter` y `CurrentOrganizadorAccessor`.
- **Riesgo**: procesamiento de imágenes puede consumir CPU/RAM en picos (2.000 participantes no suben, solo organizadores, volumen bajo); validar 10 MB y downsample 4000x4000 mitiga. MinIO bucket único con prefijo por organizador evita crear buckets por tenant (más simple, ACL por prefijo). ImageSharp WebP/AVIF sin nativo evita `Sharp` con compilación nativa.

## Referencias

- `context/media.md` — tipos de imágenes, formatos admitidos, límites 10 MB / 4000x4000, pipeline de variantes, storage y validación.
- `context/catalog.md` — modelo `elemento_imagen` con `fuente` `externa|minio`, `object_key`, `url_publica`, reutilización entre eventos, importación CSV.
- `context/domain-model.md` — `Elemento` pertenece a `Organizador`, `Favorito` con snapshot, `Pregunta` con imagen opcional.
- `context/technical.md` — monolito modular, `IImageStorageService` MinIO, ImageSharp/SkiaSharp, Docker Compose 4 contenedores, Nginx `/images/*` → MinIO.
- `context/roadmap.md` — Change 6 `media-upload` depende de `catalog-and-favorites`, prerrequisito de `contest-realtime`.
- `context/open-questions.md:7,10` — decisión MinIO con buckets/prefijos por organizador e imágenes por URL o MinIO.
- `openspec/specs/catalog-and-favorites/spec.md` — CRUD elementos con `List<string>` jsonb, métricas y snapshot (base para extensión a MinIO).
- `openspec/specs/question-bank/spec.md` — banco por organizador, `ImagenUrl` externa opcional (base para `ImagenObjectKey`).
- `openspec/specs/data-model/spec.md` — modelo de datos y aislamiento por `organizador_id`.
