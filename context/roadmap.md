# Roadmap de cambios

Este documento define el orden propuesto de cambios (changes) para construir PremiaLive de forma incremental.

Cada change se implementa con `/opsx-propose` y `/opsx-apply`, siguiendo el flujo de OpenSpec.

## Change 1: mvp-foundation (completado)

**Estado:** Completado — 68/68 tasks. Commit inicial `47aec6a`.

**Incluye:**
- Estructura del proyecto (SvelteKit + ASP.NET Core 10)
- Modelo de datos con 7 entidades core
- APIs CRUD basicas para organizadores y eventos
- Docker Compose con 4 contenedores
- .gitignore y configuracion inicial
- Health checks basicos

**NO incluye:**
- Autenticacion/autorizacion
- Logica de concursos en tiempo real
- Panel administrativo con UI
- Gestion de participantes, catalogos, preguntas
- Subida/procesamiento de imagenes

**Notas de implementacion:** Node 22 en Docker (SvelteKit exige `>=22.17`); la API aplica migraciones EF al iniciar; tests de integracion con EF Core InMemory (`api/LiveContest.Tests`).

**Ver:** `openspec/changes/mvp-foundation/`

---

## Change 2: add-auth (completado)

**Estado:** Completado — 21/21 tasks. Archivado `2026-12-06` en `openspec/changes/archive/2026-12-06-add-auth/` (commit `9eaf5a8`).

**Incluye:**
- ASP.NET Core Identity para organizadores y admins
- JWT Bearer tokens para API (1h, claims `sub`/`email`/`role`/`organizador_id`, ClockSkew 0)
- Registro y login de organizadores (atomico, lockout 5/15m, rate-limit 10/5 por IP, `OnTokenValidated`)
- Roles: Organizador, PlatformAdmin
- Seed idempotente del primer organizador y admin (`SEED_*` obligatorias)
- Autorizacion basada en claims (`organizador_id` via `CurrentOrganizadorAccessor` + `IHttpContextAccessor`)
- Integracion con query filters de multi-tenancy (deny-by-default)
- Hardening: `UseForwardedHeaders`, HSTS + `nosniff`/`DENY`, `JWT_KEY` obligatoria fuera de Testing, CORS rechaza `*` en prod

**Ver:** `openspec/changes/archive/2026-12-06-add-auth/` y `openspec/specs/auth/spec.md`

**Depende de:** mvp-foundation (necesita la estructura del proyecto y modelo de datos)

---

## Change 3: participant-registration (siguiente)

**Estado:** Siguiente — pendiente de proponer con `/opsx-propose participant-registration`

**Nota:** `add-auth` ya completado (2026-12-06), dependencia satisfecha.

**Incluye:**
- Registro de participantes por evento (sin cuenta permanente)
- Generacion de `CodigoAcceso` unico
- Autenticacion de participantes via codigo
- API para registro y actualizacion de datos
- Validacion de consentimiento (B&C, comercial)
- Anti-duplicacion (mismo email + evento)

**Ver:** `context/participants.md` para especificaciones

**Depende de:** add-auth (para tener auth de organizadores funcionando)

---

## Change 4: question-bank (despues de participant-registration)

**Estado:** Pendiente de planificar

**Incluye:**
- API CRUD de preguntas (banco de preguntas por organizador)
- Categorizacion y dificultad
- Importacion de preguntas (CSV o manual)
- Seleccion aleatoria de preguntas para evento
- Congelacion de preguntas al confirmar evento

**Ver:** `context/contest.md` para mecanica de preguntas

**Depende de:** participant-registration (para tener participantes registrados)

---

## Change 5: catalog-and-favorites (completado 08/12/2026)

**Estado:** Completado — 20/20 tasks, 164/164 tests (110 previos + 54 nuevos), migración `20261208190728_AddCatalogAndFavorites`.

**Implementado:**
- `Elemento` CRUD por organizador (`POST/GET/PUT/DELETE /api/elementos`, `HasQueryFilter`, `PlatformAdmin` transversal, filtros `buscar`/`categoria`/`estado`, orden `posicion`, `ElementosApiTests`)
- `POST /api/elementos/import` CSV (`text/csv`, ≤2 MB/1000 filas, `nombre,descripcion,precio,moneda,enlace_externo,categoria,posicion,estado,imagenes` pipe-separated, `ElementosImportTests`)
- `Evento.CatalogoHabilitado` (`bool` default `false`, toggle solo `borrador`/`programado` →409, `CatalogoHabilitado` expuesto snake_case)
- Favoritos 3 ordenados con `ParticipantCode` (`POST/GET/DELETE /api/participantes/me/favoritos`, exactamente 3 distintos, `activo`, `FavoritosApiTests`)
- Snapshot inmutable (`ElementoSnapshot` JSON, `SET NULL` al borrar elemento, `FavoritosSnapshotTests`)
- Bloqueo server-authoritative por `Estado` (`en_preparacion/en_vivo/finalizado/archivado/cancelado` →409 `favoritos_bloqueados`, `catalogo_habilitado=false` →409)
- Tracking `ElementoImpresion`/`ElementoClick` idempotente + métricas `GET /api/eventos/{id}/metricas/catalogo` y `/export?format=csv` (`votos_1ra*3+votos_2da*2+votos_3ra*1`, `tasa_completitud`, ranking, `FavoritosMetricsTests`)
- Catálogo público `GET /api/eventos/{id}/catalogo` (`ParticipantCode`, solo `activos`, paginado, `CatalogoPublicoTests`)
- Aislamiento multi-tenant 404 (no 403) + `CatalogMultiTenancyTests` + flujo completo en `FlujoCompletoTests`

**Ver:** `context/catalog.md`, `openspec/changes/catalog-and-favorites/` (spec, design, tasks 20/20), `openspec/specs/catalog-and-favorites/spec.md`

**Depende de:** question-bank (completado, banco congelable y multi-tenant)

---

## Change 6: media-upload (despues de catalog-and-favorites)

**Estado:** Completado — 20/20 tasks, migración `20261208232053_AddMediaUpload` (09/12/2026).

**Implementado:**
- `MediaAsset` con `OrganizadorId`, `Tipo` (`elemento|pregunta|evento_banner`), `Fuente` (`externa|minio`), `Variantes` jsonb, `HasQueryFilter` + migración `AddMediaUpload` + `Pregunta.ImagenObjectKey/ImagenVariantes`
- `IImageStorageService` (`MinioImageStorageService` + `InMemoryImageStorageService` en Testing) + `IImageProcessingService` (ImageSharp WebP/thumb/EXIF strip, ≤10 MB/4000px) + `IMediaService` transaccional
- `MediaController` (`POST /api/media/upload` 201, `GET /api/media` paginado, `GET /api/media/{id}`, `DELETE`) + `ElementosController` (`POST /elementos/{id}/imagenes`, `PUT /orden`, `DELETE`) + `PreguntasController` (`POST /preguntas/{id}/imagen`, `DELETE`) con `PlatformAdmin` transversal y `HasQueryFilter` 404 cross-tenant
- Catálogo público y favoritos resuelven `imagenes` a variante `thumb/webp` MinIO o fallback externa, snapshot inmutable
- Rate-limit `media_upload` 20/min por IP, snake_case aliases (`media_ids`, `url_publica`, `variantes`)
- Helpers `LiveContestFactory` + `TestAuthHelper` (`SubirMediaAsync`, `CrearElementoConImagenAsync`, etc.) + suites `MediaUploadApiTests`, `MediaListDeleteTests`, `ElementoImagenIntegrationTests`, `PreguntaImagenTests`, `FavoritoSnapshotConMediaTests`, `CatalogoPublicoConMediaTests` + flujo completo media en `FlujoCompletoTests`

**Ver:** `context/media.md`, `openspec/specs/media-upload/spec.md`, `openspec/changes/archive/2026-12-09-media-upload/`

**Depende de:** catalog-and-favorites (completado)

---

## Change 7: contest-realtime (despues de media-upload)

**Estado:** Completado — 21/21 tasks, 196 tests (190 previos + 6 nuevos), migración `20261209084311_AddContestRealtime` (09/12/2026).

**Implementado:**
- `ContestHub` SignalR en `/hub/contest` con grupos `evento_{id}`, auth mixta JWT organizador + `ParticipantCode` (`access_token`/`X-Participant-Code`), métodos `JoinEvent`, `LeaveEvent`, `Rejoin`, `SubmitAnswer`, `OnDisconnectedAsync`, broadcast personalizado con `OptionShuffler.Barajar` determinístico (Fisher-Yates seed `HashCode.Combine`)
- `Evento` ampliado con `CountdownStartedAt`, `ContestStartedAt`, `PreguntaActualIndice`, `PreguntaActualIniciaEn`, `PreguntaActualExpiraEn`, `ContestPausado`, `TiempoPorPreguntaSec` (35) y `TiempoTransicionSec` (4) + índices únicos `ux_respuesta_participante_pregunta` y `idx_respuestas_evento` + `Respuesta.PuntosObtenidos/TiempoRestante/TimestampRespuesta` + migración `AddContestRealtime`
- `ScoringService.Calcular` (`100+floor(100*(rest/total)*0.5)`) + `RankingService` (`puntaje→bonus→perfectas`, empate compartido, `GetRankingAsync` agregado `GROUP BY`) + `ContestService` con `IContestStateStore` (`ConcurrentDictionary`) + `Task.Delay` countdown 60s → `en_vivo` loop 35s+4s, `Iniciar/Pausar/Reanudar/Siguiente/Cancelar`, `RecuperarConcursosActivosAsync` al iniciar
- Bloqueo server-authoritative: `ParticipanteService.Registrar` y `FavoritoService` retornan `409 contest_started/favoritos_bloqueados` si `CountdownStartedAt`/`Estado` en concurso
- `ContestController` (`POST /concurso/iniciar|pausar|reanudar|siguiente|cancelar`, `GET /estado`, `POST /respuestas` con `ParticipantCode`, `GET /ranking`, `GET /resultado`) con 404 cross-tenant (owner check + `IgnoreQueryFilters`), `PlatformAdmin` transversal y validación ventana `now∈[inicia,expira]` + `opcion_invalida` 400 + `ya_respondido`/`fuera_de_tiempo` 409
- Rate-limit `contest_answer` 30/min por `ip:participanteId` (partition `X-Participant-Code`/`codigo`/`access_token`) con `Retry-After`, fix empty-string fallback
- `Program.cs` registra `AddSignalR()`, `MapHub<ContestHub>("/hub/contest")`, `AddSingleton<IContestStateStore>`, `AddScoped<IContestService>`, `AddScoped<IRankingService>`, `AddHostedService<ContestHostedService>`
- Broadcast `ranking_updated` tras cada `question_ended` (personalizado `top10` + `tu_posicion/tu_puntaje`) + `GET /ranking` aislado por evento + `GET /resultado` con `Favorito.ElementoSnapshot` ganador
- Tests: `FlujoCompletoConcursoTests` (15 preguntas congeladas → countdown 60s → Q1..Q15 barajado con `ScoringService` 150/133 → `finalizado` + desempate + 225 respuestas sin romper índice), `ContestMultiTenancyTests` (org A vs B 404), `ContestSeguridadTests` (`correcta_idx` no expuesta, `opcion_invalida` 400, rate-limit 429 `Retry-After`)

**Ver:** `context/contest.md`, `openspec/changes/contest-realtime/` (spec, design, tasks 21/21), `openspec/specs/contest-realtime/spec.md`

**Depende de:** media-upload (completado 09/12/2026)

---

## Change 8: admin-panel-ui (despues de contest-realtime)

**Estado:** Pendiente de planificar

**Incluye:**
- UI de SvelteKit para panel administrativo
- Gestion de organizadores (solo PlatformAdmin)
- Gestion de eventos (CRUD, configuracion)
- Gestion de preguntas (banco, seleccion)
- Gestion de catalogos (elementos, imagenes)
- Panel de operacion en vivo (durante concurso)
- Estadisticas y metricas
- Exportacion de datos

**Ver:** `context/admin.md` para especificaciones

**Depende de:** contest-realtime (para tener toda la logica de negocio funcionando)

---

## Change 9: winner-and-prizes (despues de admin-panel-ui)

**Estado:** Pendiente de planificar

**Incluye:**
- Identificacion de ganador (mayor puntaje, desempate)
- Mostrar ganador con sus 3 favoritos
- Confirmacion de ganador por operador
- Sorteo de consuelo (entre los que completaron todas las respuestas)
- Gestion de premios (estados: pendiente, contactado, entregado)
- Exportacion de resultados

**Ver:** `context/contest.md` para mecanica de ganadores

**Depende de:** admin-panel-ui (para tener panel de operacion)

---

## Cambios futuros (post-MVP)

Estos cambios vienen despues del MVP completo:

- **integrations-ecommerce**: Integracion con Shopify, Tiendanube, WooCommerce
- **email-marketing**: Integracion con herramientas de email marketing
- **advanced-analytics**: Analiticas avanzadas, reportes personalizados
- **payment-integration**: Cobro de entrada a participantes (si aplica)
- **multi-language**: Soporte para multiples idiomas (internacionalizacion)
- **mobile-app**: App nativa (React Native o similar)
- **advanced-auth**: 2FA, OAuth (Google, etc.), recuperacion de password
- **audit-logging**: Auditoria de acciones administrativas

---

## Principios de implementacion

1. **Incremental**: Cada change es funcional por si solo. Se puede probar y validar antes de continuar.

2. **Testeable**: Cada change incluye tests (unit, integration) para validar que funciona.

3. **Documentado**: Cada change tiene proposal, specs, design, y tasks en OpenSpec.

4. **Verificable**: Al finalizar cada change, se hace un deploy de prueba y se valida que funciona.

5. **Ordenado por dependencias**: No implementar un change si depende de otro que no esta completo.

---

## Comandos utiles

```bash
# Crear nuevo change
/opsx-propose <nombre-del-change>

# Implementar change
/opsx-apply <nombre-del-change>

# Ver estado de changes
openspec list --json
openspec status --change <nombre>

# Archivar change completado
/opsx-archive <nombre-del-change>
```

---

## Nota importante

Este roadmap es una guia, no esta grabado en piedra. El orden puede ajustarse segun:
- Prioridades del negocio
- Feedback de usuarios
- Dificultad tecnica
- Dependencias descubiertas durante implementacion

Lo importante es mantener el enfoque incremental y verificar que cada change funciona antes de continuar.

## Estado actual (09/12/2026)

- Change `mvp-foundation`: completado y archivado (`2026-11-15-mvp-foundation`).
- Change `add-auth`: completado y archivado (`2026-12-06-add-auth`, commit `9eaf5a8`) — 21/21 tasks, 44/44 tests, specs sincronizados.
- Change `participant-registration`: completado y archivado (`2026-12-07-participant-registration`) — registro por evento + `CodigoAcceso`.
- Change `question-bank`: completado y archivado (`2026-12-08-question-bank`) — banco por organizador, importación CSV, selección aleatoria 15-20, congelación en `EnPreparacion`.
- Change `catalog-and-favorites`: **completado 08/12/2026** — 20/20 tasks, 164/164 tests (110+54), migración `AddCatalogAndFavorites`, `Evento.CatalogoHabilitado`, CRUD elementos + import CSV, favoritos 3 con snapshot + bloqueo, métricas `3/2/1` + export, catálogo público.
- Change `media-upload`: **completado 09/12/2026** — 20/20 tasks, migración `20261208232053_AddMediaUpload`, `MediaAsset` + `MinioImageStorageService` + `ImageSharpProcessingService`, `MediaController` + `ElementoImagen`/`PreguntaImagen`, catálogo resuelve `thumb/webp`, tests 30+ nuevos (ver `openspec/changes/archive/2026-12-09-media-upload/`).
- Change `contest-realtime`: **completado 09/12/2026** — 21/21 tasks, 196/196 tests (190 previos + 6 nuevos: `FlujoCompletoConcursoTests`, `ContestMultiTenancyTests`, `ContestSeguridadTests`), migración `20261209084311_AddContestRealtime`, `ContestHub` + `ContestService` + `ScoringService`/`RankingService`/`OptionShuffler`, countdown 60s + 15 preguntas + scoring 150/133 + ranking desempate + rate-limit 30/min `Retry-After`. Ver `context/contest.md`, `openspec/changes/contest-realtime/`.
- Repositorio público: https://github.com/Emmanuel-Valdez/Premialive
- **Próximo paso:** `admin-panel-ui` (SvelteKit panel operación en vivo con `ContestHub` y métricas) — dependencia `contest-realtime` satisfecha. `openspec update` ejecutado 09/12/2026 (2.3.0).
