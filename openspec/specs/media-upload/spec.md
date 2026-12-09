# media-upload Specification

## Purpose

Habilitar upload de imágenes a MinIO por organizador con validación (tipo, tamaño 10 MB, dimensiones 4000x4000, magic bytes), procesamiento y optimización (WebP 80-85%, AVIF opcional, thumb 300x300, strip EXIF) y gestión vía `/api/media` y asociación a elementos/preguntas/eventos, aislado por `organizador_id` según `context/media.md` y `context/catalog.md`.

## Requirements

### Requirement: Upload de imagen a MinIO con validación

El sistema DEBE permitir a un organizador autenticado con JWT subir una imagen via `POST /api/media/upload` (multipart `file` + `tipo` + `entidad_id` opcional), validando extensión, mime, tamaño ≤10 MB, dimensiones ≤4000x4000, magic bytes y que sea parseable, y DEBE almacenarla en MinIO con variantes y registrar `MediaAsset`.

#### Scenario: Upload JPEG válido
- **WHEN** se envía `POST /api/media/upload` con JWT organizador A, `file` JPEG 800x800 500KB, `tipo=elemento`, `entidad_id` de elemento propio
- **THEN** se valida magic bytes `FF D8`, se genera variantes `original`/`webp`/`thumb`, se sube a MinIO en `organizadores/{A}/elementos/{id}/{uuid}_{variante}.webp`, se crea `MediaAsset` con `fuente=minio`, `object_key`, `variantes` jsonb y se retorna `201` con `variantes` y `url_publica` no vacías

#### Scenario: Validación tipo no soportado (SVG)
- **WHEN** se envía `file` con `.svg` o `ContentType image/svg+xml`
- **THEN** se retorna `400` con `tipo_no_soportado` y no se crea asset

#### Scenario: Tamaño excedido
- **WHEN** se envía `file` de 11 MB
- **THEN** se retorna `400` con `imagen_muy_grande` (límite 10 MB)

#### Scenario: Magic bytes mismatch
- **WHEN** se envía un `.txt` renombrado a `.jpg` con header no JPEG/PNG/WebP
- **THEN** se retorna `400` con `imagen_no_valida` (falla `Image.Identify` o magic bytes)

#### Scenario: Dimensiones excedidas con downsample
- **WHEN** se envía imagen 5000x5000 válida
- **THEN** se hace resize proporcional a 4000x4000 (Max) y se retorna `201` (no 400), con `ancho=4000` y `alto=4000` en response

#### Scenario: Entidad de otro organizador
- **WHEN** organizador A envía `tipo=elemento` con `entidad_id` de elemento de organizador B
- **THEN** se retorna `404` (no `403`)

#### Scenario: Sin JWT
- **WHEN** se envía `POST /api/media/upload` sin token
- **THEN** se retorna `401`

### Requirement: Variantes optimizadas (WebP, AVIF, thumb)

El sistema DEBE generar al subir variantes `original` (max 1200 lado mayor), `webp` calidad 80-85%, `thumb` 300x300 WebP crop, y `avif` si codec disponible, con strip de EXIF y resize si excede límites.

#### Scenario: Variantes generadas
- **WHEN** se sube JPEG 1200x800 válido
- **THEN** `MediaResponse.variantes` contiene `original` (url), `webp` (url), `thumb` (url 300x300) no vacías, `avif` nullable; cada url es `GetPublicUrl` (presigned o `/images/...`)

#### Scenario: Strip EXIF
- **WHEN** se sube JPEG con EXIF (orientación, GPS)
- **THEN** la variante almacenada no contiene EXIF (metadata limpiada) y el tamaño es menor que original con EXIF

#### Scenario: Thumb usado en listados
- **WHEN** se lista `GET /api/elementos` o `GET /api/eventos/{id}/catalogo` con elemento que tiene `MediaAsset` minio
- **THEN** `imagenes` expone url de `thumb`/`webp` (no original 1200) para ahorrar ancho de banda móvil

### Requirement: Listar y borrar media aislado por organizador

El sistema DEBE permitir listar `GET /api/media` paginado con filtros `tipo`/`entidad_id` y borrar `DELETE /api/media/{id}` solo al propietario, aislado por `organizador_id`.

#### Scenario: Listar propio paginado
- **WHEN** organizador A tiene 3 assets y envía `GET /api/media?page=1&pageSize=20`
- **THEN** se retorna `200` con 3 assets suyos, paginado, `AsNoTracking`

#### Scenario: Filtrar por tipo y entidad
- **WHEN** se envía `GET /api/media?tipo=elemento&entidad_id=45`
- **THEN** se retornan solo assets de ese elemento del organizador

#### Scenario: Borrar propio
- **WHEN** se envía `DELETE /api/media/{id}` sobre asset propio
- **THEN** se borran variantes de MinIO y fila DB y se retorna `204`; `GET /api/media/{id}` luego da `404`

#### Scenario: Cross-tenant en list/borrar
- **WHEN** organizador B intenta `GET /api/media/{id}` o `DELETE /api/media/{id}` de asset de A
- **THEN** se retorna `404`

#### Scenario: PlatformAdmin transversal
- **WHEN** un `PlatformAdmin` lista `GET /api/media` o lee cualquier `GET /api/media/{id}`
- **THEN** ve todos los assets sin filtro (usa `IgnoreQueryFilters`)

### Requirement: Asociación de imagen a Elemento

El sistema DEBE permitir asociar una imagen subida a un elemento via `POST /api/elementos/{elementoId}/imagenes` (file directo o `media_id` huérfano), reordenar via `PUT /orden` y quitar via `DELETE`, manteniendo `posicion` y `HasQueryFilter`.

#### Scenario: Subir directo a elemento
- **WHEN** se envía `POST /api/elementos/45/imagenes` con `file` JPEG y JWT propietario del elemento 45
- **THEN** se crea `MediaAsset` con `tipo=elemento`, `entidad_id=45`, `posicion = max+1` y se retorna `201` con `MediaResponse`

#### Scenario: Asociar huérfano
- **WHEN** se sube primero `POST /api/media/upload` con `tipo=elemento` sin `entidad_id` (huérfano) y luego `POST /api/elementos/45/imagenes` con `{ media_id: 10 }`
- **THEN** se asocia `MediaAsset` 10 a elemento 45 y se actualiza `posicion`

#### Scenario: Reordenar imágenes
- **WHEN** elemento 45 tiene 3 imágenes `mediaIds [10,11,12]` y se envía `PUT /api/elementos/45/imagenes/orden` con `{ media_ids: [12,10,11] }`
- **THEN** se actualizan `posicion` a `0,1,2` en ese orden y se retorna `200` con lista reordenada

#### Scenario: Quitar imagen de elemento
- **WHEN** se envía `DELETE /api/elementos/45/imagenes/11`
- **THEN** se desasocia/borra `MediaAsset` 11 (y variantes MinIO) y se retorna `204`; listar elemento ya no la trae

#### Scenario: Cross-tenant en asociación
- **WHEN** organizador B intenta `POST /api/elementos/{idDeA}/imagenes`
- **THEN** se retorna `404`

### Requirement: Imagen de Pregunta en MinIO

El sistema DEBE permitir subir/reemplazar la imagen de una pregunta via `POST /api/preguntas/{preguntaId}/imagen` (multipart file) y exponer `imagen_url` resuelta desde MinIO o fallback externa.

#### Scenario: Subir imagen a pregunta propia
- **WHEN** se envía `POST /api/preguntas/20/imagen` con JPEG válido y JWT propietario de la pregunta 20
- **THEN** se crea `MediaAsset` tipo `pregunta` o se actualiza `Pregunta.ImagenObjectKey` + `ImagenVariantes`, se borra asset viejo si existía, y se retorna `200` con `imagen_url` = url de variante `webp`

#### Scenario: Reemplazo borra anterior
- **WHEN** pregunta 20 ya tenía imagen MinIO y se sube otra
- **THEN** el asset viejo se borra de MinIO y DB y queda solo el nuevo

#### Scenario: Cross-tenant en pregunta
- **WHEN** organizador B intenta `POST /api/preguntas/{idDeA}/imagen`
- **THEN** se retorna `404`

#### Scenario: Exposición en banco
- **WHEN** se envía `GET /api/preguntas` o `GET /api/preguntas/{id}` sobre pregunta con `ImagenObjectKey`
- **THEN** se expone `imagen_url` como url pública de variante `webp` (no `ImagenUrl` externa vieja)

### Requirement: Resolución de URLs en catálogo público y favoritos

El sistema DEBE resolver en `GET /api/eventos/{eventoId}/catalogo` (ParticipantCode) y en elemento/pregunta para organizador las URLs a variantes MinIO si existen, con fallback a `url_externa`, y DEBE mantener snapshot de favorito inmutable.

#### Scenario: Catálogo público ve thumb MinIO
- **WHEN** elemento 45 tiene `MediaAsset` minio con `thumb` y un participante con `X-Participant-Code` válido lista `GET /api/eventos/{eventoId}/catalogo`
- **THEN** se retorna `200` con `imagenes` que contiene url de `thumb` (no url externa vieja)

#### Scenario: Fallback a externa si no hay MinIO
- **WHEN** elemento solo tiene `MediaAsset` con `fuente=externa` (migrado de jsonb) y no tiene variante minio
- **THEN** `imagenes` expone `url_externa` original

#### Scenario: Snapshot inmutable tras nuevo upload
- **WHEN** participante seleccionó favorito con `imagen_principal` externa y luego organizador sube nueva imagen MinIO al mismo elemento
- **THEN** `GET /api/participantes/me/favoritos` sigue mostrando snapshot con url externa vieja (no se reescribe)

### Requirement: Aislamiento multi-tenant y validación de estado para media

El sistema DEBE garantizar que cada organizador solo suba, liste y borre su media, y que participante solo vea media del organizador de su evento via catálogo público.

#### Scenario: Media aislada por organizador
- **WHEN** organizador A sube 2 imágenes y B sube 1, y A lista `GET /api/media`
- **THEN** A ve 2, B ve 1, nunca cruzados

#### Scenario: Participante solo ve catálogo de su evento con media
- **WHEN** participante de evento de A lista `GET /api/eventos/{eventoAId}/catalogo` y ve thumb MinIO; si intenta `eventoBId` ve `404`
- **THEN** no se expone media de otro organizador
