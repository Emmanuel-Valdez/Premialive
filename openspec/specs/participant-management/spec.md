## Purpose

Habilitar el registro público de participantes por evento sin cuenta permanente, con generación de `CodigoAcceso` único, autenticación via código opaco, actualización de datos propios y consulta/listado aislado por organizador, cumpliendo consentimientos separados y anti-duplicación según `context/participants.md`.

## Requirements

### Requirement: Registro de participante por evento

El sistema DEBE permitir a cualquier persona registrarse a un evento específico vía `POST /api/eventos/{eventoId}/participantes/registro` con nombre, email, teléfono opcional, aceptación de bases y consentimiento comercial opcional, y DEBE generar un `CodigoAcceso` único para ese participante en ese evento.

#### Scenario: Registro exitoso
- **WHEN** se envía `POST /api/eventos/{eventoId}/participantes/registro` con `nombre`, `email` válido, `bases_aceptadas=true`, `bases_version` y evento en estado `borrador`/`programado`/`en_preparacion`
- **THEN** se crea el participante con `organizador_id` heredado del evento, se genera `CodigoAcceso` único de 32+ caracteres (GUID/base64url, no secuencial), se retorna `201` con `id`, `evento_id`, `codigo_acceso` y `created_at`

#### Scenario: Bases no aceptadas
- **WHEN** se envía registro con `bases_aceptadas=false` o sin el campo
- **THEN** se retorna `400 Bad Request` con error `bases_aceptadas_requeridas` y no se crea participante

#### Scenario: Email inválido
- **WHEN** se envía registro con `email` sin formato válido
- **THEN** se retorna `400` con error de validación de email

#### Scenario: Evento no existe
- **WHEN** se envía registro a `{eventoId}` inexistente
- **THEN** se retorna `404 Not Found`

#### Scenario: Evento no admite registro
- **WHEN** el evento está en `en_vivo`, `finalizado`, `archivado` o `cancelado`
- **THEN** se retorna `409 Conflict` con `evento_no_disponible_para_registro` y no se crea participante

#### Scenario: CodigoAcceso único
- **WHEN** se inspecciona la base tras dos registros en eventos distintos
- **THEN** cada participante tiene `codigo_acceso` distinto y existe índice único sobre la columna

### Requirement: Anti-duplicación por evento y email

El sistema DEBE impedir inscripciones duplicadas para el mismo par `evento_id + email` (índice único) y DEBE responder de forma idempotente sin crear duplicados.

#### Scenario: Primer registro
- **WHEN** se registra `ana@test.com` en evento 1 por primera vez
- **THEN** se crea el participante y se retorna `201`

#### Scenario: Duplicado en mismo evento
- **WHEN** se intenta registrar nuevamente `ana@test.com` en el mismo evento 1
- **THEN** se retorna `409 Conflict` con `email_duplicado` y no se crea duplicado (el body puede incluir `{ participante_id, evento_id }` sin exponer `CodigoAcceso` ajeno)

#### Scenario: Mismo email en evento distinto
- **WHEN** `ana@test.com` se registra en evento 2 (distinto `evento_id`)
- **THEN** se crea un nuevo participante con distinto `CodigoAcceso` y se retorna `201`

### Requirement: Autenticación de participante via CodigoAcceso

El sistema DEBE autenticar participantes mediante el código opaco sin JWT ni Identity, aceptando `X-Participant-Code` (header) o `?codigo=` (query) en `GET /api/participantes/me` y `PUT /api/participantes/me`, y DEBE permitir solo acceso a sus propios datos.

#### Scenario: Consulta con código válido
- **WHEN** se envía `GET /api/participantes/me` con `X-Participant-Code: <codigo_valido>`
- **THEN** se retorna `200` con `id`, `evento_id`, `nombre`, `email`, `telefono`, `bases_aceptadas`, `consentimiento_comercial`, `codigo_acceso` y `created_at` del participante propietario del código

#### Scenario: Consulta sin código
- **WHEN** se envía `GET /api/participantes/me` sin header ni query `codigo`
- **THEN** se retorna `401 Unauthorized` con `codigo_requerido`

#### Scenario: Código inválido
- **WHEN** se envía `GET /api/participantes/me` con un código inexistente o malformado
- **THEN** se retorna `401 Unauthorized`

#### Scenario: Código via query param
- **WHEN** se envía `GET /api/participantes/me?codigo=<codigo_valido>`
- **THEN** se retorna `200` con los datos del participante (equivalente al header)

#### Scenario: Aislamiento por código
- **WHEN** un participante autenticado con su código intenta acceder a datos de otro participante (no hay endpoint para ello, pero si se intenta via `me` con código ajeno)
- **THEN** solo ve sus propios datos, nunca los de otro

### Requirement: Actualización de datos propios

El sistema DEBE permitir a un participante autenticado por código actualizar `nombre`, `telefono` y `consentimiento_comercial` (y su versión) vía `PUT /api/participantes/me`, y DEBE registrar auditoría de consentimiento.

#### Scenario: Actualización exitosa
- **WHEN** se envía `PUT /api/participantes/me` con `X-Participant-Code` válido y `nombre`, `telefono`, `consentimiento_comercial=true`, `consentimiento_version`
- **THEN** se actualiza el participante, se registra `consentimiento_fecha=now`, `ip_origen` y `user_agent`, y se retorna `200` con datos actualizados

#### Scenario: Sin código
- **WHEN** se envía `PUT /api/participantes/me` sin código
- **THEN** se retorna `401`

#### Scenario: Email no modificable
- **WHEN** se intenta cambiar `email` vía `PUT /me`
- **THEN** se ignora o se retorna `400` `email_no_modificable` (el email es clave de anti-duplicación)

#### Scenario: Actualización en evento en vivo
- **WHEN** el evento ya está en `en_vivo`
- **THEN** se permite actualizar `nombre/telefono` pero no se permite cambiar `bases_aceptadas` (ya cerrada); el sistema puede retornar `409` si se intenta modificar campos bloqueados

### Requirement: Consulta y listado por organizador

El sistema DEBE permitir a un organizador autenticado con JWT listar y buscar participantes de sus propios eventos vía `GET /api/eventos/{eventoId}/participantes`, aislado por `organizador_id` del token y paginado, y DEBE negar acceso cross-tenant.

#### Scenario: Listado por organizador propietario
- **WHEN** un `Organizador` con JWT válido envía `GET /api/eventos/{eventoId}/participantes` donde `eventoId` pertenece a su `organizador_id`
- **THEN** se retorna `200` con lista paginada (`page`, `pageSize` default 20) de participantes de ese evento, sin exponer `codigo_acceso` en el listado

#### Scenario: Búsqueda por email/nombre
- **WHEN** se envía `GET /api/eventos/{eventoId}/participantes?buscar=ana`
- **THEN** se retornan participantes cuyo `nombre` o `email` contengan "ana" (case-insensitive)

#### Scenario: Filtro por consentimiento comercial
- **WHEN** se envía `GET /api/eventos/{eventoId}/participantes?consentimiento_comercial=true`
- **THEN** se retornan solo participantes con `consentimiento_comercial=true`

#### Scenario: Cross-tenant
- **WHEN** un organizador intenta listar participantes de un evento de otro organizador
- **THEN** se retorna `404 Not Found` (no `403`, para no revelar existencia)

#### Scenario: PlatformAdmin
- **WHEN** un `PlatformAdmin` lista participantes de cualquier evento
- **THEN** se retorna la lista completa del evento sin filtro de tenant

#### Scenario: Sin JWT
- **WHEN** se envía `GET /api/eventos/{eventoId}/participantes` sin token
- **THEN** se retorna `401 Unauthorized`

### Requirement: Consentimientos separados y auditoría

El sistema DEBE tratar `bases_aceptadas` (obligatorio) y `consentimiento_comercial` (opcional) como consentimientos independientes, registrar versión, fecha, IP y user-agent, y DEBE permitir exportar estos campos.

#### Scenario: Registro con ambos consentimientos
- **WHEN** se registra con `bases_aceptadas=true`, `bases_version="v2"`, `consentimiento_comercial=true`, `consentimiento_version="v1"`
- **THEN** se persisten todos los campos con `consentimiento_fecha=now`, `ip_origen` y `user_agent` del request

#### Scenario: Solo bases
- **WHEN** se registra con `bases_aceptadas=true` y `consentimiento_comercial=false` o ausente
- **THEN** se crea el participante con comercial en `false` y sin requerir versión comercial

#### Scenario: Campos en listado
- **WHEN** un organizador lista participantes
- **THEN** cada item incluye `bases_aceptadas`, `consentimiento_comercial` y sus versiones/fechas para exportación

### Requirement: Rate limiting para registro de participantes

El sistema DEBE limitar el registro de participantes por IP a 20 por minuto por defecto (configurable via `RATE_LIMIT_PARTICIPANT_REGISTRO`) y DEBE retornar `429` con `Retry-After` al exceder.

#### Scenario: Dentro del límite
- **WHEN** una IP realiza 20 o menos `POST /registro` en un minuto
- **THEN** todas se procesan normalmente

#### Scenario: Por encima del límite
- **WHEN** una IP supera 20 registros en un minuto
- **THEN** se retorna `429 Too Many Requests` con header `Retry-After`

#### Scenario: Configurable
- **WHEN** se ajusta `RATE_LIMIT_PARTICIPANT_REGISTRO` por configuración
- **THEN** el sistema aplica el nuevo valor sin cambiar código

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
