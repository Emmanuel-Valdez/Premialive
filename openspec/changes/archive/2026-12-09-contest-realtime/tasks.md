# Tasks — contest-realtime

## 1. Modelo de datos y migración

- [x] 1.1 Ampliar `Evento` con `CountdownStartedAt`, `ContestStartedAt`, `PreguntaActualIndice`, `PreguntaActualIniciaEn`, `PreguntaActualExpiraEn`, `ContestPausado`, `TiempoPorPreguntaSec` (default 35) y `TiempoTransicionSec` (default 4) y verificar `GET /api/eventos/{id}` los expone en snake_case (`countdown_started_at`, etc.)
- [x] 1.2 Crear migración `AddContestRealtime` con columnas nullable + `ContestPausado default false` y `CREATE UNIQUE INDEX ux_respuesta_participante_pregunta (participante_id, pregunta_id)` y `idx_respuestas_evento`, y verificar `dotnet ef database update` en `Testing` (InMemory) y `Npgsql` no rompe datos existentes
- [x] 1.3 Añadir validación de `Respuesta.PuntosObtenidos/TiempoRestante/TimestampRespuesta` y índice único en `ApplicationDbContext.OnModelCreating` y verificar `Respuesta` duplicada lanza `DbUpdateException` → mapeada a 409

## 2. Servicios de dominio (Scoring, Shuffler, Ranking)

- [x] 2.1 Implementar `ScoringService.Calcular(correcta, tiempoRestante, tiempoTotal)` con fórmula `100 + floor(100*(rest/total)*0.5)` y verificar `ScoringServiceTests` cubre tabla `contest.md` (150/133/117/100/0) y redondeo
- [x] 2.2 Implementar `OptionShuffler.Barajar(opciones, participanteId, preguntaId, eventoId) → (opcionesBarajadas[], mapeo barajado→real)` determinístico (Fisher-Yates con seed `HashCode.Combine`) y verificar `ShufflerTests` (mismo seed mismo orden, distintos participantes distinto orden, mapeo correcto)
- [x] 2.3 Implementar `RankingService`/`IRankingService` con `Dictionary<int,Acumulado>` por evento y agregado `GET /ranking` (`GROUP BY participante_id SUM(puntos)`) con desempate `puntaje→bonus→perfectas` y verificar `RankingTests` (bonus desempatado, empate compartido)

## 3. ContestService y estado vivo

- [x] 3.1 Crear `IContestStateStore` (`ConcurrentDictionary<int,ContestLiveState{ Cts, CountdownStartedAt,…}>`) singleton + `ContestService` con `IniciarAsync(eventoId)` (valida `en_preparacion`, `PreguntasCongeladas`, ≥1 pregunta), `Pausar/Reanudar/Siguiente/CancelarAsync` y loop `Task.Delay` countdown 60s → `en_vivo` → por cada `EventoPregunta` `question_started` → delay `TiempoPorPreguntaSec` → `question_ended` → delay `TiempoTransicionSec`, y verificar transición `en_preparacion→en_vivo→finalizado` con `FakeHubContext`
- [x] 3.2 Añadir bloqueo server-authoritative: `ParticipanteService.Registrar` y `FavoritoService` consultan `Evento.CountdownStartedAt/Estado` y retornan `409 contest_started / favoritos_bloqueados` si iniciado, y verificar `ContestBloqueoTests` (registro y favorito bloqueados tras `countdown_started`)
- [x] 3.3 Implementar `RecuperarConcursosActivosAsync()` al iniciar `HostedService` que reprograma timers según `now` vs `ExpiraEn` y verificar `ContestRecoveryTests` (reinicio no pierde `question_started`)

## 4. Hub SignalR ContestHub

- [x] 4.1 Crear `ContestHub : Hub` en `LiveContest.Api/Hubs/ContestHub.cs` con `JoinEvent(int eventoId)` (valida JWT owner o `ParticipantCode` de `Context.GetHttpContext().Request.Query["access_token"]`), `LeaveEvent`, `Rejoin(eventoId, lastIdx)` que retorna `contest_state`, y `SubmitAnswer(eventoId, preguntaId, opcionIdxBarajado)` que delega a `ContestService.SubmitAnswerAsync`, y verificar `ContestHubTests` (join válido, cross-evento rechazado, sin auth 401)
- [x] 4.2 Implementar broadcast por conexión con payload personalizado (barajado por participante) vía `IHubContext<ContestHub>` y `Foreach Client.SendAsync("question_started", payloadPersonalizado)` y verificar `ContestHubTests` que `opciones_barajadas` no expone `correcta_idx` y es distinto por participante
- [x] 4.3 Implementar `OnDisconnectedAsync` (solo quita del grupo, no borra `Respuesta`) y `Rejoin` que responde `contest_state { estado, countdown_restante, pregunta_actual{…tiempo_restante}, ya_respondiste, ranking }` y verificar `ReconexionTests` (desconexión Q3 → rejoin ve `tiempo_restante≈10s` y puede responder)

## 5. Controllers REST y auth mixta

- [x] 5.1 Crear `ContestController` (`/api/eventos/{id}/concurso/iniciar|pausar|reanudar|siguiente|cancelar` con `[Authorize]` JWT, owner check 404 cross-tenant, y `GET /api/eventos/{id}/concurso/estado`) y `POST /api/eventos/{id}/respuestas` + `GET /ranking` + `GET /resultado` con `[Authorize(AuthenticationSchemes="ParticipantCode")]` fallback, y verificar `ContestControllerAuthTests` (sin JWT 401, cross-tenant 404, PlatformAdmin transversal)
- [x] 5.2 Implementar `POST /respuestas` con validación ventana `now∈[inicia,expira]`, `opcion_idx` rango, duplicado 409 `ya_respondido`, `fuera_de_tiempo` 409, cálculo vía `ScoringService` y persistencia `Respuesta`, y verificar `RespuestaApiTests` (201 válida, duplicado 409, fuera_de_tiempo 409, opcion_invalida 400)
- [x] 5.3 Registrar en `Program.cs` `AddSignalR()`, `MapHub<ContestHub>("/hub/contest")`, `AddSingleton<IContestStateStore>`, `AddScoped<IContestService, ContestService>`, `AddScoped<IRankingService>`, policy `contest_answer` 30/min por `ip:participanteId` con `Retry-After`, y verificar `ProgramTests` (hub mapeado, rate-limit 429)

## 6. Integración, ranking broadcast y fallback

- [x] 6.1 Broadcastear `ranking_updated { top10, tu_posicion, tu_puntaje }` tras cada `question_ended` (y opcional cada 2–5s si `Contest__RankingIntervalSec`) y exponer `GET /ranking` ordenado con desempate, y verificar `RankingBroadcastTests` + `GET /ranking` paginado y aislado por evento
- [x] 6.2 Exponer `GET /api/eventos/{id}/resultado` al `finalizado` con ganador + `Favorito.ElementoSnapshot` (1ra/2da/3ra) y verificar `ResultadoTests` (ganador según desempate, snapshot inmutable tras media-upload)
- [x] 6.3 Añadir `POST /next` durante `en_vivo` que fuerza `question_ended` anticipado y `GET /concurso/estado` con `conectados/respondieron` (conteo `ContestStateStore.Connections`), y verificar `ContestOperacionTests` (pausar/reanudar/siguiente/cancelar + estado)

## 7. Tests de flujo completo y docs

- [x] 7.1 Escribir `FlujoCompletoConcursoTests` (WebApplicationFactory + TestServer + Hub `TestClient`): `en_preparacion` con 15 congeladas → `iniciar` → countdown 60s (verifica registro bloqueado) → Q1…Q15 con `SubmitAnswer` barajado y `Scoring` 150/133 → `contest_ended` → `finalizado` y ranking verifica desempate, y verificar 2.000 respuestas simuladas no rompen índice único
- [x] 7.2 Escribir `ContestMultiTenancyTests` (org A evento 10 vs org B evento 11: B no ve ranking/estado de A, participante de A no puede `SubmitAnswer` en B) y `ContestSeguridadTests` (correcta no expuesta, opcion_invalida 400, rate-limit 429 con `Retry-After`)
- [x] 7.3 Actualizar `context/roadmap.md` y `AGENTS.md` con estado `contest-realtime` y verificar `openspec validate --change contest-realtime --strict` pasa sin warnings

## Workflow follow-up

- Archivar el change tras review (`openspec archive contest-realtime`).
- Verificar `openspec/specs/contest-realtime/spec.md` y deltas sincronizados.
