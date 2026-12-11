# Proposal: winner-and-prizes

## Why

El concurso ya puede correrse de punta a punta — `contest-realtime` corre countdown 60s, 15 preguntas con `ScoringService 100+bonus 0.5` y `RankingService` con desempate `puntaje→bonus→perfectas`, y `admin-panel-ui` muestra el panel en vivo y un preview `GET /resultado` con ganador y sus 3 favoritos snapshot — pero falta el cierre formal que exige `context/contest.md` y `context/domain-model.md`: confirmación del ganador por el operador, sorteo de consuelo configurable, y gestión del ciclo de vida del premio `pendiente→entregado` antes de archivar. Sin esto el `finalizado→archivado` de `context/admin.md` es manual y sin trazabilidad, el ganador no queda “oficial”, no hay sorteo auditable ni exportación de ganadores/premios, y la operación en vivo no puede anunciar `ganador_confirmado` / `consuelo_sorteado` a participantes conectados.

## What Changes

- **Identificación server-authoritative del ganador principal** — `WinnerService` consume `RankingService.GetRankingAsync(eventoId)` (mismo cálculo `sum(puntos) → sum(bonus) → count(perfectas)`), aplica `AsignarPosiciones` con empate compartido, y expone `GET /api/eventos/{id}/resultado` ampliado con `ganador_principal { participante_id, nombre, puntaje_total, bonus_total, perfectas, posicion, favoritos[3] con ElementoSnapshot inmutable }` + `top10` + `posicion`. El ganador es determinístico (no re-sortea). Mientras `Estado != finalizado` retorna `409 concurso_no_finalizado`.

- **Confirmación del ganador por operador** — `POST /api/eventos/{id}/premios/ganador/confirmar` (solo JWT organizador owner o `PlatformAdmin` transversal, 404 cross-tenant, `HasQueryFilter`). Valida `Estado==finalizado`, `ganador_principal != null`, idempotente si ya confirmado. Persiste `Evento.GanadorParticipanteId` + `Evento.GanadorConfirmadoAt` + `Evento.GanadorConfirmadoPor` + `PremioEntrega` inicial `estado=pendiente` para el ganador principal (1ra preferencia = premio). Broadcastea `ganador_confirmado { evento_id, ganador, premio_descripcion }` a `evento_{id}` vía `ContestHub` y bloquea re-cálculo de ranking posterior (ranking queda congelado). Estados posteriores siguen `finalizado` (no nuevo `EstadoEvento`), con flags `ganador_confirmado=true`.

- **Sorteo de consuelo (opcional, auditable)** — Config ya existente `Evento.ConsueloHabilitado / PremioConsuelo / ConsueloMinRespuestas` (default `false` / `""` / `CantidadPreguntas`). `POST /api/eventos/{id}/premios/consuelo/sortear` solo tras ganador confirmado y si `consuelo_habilitado==true`. Elegibles: `Participantes` del evento con `count(Respuestas) >= consuelo_min_respuestas` (o `==CantidadPreguntas` si no configurado), excluye `GanadorParticipanteId`. Usa `RandomNumberGenerator` (crypto) para sorteo; opcional seed auditable `Evento.ConsueloSorteoSeed`. Persiste `Evento.ConsueloGanadorParticipanteId + ConsueloSorteadoAt + ConsueloSorteoParticipanteIdsSnapshot (jsonb) + ConsueloElegiblesCount`. Permite re-sorteo solo con `?forzar=true` re-auditable (guarda historial en `PremioEntrega` notas). Broadcastea `consuelo_sorteado { ganador, premio_consuelo }`. Si no hay elegibles retorna `409 sin_elegibles`. `GET` de estado incluye `consuelo { habilitado, premio, min_respuestas, elegibles_count, ganador, sorteado_at }`.

- **Gestión de premios — máquina de estados separada del Evento** — Nueva entidad `PremioEntrega` (`id, evento_id, participante_id, tipo: principal|consuelo, estado: pendiente→contactado→reservado→en_preparacion→entregado, descripcion_premio, favorito_snapshot_json (para principal la 1ra preferencia), notas, created_at, updated_at`) con transición secuencial validada server-side. `PATCH /api/eventos/{id}/premios/{premioId}/estado { estado: "contactado" }` avanza un paso; `409 transicion_invalida` si salta. Lista `GET /api/eventos/{id}/premios` con ambos premios (principal siempre tras confirmar, consuelo solo si sorteado). `GET /api/eventos/{id}/premios/export?format=csv` y `GET /ranking/export?format=csv` y `GET /resultado/export?format=csv` ya existentes se amplían con columnas premio/estado. Aislamiento multi-tenant 404 (no 403), `PlatformAdmin IgnoreQueryFilters`.

- **Archivado post-premios y bloqueos** — `PATCH /api/eventos/{id}/estado { archivado }` solo si `Estado==finalizado` **y** `ganador_confirmado==true` (si hay ganador) y si `consuelo_habilitado` entonces sorteo realizado o explícitamente descartado `POST .../consuelo/descartar`. Tras `archivado` bloquea `POST /premios/*`. Mantiene compatibilidad: eventos viejos sin ganador confirmado pueden archivarse con warning.

- **Frontend panel (`frontend/src/routes/admin/eventos/[id]/resultado` + `operacion`)** — ampliar vista `resultado` (ya muestra ganador preview): badge `ganador_confirmado`, botón `Confirmar ganador` (modal “¿Confirmar a Juan P. como ganador? Esta acción congela el ranking”), botón `Sortear consuelo` (solo si habilitado y tras confirmar, muestra elegibles `1.499`, spinner sorteo, toast ganador), tabla `Gestión de premios` con selector `estado` por premio (pendiente/contactado/…/entregado) + `Exportar CSV`. Operación en vivo suscribe `ganador_confirmado` y `consuelo_sorteado` para banner. Todo `es-AR`, snake_case, mobile-first, skeletons/toasts ya en `admin-panel-ui`.

## Capabilities

### New Capabilities
- `winner-and-prizes`: identificación determinística del ganador y empates (`RankingService` + snapshot favoritos), confirmación auditable por operador, sorteo de consuelo crypto con elegibilidad configurable y re-sorteo auditable, ciclo de vida `PremioEntrega` `pendiente→entregado`, y exportaciones de ranking/resultado/premios con aislamiento por organizador y broadcasts `ganador_confirmado`/`consuelo_sorteado`.

### Modified Capabilities
- `event-management`: ampliar `PATCH /estado` y `GET /eventos/{id}` con flags `ganador_confirmado`, `consuelo_sorteado`, reglas de archivado que exigen confirmación/sorteo, y bloqueo de edición en `finalizado` (ya 409) manteniendo compatibilidad con eventos existentes.
- `data-model`: añadir columnas a `Evento` (`ganador_participante_id, ganador_confirmado_at, ganador_confirmado_por, consuelo_ganador_id, consuelo_sorteado_at, consuelo_sorteo_seed, consuelo_snapshot_json`) y nueva entidad `PremioEntrega` con `HasQueryFilter` por `organizador_id` vía evento, migración `AddWinnerAndPrizes` nullable sin romper datos.
- `contest-realtime`: extender `ContestHub` broadcasts (`ganador_confirmado`, `consuelo_sorteado`) y `GET /ranking`/`GET /resultado` para incluir favoritos snapshot y estado de premios; ranking permanece congelado tras `finalizado`.

## Impact

- **API** (`api/LiveContest.Core/Entities/Evento.cs`, nuevo `PremioEntrega.cs`, `EstadoPremio` enum, `LiveContest.Infrastructure/Data/ApplicationDbContext.cs` + migración `AddWinnerAndPrizes`, `LiveContest.Infrastructure/Services/WinnerService.cs` + `ConsueloService.cs` + `PremioEntregaService.cs`, `LiveContest.Api/Controllers/PremiosController.cs` + ampliación `EventosController`/`ContestController` con owner check 404 y `IgnoreQueryFilters` para `PlatformAdmin`, `LiveContest.Core/Interfaces/IWinnerService.cs` etc., `ContestHub` ampliación notifier `IContestNotifier`, `Program.cs` DI, rate-limit no aplica a premios — reutiliza auth JWT existente).
- **Frontend** (`frontend/src/routes/admin/eventos/[id]/resultado/+page.svelte` ampliación confirmación/sorteo/gestión + `src/lib/contestHub.ts` nuevos handlers + `src/lib/api.ts` helpers export CSV, `frontend/tests/winner-and-prizes.spec.ts` Playwright mock Hub + resultado con snapshot aunque `Elemento` borrado `SET NULL`).
- **Infra** (`docker-compose.yml` sin cambios; `Nginx` ya proxy `/hub`).
- **Tests** (`LiveContest.Tests/WinnerAndPrizesTests.cs`, `ConsueloSorteoTests.cs`, `PremioEntregaStateTests.cs`, `WinnerMultiTenancyTests.cs` + ampliación `FlujoCompletoConcursoTests` hasta `finalizado→confirmado→sorteado→entregado→archivado` con 500 participantes y empate compartido).
- **Riesgo**: sorteo debe ser criptográficamente aleatorio y auditable; se evita `Random()`; re-sorteo solo con `forzar` y snapshot previo preservado.

## No-objetivos

- Nuevas fórmulas de puntuación o cambios en desempate más allá de `puntaje→bonus→perfectas→empate compartido` de `context/contest.md`.
- Múltiples ganadores por categoría, premios por ranking 2º/3º puesto, o reparto del premio entre empates (empate compartido ya expone `posicion` igual; reparto queda manual vía notas de `PremioEntrega`).
- Integraciones ecommerce (Shopify/Tiendanube/WooCommerce), email-marketing, analíticas avanzadas, cobro de entrada, internacionalización, o app nativa (`roadmap.md` cambios futuros).
- 2FA/OAuth, recuperación de password, o auditoría completa de acciones más allá de `ganador_confirmado_por/at` y `consuelo_sorteado_at/seed`.
- Redis backplane o batch inserts para ranking (single-instance `IContestStateStore` vigente).
- Cambios visuales de marca Ukiyo hardcodeados — identidad sigue en `config_visual`.

## Referencias

- `context/contest.md` — Final del concurso y ganadores (ganador 1ra preferencia + 3 favoritos, sorteo consuelo entre `>= N` respuestas excluyendo ganador, estados `finalizado→ganador_confirmado→consuelo_sorteado→gestion_premios→archivado`).
- `context/domain-model.md` — Estados del premio `pendiente→contactado→reservado→en_preparacion→entregado`, estados del evento `finalizado→archivado` con selección de ganador y gestión premio, `Favorito` snapshot inmutable `SET NULL`.
- `context/admin.md` — Post-concurso (confirmar ganador, ver 3 favoritos, botón sortear consuelo, re-sortear, exportar resultados) y transiciones `finalizado→archivado` / `cancelado`.
- `context/roadmap.md` — Change 9 `winner-and-prizes` depende de `admin-panel-ui` (completado 10/12/2026) y cierra el MVP; `context/technical.md` — SvelteKit + ASP.NET 10 + SignalR grupos `evento_{id}` + PostgreSQL jsonb.
- `openspec/specs/contest-realtime/spec.md` — `RankingService` desempate y `GET /ranking|/resultado` con `posicion` empate compartido; `openspec/specs/event-management/spec.md` — `PATCH /estado` y aislamiento 404; `openspec/specs/data-model/spec.md` — `Evento` campos concurso + `Respuesta` `PuntosObtenidos`.
