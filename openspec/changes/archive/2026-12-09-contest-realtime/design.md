# Design — contest-realtime

## Context

Estado actual: `question-bank` congeló `EventoPregunta` con snapshot y `PreguntasCongeladas`; `participant-management` aisló registro por `organizador_id` y `CodigoAcceso`; `catalog-and-favorites` y `media-upload` resolvieron `imagen_url` a variante MinIO. Falta el núcleo en vivo: countdown, broadcast, respuestas y ranking. Stack fijado en `technical.md` es ASP.NET Core 10 + SignalR + PostgreSQL 16 + MinIO en monolito modular (no microservicios) desplegado en Ubuntu VPS tras Nginx. Restricciones: 50–2.000 concurrentes, latencia <500 ms, mobile-first 3G/4G argentino, server-authoritative (cliente no puntúa), entrada cerrada, `ParticipantCode` opaco (no JWT) debe autenticar tanto REST como Hub. Ver propuesta — Why/What Changes — y `context/contest.md` para flujo y fórmula.

## Goals / Non-Goals

**Goals:**
- Hub `ContestHub` con grupos `evento_{id}` y auth mixta JWT+ParticipantCode, con reconexión `contest_state`.
- Máquina de estados `en_preparacion → (countdown 60s) → en_vivo → finalizado` controlada por `ContestService` con timers server-side y transición automática entre preguntas (35s + 4s) más controles operador.
- Recepción de una respuesta/pregunta con validación de ventana, barajado determinístico y puntuación `100 + 100*(rest/total)*0.5` server-side.
- Ranking en vivo (top10 + posición propia) y final con desempate `puntaje→bonus→perfectas`.
- Aislamiento multi-tenant (404 cross-tenant) y seguridad anti-manipulación; single-instance MVP con seam para Redis.

**Non-Goals:**
- UI SvelteKit, sorteos de consuelo, analíticas avanzadas, Redis backplane multi-instancia, modalidad asincrónica, pagos/email.

## Decisions

### 1. SignalR Hub con auth mixta JWT + ParticipantCode (no Identity para participantes)

**Decisión:** `ContestHub : Hub` en `/hub/contest`. Autenticación en `OnConnectedAsync` leyendo `Context.GetHttpContext().Request.Query["access_token"]` o `Header["X-Participant-Code"]` y validando contra `Participantes` (índice `CodigoAcceso`), o JWT estándar vía `Context.User` (`CurrentOrganizadorAccessor`). Registrar `AddSignalR()` con `AddAuthentication().AddJwtBearer()` ya existente y un esquema secundario `ParticipantCode` (ya añadido en `Program.cs` con `ParticipantCodeAuthenticationHandler`). `JoinEvent(int eventoId)` verifica pertenencia: si caller es participante → `participante.EventoId == eventoId`; si organizador → `evento.OrganizadorId == organizador_id claim`. Usa `Groups.AddToGroupAsync(connectionId, $"evento_{eventoId}")`.

**Alternativas:** JWT para participantes (requiere Identity, rompe `participants.md` que prohíbe cuenta permanente) → descartado. Cookie/Session → no mobile-friendly, CORS complejo. API-key header solo en REST sin Hub → dejaría WebSocket sin auth.

**Justificación:** Reusa patrón ya probado en `ParticipantCodeAuthenticationHandler` para REST (`[Authorize(AuthenticationSchemes="ParticipantCode")]`), extiende al Hub sin duplicar lógica; mantiene `HasQueryFilter` y 404 cross-tenant.

### 2. Estado vivo en fila `Evento` + store en memoria (no entidad nueva separada)

**Decisión:** Ampliar `Evento` con `CountdownStartedAt`, `ContestStartedAt`, `PreguntaActualIndice`, `PreguntaActualIniciaEn`, `PreguntaActualExpiraEn`, `ContestPausado` (todos nullable, default null/false). Evitar tabla `ConcursoSesion` separada para no join extra por broadcast. Añadir servicio `IContestStateStore` in-memory (`ConcurrentDictionary<int, ContestLiveState>`) como seam; en segunda etapa reemplazar por `IDistributedCache`/`Redis` sin cambiar `ContestService`. Persistir en DB para survive restart; recargar en `ContestService` al arrancar si había concurso activo.

**Alternativas:** Tabla `ConcursoSesion` 1:1 con `Evento` → más normalizado pero join en cada tick; Redis obligatorio desde día 0 → overkill (2.000 no necesita backplane, `technical.md` lo marca opcional). Solo memoria sin DB → se pierde estado al reiniciar API.

### 3. Timers con `Task.Delay` + `CancellationToken` por evento (no Hangfire/Quartz)

**Decisión:** `ContestService.IniciarAsync(eventoId)` guarda `CountdownStartedAt=UtcNow`, hace `await Task.Delay(60s, cts.Token)` (vinculado a `CancellationTokenSource` por evento almacenado en `IContestStateStore`). Al expirar, cambia a `en_vivo`, inicia loop: para cada `EventoPregunta` ordenado por `Orden`, setea `PreguntaActual*`, broadcastea `question_started`, `await Task.Delay(tiempoPorPregunta, cts.Token)`, broadcastea `question_ended`, `await Task.Delay(transicion, cts.Token)`. Cancelable por `Pausar` (cancela delay y recalcula `ExpiraEn` extendido), `Siguiente` (cancela delay y salta), `Cancelar`.

**Alternativas:** Hangfire/Quartz → persistencia de jobs, overhead infra para 15 timers/evento. `PeriodicTimer` global → más complejo para pause/resume. `System.Threading.Timer` → callback hell.

### 4. Barajado determinístico (Fisher–Yates con seed `Hash(participanteId, preguntaId)`)

**Decisión:** `Shuffler.Barajar(opciones, seed)` donde `seed = HashCode.Combine(participanteId, preguntaId, eventoId)` (estable). Guardar mapeo por conexión no es necesario; recalcular al validar: `opcionReal = Array.IndexOf(opcionesReales, opcionesBarajadas[opcionIdxBarajado])` o guardar diccionario `barajado→real` en `Respuesta` para auditoría. Broadcast individual: en `ContestHub` no usar `Clients.Group` con payload único, sino `foreach(var conn in groupConnections) await Clients.Client(connId).SendAsync("question_started", payloadPersonalizado)` — costo O(n) pero n≤2.000, payload <1 KB, aceptable; alternativa agrupar por hash bucket si escala a 10k.

**Alternativas:** Un solo orden global → rompe `contest.md:7` que pide variar por participante para dificultar copia. Guardar `opciones_barajadas` en DB por participante×pregunta → explosión filas (2.000×15=30k filas por evento).

### 5. Recepción vía Hub + fallback REST, índice único y batch opcional

**Decisión:** Hub `SubmitAnswer` para baja latencia (<500 ms); REST `POST /api/eventos/{id}/respuestas` para clientes sin WS. Validación idempotente: `UNIQUE(participante_id, pregunta_id)` en `Respuestas` (migración) + check previo `AnyAsync`. Cálculo `PuntosObtenidos` puro en `ScoringService.Calcular(correcta, tiempoRestante, tiempoTotal)`. Persistencia inmediata con `SaveChangesAsync`; si carga >500 resp/s, activar buffer `Channel<Respuesta>` + `BackgroundService` que `AddRange` cada 2s (feature-flag `Contest__UseBatchInsert`).

**Alternativas:** Solo Hub → deja fuera clientes con WS bloqueado. Solo REST polling → latencia >500 ms y overhead HTTP. Redis stream → overkill.

### 6. Ranking incremental (no recalcular full scan por respuesta)

**Decisión:** `RankingService` mantiene `Dictionary<participanteId, PuntajeAcumulado>` en memoria por evento, actualizado en cada `Respuesta` (O(1)). Broadcast `ranking_updated` tras cada `question_ended` (no por cada respuesta para no spamear 2.000×15 eventos/s). `GET /ranking` hace agregación SQL `GROUP BY participante_id SUM(puntos)` con `AsNoTracking` para consistencia tras restart.

**Alternativas:** Recalcular `SELECT SUM` por cada respuesta → N+1 queries. Solo DB → no latencia 2–5s garantizada.

### 7. Rate limiting y seguridad

**Decisión:** Nueva policy `contest_answer` 30/min por `IP + participante_id` (partición `GetFixedWindowLimiter($"{ip}:{participanteId}")`). Validar `opcion_idx` rango, `eventoId` pertenece, `now ∈ ventana`. Nunca enviar `correcta_idx` en `question_started`; `explicacion` solo tras `question_ended` si existe.

## Risks / Trade-offs

- **2.000 `SendAsync` individuales por pregunta** → 2.000×15 mensajes = 30k envíos/evento; mitigación: payload pequeño, `Task.WhenAll`, fallback a `Group` si se introduce bucket de barajado (ej 8 permutaciones fijas en lugar de per-participante).
- **`Task.Delay` por evento no sobrevive reinicio** → mitigación: persistir `Evento.*En` en DB y al arrancar `ContestService.RecuperarConcursosActivosAsync()` reprograma timers según `now` vs `ExpiraEn`.
- **WS detrás de Nginx** → requiere `proxy_http_version 1.1`, `Upgrade` y `Connection` headers y `/hub` no rate-limitado por IP global; mitigación: documentar en `deployment` y test con `WebApplicationFactory` + `TestServer`.
- **Batch insert pierde feedback inmediato de duplicado** → mitigación: mantener check previo en memoria + índice único como guard, activar batch solo si `Contest__UseBatchInsert=true`.
- **Reconexión durante `question_ended` transición** → cliente ve estado intermedio; mitigación: `contest_state` siempre incluye `fase: "transicion"` + `siguiente_en`.

## Migration Plan

1. Migración `AddContestRealtime`: `ALTER TABLE eventos ADD COLUMN countdown_started_at timestamptz, contest_started_at timestamptz, pregunta_actual_indice int, pregunta_actual_inicia_en timestamptz, pregunta_actual_expira_en timestamptz, contest_pausado bool NOT NULL DEFAULT false`; `ALTER TABLE respuestas ADD COLUMN puntos_obtenidos int NOT NULL DEFAULT 0, tiempo_restante int NOT NULL DEFAULT 0, timestamp_respuesta timestamptz NOT NULL DEFAULT now()` (o mapear a existentes `PuntosObtenidos/TimestampRespuesta`), `CREATE UNIQUE INDEX ux_respuesta_participante_pregunta ON respuestas(participante_id, pregunta_id)`, `CREATE INDEX ix_respuestas_evento ON respuestas(pregunta_id)`; backfill no necesario.
2. Deploy: `dotnet ef database update` en startup ya existente (`db.Database.Migrate()`); registro `AddSignalR`, `MapHub<ContestHub>`, `IContestStateStore` singleton, `ContestService` scoped.
3. Nginx: `location /hub/ { proxy_pass http://api:5000; proxy_http_version 1.1; proxy_set_header Upgrade $http_upgrade; proxy_set_header Connection "upgrade"; }`.
4. Rollback: `dotnet ef database update` a migración previa elimina columnas nullable (sin pérdida, respuestas con 0 pts quedan); Hub se deja mapeado pero sin uso (404 si no se llama). No hay data-migration destructiva.

## Open Questions

- ¿Tiempo por pregunta fijo 35s o configurable por evento (`Evento.TiempoPorPreguntaSec` + `TiempoTransicionSec`)? Propuesta lo deja configurable; design asume campos nuevos o fallback a constantes con `Contest__TiempoPorPreguntaSec` como default — no cambia specs.
- ¿Rank broadcast cada 2s o solo tras `question_ended`? Spec dice cada 2–5s o tras cierre; diseño elige tras cierre para MVP y deja timer 2s como extensión sin cambiar contrato.
