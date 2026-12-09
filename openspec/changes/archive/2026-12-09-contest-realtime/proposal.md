# Propuesta: contest-realtime

## Why

La plataforma ya permite registrar participantes, gestionar bancos de preguntas con selección y congelación, catálogo con favoritos 3/2/1 y upload a MinIO, pero aún no puede ejecutar el concurso en vivo que es su valor central. `context/contest.md` y `context/technical.md` exigen un flujo server-authoritative sincronizado — countdown 1 min con entrada cerrada, broadcast de 15–20 preguntas con temporizador server-side, recepción de una sola respuesta por pregunta, puntuación `100 + bonus_velocidad 0.5`, ranking en vivo, reconexión sin pérdida y desempate — implementado vía SignalR `ContestHub` con grupos por `eventoId`. Sin este change no hay forma de validar la promesa de 2.000 concurrentes con latencia <500 ms ni de operar el evento desde el panel.

## What Changes

- **Hub SignalR `ContestHub` server-authoritative** en `LiveContest.Api/Hubs` con grupos `evento_{id}`: `JoinEvent` (validación JWT organizador u código participante `X-Participant-Code` como `?codigo=` en query del handshake), `LeaveEvent`, broadcast `countdown_started { evento_id, inicia_en, countdown_sec=60 }`, `question_started { pregunta_id, indice, enunciado, opciones_barajadas[], tiempo_total, inicia_en, expira_en, imagen_url }`, `question_ended`, `contest_ended { ranking_final }`, `ranking_updated` cada 2–5s. Temporizadores controlados por servidor (no por cliente); cliente solo muestra cuenta regresiva visual.

- **Máquina de estados del concurso** acoplada a `Evento.Estado` y nueva entidad `ConcursoSesion`/`EventoEstadoVivo` (o campos en `Evento`: `ContestStartedAt`, `CountdownStartedAt`, `PreguntaActualIndice`, `PreguntaActualIniciaEn`, `PreguntaActualExpiraEn`, `ContestHubConnectionMap` en memoria / Redis opcional): transición `en_preparacion → en_vivo` solo vía `POST /api/eventos/{id}/concurso/iniciar` (organizador JWT, valida ≥1 participante y `PreguntasCongeladas=true`); dispara countdown 60s (bloquea `POST /participantes/registro` y `POST /favoritos` →409 `contest_started`), al expirar pasa a `en_vivo` y arranca Q1 automáticamente; `POST /concurso/pausar`, `POST /concurso/siguiente`, `POST /concurso/cancelar` para operador.

- **Sincronización por pregunta server-side**: `ContestService` programa `question_started` → ventana `tiempo_por_pregunta` (default 35s configurable por evento, ver `contest.md: Distribución temporal`) → `question_ended` → transición 3–5s → siguiente. Todos los participantes reciben *mismo* `pregunta_id` y *mismo* `índice` pero `opciones` barajadas por participante (shuffle con seed por par `participante_id+pregunta_id`, mapeo `opcion_correcta_real → indice_barajado` guardado server-side para validar). Conjunto congelado (`EventoPregunta` snapshot) inmutable.

- **Recepción de respuestas concurrentes**: vía Hub `SubmitAnswer(eventoId, preguntaId, opcion_idx_barajado)` **y** fallback REST `POST /api/eventos/{id}/respuestas` (para clientes sin WebSocket) — valida una sola respuesta por `participante_id+pregunta_id` (índice único, duplicado →409 `ya_respondido`), ventana abierta (`now ∈ [inicia_en, expira_en]` else 409 `fuera_de_tiempo` → 0 pts), autenticada por `ParticipantCode` (no JWT organizador). Calcula puntuación server-side `puntos = correcta ? 100 + 100*(tiempo_restante/tiempo_total)*0.5 : 0` (redondeo `Floor`), guarda `Respuesta { participante_id, pregunta_id, opcion_elegida (real), correcta, puntos, tiempo_restante, timestamp }`, hace batch insert si >500 concurrentes (buffer `ConcurrentDictionary` + flush 2s) opcional.

- **Ranking en vivo y final**: `ScoringService` agrega por participante `puntaje_total = sum(puntos)`, `bonus_total`, `respuestas_perfectas (puntos==150)`. Broadcast `ranking_updated { top10[], tu_posicion, tu_puntaje }` cada pregunta cerrada o 2–5s. Al `contest_ended` calcula ganador con desempate (`puntaje_total → bonus_total → perfectas → empate compartido`) y expone `GET /api/eventos/{id}/ranking` (JWT organizador o ParticipantCode) y `GET /api/eventos/{id}/resultado` con ganador + sus 3 favoritos snapshot (reusa `Favorito.ElementoSnapshot`).

- **Reconexión robusta**: `OnConnectedAsync`/`OnDisconnectedAsync` con `Groups.AddToGroupAsync`; al reconectar cliente envía `Rejoin(eventoId, last_question_idx_seen)` y servidor responde `contest_state { estado, pregunta_actual, tiempo_restante, ranking, ya_respondiste }` sin perder `Respuesta` previas. Backoff 1s/2s/4s/10s documentado para frontend.

- **Seguridad anti-manipulación**: cliente nunca envía puntaje; `opcion_correcta_idx` nunca expuesto en broadcast (solo `opciones_barajadas` sin marcar); validación `participante_id` pertenece a `evento_id`; `ParticipantCode` llega como `access_token` o query en negociación SignalR y se valida en `OnConnectedAsync`; rate-limit `contest_answer` 30/min por IP/participante.

- **APIs REST de control para operador (JWT organizador, `event-management` owner check 404 cross-tenant)**:
  - `POST /api/eventos/{id}/concurso/iniciar` → inicia countdown (409 si no `en_preparacion` o sin preguntas congeladas)
  - `POST /api/eventos/{id}/concurso/pausar` / `reanudar` / `siguiente` / `cancelar`
  - `GET /api/eventos/{id}/concurso/estado` → `{ estado, countdown_restante, pregunta_actual, tiempo_restante, conectados, respondieron }`
  - `POST /api/eventos/{id}/respuestas` (ParticipantCode) y `GET /api/eventos/{id}/ranking`

## Capabilities

### New Capabilities

- `contest-realtime`: concurso en vivo server-authoritative vía SignalR `ContestHub` con countdown 60s y entrada cerrada, sincronización de preguntas (broadcast + temporizador server-side + barajado de opciones por participante), recepción de una respuesta por pregunta, cálculo de puntuación `100+bonus 0.5`, ranking en vivo/final con desempate, reconexión con `contest_state`, y controles de operador; aislado por `evento_id`/`organizador_id`.

### Modified Capabilities

- `event-management`: amplía máquina de estados con transiciones `en_preparacion → en_vivo → finalizado` disparadas por `ContestService` (no solo `PATCH /estado`), añade campos `CountdownStartedAt/ContestStartedAt/PreguntaActualIndice` y validación `evento_no_disponible` durante concurso; `GET /eventos/{id}` expone `concurso_estado`.
- `question-bank`: detalla que opciones se barajan por participante manteniendo correspondencia correcta server-side y que `EventoPregunta` snapshot se usa como fuente del broadcast (ya congelado).
- `participant-management`: precisa que registro y edición de favoritos se bloquean tras `countdown_started` (409 `contest_started`), y que `ParticipantCode` autentica tanto REST como SignalR.
- `data-model`: añade `Respuesta` con `PuntosObtenidos/TiempoRestante/Timestamp` y `ConcursoSesion` o campos en `Evento` para estado vivo; índice único `(participante_id, pregunta_id)`.

## No-objetivos

- UI SvelteKit del panel de operación en vivo, animación del countdown o ranking visual (change `admin-panel-ui`).
- Identificación/confirmación del ganador, sorteo de consuelo y gestión post-premio (change `winner-and-prizes`).
- Importación masiva de respuestas, exportación avanzada o analíticas más allá de `ranking_updated` (futuro `advanced-analytics`).
- Procesamiento de imágenes más allá de exponer `imagen_url` ya existente en la pregunta (ya resuelto en `media-upload`).
- Escalado a múltiples instancias con Redis backplane / pub-sub (segunda etapa; `technical.md` lo deja opcional para MVP — aquí single-instance con `ConcurrentDictionary` y `Groups` en memoria, dejando `IDistributedCache` como seam).
- Soporte para modalidad asincrónica/individual con 20 preguntas distintas por participante (futuro, `contest.md` lo marca NO MVP).
- Integración con pagos, email marketing o ecommerce durante el concurso.
- Autenticación adicional (2FA/OAuth) o auditoría más allá de `Respuesta.Timestamp`.

## Impact

- **API**: nuevo `ContestHub : Hub` (`/hub/contest`, negotiates con `access_token=codigo` o `Authorization: Bearer`), `ContestController` (`/api/eventos/{id}/concurso/*` y `/respuestas`, `/ranking`, `/estado`), registro `AddSignalR()`, `MapHub<ContestHub>("/hub/contest")`, auth mixta JWT+ParticipantCode, CORS con `AllowCredentials` ya existente, rate-limit `contest_answer`.
- **Core**: `ContestService` (máquina de estados, timers `PeriodicTimer`/`Task.Delay`), `ScoringService` (`CalcularPuntos`), `RankingService`, DTOs `QuestionStartedPayload`, `RankingUpdatedPayload`, `SubmitAnswerRequest/Response`, `ContestStateResponse`.
- **Infrastructure**: `ApplicationDbContext` (índice único `Respuesta(participante_id, pregunta_id)`, campos `Evento.*Concurso*`), migración `AddContestRealtime`, servicios `InMemoryContestStateStore` (seam para Redis), `EfCoreRespuestaRepository` con batch insert opcional.
- **Tests**: `ContestHubTests` (countdown bloquea registro, broadcast orden, barajado), `ScoringServiceTests` (tabla de `contest.md` p.ej. 150/133/117/100), `RespuestaApiTests` (una sola respuesta, fuera_de_tiempo, duplicado 409), `RankingTests` (desempate bonus/perfectas), `ReconexionTests`, `FlujoCompletoConcursoTests` (en_preparacion → countdown → Q1→Qn → finalizado).
- **Config**: opcional `Contest__TiempoPorPreguntaSec=35`, `Contest__TransicionSec=4`, `Contest__CountdownSec=60`; `docker-compose.yml` sin cambios (SignalR va en contenedor `api` tras Nginx `/hub`).
- **Riesgo**: 2.000 respuestas simultáneas al cierre de ventana → mitigado con índice único + `409` + batch flush y `ScoringService` puro sin I/O por respuesta.

## Referencias

- `context/contest.md` — flujo completo, countdown 1 min, sincronización server-authoritative, fórmula `100+bonus 0.5`, desempate, reconexión, 15–20 preguntas congeladas y barajado.
- `context/technical.md` — SignalR `ContestHub` con `Groups.AddToGroupAsync(eventId)`, Redis backplane opcional, health checks `/health/ready`, monolito modular `LiveContest.Api/Hubs`.
- `context/domain-model.md` — `Evento.Estado` (`en_preparacion→en_vivo→finalizado`), `Participante.CodigoAcceso`, `Respuesta`, `Favorito` snapshot.
- `context/participants.md` — `CodigoAcceso` opaco, anti-duplicación `email+evento`, consentimientos.
- `context/roadmap.md` — Change 7 `contest-realtime` depende de `media-upload` (completado 09/12/2026) y es prerrequisito de `admin-panel-ui` y `winner-and-prizes`.
- `context/admin.md` — controles del operador (iniciar/pausar/siguiente/cancelar) y vista `en_vivo` con conectados/respondieron y TOP 5.
- `openspec/specs/event-management/spec.md`, `question-bank/spec.md`, `participant-management/spec.md`, `data-model/spec.md` — base para modificaciones de estado, snapshot congelado y aislamiento por `organizador_id`.
- `openspec/specs/media-upload/spec.md` — `imagen_url` ya resuelta a variante `webp/thumb` para broadcast de pregunta.
