# question-bank Specification

## Purpose

Habilitar el banco de preguntas por organizador (CRUD, categorización, dificultad, importación CSV), la selección aleatoria equilibrada de 15-20 preguntas por evento con gestión manual, y la congelación server-authoritative del conjunto al confirmar el evento, aislado por `organizador_id` según `context/contest.md` y `context/domain-model.md`.

## Requirements

### Requirement: CRUD del banco de preguntas por organizador

El sistema DEBE permitir a un organizador autenticado con JWT gestionar su banco de preguntas via `/api/preguntas` (POST, GET, GET/{id}, PUT/{id}, DELETE/{id}) aislado por `organizador_id` del token y paginado, con validaciones de `enunciado`, `opciones` (2..5), `correcta_idx` y enums de dificultad/estado.

#### Scenario: Creación exitosa
- **WHEN** se envía `POST /api/preguntas` con JWT organizador y body `{ enunciado, opciones=["A","B","C"], correcta_idx=1, categoria="historia", dificultad="medio", estado="publicada" }`
- **THEN** se crea la pregunta con `organizador_id` del token, se retorna `201` con `id`, `organizador_id`, `enunciado`, `opciones`, `correcta_idx`, `categoria`, `dificultad`, `estado` y `created_at`

#### Scenario: Validación opciones fuera de rango
- **WHEN** se envía `POST /api/preguntas` con `opciones` de 1 elemento o `correcta_idx` >= opciones.length
- **THEN** se retorna `400 Bad Request` con error `opciones_invalidas` o `correcta_idx_fuera_de_rango` y no se crea

#### Scenario: Dificultad inválida
- **WHEN** se envía `POST /api/preguntas` con `dificultad="extrema"`
- **THEN** se retorna `400` con error de validación

#### Scenario: Listado paginado del banco propio
- **WHEN** se envía `GET /api/preguntas?page=1&pageSize=20` con JWT organizador A
- **THEN** se retorna `200` con lista paginada de solo preguntas de A

#### Scenario: Obtener, actualizar y eliminar propia
- **WHEN** se envía `GET /api/preguntas/{id}`, `PUT /api/preguntas/{id}` con enunciado actualizado, o `DELETE /api/preguntas/{id}` sobre pregunta propia
- **THEN** se retorna `200` (GET/PUT) o `204` (DELETE) y los cambios se persisten

#### Scenario: Cross-tenant
- **WHEN** organizador B intenta `GET/PUT/DELETE /api/preguntas/{id}` de una pregunta de A
- **THEN** se retorna `404 Not Found` (no `403`)

#### Scenario: Sin JWT
- **WHEN** se envía cualquier request a `/api/preguntas` sin token
- **THEN** se retorna `401 Unauthorized`

#### Scenario: PlatformAdmin transversal
- **WHEN** un `PlatformAdmin` lista o lee cualquier pregunta
- **THEN** se retorna la pregunta sin filtro de tenant (usa `IgnoreQueryFilters`)

### Requirement: Filtros y búsqueda del banco

El sistema DEBE permitir filtrar y buscar en `GET /api/preguntas` por `buscar` (enunciado/categoría), `categoria`, `dificultad` y `estado`, combinables y case-insensitive.

#### Scenario: Filtro por categoría
- **WHEN** se envía `GET /api/preguntas?categoria=historia`
- **THEN** se retornan solo preguntas de ese organizador con `categoria=historia`

#### Scenario: Filtro por dificultad
- **WHEN** se envía `GET /api/preguntas?dificultad=dificil`
- **THEN** se retornan solo preguntas con `dificultad=dificil`

#### Scenario: Búsqueda por texto
- **WHEN** se envía `GET /api/preguntas?buscar=capital`
- **THEN** se retornan preguntas cuyo `enunciado` o `categoria` contengan "capital"

#### Scenario: Filtro combinado
- **WHEN** se envía `GET /api/preguntas?categoria=ciencia&dificultad=facil&estado=publicada`
- **THEN** se retornan solo las que cumplen todos los filtros

### Requirement: Importación masiva via CSV

El sistema DEBE permitir importar preguntas masivamente via `POST /api/preguntas/import` con `multipart/form-data` (`file` CSV), validando por fila y retornando resumen con errores sin abortar todo el lote.

#### Scenario: Importación válida
- **WHEN** se envía `POST /api/preguntas/import` con CSV de 2 filas válidas (`enunciado,opciones,correcta_idx,categoria,dificultad`) con `opciones` pipe-separated `A|B|C`
- **THEN** se crean 2 preguntas del organizador y se retorna `200 { total:2, creadas:2, errores:[] }`

#### Scenario: Fila inválida reportada
- **WHEN** se envía CSV con 1 fila válida y 1 fila con `correcta_idx=5` fuera de rango
- **THEN** se crea 1 pregunta y se retorna `200 { total:2, creadas:1, errores:[{fila:2,motivo:"correcta_idx_fuera_de_rango"}] }`

#### Scenario: MIME o tamaño inválido
- **WHEN** se envía archivo no CSV o >2MB o >1000 filas
- **THEN** se retorna `400` con error `formato_invalido` o `archivo_muy_grande`

### Requirement: Selección aleatoria de preguntas para evento

El sistema DEBE permitir seleccionar aleatoriamente 15-20 preguntas del banco del organizador para un evento via `POST /api/eventos/{eventoId}/preguntas/seleccion` con equilibrio por categoría/dificultad, sin repetir, creando `EventoPregunta` con snapshot y orden.

#### Scenario: Selección exitosa 15 preguntas
- **WHEN** un organizador con 20 preguntas en banco envía `POST /api/eventos/{eventoId}/preguntas/seleccion` con `{ cantidad:15 }` donde el evento es suyo y está en `borrador`/`programado`
- **THEN** se crean 15 registros `EventoPregunta` con `orden` 0..14, snapshot del enunciado/opciones/correcta_idx al momento de seleccionar, y se retorna `201` con lista ordenada

#### Scenario: Cantidad fuera de rango
- **WHEN** se envía `cantidad=10` o `cantidad=25`
- **THEN** se retorna `400` con `cantidad_fuera_de_rango`

#### Scenario: Insuficientes disponibles
- **WHEN** el banco tiene 10 preguntas y se pide `cantidad=15`
- **THEN** se retorna `409` con `seleccion_insuficiente`

#### Scenario: Idempotencia de selección
- **WHEN** se envía `POST /seleccion` por segunda vez sobre el mismo evento no congelado
- **THEN** se reemplaza el conjunto previo (se borran las 15 anteriores y se crean 15 nuevas con nuevo orden aleatorio)

#### Scenario: Cross-tenant en selección
- **WHEN** organizador B intenta seleccionar para evento de A
- **THEN** se retorna `404`

### Requirement: Gestión manual del conjunto por evento

El sistema DEBE permitir listar, quitar y reordenar preguntas seleccionadas para un evento mientras no esté congelado.

#### Scenario: Listar seleccionadas con orden y snapshot
- **WHEN** se envía `GET /api/eventos/{eventoId}/preguntas` sobre evento propio con 15 seleccionadas
- **THEN** se retorna `200` con lista ordenada por `orden`, cada item con `id`, `enunciado` (snapshot), `opciones` (snapshot), `categoria`, `dificultad`, `orden`

#### Scenario: Quitar una pregunta del evento
- **WHEN** se envía `DELETE /api/eventos/{eventoId}/preguntas/{preguntaId}` sobre evento no congelado
- **THEN** se elimina ese `EventoPregunta`, se retorna `204` y la pregunta sigue existiendo en el banco

#### Scenario: Reordenar
- **WHEN** se envía `PUT /api/eventos/{eventoId}/preguntas/orden` con `{ preguntaIds: [3,1,2,...] }` que coincide con las seleccionadas
- **THEN** se actualizan los `orden` y se retorna `200` con lista reordenada

#### Scenario: Reorden con lista incompleta
- **WHEN** se envía `PUT /orden` con array que no coincide exactamente con las seleccionadas
- **THEN** se retorna `400` con `orden_invalido`

### Requirement: Congelación server-authoritative al confirmar evento

El sistema DEBE congelar el conjunto de `EventoPregunta` al pasar el evento a `en_preparacion` o `en_vivo` (campo `Evento.PreguntasCongeladas=true` o derivado de estado), bloqueando toda modificación posterior hasta que vuelva a `borrador`/`programado`, y DEBE exponer el flag en el evento.

#### Scenario: Congelación automática
- **WHEN** se envía `PATCH /api/eventos/{id}/estado` con `{"estado":"en_preparacion"}` sobre evento con 15 seleccionadas
- **THEN** el evento queda con `preguntas_congeladas=true` y `GET /api/eventos/{id}` lo expone

#### Scenario: Bloqueo de selección cuando está congelado
- **WHEN** se intenta `POST /seleccion`, `DELETE /{preguntaId}` o `PUT /orden` sobre evento con `preguntas_congeladas=true`
- **THEN** se retorna `409 Conflict` con `preguntas_congeladas` y no se modifica nada

#### Scenario: Descongelación al volver a borrador
- **WHEN** se envía `PATCH /api/eventos/{id}/estado` con `{"estado":"borrador"}` desde `programado` (o se resetea el flag)
- **THEN** `preguntas_congeladas` vuelve a `false` y se permite volver a seleccionar/reordenar

#### Scenario: Snapshot inmutable
- **WHEN** el organizador edita una pregunta en `PUT /api/preguntas/{id}` después de haberla seleccionado y congelado para un evento
- **THEN** el `GET /api/eventos/{eventoId}/preguntas` sigue mostrando el `enunciado`/`opciones` del snapshot original (no el editado)

### Requirement: Aislamiento multi-tenant y validación de estado

El sistema DEBE garantizar que cada organizador solo vea y modifique su banco y las selecciones de sus eventos, y DEBE validar que la selección/gestión solo sea posible en estados permitidos.

#### Scenario: Banco aislado
- **WHEN** organizador A tiene 5 preguntas y B tiene 3, y A lista su banco
- **THEN** A ve 5, B ve 3, nunca cruzados

#### Scenario: Selección en evento no permitido
- **WHEN** se intenta `POST /seleccion` sobre evento en `en_vivo`, `finalizado`, `archivado` o `cancelado`
- **THEN** se retorna `409` con `evento_no_disponible`

#### Scenario: Listar preguntas de evento ajeno
- **WHEN** organizador B envía `GET /api/eventos/{eventoAId}/preguntas`
- **THEN** se retorna `404`

### Requirement: Barajado de opciones por participante manteniendo correspondencia correcta

El sistema DEBE (MUST) SHALL barajar el orden de `opciones` por participante de forma determinística (seed = `participante_id + pregunta_id`) al emitir `question_started` y al exponer preguntas del evento durante `en_vivo`, guardando el mapeo `índice_barajado → índice_real` server-side para validar respuestas, sin mutar el snapshot congelado de `EventoPregunta`.

#### Scenario: Mismo participante siempre ve mismo orden para misma pregunta

- **WHEN** participante 5 recibe Q1 dos veces (reconexión) con opciones reales `[A,B,C]` (`correcta_idx=1`)
- **THEN** ambas veces recibe idéntico `opciones_barajadas` (ej `[C,A,B]`) y el mapeo `2 → 1` se mantiene

#### Scenario: Participantes distintos ven órdenes distintos

- **WHEN** participantes 5 y 6 reciben Q1
- **THEN** `opciones_barajadas` de 5 ≠ `opciones_barajadas` de 6 (probabilísticamente) pero ambos mapean su correcta a `B`

#### Scenario: Respuesta se valida contra índice real

- **WHEN** participante 5 envía `opcion_idx_barajado=2` que mapea a `correcta_idx=1`
- **THEN** se marca `Correcta=true`

#### Scenario: Snapshot no mutado

- **WHEN** se lista `GET /api/eventos/{id}/preguntas` fuera de concurso (borrador/programado)
- **THEN** se retorna `opciones` en orden original del snapshot, sin barajar
