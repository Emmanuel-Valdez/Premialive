# Spec Delta — event-management

## ADDED Requirements

### Requirement: Control de concurso en vivo por operador y estado expuesto

El sistema DEBE (MUST) SHALL permitir al organizador propietario (JWT, 404 cross-tenant) controlar el concurso vía `POST /api/eventos/{id}/concurso/iniciar|pausar|reanudar|siguiente|cancelar`, validar transiciones contra `Evento.Estado` y exponer `GET /api/eventos/{id}/concurso/estado` y campos `concurso_estado/countdown_restante/pregunta_actual` en `GET /api/eventos/{id}`.

#### Scenario: Iniciar desde en_preparacion

- **WHEN** organizador owner envía `POST /api/eventos/10/concurso/iniciar` con evento en `en_preparacion`, `PreguntasCongeladas=true` y ≥1 participante
- **THEN** se inicia countdown 60s, `GET /concurso/estado` retorna `{ estado:"en_preparacion", countdown_restante:60, pregunta_actual:null }` y `GET /eventos/10` expone `concurso_estado:"countdown"`

#### Scenario: Iniciar sin permisos o estado inválido

- **WHEN** se envía `POST /iniciar` con evento en `borrador` o sin preguntas congeladas, o con JWT de otro organizador
- **THEN** se retorna `409 evento_no_disponible` o `404` respectivamente y no se inicia

#### Scenario: Pausar y reanudar

- **WHEN** durante `en_vivo` Q3 el operador envía `POST /pausar` y luego `POST /reanudar`
- **THEN** `pausar` congela `expira_en` y broadcastea `contest_paused`, `reanudar` reanuda y broadcastea `contest_resumed`

#### Scenario: Siguiente fuerza avance

- **WHEN** operador envía `POST /siguiente` durante Q3 abierta
- **THEN** se cierra Q3 anticipadamente con `question_ended` y se inicia Q4 sin esperar `expira_en`

#### Scenario: Cancelar durante countdown o en_vivo

- **WHEN** operador envía `POST /cancelar` durante `countdown` o `en_vivo`
- **THEN** `Estado` pasa a `cancelado`, se broadcastea `contest_cancelled` y se bloquean nuevos `question_started`

#### Scenario: Estado sin JWT

- **WHEN** se envía cualquier `POST /concurso/*` sin token
- **THEN** se retorna `401`

#### Scenario: PlatformAdmin transversal

- **WHEN** un `PlatformAdmin` invoca `GET /concurso/estado` sobre cualquier evento
- **THEN** se retorna el estado sin filtro de tenant (usa `IgnoreQueryFilters`)
