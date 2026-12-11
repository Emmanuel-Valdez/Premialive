# Spec Delta — admin-panel

## Purpose

Panel administrativo SvelteKit para organizadores y PlatformAdmin que expone toda la capacidad del backend — gestión de eventos, preguntas, catálogo y operación del concurso en vivo vía SignalR — con aislamiento multi-tenant y experiencia mobile-first.

## ADDED Requirements

### Requirement: Autenticación y guard del panel
El sistema SHALL exigir autenticación JWT para toda ruta bajo `/(admin)` y redirigir a `/login` cuando no haya token válido. El token SHALL guardarse en `localStorage` tras `POST /api/auth/login` y enviarse como `Authorization: Bearer` en cada `apiFetch`; un 401 SHALL limpiar el token y redirigir a login.

#### Scenario: Login exitoso de organizador
- **WHEN** un usuario envía `POST /api/auth/login` con email/password válidos
- **THEN** el sistema guarda el JWT, decodifica `role` y `organizador_id` y navega a `/admin/eventos`

#### Scenario: Acceso sin token
- **WHEN** un usuario sin token navega a `/admin/eventos`
- **THEN** el sistema redirige a `/login?redirect=/admin/eventos` y no renderiza contenido protegido

#### Scenario: Token expirado durante sesión
- **WHEN** una request `apiFetch` recibe 401 por token expirado (1h, `ClockSkew 0`)
- **THEN** el sistema borra `localStorage`, muestra toast "Sesión expirada" y redirige a `/login`

#### Scenario: PlatformAdmin ve sección Organizadores
- **WHEN** un usuario con `role=PlatformAdmin` abre el sidebar
- **THEN** se muestra el item "Organizadores" y al entrar consume `GET /api/organizadores`; un `Organizador` no ve ese item y recibe 403 si lo invoca directo

### Requirement: Gestión de organizadores (solo PlatformAdmin)
El sistema SHALL permitir a `PlatformAdmin` listar (paginado + `?buscar`), crear (nombre, slug, email, password, contacto), editar y desactivar/reactivar (`PATCH /api/organizadores/{id}/activo`) organizadores. Un organizador inactivo no puede loguearse.

#### Scenario: Listado paginado con búsqueda
- **WHEN** `PlatformAdmin` envía `GET /api/organizadores?buscar=ukiyo&page=1&pageSize=10`
- **THEN** la UI renderiza tabla paginada con nombre/slug/email/activo y paginador 10 por página

#### Scenario: Creación exitosa vía registro
- **WHEN** `PlatformAdmin` completa el formulario y envía `POST /api/auth/registro` con slug único
- **THEN** la UI muestra 201, añade el organizador a la lista y ofrece copiar credenciales

#### Scenario: Slug duplicado
- **WHEN** se intenta crear un organizador con slug existente
- **THEN** el backend retorna 409 y la UI muestra error inline "Slug ya existe"

#### Scenario: Rol Organizador bloqueado
- **WHEN** un `Organizador` intenta `GET /api/organizadores`
- **THEN** recibe 403 y la UI no renderiza la ruta (guard `role !== PlatformAdmin` → 403 page)

### Requirement: Gestión de eventos CRUD y estados
El sistema SHALL permitir al organizador propietario crear, listar con filtros (`estado`, `buscar`), obtener por ID, editar (solo `borrador`/`programado`), cambiar estado (`PATCH /api/eventos/{id}/estado` con transiciones `borrador→programado→en_preparacion→en_vivo→finalizado→archivado` y `cancelado` desde `programado`/`en_preparacion`/`en_vivo`), duplicar y eliminar (solo `borrador`/`cancelado`). El `organizador_id` se resuelve del JWT; requests cross-tenant SHALL retornar 404.

#### Scenario: Creación de evento con config completa
- **WHEN** organizador envía `POST /api/eventos` con `nombre, slug, fecha_hora, duracion, cantidad_preguntas 15-20, tiempo_por_pregunta 35, tiempo_transicion 4, catalogo_habilitado, premio, consuelo_habilitado/premio/min_respuestas, bases_y_condiciones, consentimiento_comercial, config_visual {color_primario, logo_url}`
- **THEN** el evento se crea en `borrador` (201) y aparece en `/admin/eventos`

#### Scenario: Edición bloqueada en vivo
- **WHEN** se envía `PUT /api/eventos/{id}` con evento en `en_vivo`
- **THEN** el backend retorna 409 `evento_no_disponible` y la UI deshabilita el form con mensaje

#### Scenario: Duplicar evento
- **WHEN** organizador pulsa "Duplicar" sobre evento `finalizado` y confirma slug nuevo
- **THEN** la UI hace `GET /api/eventos/{id}` → `POST /api/eventos` con mismos `config_visual`, `premio`, `preguntas_congeladas` (copiadas), sin participantes/respuestas, y navega al nuevo borrador

#### Scenario: Filtro cross-tenant
- **WHEN** organizador A intenta `GET /api/eventos/{id_de_B}`
- **THEN** recibe 404 y la UI muestra "Evento no encontrado"

### Requirement: Banco de preguntas en el panel
El sistema SHALL exponer CRUD de preguntas del organizador con filtros `categoria/dificultad/estado/buscar`, validación `opciones 2..N` y `correcta_idx` en rango, y subida de imagen opcional vía `POST /api/media/upload`. El listado SHALL paginar y mostrar `estado` con badge color.

#### Scenario: Crear pregunta con imagen
- **WHEN** editor completa enunciado + 4 opciones + `correcta_idx=1` + `categoria=general` + `dificultad=medio` y adjunta imagen ≤10 MB
- **THEN** la UI sube a `POST /media/upload` (devuelve `url_publica`/`variantes`), luego `POST /api/preguntas` con `imagen_object_key`, y la fila aparece con thumb

#### Scenario: Filtro combinado
- **WHEN** se aplica `?categoria=historia&dificultad=dificil&estado=publicada&buscar=colon`
- **THEN** se retornan solo preguntas propias que cumplen todos los filtros

#### Scenario: Importación CSV (fallback loop)
- **WHEN** usuario selecciona CSV con 50 preguntas válidas y pulsa "Importar"
- **THEN** la UI parsea client-side y hace `POST /api/preguntas` en serie (o `POST /preguntas/import` si existe), muestra progreso 50/50 y lista errores por fila si alguna falla

#### Scenario: Opción correcta fuera de rango
- **WHEN** se envía `correcta_idx=5` con solo 3 opciones
- **THEN** el backend retorna 400 y la UI marca el campo en rojo

### Requirement: Preparación del evento (selección y congelación)
El sistema SHALL implementar el flujo `admin.md` § Preparación: seleccionar banco → selección aleatoria `POST /api/eventos/{id}/preguntas/seleccion-aleatoria {cantidad:15-20}` → revisión tabla con enunciado/categoría/dificultad → reemplazar (`DELETE …/preguntas/{pid}` + `POST …/preguntas/{nueva}`) → confirmar (`POST /api/eventos/{id}/preguntas/confirmar` o `PATCH estado=en_preparacion`) que congela el snapshot `EventoPregunta` como inmutable.

#### Scenario: Selección aleatoria 15
- **WHEN** organizador pulsa "Selección aleatoria 15" en evento `borrador`
- **THEN** el sistema elige 15 preguntas aleatorias equilibradas del banco y las muestra en tabla revisable

#### Scenario: Reemplazo manual
- **WHEN** organizador pulsa "Reemplazar" en pregunta 3 y elige otra del banco
- **THEN** la pregunta 3 se sustituye y el contador sigue en 15 sin duplicados

#### Scenario: Confirmación congela
- **WHEN** organizador pulsa "Confirmar conjunto" con 15 seleccionadas
- **THEN** el backend marca `preguntas_congeladas=true`, `PATCH estado=en_preparacion` si faltan <30 min, y la UI bloquea edición con badge "Congelado"

#### Scenario: Intento de editar tras congelar
- **WHEN** se intenta `POST /eventos/{id}/preguntas/seleccion-aleatoria` tras confirmar
- **THEN** retorna 409 y la UI muestra "Preguntas ya congeladas"

### Requirement: Galería y catálogo de elementos
El sistema SHALL permitir CRUD de `Elemento` con validaciones, importación `POST /api/elementos/import` (`text/csv` ≤2 MB/1000 filas) y upload `POST /api/media/upload` + `POST /api/elementos/{id}/imagenes`. El catálogo público SHALL resolver a variante `thumb/webp` y el toggle `CatalogoHabilitado` solo en `borrador`/`programado`.

#### Scenario: Crear elemento con imagen MinIO
- **WHEN** se envía `POST /media/upload` con `file` y luego `POST /api/elementos/{id}/imagenes { media_ids: [...] }`
- **THEN** el elemento guarda `imagenes` resueltas y el catálogo público muestra `variantes.thumb`

#### Scenario: Import CSV válido
- **WHEN** se sube CSV `nombre,descripcion,precio,moneda,enlace_externo,categoria,posicion,estado,imagenes` con 100 filas válidas a `POST /api/elementos/import`
- **THEN** retorna 201 con `creados:100` y la tabla lista 100 elementos ordenados por `posicion`

#### Scenario: Toggle catalogo_habilitado bloqueado en vivo
- **WHEN** evento está en `en_vivo` y se intenta `PATCH /api/eventos/{id}` con `catalogo_habilitado=true`
- **THEN** retorna 409 `evento_no_disponible` y la UI deshabilita el switch

#### Scenario: Reorden drag-drop
- **WHEN** usuario arrastra elemento de posición 5 a 1
- **THEN** la UI llama `PUT /api/elementos/{id}/orden { posicion:1 }` y re-renderiza lista ordenada

### Requirement: Consulta de participantes y exportación
El sistema SHALL listar participantes por evento (`GET /api/eventos/{id}/participantes`) con `buscar` por nombre/email, filtro `consentimiento_comercial` y paginación, y exportar `GET …/participantes/export?format=csv` con `Content-Disposition: attachment`. Debe mostrar `codigo_acceso` truncado y respetar aislamiento (404 cross-tenant).

#### Scenario: Búsqueda por email
- **WHEN** se envía `GET /api/eventos/{id}/participantes?buscar=maria@test.com`
- **THEN** retorna solo participantes propios cuyo email contiene el término

#### Scenario: Exportar CSV
- **WHEN** organizador pulsa "Exportar" en la vista de participantes
- **THEN** descarga CSV con `nombre,email,telefono,consentimiento_comercial,created_at` y toast "Exportado"

#### Scenario: Filtro consentimiento comercial
- **WHEN** se filtra `?consentimiento_comercial=true`
- **THEN** solo se muestran quienes aceptaron consentimiento comercial

### Requirement: Estadísticas y métricas de catálogo y ranking
El sistema SHALL mostrar resumen por evento (inscriptos, activos, `completaron_favoritos`, promedio correctas) y métricas de catálogo `GET /api/eventos/{id}/metricas/catalogo` y `…/export?format=csv` con `votos_1ra*3+votos_2da*2+votos_3ra*1 = popularidad`, `tasa_completitud`, ranking de elementos, y `GET /api/eventos/{id}/ranking` con desempate `puntaje→bonus→perfectas`.

#### Scenario: Métricas ponderadas
- **WHEN** 10 participantes eligen elemento X como 1ra (10*3=30) + 5 como 2da (10) + 2 como 3ra (2)
- **THEN** `metricas/catalogo` retorna `popularidad=42` para X y lo ordena primero

#### Scenario: Export métricas CSV
- **WHEN** organizador pulsa "Exportar métricas" y elige `format=csv`
- **THEN** descarga CSV con columnas `elemento_id,nombre,votos_1ra,votos_2da,votos_3ra,popularidad,tasa_completitud,impresiones,clics`

#### Scenario: Ranking con desempate
- **WHEN** dos participantes empatan `puntaje=850` pero uno tiene `bonus=120` vs `100`
- **THEN** `GET /ranking` ordena primero al de mayor bonus y la UI muestra TOP 10 con `posicion` y `empate_compartido` si persiste

### Requirement: Panel de operación en vivo (SignalR)
El sistema SHALL ofrecer en `/admin/eventos/{id}/operacion` un cliente SignalR en `/hub/contest` con `accessTokenFactory` JWT que hace `JoinEvent` y escucha `countdown_started`, `question_started`, `question_ended`, `ranking_updated` y `contest_*`. SHALL exponer controles `POST /concurso/*` con checks 404/401/409 y mostrar `EN_VIVO`, `conectados/respondieron`, barra `tiempo_restante/total`, `7/15` y TOP 5 con reconexión `Rejoin` backoff.

#### Scenario: Iniciar concurso desde en_preparacion
- **WHEN** operador pulsa "Iniciar" con evento en `en_preparacion` y `preguntas_congeladas=true`
- **THEN** `POST /concurso/iniciar` retorna 200, todos los clientes reciben `countdown_started` 60s y la UI inicia animación; `POST /participantes/registro` queda bloqueado 409 `contest_started`

#### Scenario: Timer server-authoritative durante pregunta
- **WHEN** `question_started` con `tiempo_total=35, inicia_en=T, expira_en=T+35` llega al panel
- **THEN** la UI muestra barra `████████░░ 18s/35s` calculada desde `server_time` (no relógio local) y cuenta descendente sin poder modificar puntaje

#### Scenario: Pausar y reanudar
- **WHEN** operador pulsa "Pausar" en Q3 y luego "Reanudar"
- **THEN** `POST /pausar` congela `expira_en` (broadcastea `contest_paused`), timer se detiene; `POST /reanudar` reanuda (broadcastea `contest_resumed`) y timer continúa

#### Scenario: Siguiente fuerza avance
- **WHEN** operador pulsa "Siguiente" durante Q3 abierta
- **THEN** `POST /siguiente` cierra Q3 con `question_ended` anticipado e inicia Q4 sin esperar `expira_en`

#### Scenario: Cancelar durante countdown
- **WHEN** operador pulsa "Cancelar concurso" y confirma
- **THEN** `POST /cancelar` pasa `Estado` a `cancelado`, broadcastea `contest_cancelled` y bloquea nuevos `question_started`

#### Scenario: Reconexión sin pérdida
- **WHEN** el panel pierde conexión en Q7 y reconecta enviando `Rejoin(eventoId, 6)`
- **THEN** el servidor responde `contest_state {estado:en_vivo, pregunta_actual:7, tiempo_restante:12, ya_respondiste:false, ranking}` y la UI retoma sin recargar

#### Scenario: Correcta nunca expuesta en broadcast
- **WHEN** `question_started` llega con `opciones_barajadas ["A","B","C"]`
- **THEN** el payload no contiene `correcta_idx`; la validación queda server-side

### Requirement: Visualización post-concurso (preview ganador)
El sistema SHALL al estado `finalizado` mostrar `GET /api/eventos/{id}/resultado` con ganador (mayor puntaje con desempate, empate compartido), su puntaje/bonus/perfectas y sus 3 favoritos snapshot (`ElementoSnapshot {nombre, descripcion, imagen_principal, precio, moneda, categoria}` immutable, `SET NULL` si elemento borrado), y `GET /ranking` completo paginado con export. La confirmación formal y sorteo quedan para `winner-and-prizes`.

#### Scenario: Mostrar ganador con favoritos snapshot
- **WHEN** evento pasa a `finalizado` y organizador abre `/admin/eventos/{id}/resultado`
- **THEN** ve "Ganador: Juan P. — 1250 pts (bonus 180, 8 perfectas)" y sus 3 tarjetas con `imagen_principal` thumb, nombre y precio, aunque el elemento original haya sido eliminado después (snapshot inmutable)

#### Scenario: Export ranking final
- **WHEN** organizador pulsa "Exportar ranking" tras `finalizado`
- **THEN** descarga CSV con `posicion, participante, puntaje_total, bonus_total, perfectas, tiempo_promedio`

#### Scenario: Empate compartido
- **WHEN** dos participantes terminan con idéntico `puntaje, bonus, perfectas`
- **THEN** `GET /resultado` retorna ambos con misma `posicion=1` y la UI muestra "Empate — 2 ganadores"

### Requirement: Aislamiento multi-tenant y seguridad
Todas las rutas SHALL resolver `organizador_id` desde el JWT y filtrar por él (`HasQueryFilter`); accesos a eventos/participantes/preguntas/elementos de otro organizador SHALL retornar 404 (no 403) para no revelar existencia. `PlatformAdmin` SHALL acceder transversal con `IgnoreQueryFilters`. Rate-limit `media_upload` 20/min por IP y `contest_answer` 30/min por `ip:participanteId` no afectan al panel.

#### Scenario: Aislamiento listado
- **WHEN** organizador A lista `GET /api/eventos` y `GET /api/preguntas`
- **THEN** solo ve entidades con `organizador_id=A`, nunca las de B

#### Scenario: 404 cross-tenant en operación
- **WHEN** organizador B intenta `POST /api/eventos/{id_de_A}/concurso/iniciar`
- **THEN** recibe 404 y la UI muestra "Evento no encontrado"

### Requirement: Navegación, estados vacíos y feedback (MVP)
El sistema SHALL ofrecer layout responsive (sidebar colapsable mobile, topbar), estados vacíos ("No hay eventos aún — Crear evento"), skeletons de carga, toasts de éxito/error, y confirmaciones para acciones destructivas (eliminar/desactivar/cancelar concurso). Debe usar `es-AR` y formato snake_case en API (aliases `media_ids`, `url_publica`).

#### Scenario: Estado vacío eventos
- **WHEN** organizador sin eventos abre `/admin/eventos`
- **THEN** ve ilustración + CTA "Crear tu primer evento" que navega al form

#### Scenario: Acción destructiva con confirmación
- **WHEN** usuario pulsa "Eliminar elemento" y confirma en modal "¿Eliminar? Esta acción no se puede deshacer"
- **THEN** se ejecuta `DELETE /api/elementos/{id}` y toast "Elemento eliminado"

