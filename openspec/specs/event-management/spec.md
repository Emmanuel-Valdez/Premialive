# event-management Specification

## Purpose

Provee la API para gestion de eventos (CRUD), permitiendo a los organizadores crear, configurar, y administrar sus concursos. Cada evento pertenece a un organizador y tiene su propia configuracion, identidad visual, y reglas.

## Requirements

### Requirement: Autenticacion obligatoria en endpoints de eventos

El sistema DEBE exigir un token JWT valido en todos los endpoints de `api/eventos`. El organizador propietario se DEBE resolver desde el claim `organizador_id`, nunca desde el cuerpo o query string de la request.

#### Scenario: Request valida
- **WHEN** un organizador autenticado envia una request a `api/eventos`
- **THEN** el sistema usa el `organizador_id` del token para todas las operaciones

#### Scenario: Sin token
- **WHEN** se envia cualquier request a `api/eventos` sin token
- **THEN** se retorna 401 Unauthorized

#### Scenario: Rol PlatformAdmin
- **WHEN** un usuario `PlatformAdmin` sin `organizador_id` intenta acceder a `api/eventos`
- **THEN** no se retorna ningun evento de ningun organizador

#### Scenario: Intento de acceso cruzado
- **WHEN** un organizador intenta obtener, modificar o eliminar un evento de otro organizador
- **THEN** se retorna 404 Not Found

### Requirement: Crear evento

El sistema DEBE permitir a un organizador autenticado crear un nuevo evento con nombre, slug, fecha/hora, duracion, configuracion visual, y reglas basicas. El organizador propietario se toma del token; el `organizador_id` del cuerpo, si se envia, DEBE coincidir con el del token.

#### Scenario: Creacion exitosa
- **WHEN** un organizador autenticado envia POST `/api/eventos` con datos validos (nombre, slug, fecha_hora) y un `organizador_id` igual al de su token
- **THEN** se crea el evento en estado "borrador", se retorna 201 con el ID generado

#### Scenario: Slug duplicado dentro del mismo organizador
- **WHEN** se intenta crear un evento con un slug que ya existe para ese organizador
- **THEN** se retorna 409 Conflict

#### Scenario: Slug permitido en diferentes organizadores
- **WHEN** dos organizadores diferentes crean eventos con el mismo slug
- **THEN** ambos se crean exitosamente (el slug es unico por organizador, no global)

#### Scenario: Organizador inexistente
- **WHEN** se envia un `organizador_id` que no corresponde a ningun organizador registrado
- **THEN** se retorna 400 Bad Request

#### Scenario: Organizador distinto al del token
- **WHEN** se envia un `organizador_id` que no coincide con el claim del token
- **THEN** se retorna 400 Bad Request y no se crea el evento

#### Scenario: Datos invalidos
- **WHEN** se envian datos invalidos (nombre vacio, fecha en el pasado, duracion <= 0)
- **THEN** se retorna 400 Bad Request con detalles de validacion

### Requirement: Listar eventos

El sistema DEBE permitir a un organizador autenticado listar exclusivamente sus propios eventos, con filtros por estado y busqueda por nombre. El filtro por organizador DEBE salir del token; un `organizador_id` distinto en la query no DEBE revelar datos de otro organizador.

#### Scenario: Listado de todos los eventos
- **WHEN** un organizador autenticado envia GET `/api/eventos`
- **THEN** se retorna la lista paginada de todos sus eventos

#### Scenario: Filtrar por organizador
- **WHEN** un organizador envia GET `/api/eventos?organizador_id=<su_id>`
- **THEN** se retornan solo eventos de ese organizador

#### Scenario: Filtro por otro organizador
- **WHEN** un organizador envia GET `/api/eventos?organizador_id=<otro_id>`
- **THEN** se retorna una lista vacia, sin datos del otro organizador

#### Scenario: Filtrar por estado
- **WHEN** se envia GET `/api/eventos?estado=borrador`
- **THEN** se retornan solo eventos propios en estado "borrador"

#### Scenario: Busqueda por nombre
- **WHEN** se envia GET `/api/eventos?buscar=navidad`
- **THEN** se retornan eventos propios cuyo nombre contenga "navidad"

#### Scenario: Paginacion
- **WHEN** se envia GET `/api/eventos?page=2&pageSize=10`
- **THEN** se retornan 10 eventos propios de la pagina 2

### Requirement: Obtener evento por ID

El sistema DEBE permitir obtener los detalles completos de un evento especifico.

#### Scenario: Evento existente
- **WHEN** se envia GET `/api/eventos/{id}` con un ID valido
- **THEN** se retornan los detalles completos del evento incluyendo configuracion, reglas, y premios

#### Scenario: Evento inexistente
- **WHEN** se envia GET `/api/eventos/{id}` con un ID que no existe
- **THEN** se retorna 404 Not Found

### Requirement: Actualizar evento

El sistema DEBE permitir actualizar la configuracion de un evento en estados "borrador" o "programado".

#### Scenario: Actualizacion exitosa en borrador
- **WHEN** se envia PUT `/api/eventos/{id}` con datos validos y el evento esta en estado "borrador"
- **THEN** se actualiza el evento y se retorna 200

#### Scenario: Actualizacion exitosa en programado
- **WHEN** se envia PUT `/api/eventos/{id}` con datos validos y el evento esta en estado "programado"
- **THEN** se actualiza el evento y se retorna 200

#### Scenario: Actualizacion de evento en vivo
- **WHEN** se intenta actualizar un evento en estado "en_vivo"
- **THEN** se retorna 409 Conflict con mensaje "No se puede modificar un evento en vivo"

#### Scenario: Actualizacion de evento finalizado
- **WHEN** se intenta actualizar un evento en estado "finalizado" o "archivado"
- **THEN** se retorna 409 Conflict

#### Scenario: Evento inexistente
- **WHEN** se intenta actualizar un evento que no existe
- **THEN** se retorna 404 Not Found

### Requirement: Cambiar estado del evento

El sistema SHALL (DEBE) permitir transiciones de estado según las reglas definidas en `context/admin.md`.

#### Scenario: Transicion de borrador a programado
- **WHEN** se envia PATCH `/api/eventos/{id}/estado` con `{"estado": "programado"}` y el evento tiene configuracion minima
- **THEN** el evento cambia a estado "programado"

#### Scenario: Transicion de programado a borrador
- **WHEN** se envia PATCH `/api/eventos/{id}/estado` con `{"estado": "borrador"}` y el evento esta en "programado"
- **THEN** el evento vuelve a estado "borrador"

#### Scenario: Transicion invalida
- **WHEN** se intenta cambiar de "borrador" a "en_vivo" directamente
- **THEN** se retorna 400 Bad Request con mensaje de transicion invalida

#### Scenario: Transicion a en_preparacion
- **WHEN** se envia PATCH `/api/eventos/{id}/estado` con `{"estado": "en_preparacion"}` y faltan menos de 30 minutos para el inicio
- **THEN** el evento cambia a estado "en_preparacion"

#### Scenario: Cancelar evento
- **WHEN** se envia PATCH `/api/eventos/{id}/estado` con `{"estado": "cancelado"}` y el evento esta en "programado" o "en_preparacion"
- **THEN** el evento cambia a estado "cancelado"

#### Scenario: Transición a archivado requiere premios confirmados
- **WHEN** se envía PATCH `/api/eventos/{id}/estado` con `{"estado": "archivado"}` y el evento está `finalizado` sin `ganador_confirmado`
- **THEN** se retorna `409 premios_no_confirmados`; si `consuelo_habilitado` sin sorteo ni descarte, `409 consuelo_pendiente`

### Requirement: Eliminar evento

El sistema DEBE permitir eliminar eventos solo en estado "borrador" o "cancelado".

#### Scenario: Eliminacion exitosa en borrador
- **WHEN** se envia DELETE `/api/eventos/{id}` y el evento esta en estado "borrador"
- **THEN** se elimina el evento y se retorna 204 No Content

#### Scenario: Eliminacion exitosa en cancelado
- **WHEN** se envia DELETE `/api/eventos/{id}` y el evento esta en estado "cancelado"
- **THEN** se elimina el evento y se retorna 204 No Content

#### Scenario: Eliminacion de evento en otros estados
- **WHEN** se intenta eliminar un evento en estado "programado", "en_vivo", "finalizado", o "archivado"
- **THEN** se retorna 409 Conflict con mensaje indicando el estado actual

#### Scenario: Evento inexistente
- **WHEN** se intenta eliminar un evento que no existe
- **THEN** se retorna 404 Not Found

### Requirement: Configuracion del evento

El sistema DEBE permitir configurar todos los aspectos del evento segun `context/admin.md`.

#### Scenario: Configuracion de duracion y preguntas
- **WHEN** se actualiza un evento con `duracion: 600` y `cantidad_preguntas: 15`
- **THEN** los valores se guardan correctamente (duracion en segundos, preguntas entre 15-20)

#### Scenario: Configuracion de premio
- **WHEN** se actualiza un evento con `premio: "Gift card de $10.000"`
- **THEN** el premio se guarda correctamente

#### Scenario: Configuracion de premio de consuelo
- **WHEN** se actualiza un evento con `consuelo_habilitado: true`, `consuelo_premio: "Descuento 20%"`, y `consuelo_min_respuestas: 15`
- **THEN** la configuracion de consuelo se guarda correctamente

#### Scenario: Configuracion visual
- **WHEN** se actualiza un evento con `config_visual: {color_primario: "#FF5733", logo_url: "..."}`
- **THEN** la configuracion visual se guarda correctamente

### Requirement: Isolacion por organizador

El sistema DEBE garantizar que cada organizador solo pueda gestionar sus propios eventos.

#### Scenario: Organizador ve solo sus eventos
- **WHEN** un organizador autenticado lista sus eventos
- **THEN** solo ve eventos de su organizador_id

#### Scenario: Organizador no puede acceder a eventos de otros
- **WHEN** un organizador intenta obtener o modificar un evento de otro organizador
- **THEN** se retorna 404 Not Found (no 403, para no revelar existencia)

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

### Requirement: Estado de premios expuesto en el evento

El sistema SHALL exponer en `GET /api/eventos/{id}` y `GET /api/eventos/{id}/concurso/estado` los flags `ganador_participante_id, ganador_confirmado (bool), ganador_confirmado_at, ganador_confirmado_por, consuelo_habilitado, consuelo_sorteado (bool), consuelo_ganador_id, consuelo_sorteado_at, premios_count` calculados desde `Evento` y `PremioEntrega`, aislados por tenant.

#### Scenario: Evento finalizado sin confirmar

- **WHEN** evento 10 está `finalizado` sin `ganador_confirmado`
- **THEN** `GET /eventos/10` retorna `estado:"finalizado", ganador_confirmado:false, ganador_participante_id:<ganador_calculado>` con ganador sugerido pero no oficial

#### Scenario: Tras confirmar expone oficial

- **WHEN** se confirma ganador A y se sortea consuelo B
- **THEN** `GET /concurso/estado` retorna `ganador_confirmado:true, ganador_participante_id:A, consuelo_sorteado:true, consuelo_ganador_id:B`

#### Scenario: Cross-tenant 404

- **WHEN** organizador B consulta `GET /eventos/10` de A
- **THEN** retorna `404` y no expone flags de premios

### Requirement: Reglas de archivado post-concurso

El sistema SHALL permitir `PATCH /api/eventos/{id}/estado { estado:"archivado" }` solo si `Estado==finalizado` y `ganador_confirmado==true`; si `consuelo_habilitado==true` además exige `consuelo_sorteado==true` o `consuelo_descartado==true`. Tras `archivado` bloquea `POST /premios/*` y `PATCH /premios/*`.

#### Scenario: Archivado exitoso tras premios completos

- **WHEN** evento `finalizado` con ganador confirmado y consuelo sorteado (o descartado) y owner envía `PATCH /estado archivado`
- **THEN** pasa a `archivado` con `200`

#### Scenario: Archivado sin confirmar bloqueado

- **WHEN** se intenta archivar `finalizado` sin `ganador_confirmado`
- **THEN** retorna `409 premios_no_confirmados` y no archiva

#### Scenario: Consuelo habilitado exige sorteo o descarte

- **WHEN** evento `finalizado` con `consuelo_habilitado=true`, ganador confirmado, sin sorteo ni descarte y se intenta archivar
- **THEN** retorna `409 consuelo_pendiente`

#### Scenario: Archivado bloquea gestión premios

- **WHEN** evento ya `archivado` y se intenta `POST /premios/consuelo/sortear` o `PATCH /premios/{id}/estado`
- **THEN** retorna `409 evento_archivado`

#### Scenario: PlatformAdmin puede archivar transversal

- **WHEN** `PlatformAdmin` invoca `PATCH /estado archivado` sobre cualquier evento que cumple condiciones
- **THEN** archiva usando `IgnoreQueryFilters`
