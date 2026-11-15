# event-management Specification

## Purpose

Provee la API para gestion de eventos (CRUD), permitiendo a los organizadores crear, configurar, y administrar sus concursos. Cada evento pertenece a un organizador y tiene su propia configuracion, identidad visual, y reglas.

## Requirements

### Requirement: Crear evento

El sistema DEBE permitir a un organizador crear un nuevo evento con nombre, slug, fecha/hora, duracion, configuracion visual, y reglas basicas.

#### Scenario: Creacion exitosa
- **WHEN** un organizador autenticado envia POST `/api/eventos` con datos validos (nombre, slug, organizador_id, fecha_hora)
- **THEN** se crea el evento en estado "borrador", se retorna 201 con el ID generado

#### Scenario: Slug duplicado dentro del mismo organizador
- **WHEN** se intenta crear un evento con un slug que ya existe para ese organizador
- **THEN** se retorna 409 Conflict

#### Scenario: Slug permitido en diferentes organizadores
- **WHEN** dos organizadores diferentes crean eventos con el mismo slug
- **THEN** ambos se crean exitosamente (el slug es unico por organizador, no global)

#### Scenario: Organizador inexistente
- **WHEN** se envia un organizador_id que no existe
- **THEN** se retorna 400 Bad Request

#### Scenario: Datos invalidos
- **WHEN** se envian datos invalidos (nombre vacio, fecha en el pasado, duracion <= 0)
- **THEN** se retorna 400 Bad Request con detalles de validacion

### Requirement: Listar eventos

El sistema DEBE permitir listar eventos con filtros por organizador, estado, y busqueda por nombre.

#### Scenario: Listado de todos los eventos
- **WHEN** se envia GET `/api/eventos`
- **THEN** se retorna lista paginada de todos los eventos

#### Scenario: Filtrar por organizador
- **WHEN** se envia GET `/api/eventos?organizador_id=123`
- **THEN** se retornan solo eventos de ese organizador

#### Scenario: Filtrar por estado
- **WHEN** se envia GET `/api/eventos?estado=borrador`
- **THEN** se retornan solo eventos en estado "borrador"

#### Scenario: Busqueda por nombre
- **WHEN** se envia GET `/api/eventos?buscar=navidad`
- **THEN** se retornan eventos cuyo nombre contenga "navidad"

#### Scenario: Paginacion
- **WHEN** se envia GET `/api/eventos?page=2&pageSize=10`
- **THEN** se retornan 10 eventos de la pagina 2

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

El sistema DEBE permitir transiciones de estado segun las reglas definidas en `context/admin.md`.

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
