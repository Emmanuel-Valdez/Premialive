# Spec Delta — participant-management

## ADDED Requirements

### Requirement: Bloqueo de registro y favoritos tras countdown y auth SignalR por código

El sistema DEBE (MUST) SHALL bloquear `POST /api/eventos/{id}/participantes/registro` y `PUT /api/participantes/me` (para cambios de favoritos/bases) tras `countdown_started` con `409 contest_started`, y DEBE autenticar conexiones SignalR con `ParticipantCode` (query `access_token` o header `X-Participant-Code` durante negotiate) validando pertenencia al evento.

#### Scenario: Registro bloqueado tras countdown

- **WHEN** tras `POST /concurso/iniciar` (countdown activo) se intenta `POST /api/eventos/10/participantes/registro` con email nuevo válido
- **THEN** se retorna `409` con `contest_started`

#### Scenario: Registro antes de countdown permitido

- **WHEN** evento en `en_preparacion` sin countdown se intenta registro
- **THEN** se retorna `201` normalmente

#### Scenario: Hub auth por código válido

- **WHEN** participante negocia `/hub/contest?access_token=<codigo_de_evento_10>` y hace `JoinEvent(10)`
- **THEN** se autentica y se une al grupo

#### Scenario: Hub auth con código de otro evento falla

- **WHEN** participante con código de evento 11 negocia y hace `JoinEvent(10)`
- **THEN** `JoinEvent` lanza `HubException` y no se une

#### Scenario: Organizador también puede usar Hub con JWT

- **WHEN** organizador con JWT hace negotiate con `Authorization: Bearer` y `JoinEvent(10)` de su evento
- **THEN** se une como operador
