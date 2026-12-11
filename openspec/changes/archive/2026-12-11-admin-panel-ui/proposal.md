# Propuesta: admin-panel-ui

## Why

Todo el backend está completo y verificado — `add-auth` (Identity + JWT + multi-tenancy), `participant-registration`, `question-bank` (banco por organizador, selección 15-20 y congelación), `catalog-and-favorites` (CRUD `Elemento`, `CatalogoHabilitado`, favoritos 3/2/1 y métricas), `media-upload` (MinIO + ImageSharp + `MediaAsset`) y `contest-realtime` (SignalR `ContestHub` con countdown 60s, `question_started/ended`, `ranking_updated`, `ScoringService` y controles operador) — con 196 tests y migraciones aplicadas. Sin embargo no existe interfaz operable: hoy solo hay un `frontend/src/routes/+page.svelte` placeholder y un `lib/api.ts` mínimo. `context/admin.md` y `context/roadmap.md` definen que el siguiente paso es exponer esa capacidad a usuarios no técnicos: gestión de organizadores/eventos/preguntas/elementos, consulta de participantes y métricas, y sobre todo el **panel de operación en vivo** que consume `ContestHub` en `/hub/contest`. Sin este change el operador debe disparar `POST /concurso/iniciar|pausar|…` con curl y no puede ver `conectados/respondieron`, timer ni ranking en tiempo real, lo que bloquea un evento real.

## What Changes

- **Shell SvelteKit del panel** (`frontend/src/routes/(admin)/+layout.svelte` + `src/lib/{auth,stores,api}`): login con JWT (guarda en `localStorage`, `apiFetch` añade `Authorization: Bearer`, expira 1h), guard `redirect /login` sin token, layout con sidebar/topbar responsive mobile-first, navegación por rol (`PlatformAdmin` ve "Organizadores", organizador ve "Eventos/Preguntas/Catálogo"), tema Tailwind v4 ya instalado.

- **Gestión de organizadores (solo `PlatformAdmin`)** — consume `GET/POST /api/auth/registro` y `GET/PUT/PATCH /api/organizadores/{id}/activo` existentes: listado paginado con `buscar`, crear (form nombre/slug/email/password/contacto), editar, desactivar/reactivar (confirma y bloquea login), 403 para rol `Organizador`, 401 sin token.

- **Gestión de eventos (CRUD + estados)** — consume `api/eventos` existente: crear (nombre, slug, fecha_hora, duración, `cantidad_preguntas` 15-20, `tiempo_por_pregunta`/`transición`, `catalogo_habilitado`, `premio`, `consuelo_habilitado/premio/min_respuestas`, `bases_y_condiciones`, `config_visual` color/logo/banner), editar solo `borrador`/`programado` (409 si `en_vivo`/`finalizado`), duplicar (copia client-side: `GET /eventos/{id}` → `POST /eventos` con slug nuevo, no copia participantes/respuestas), archivar/cancelar vía `PATCH /eventos/{id}/estado`, listado con filtros `estado`/`buscar`, paginación.

- **Banco de preguntas** — consume `api/preguntas` existente: CRUD (enunciado, opciones 2-N, `correcta_idx`, categoría/dificultad, `estado` borrador/publicada/archivada, explicación, `imagen_url` vía `media/upload`), filtros `categoria/dificultad/estado/buscar`, import CSV client-side parsing hacia `POST /preguntas/import` si existe o `POST /preguntas` en loop, preview con imagen thumb.

- **Preparación del evento** — flujo de `admin.md` § Preparación: selector banco → `POST /eventos/{id}/preguntas/seleccion-aleatoria { cantidad:15 }` (ya implementado en `question-bank`) → revisión tabla de 15-20 congelables → reemplazar (`DELETE /eventos/{id}/preguntas/{pid}` + `POST …/preguntas/{nuevaId}`) → confirmar congela (`POST /eventos/{id}/preguntas/confirmar` / `PATCH estado=en_preparacion`), bloquea edición posterior.

- **Galería / catálogo** — consume `api/elementos` + `api/media` existentes: CRUD elemento (`nombre, descripcion, precio/moneda, enlace_externo, categoria, posicion, estado, imagenes`), import `POST /elementos/import` (`text/csv` ≤2 MB/1000 filas), upload `POST /media/upload` + `POST /elementos/{id}/imagenes` (preview `thumb/webp`), orden drag-drop vía `PUT /elementos/{id}/orden`, toggle `CatalogoHabilitado` solo `borrador`/`programado`.

- **Consulta de participantes** — consume `GET /api/eventos/{id}/participantes` + `GET /api/participantes/me` (organizador): tabla con nombre/email/teléfono/`codigo_acceso` parcial, filtros `buscar`/`consentimiento_comercial`, paginación, `Exportar CSV` (descarga `GET …/participantes/export?format=csv` con `Content-Disposition`), 404 cross-tenant nunca 403.

- **Estadísticas y métricas** — consume `GET /api/eventos/{id}/metricas/catalogo` y `…/export?format=csv` + `GET /api/eventos/{id}/ranking`/`resultado`: tarjetas resumen (inscriptos, activos, completaron favoritos, promedio correctas), tabla `Elemento` con `votos_1ra/2da/3ra`, `popularidad 3/2/1`, `tasa_completitud`, `impresiones/clics`, ranking completo paginado.

- **Panel de operación en vivo** (`/admin/eventos/{id}/operacion`) — cliente SignalR `@microsoft/signalr` (WebSocket `/hub/contest` con `access_token` JWT organizador): `connection.on("countdown_started")` → cuenta 60s animada + `connected/expected`, `question_started {pregunta_id,indice,enunciado,opciones_barajadas,tiempo_total,inicia_en,expira_en,imagen_url}` → barra `████████░░ 18s/35s` + `respondieron/conectados`, `question_ended` → `top5` + `tu_posicion`, `ranking_updated`, `contest_ended` → ranking final. Controles `POST /concurso/iniciar|pausar|reanudar|siguiente|cancelar` con confirmaciones, estado `pausado` congela timer, `Rejoin` al reconectar (backoff 1s/2s/4s/10s) re-sincroniza `contest_state`. Muestra `pregunta_actual`, `tiempo_restante` server-side (cliente no calcula puntaje), botón `Incidente` solo log local en MVP.

- **Post-concurso (preview)** — al `finalizado` muestra `GET /resultado` (ganador nombre/puntaje + sus 3 `Favorito.ElementoSnapshot` + `1ra preferencia` como premio) y ranking exportable; la confirmación formal, sorteo de consuelo y gestión de estados `pendiente→entregado` quedan para el change `winner-and-prizes` (ver No-objetivos).

## Capabilities

### New Capabilities

- `admin-panel`: panel administrativo SvelteKit (autenticación JWT, guards y layout por rol), gestión de organizadores/eventos/preguntas/elementos con filtros/paginación/import/orden, consulta de participantes y métricas de catálogo/ranking, panel de operación en vivo vía SignalR `ContestHub` con controles server-authoritative y visualización post-concurso del ganador y sus 3 favoritos snapshot. Todo aislado por `organizador_id` (404 cross-tenant) y mobile-first.

### Modified Capabilities

- (vacío) — este change consume APIs ya especificadas (`auth`, `organizer-management`, `event-management`, `question-bank`, `catalog-and-favorites`, `media-upload`, `contest-realtime`, `participant-management`); no modifica requisitos de comportamiento. Si durante implementación se detecta falta de endpoint helper (p.ej. `POST /eventos/{id}/duplicar`), se añadirá como enmienda menor sin cambiar semántica de specs existentes.

## Impact

- **Frontend** (`frontend/`): nuevas rutas `src/routes/(admin)/{login,organizadores,eventos,preguntas,elementos,participantes,metricas} + /admin/eventos/[id]/operacion`, stores Svelte 5 (`$state`/`$derived` para auth, evento, concurso), cliente SignalR `src/lib/contestHub.ts` (wrapper `@microsoft/signalr` con `HubConnectionBuilder().withUrl("/hub/contest", { accessTokenFactory: () => jwt })`), `src/lib/api.ts` ampliado con `apiFetch` que inyecta `Authorization` y maneja 401→`/login`, 409→toast, helpers `csvParse`, `dragOrder`. Tailwind v4 ya disponible, sin nuevo framework. Tests Playwright `tests/admin-panel.spec.ts` para login/guard/CRUD/operación mockeada con `WebSocket` fake.
- **API**: sin cambios de comportamiento; solo verifica que CORS `AllowCredentials` y Nginx `location /hub/ { proxy_http_version 1.1; Upgrade/Connection }` ya documentados en `contest-realtime` siguen vigentes. Si se añade `POST /eventos/{id}/duplicar`, sería `OrganizerController` con owner check 404.
- **Infra/Deploy**: `docker-compose.yml` sin cambios (frontend :3000 → Nginx → `api:5000` y `/hub`); `frontend/Dockerfile` usa `adapter-node`. Variables `PUBLIC_API_URL` (ya `http://api:5000` en compose, `http://localhost:5000` local).
- **Tests**: unit de stores (`authStore`, `contestStore`), integration Playwright + `WebApplicationFactory` mocking JWT y `TestServer` para SignalR, `FlujoCompletoAdminTests` que crea organizador → evento → 15 preguntas → inicia countdown vía API y verifica UI operación recibe `question_started`.
- **Riesgo**: 2.000 `SendAsync` individuales en `ContestHub` ya resuelto; frontend solo suscribe a grupo, no amplifica carga. SignalR reconexión detrás de Nginx requiere headers `Upgrade` correctos — se valida en `deployment/spec.md`.

## No-objetivos

- Confirmación formal del ganador, sorteo de consuelo aleatorio, y máquina de estados post-premio `pendiente→contactado→entregado` (change `winner-and-prizes`).
- Gestión granular de roles editor/operador/solo-lectura y permisos por recurso más allá de `Organizador` vs `PlatformAdmin` (futuro, `admin.md` tabla completa).
- Integraciones ecommerce (Shopify/Tiendanube/WooCommerce), email-marketing, analíticas avanzadas/personalizadas, cobro de entrada o internacionalización (futuros `integrations-ecommerce`, `email-marketing`, `advanced-analytics`, `payment-integration`, `multi-language`).
- App nativa móvil, 2FA/OAuth, recuperación de password o auditoría completa (futuros `mobile-app`, `advanced-auth`, `audit-logging`).
- Procesamiento batch de respuestas o Redis backplane para múltiples instancias (ya marcado opcional en `technical.md`; MVP single-instance con `IContestStateStore`).
- Cambios visuales de marca Ukiyo hardcodeados — toda identidad es configurable por `config_visual` del evento/organizador.

## Referencias

- `context/admin.md` — panel administrativo, preparación (selección aleatoria 15-20 → revisión → congelación), galería, premios/consuelo, operación en vivo (diagrama `EN_VIVO` con `Pregunta 7/15`, timer 35s, `Respondieron 1102/1247`, `TOP 5`, controles `Pausar/Siguiente/Cancelar/Incidente`, post-concurso confirmación/sorteo/export).
- `context/roadmap.md` — Change 8 `admin-panel-ui` depende de `contest-realtime` (completado 09/12/2026) y precede a `winner-and-prizes`; `context/technical.md` — SvelteKit + ASP.NET Core 10 + SignalR groups `evento_{id}`, Nginx `/hub`, Docker 4 contenedores; `context/vision.md` — mobile-first, server-authoritative, multi-organizador.
- `context/contest.md` — countdown 60s entrada cerrada, scoring `100+bonus 0.5`, desempate, `question_bank` congelado y barajado por participante.
- `openspec/specs/contest-realtime/spec.md` — `ContestHub` y `POST /concurso/*`, `GET /estado/ranking/resultado`; `event-management/spec.md` — CRUD y `PATCH /estado` con estados `borrador→programado→en_preparacion→en_vivo→finalizado→archivado`; `question-bank/spec.md` — banco por organizador, `seleccion-aleatoria` y snapshot; `catalog-and-favorites/spec.md` — `Elemento` CRUD/import, `CatalogoHabilitado`, favoritos 3 con `ElementoSnapshot`, métricas `3/2/1`; `media-upload/spec.md` — `MediaAsset` MinIO/WebP; `auth/spec.md` y `organizer-management/spec.md` — JWT `sub/email/role/organizador_id`, lockout, `PlatformAdmin` transversal.
