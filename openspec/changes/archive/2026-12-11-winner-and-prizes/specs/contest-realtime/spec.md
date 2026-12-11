# Spec Delta — contest-realtime

## ADDED Requirements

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

## MODIFIED Requirements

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
