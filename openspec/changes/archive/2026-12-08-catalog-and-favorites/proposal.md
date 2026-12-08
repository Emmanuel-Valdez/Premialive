# Propuesta: catalog-and-favorites

## Why

Sin catálogo no hay diferencial comercial y sin favoritos no hay personalización del premio: `mvp-foundation` dejó `Elemento` y `Favorito` como entidades mínimas (sin CRUD aislado, sin import, sin snapshot robusto) y `participant-registration` + `question-bank` cerraron el flujo de inscriptos y el banco de preguntas, pero el organizador aún no puede crear ni curar su galería reutilizable por organizador ni el participante puede elegir sus 3 favoritos ordenados antes del concurso. Este change implementa las decisiones ya resueltas en `context/catalog.md` (galería por organizador, imágenes por URL externa o MinIO, importación CSV, métricas comerciales), `context/domain-model.md` (Elemento pertenece a Organizador, Favorito 1:3 por Participante con snapshot), `context/contest.md` (flujo registro → galería → 3 favoritos → sala de espera → countdown cerrado) y `context/participants.md` para habilitar el pipeline `catálogo → favoritos → métricas → contest-realtime`. Es prerrequisito de `media-upload` (procesamiento MinIO) y `contest-realtime` (el ganador recibe su 1ra preferencia).

La galería debe ser **por organizador** (multi-tenant aislada), reutilizable entre eventos del mismo organizador, con nombre/descripción/imágenes/precio/moneda/enlace/categoría/posición/estado, imágenes en dos fuentes (URL externa para MVP rápido, MinIO en `media-upload`), importación masiva CSV, activable por evento (`catalogo_habilitado`), y con métricas de impresiones/clics/votos por posición + popularidad ponderada `3/2/1`. Los favoritos deben ser exactamente 3 ordenados por participante, con snapshot del elemento al momento de elegir, bloqueados al iniciar el countdown (`en_preparacion`/`en_vivo`), conservados aunque el elemento se modifique o elimine después, y autenticados vía `CodigoAcceso` (no JWT).

## What Changes

- Evolucionar `Elemento` para catálogo por organizador completo: mantener `OrganizadorId` como owner con `HasQueryFilter`, validar `nombre` requerido, `descripcion` opcional, `imagenes` como lista de URLs externas (mantener `List<string>` jsonb en este change; `ElementoImagen` con `fuente=minio` se introduce en `media-upload`), `precio`/`moneda` opcionales acoplados, `enlace_ext` URL opcional, `categoria` string libre opcional, `posicion` int opcional para ordenamiento manual, `estado` `activo|inactivo` (default `activo`), añadir índices por `organizador_id`, `categoria`, `estado` y únicos por si aplica.
- Agregar CRUD de catálogo por organizador con JWT: `POST /api/elementos`, `GET /api/elementos` (paginado, filtros `buscar`/`categoria`/`estado`, orden por `posicion`), `GET /api/elementos/{id}`, `PUT /api/elementos/{id}`, `DELETE /api/elementos/{id}`. Todo aislado por `organizador_id` del token vía `HasQueryFilter`; `PlatformAdmin` transversal con `IgnoreQueryFilters`. Validar `nombre` requerido 1..200, `descripcion` 0..2000, `precio >=0`, `moneda` ISO 3 si hay precio, `enlace_ext` URL, `categoria` max 100, `posicion >=0`.
- Agregar `POST /api/elementos/import` (multipart `file` CSV) para importación masiva: columnas `nombre,descripcion,precio,moneda,enlace_externo,categoria,posicion,estado,imagenes` donde `imagenes` es pipe-separated de URLs (`https://...|https://...`). Validar fila por fila, retornar `{ total, creados, errores: [{fila,motivo}] }`, transaccional parcial (crear válidas, reportar inválidas). Validar MIME `text/csv`, tamaño max 2MB, max 1000 filas.
- Añadir flag por evento `CatalogoHabilitado` (`Evento.CatalogoHabilitado bool`, default `false`) y exponer `catalogo_habilitado` en `EventoResponse` y en `GET /api/eventos/{id}`. Si `false`, el flujo de favoritos se omite. Validar que solo se puede toggle en `borrador`/`programado` (no en `en_preparacion`/`en_vivo`/`finalizado`/etc. → `409 evento_no_disponible`). El operador configura al crear/editar evento (`CrearEventoRequest`/`ActualizarEventoRequest` con `catalogo_habilitado`).
- Implementar selección de 3 favoritos por participante con `CodigoAcceso`: `POST /api/participantes/me/favoritos` (auth `ParticipantCode`), body `{ elemento_ids: [id1, id2, id3] }` exactamente 3 IDs distintos del mismo organizador del evento, ordenados como 1ra/2da/3ra preferencia. Crear/reescribir `Favorito` (3 registros) con `ParticipanteId`, `ElementoId`, `Posicion` 1..3, `EventoId` (del participante), y `ElementoSnapshot` JSON (nombre + imagen principal al momento). Si `catalogo_habilitado=false` → `409 catalogo_no_habilitado`. Si evento en `en_preparacion`/`en_vivo`/`finalizado`/`archivado`/`cancelado` → `409 favoritos_bloqueados`. Si elemento no pertenece al organizador del evento → `404`. Idempotente: re-POST antes de bloqueo reemplaza los 3.
- Implementar `GET /api/participantes/me/favoritos` (auth `ParticipantCode`) lista ordenada por `posicion` con snapshot, y `DELETE /api/participantes/me/favoritos` opcional para reset antes de bloqueo (204). `GET /api/eventos/{eventoId}/favoritos` para organizador (JWT) lista agregada por participante (para admin) con paginación y filtros.
- Garantizar **snapshot inmutable**: al crear favoritos se copia `nombre`, `descripcion`, `imagen_principal` (primera URL) y `precio/moneda` al momento. Si el organizador edita o elimina el elemento después, `GET /me/favoritos` sigue mostrando snapshot original; `ElementoId` puede quedar `SET NULL` (ya es nullable) pero snapshot persiste.
- Implementar métricas comerciales por evento: endpoint `GET /api/eventos/{eventoId}/metricas/catalogo` (JWT organizador) que retorna por elemento: `impresiones` (contador de `GET /api/eventos/{eventoId}/elementos/{elementoId}` o `POST /impresion` si se trackea), `clics_externos`, `votos_1ra`/`votos_2da`/`votos_3ra`, `popularidad` (`votos_1ra*3 + votos_2da*2 + votos_3ra*1`), `tasa_completitud` (participantes con 3 favoritos / total inscriptos), y ranking ordenado por popularidad. Para MVP, `votos_*` y `popularidad` se calculan por query sobre `Favorito` (COUNT por posicion), `impresiones`/`clics` se registran vía `POST /api/participantes/me/elementos/{elementoId}/impresion` y `/click` (auth `ParticipantCode`, idempotente por participante+elemento+evento) con tablas `ElementoImpresion`/`ElementoClick` o contadores en memoria + flush; si no hay datos, retornan 0. Incluir `GET /api/eventos/{eventoId}/metricas/catalogo/export?format=csv` para exportar ranking.
- Añadir endpoints de tracking para participante: `POST /api/participantes/me/elementos/{elementoId}/impresion` y `/click` (auth `ParticipantCode`), validan pertenencia al evento y catalogo habilitado, incrementan métrica y retornan 204. Listado público de catálogo para participante: `GET /api/eventos/{eventoId}/catalogo` (auth `ParticipantCode`) lista paginada de elementos `activos` del organizador del evento, con filtros `buscar`/`categoria`, sin exponer datos de otro organizador (404 si evento no pertenece).
- Mantener multi-tenancy y aislamiento: todas las queries de elementos y favoritos validan `organizador_id` del token o del participante (`participante.OrganizadorId`); cross-tenant retorna `404` (no `403`) para no enumerar. `PlatformAdmin` ve todo con `IgnoreQueryFilters`.
- Tests de integración para CRUD de elementos, filtros, import CSV, tenant isolation, selección de 3 favoritos (crear, reemplazar, snapshot, bloqueo por estado, catalogo deshabilitado, cross-tenant), métricas de votos/popularidad y tracking.

## Capabilities

### New Capabilities

- `catalog-and-favorites`: galería de elementos por organizador (CRUD, filtros, importación CSV, imágenes por URL externa, ordenamiento, estado), flag `catalogo_habilitado` por evento, selección de 3 favoritos ordenados por participante con snapshot inmutable y bloqueo por estado, tracking de impresiones/clics y métricas ponderadas con export.

### Modified Capabilities

- `data-model`: `Elemento` completa validaciones/índices y flujo de imágenes (jsonb URL); `Evento` añade `CatalogoHabilitado`; `Favorito` documenta snapshot JSON y constraints únicos `(participante_id, posicion)` + índices por `evento_id`; nuevas entidades `ElementoImpresion`/`ElementoClick` para métricas (o contadores).
- `event-management`: `CrearEvento`/`ActualizarEvento` aceptan `catalogo_habilitado`; `GET /eventos/{id}` expone flag; transiciones validan bloqueo de catálogo/favoritos.
- `participant-management`: reutiliza `CodigoAcceso` para favoritos y catálogo público por evento.
- `auth`: reutiliza JWT organizador y `ParticipantCode` existente; no se añade auth nuevo.

## No-objetivos

- UI en SvelteKit para galería o selección de favoritos (change `admin-panel-ui`).
- Upload/procesamiento/optimización de imágenes a MinIO (WebP/AVIF, miniaturas, validación magic bytes) — change `media-upload`; aquí solo URLs externas como `List<string>` jsonb, sin descargar ni copiar a MinIO.
- Integración con APIs de ecommerce (Shopify, Tiendanube, WooCommerce) ni “importar y copiar a MinIO” — segunda etapa (`context/catalog.md: Segunda etapa`).
- Lógica de concurso en tiempo real, SignalR `ContestHub`, cálculo de puntuación, ranking en vivo, countdown, reconexión, entrada cerrada — change `contest-realtime`.
- Regla de premio configurable más allá de campo `premio` existente y 1ra preferencia por defecto; sorteo de consuelo detallado — change `winner-and-prizes`.
- Exportación general de participantes/resultados, herramientas de email marketing, analíticas ampliadas — post-MVP.
- Tabla separada de auditoría de consentimientos o recuperación de `CodigoAcceso`.
- Rate limiting específico para catálogo/favoritos más allá del existente para participantes.

## Impact

- **API**: nuevo `ElementosController` (`/api/elementos` CRUD + `/import`), endpoints en `ParticipantesController` o nuevo `FavoritosController` (`POST/GET /api/participantes/me/favoritos`, `POST /impresion`, `/click`, `GET /api/eventos/{eventoId}/catalogo` para participante), y `GET /api/eventos/{eventoId}/metricas/catalogo` (+ `/export`) para organizador; actualización de `EventosController` para `catalogo_habilitado` y de `Program.cs` (registro servicios).
- **Core**: DTOs `CrearElementoRequest`, `ActualizarElementoRequest`, `ElementoResponse`, `ImportarElementosResponse`, `SeleccionFavoritosRequest`, `FavoritoResponse`, `MetricaCatalogoResponse`; interfaces `IElementoService`/`ElementoService`, `IFavoritoService`/`FavoritoService`, `IMetricaCatalogoService`; validaciones DataAnnotations + lógica; snapshot helper.
- **Infrastructure**: `ApplicationDbContext` (índices `OrganizadorId`, `Categoria`, `Estado`, `EventoId` para Favorito, `HasQueryFilter` para Elemento y Favorito via join, contadores o tablas `ElementoImpresion`/`ElementoClick`), migración `AddCatalogAndFavorites` (añadir `Evento.CatalogoHabilitado`, ajustar `Elemento` si hace falta, crear tablas de métricas si se opta por tabla), `ElementoSnapshot` JSON handling.
- **Tests**: `ElementosApiTests`, `ElementosImportTests`, `FavoritosApiTests`, `FavoritosMetricsTests`, `CatalogMultiTenancyTests`, actualización de `FlujoCompletoTests` (`crear organizador → crear evento con catalogo_habilitado → crear elementos → registrar participante → seleccionar 3 favoritos → verificar snapshot y bloqueo`).
- **Configuración**: sin variables nuevas; reutiliza `CurrentOrganizadorAccessor`, `ParticipantCode` handler y query filters existentes.
- **Reuso**: patrón de `PreguntaService` (ownership por `organizador_id`, validación de estado de evento, `409` si congelado/bloqueado).
- **Riesgo**: volumen 2.000 participantes × 3 favoritos = 6.000 filas por evento → índice `(evento_id, elemento_id)` + `(participante_id, posicion)` unique ya existe; métricas de popularidad deben evitar N+1 (agregación SQL `GROUP BY elemento_id, posicion`). Import CSV 1000 filas → validar tamaño 2MB y streaming.

## Referencias

- `context/catalog.md` — galería, imágenes, importación, favoritos, métricas y criterios de aceptación.
- `context/domain-model.md` — entidades `Elemento` y `Favorito`, relaciones `Organizador 1:N Elemento`, `Participante 1:3 Favorito`.
- `context/contest.md` — flujo registro → galería → 3 favoritos → sala de espera → countdown 1 min (bloqueo).
- `context/participants.md` — registro por evento, `CodigoAcceso`, consentimientos.
- `context/media.md` — pipeline de imágenes (diferido a `media-upload`).
- `context/technical.md` — monolito modular, EF Core + Npgsql (jsonb), Docker Compose.
- `openspec/specs/data-model/spec.md`, `openspec/specs/event-management/spec.md`, `openspec/specs/participant-management/spec.md`.
