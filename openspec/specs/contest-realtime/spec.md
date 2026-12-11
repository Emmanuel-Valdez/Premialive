# contest-realtime Specification

## Purpose

Habilitar el concurso en vivo server-authoritative vía SignalR con countdown, sincronización de preguntas, recepción de respuestas con puntuación y ranking en vivo según `context/contest.md` y `context/technical.md`.

## Requirements

### Requirement: Hub SignalR ContestHub con grupos por evento y auth mixta

El sistema DEBE (MUST) SHALL exponer `ContestHub` en `/hub/contest` con grupos `evento_{id}`, autenticación por JWT organizador (`Authorization: Bearer`) o por código de participante (`access_token=codigo` en query de negociación o `X-Participant-Code`), y métodos `JoinEvent`, `LeaveEvent`, `Rejoin` y `SubmitAnswer`, validando pertenencia al evento.

#### Scenario: Participante se une al grupo de su evento

- **WHEN** un participante con `CodigoAcceso` válido de evento 10 negocia `/hub/contest?access_token=<codigo>` y invoca `JoinEvent(10)`
- **THEN** el servidor valida que el código pertenece al evento 10, hace `Groups.AddToGroupAsync(connectionId, "evento_10")` y retorna `Joined` con `contest_state` actual

#### Scenario: Organizador se une para operar

- **WHEN** un organizador con JWT válido (owner del evento 10) negocia con `Authorization: Bearer <jwt>` e invoca `JoinEvent(10)`
- **THEN** se une al grupo y puede invocar controles de operador

#### Scenario: Código de otro evento rechazado

- **WHEN** un participante de evento 11 intenta `JoinEvent(10)`
- **THEN** se retorna error `HubException` `evento_no_pertenece` y no se une al grupo

#### Scenario: Sin auth rechazado

- **WHEN** se negocia `/hub/contest` sin JWT ni codigo
- **THEN** `OnConnectedAsync` falla con `401` y la conexión se cierra

### Requirement: Countdown de 1 minuto con entrada cerrada

El sistema DEBE (MUST) SHALL iniciar countdown de 60s al ejecutar `POST /api/eventos/{id}/concurso/iniciar` (solo `en_preparacion`, con `PreguntasCongeladas=true` y ≥1 participante), broadcastear `countdown_started { evento_id, countdown_sec:60, inicia_en, expira_en }` a `evento_{id}`, bloquear `POST /eventos/{id}/participantes/registro` y `POST /participantes/me/favoritos` con `409 contest_started`, y al expirar transicionar a `en_vivo` y emitir `question_started` Q1.

#### Scenario: Inicio exitoso dispara countdown

- **WHEN** organizador owner envía `POST /api/eventos/10/concurso/iniciar` con evento en `en_preparacion` y 15 preguntas congeladas
- **THEN** se guarda `CountdownStartedAt=now`, `Estado` permanece `en_preparacion` durante 60s, se broadcastea `countdown_started` y `GET /concurso/estado` retorna `{ estado:"en_preparacion", countdown_restante:60 }`

#### Scenario: Registro bloqueado tras countdown

- **WHEN** tras `countdown_started` se intenta `POST /api/eventos/10/participantes/registro` con datos válidos
- **THEN** se retorna `409` con `contest_started` y no se crea participante

#### Scenario: Favoritos bloqueados tras countdown

- **WHEN** participante autenticado intenta `POST /api/participantes/me/favoritos` tras countdown
- **THEN** se retorna `409` con `favoritos_bloqueados` (ya existente) o `contest_started`

#### Scenario: Expiración pasa a en_vivo

- **WHEN** pasan 60s desde `countdown_started` sin cancelación
- **THEN** el servidor cambia `Estado=en_vivo`, `ContestStartedAt=now`, `PreguntaActualIndice=0` y broadcastea `question_started` Q1 a todo el grupo

#### Scenario: Iniciar sin preguntas congeladas falla

- **WHEN** se envía `POST /iniciar` con evento en `en_preparacion` pero `PreguntasCongeladas=false`
- **THEN** se retorna `409` con `preguntas_no_congeladas`

### Requirement: Sincronización server-authoritative por pregunta con barajado por participante

El sistema DEBE (MUST) SHALL broadcastear `question_started` con opciones barajadas determinísticamente por participante y `question_ended` al expirar el tiempo, con transición 3–5s hasta `contest_ended`. Payload incluye `pregunta_id, indice, tiempo_total_sec, inicia_en, expira_en` sin exponer `correcta_idx`.

#### Scenario: Broadcast Q1 con barajado determinístico

- **WHEN** evento 10 con 15 preguntas congeladas inicia Q1 (`Pregunta 101` con opciones `[A,B,C]` y `correcta_idx=1 → B`)
- **THEN** participante 1 recibe `opciones_barajadas=[C,A,B]` con mapeo interno `B→2`, participante 2 recibe `[B,C,A]` con `B→0`; el payload no incluye `correcta_idx` y ambos ven mismo `tiempo_total_sec=35`, `indice=0`

#### Scenario: Cierre y transición automática

- **WHEN** Q1 `expira_en` se cumple (35s)
- **THEN** se broadcastea `question_ended { pregunta_id:101 }` y tras 4s se broadcastea `question_started` Q2 sin intervención del operador

#### Scenario: Fin del concurso tras última pregunta

- **WHEN** Q15 cierra
- **THEN** se broadcastea `contest_ended { ranking_final: [...] }`, `Estado` pasa a `finalizado` y `GET /concurso/estado` retorna `finalizado`

#### Scenario: Pausar y reanudar por operador

- **WHEN** operador envía `POST /api/eventos/10/concurso/pausar` durante Q3 abierta
- **THEN** se congela `expira_en` (extiende ventana), se broadcastea `contest_paused`, y `POST /reanudar` restaura countdown de la ventana

### Requirement: Recepción de una sola respuesta por pregunta con validación de ventana

El sistema DEBE (MUST) SHALL aceptar `SubmitAnswer(eventoId, preguntaId, opcion_idx_barajado)` vía Hub y `POST /api/eventos/{id}/respuestas` vía REST (ParticipantCode), validar ventana `now ∈ [inicia_en, expira_en]`, resolver `opcion_real` vía mapeo barajado, verificar `Participante` pertenece a `eventoId`, rechazar duplicados con `409 ya_respondido` (índice único `(participante_id, pregunta_id)`), y respuestas fuera de ventana con `409 fuera_de_tiempo` (0 pts).

#### Scenario: Respuesta válida dentro de ventana

- **WHEN** participante 5 de evento 10 envía `SubmitAnswer(10, 101, 2)` a los 10s de Q1 (tiempo_total 30s, tiempo_restante 20s) donde idx barajado 2 mapea a correcta real
- **THEN** se resuelve `opcion_real=1` correcta, `tiempo_restante=20`, se guarda `Respuesta { correcta=true }` y se retorna `AnswerResult { correcta:true, puntos:133 }` solo al emisor (no broadcast)

#### Scenario: Duplicado rechazado

- **WHEN** el mismo participante envía segunda `SubmitAnswer(10, 101, 0)` para la misma pregunta 101
- **THEN** se retorna `409` con `ya_respondido` y no se crea segunda fila

#### Scenario: Fuera de ventana

- **WHEN** se envía respuesta tras `expira_en` de Q1
- **THEN** se retorna `409` con `fuera_de_tiempo` y se registra como no respondida (0 pts) si no había respuesta previa

#### Scenario: Cross-evento rechazado

- **WHEN** participante de evento 11 envía `SubmitAnswer(10, 101, 0)`
- **THEN** se retorna `404` o `403` y no se guarda

#### Scenario: Fallback REST

- **WHEN** cliente sin WebSocket envía `POST /api/eventos/10/respuestas` con `X-Participant-Code` válido y `{ pregunta_id:101, opcion_idx:2 }`
- **THEN** se aplica misma validación y se retorna `201` con `AnswerResult`

### Requirement: Cálculo de puntuación server-authoritative lineal 100 + bonus 0.5

El sistema DEBE (MUST) SHALL calcular `puntos = correcta ? 100 + floor(100 * (tiempo_restante / tiempo_total) * 0.5) : 0` server-side, nunca aceptando puntaje del cliente, y DEBE persistir `PuntosObtenidos` y `TiempoRestante` en `Respuesta`.

#### Scenario: Tabla de puntuación de contest.md

- **WHEN** `tiempo_total=30s` y respuestas correctas en `t=0s` (rest 30), `t=10s` (rest 20), `t=20s` (rest 10), `t=30s` (rest 0)
- **THEN** se calculan `150, 133, 117, 100` respectivamente

#### Scenario: Incorrecta siempre 0

- **WHEN** se envía opción incorrecta con `tiempo_restante=30`
- **THEN** `puntos=0`

#### Scenario: Cliente no puede manipular puntaje

- **WHEN** el payload incluye campo `puntos` o `tiempo_restante` enviado por cliente
- **THEN** se ignora y se recalcula server-side

### Requirement: Ranking en vivo y final con desempate

El sistema DEBE (MUST) SHALL mantener `puntaje_total = sum(puntos)`, `bonus_total = sum(puntos-100 por correctas)`, `perfectas = count(puntos==150)`, broadcastear `ranking_updated { top10: [{participante_id, nombre, puntaje_total}], tu_posicion, tu_puntaje }` tras cada `question_ended` (o cada 2–5s si hay batch), y al `contest_ended` exponer `GET /api/eventos/{id}/ranking` y `GET /resultado` ordenados por desempate `puntaje_total → bonus_total → perfectas → empate compartido`.

#### Scenario: Ranking actualizado tras Q1

- **WHEN** cierran Q1 con 3 participantes: A 150, B 133, C 0
- **THEN** se broadcastea `ranking_updated` con `top10=[A:150, B:133, C:0]` y cada cliente recibe su `tu_posicion`

#### Scenario: Desempate por bonus

- **WHEN** al final A y B tienen `puntaje_total=1200` pero `bonus_total A=250` vs `B=200`
- **THEN** `GET /ranking` lista A antes que B

#### Scenario: Empate compartido

- **WHEN** A y B empatan en `puntaje_total`, `bonus_total` y `perfectas`
- **THEN** ambos comparten `posicion=1` y el siguiente es `posicion=3` (o ambos `1` según spec de winner-and-prizes, pero ranking expone empate)

#### Scenario: Ranking solo del evento

- **WHEN** evento 10 tiene ranking y evento 11 tiene otro
- **THEN** `GET /api/eventos/10/ranking` nunca incluye participantes de 11

#### Scenario: Ranking congelado tras finalizado

- **WHEN** evento pasa a `finalizado`
- **THEN** `GET /ranking` y `GET /resultado` retornan ranking final inmutable; `SubmitAnswer` posteriores retornan `409 fuera_de_tiempo`

#### Scenario: Ganador oficial tras confirmar

- **WHEN** se confirma ganador A tras `finalizado`
- **THEN** `GET /resultado` incluye `ganador_confirmado:true, ganador_confirmado_at, ganador_principal` con `favoritos` snapshot y `GET /ranking` no cambia orden

### Requirement: Reconexión sin pérdida de respuestas

El sistema DEBE (MUST) SHALL en `OnDisconnectedAsync` mantener `Respuesta` persistidas, y al `Rejoin(eventoId, last_question_idx)` re-agregar al grupo y responder `contest_state { estado, countdown_restante, pregunta_actual { indice, enunciado, opciones_barajadas, tiempo_restante }, ya_respondiste, ranking }` para que el cliente recupere la vista sin reenviar respuestas previas.

#### Scenario: Reconexión durante pregunta abierta

- **WHEN** participante pierde conexión en Q3 con `tiempo_restante=10s`, no había respondido Q3, y re-ejecuta `Rejoin(10, last_idx=1)`
- **THEN** recibe `contest_state` con Q3 actual, `tiempo_restante≈10s`, `ya_respondiste=false` y puede responder antes de `expira_en`

#### Scenario: Reconexión tras pregunta cerrada

- **WHEN** participante reconecta cuando Q3 ya cerró y Q4 está por iniciar
- **THEN** recibe `contest_state` con `pregunta_actual=Q4` o `transición` y `ya_respondiste` para Q3 según haya respondido

#### Scenario: Respuestas previas conservadas

- **WHEN** participante había respondido Q1 y Q2, se desconecta y reconecta
- **THEN** `GET /ranking` y `contest_state` reflejan sus `puntaje_total` previo sin pérdida

### Requirement: Prevención de manipulación y rate limiting

El sistema DEBE (MUST) SHALL nunca exponer `correcta_idx` en `question_started`, validar `ParticipantCode` pertenece al grupo, rechazar `opcion_idx` fuera de rango con `400 opcion_invalida`, limitar `SubmitAnswer` a 30/min por participante/IP (429 con `Retry-After`), y validar que participante no pueda leer ranking de otro evento.

#### Scenario: Opcion_idx fuera de rango

- **WHEN** se envía `opcion_idx=5` cuando hay 3 opciones barajadas
- **THEN** se retorna `400` con `opcion_invalida`

#### Scenario: Rate limit excedido

- **WHEN** un participante/IP envía 31 `SubmitAnswer` en 60s
- **THEN** la 31ª retorna `429` con header `Retry-After`

#### Scenario: Correcta no expuesta

- **WHEN** se inspecciona payload `question_started` en cliente
- **THEN** no contiene `correcta_idx` ni campo que permita deducirla sin adivinar

### Requirement: Broadcast de ganador confirmado y consuelo sorteado

El sistema SHALL broadcastear vía `ContestHub` a `evento_{id}` los eventos `ganador_confirmado { evento_id, ganador { participante_id, nombre, puntaje_total }, premio_descripcion, confirmado_at }` tras `POST /premios/ganador/confirmar` y `consuelo_sorteado { evento_id, ganador, premio_consuelo, sorteado_at }` tras `POST /premios/consuelo/sortear`, y exponerlos en `GET /concurso/estado` y `Rejoin` `contest_state`.

#### Scenario: Ganador confirmado llega a participantes conectados

- **WHEN** organizador confirma ganador A en evento 10 con 2 participantes conectados (`JoinEvent(10)`)
- **THEN** ambos reciben `ganador_confirmado` con `ganador.participante_id=A` en < 500ms y `GET /concurso/estado` incluye `ganador_confirmado:true`

#### Scenario: Consuelo sorteado llega tras confirmación

- **WHEN** tras ganador confirmado se sortea consuelo B
- **THEN** grupo `evento_10` recibe `consuelo_sorteado { ganador:B }` y `Rejoin(10, last_idx)` posterior incluye `consuelo_sorteado:true` en `contest_state`

#### Scenario: Sin broadcasteo fuera del grupo

- **WHEN** se confirma ganador en evento 10
- **THEN** participantes de evento 11 no reciben `ganador_confirmado` (grupo aislado `evento_11`)

### Requirement: Ranking congelado tras finalizado y expuesto en resultado

El sistema SHALL congelar `RankingService` tras `Estado==finalizado` (no aceptar más `Acumular`), y `GET /api/eventos/{id}/ranking` y `GET /resultado` SHALL retornar ranking ordenado por desempate con `posicion` empate compartido y `ganador_principal` oficial tras confirmar.

#### Scenario: Ranking no cambia tras finalizado

- **WHEN** evento 10 pasa a `finalizado` y se intenta enviar `SubmitAnswer` tardía
- **THEN** se retorna `409 fuera_de_tiempo` y `GET /ranking` permanece idéntico al `contest_ended`

#### Scenario: Resultado incluye ganador oficial tras confirmar

- **WHEN** evento `finalizado` sin confirmar muestra ganador sugerido, y luego se confirma A
- **THEN** `GET /resultado` pasa de `ganador_sugerido` a `ganador_confirmado` con `confirmado_at` y `favoritos` snapshot
