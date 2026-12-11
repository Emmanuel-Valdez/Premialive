# Tasks — admin-panel-ui

## 1. Shell, auth y layout base

- [x] 1.1 Instalar `@microsoft/signalr` en `frontend/` (`npm i @microsoft/signalr`) y verificar `package.json` lo lista y `npm run check` pasa sin errores TS
- [x] 1.2 Ampliar `src/lib/api.ts` para inyectar `Authorization: Bearer` desde `localStorage`, mapear 401→`logout()`+`goto("/login")`, 409/400 a `throw` con `details`, y verificar con test unit `api.test.ts` (fetch mock: 401 limpia token, 409 propaga `evento_no_disponible`)
- [x] 1.3 Crear `src/lib/stores/auth.svelte.ts` (`$state` token/role/organizadorId, `login(email,password)` → `POST /api/auth/login`, `logout()`, `isPlatformAdmin` derived) y `src/routes/(auth)/login/+page.svelte` con form, validación y redirect `?redirect=`; verificar login con credenciales seed `SEED_ORGANIZADOR_*` navega a `/admin/eventos` y sin token `/admin/eventos` redirige a `/login`
- [x] 1.4 Crear `src/routes/(admin)/+layout.svelte` con guard `$effect`, `Sidebar` (links filtrados por `role`: Organizadores solo `PlatformAdmin`) + `Topbar` + `Toast` store + `Modal` confirm, responsive collapse mobile; verificar navegando como organizador no se ve "Organizadores" y como `PlatformAdmin` sí, y layout colapsa <768px

## 2. Gestión de organizadores (PlatformAdmin)

- [x] 2.1 Implementar `src/routes/(admin)/organizadores/+page.svelte` listado paginado `GET /api/organizadores?buscar=&page=&pageSize=10` con búsqueda debounced, paginador y badge `activo`; verificar `PlatformAdmin` ve 2 organizadores seed y `?buscar=demo` filtra, `Organizador` recibe 403 y es redirigido
- [x] 2.2 Implementar crear organizador (modal form nombre/slug/email/password/contacto → `POST /api/auth/registro`, maneja 409 slug duplicado inline) y editar (`PUT /api/organizadores/{id}`) + desactivar/reactivar (`PATCH /{id}/activo {activo:false}` con confirm), y verificar crear con slug único aparece en lista y desactivar bloquea login posterior (intento `POST /auth/login` retorna 401)

## 3. Gestión de eventos (CRUD, estados, duplicar)

- [x] 3.1 Implementar `src/routes/(admin)/eventos/+page.svelte` lista con filtros `estado`/`buscar`, paginación URL-synced (`?estado=borrador&buscar=navidad&page=1`), y `EventoForm.svelte` (nombre, slug, fecha_hora, duracion, cantidad_preguntas 15-20, tiempo_por_pregunta/transicion, catalogo_habilitado switch, premio, consuelo_habilitado/premio/min_respuestas, bases_y_condiciones, consentimiento_comercial, config_visual color/logo/banner) con validación client-side y mapeo 400→`errors`; verificar crear evento en `borrador` (201) aparece y editar en `borrador` actualiza, editar en `en_vivo` muestra 409 y deshabilita form
- [x] 3.2 Implementar cambio de estado (`PATCH /api/eventos/{id}/estado` con select `borrador/programado/en_preparacion/cancelado/archivado` y validación transiciones `admin.md`), duplicar (`GET /eventos/{id}` → `POST /eventos` con slug nuevo, sin participantes/respuestas) y eliminar (`DELETE` solo `borrador`/`cancelado` con modal confirm); verificar transición `borrador→programado` funciona, `borrador→en_vivo` retorna 400, duplicar crea copia en `borrador` y cross-tenant `GET /eventos/{id_de_B}` retorna 404 genérico

## 4. Banco de preguntas y preparación del evento

- [x] 4.1 Implementar `src/routes/(admin)/preguntas/+page.svelte` CRUD con filtros `categoria/dificultad/estado/buscar`, `PreguntaForm.svelte` (enunciado, opciones dinámicas 2-N, `correcta_idx` select, categoria/dificultad/estado, explicacion, imagen upload via `POST /media/upload` → `imagen_object_key`), paginación y badge estado; verificar crear con 4 opciones e imagen thumb, filtro combinado `?categoria=general&dificultad=medio` retorna subset, `correcta_idx=5` con 3 opciones muestra error 400
- [x] 4.2 Implementar import CSV preguntas (parse client-side, validación filas, `POST /api/preguntas` en serie o `POST /preguntas/import` si disponible) con progreso y tabla errores por fila; verificar CSV 5 filas válidas crea 5 preguntas y fila inválida reporta error sin abortar resto
- [x] 4.3 Implementar `src/routes/admin/eventos/[id]/preparacion/+page.svelte` flujo: `POST /eventos/{id}/preguntas/seleccion-aleatoria {cantidad:15}` → tabla revisión (enunciado/categoria/dificultad/imagen) con "Reemplazar" (`DELETE …/preguntas/{pid}` + `POST …/preguntas/{nuevaId}`) y "Confirmar conjunto" (`POST /eventos/{id}/preguntas/confirmar` → congela snapshot `EventoPregunta`, badge "Congelado", bloquea nueva selección); verificar seleccionar 15, reemplazar 1 mantiene 15 sin duplicados, confirmar bloquea y `GET /eventos/{id}` muestra `preguntas_congeladas=true`, segundo intento retorna 409

## 5. Galería / catálogo de elementos

- [x] 5.1 Implementar `src/routes/(admin)/elementos/+page.svelte` CRUD `Elemento` (nombre, descripcion, precio+moneda acoplados, enlace_externo, categoria, posicion, estado, imagenes ≤5), `ElementoForm.svelte` con upload `POST /media/upload` + `POST /elementos/{id}/imagenes {media_ids}` (preview `thumb/webp`), validación url https y `precio/moneda` juntos; verificar crear con imagen MinIO muestra thumb y precio mal acoplado retorna 400
- [x] 5.2 Implementar import `POST /api/elementos/import` (`text/csv` ≤2 MB/1000 filas, columnas `nombre,descripcion,precio,moneda,enlace_externo,categoria,posicion,estado,imagenes` pipe-separated) con file input y feedback `creados: N` + reorden drag-drop vía `PUT /elementos/{id}/orden {posicion}` y toggle `catalogo_habilitado` del evento (switch solo `borrador`/`programado`); verificar import 100 filas OK, toggle en `en_vivo` muestra 409 y drag de pos 5→1 actualiza orden

## 6. Consulta de participantes y métricas

- [x] 6.1 Implementar `src/routes/admin/eventos/[id]/participantes/+page.svelte` tabla `GET /eventos/{id}/participantes?buscar=&consentimiento_comercial=&page=` con `codigo_acceso` truncado, búsqueda nombre/email, filtro consentimiento, paginación y `Exportar CSV` (`GET …/participantes/export?format=csv` → download con `Content-Disposition`); verificar `?buscar=maria@test.com` filtra, `consentimiento_comercial=true` subset, export descarga CSV con headers `nombre,email,telefono,consentimiento_comercial` y 404 cross-tenant
- [x] 6.2 Implementar `src/routes/admin/eventos/[id]/metricas/+page.svelte` tarjetas resumen (inscriptos, activos, completaron_favoritos, promedio correctas) + tablas `GET /eventos/{id}/metricas/catalogo` (`votos_1ra/2da/3ra`, `popularidad=3/2/1`, `tasa_completitud`, `impresiones/clics`) ordenadas por `popularidad` y `GET /ranking` paginado con desempate `puntaje→bonus→perfectas`, más `Exportar métricas CSV` (`…/metricas/catalogo/export?format=csv`); verificar elemento con 10/5/2 votos muestra `popularidad=42` primero y ranking con empate `puntaje+bonus` ordena por bonus

## 7. Panel de operación en vivo (SignalR)

- [x] 7.1 Crear `src/lib/contestHub.ts` wrapper `HubConnectionBuilder().withUrl(`${PUBLIC_API_URL}/hub/contest`, { accessTokenFactory: () => token }).withAutomaticReconnect([0,1000,2000,4000,10000])` con métodos `connect(eventoId)`, `onCountdown`, `onQuestionStarted`, `onQuestionEnded`, `onRankingUpdated`, `onContestEnded`, `rejoin(lastIdx)` y `src/lib/stores/contest.svelte.ts` (`$state` estado/countdownRestante/preguntaActual{t, indice, enunciado, opcionesBarajadas, imagen, tiempoTotal, inicia, expira}/conectados/respondieron/top5/pausado + `tiempoRestante` derivado con `setInterval 250ms`); verificar conexión con JWT organizador recibe `countdown_started` y sin token falla con 401
- [x] 7.2 Implementar `src/routes/admin/eventos/[id]/operacion/+page.svelte` vista `admin.md` (header `Estado: EN_VIVO`, `Participantes conectados: 1247/1500`, tarjeta `Pregunta 7/15` con enunciado e imagen, barra `████████░░ tiempo 18s/35s` desde `serverTime`, `Respondieron 1102/1247`, `TOP 5` ranking y `Controles`); verificar `question_started {tiempo_total:35, inicia, expira}` renderiza barra y `ranking_updated` actualiza TOP 5 sin exponer `correcta_idx` en payload
- [x] 7.3 Implementar controles operador `POST /api/eventos/{id}/concurso/{iniciar,pausar,reanudar,siguiente,cancelar}` con confirmaciones, estados `pausado` (timer congelado, broadcastea `contest_paused`), `siguiente` (cierra Q actual anticipado), `cancelar` (→`cancelado` + `contest_cancelled`), y reconexión `Rejoin(eventoId, lastIdx)` con backoff que re-sincroniza `contest_state {estado, pregunta_actual, tiempo_restante, ranking, ya_respondiste}`; verificar `iniciar` desde `en_preparacion` dispara countdown 60s y bloquea `POST /participantes/registro` 409, `pausar/reanudar` congela/reanuda timer, `siguiente` fuerza Q+1, desconexión en Q7 + rejoin muestra `tiempo_restante≈12s` y permite seguir

## 8. Post-concurso preview, estados vacíos y verificación final

- [x] 8.1 Implementar `src/routes/admin/eventos/[id]/resultado/+page.svelte` que al `finalizado` muestra `GET /api/eventos/{id}/resultado` (ganador nombre/puntaje/bonus/perfectas + 3 tarjetas `Favorito.ElementoSnapshot` con `imagen_principal` thumb, nombre, precio, categoria inmutable `SET NULL` friendly) y `GET /ranking` completo con `posicion` y `empate_compartido`, más `Exportar ranking CSV`; verificar ganador con 1250 pts y 3 favoritos renderiza aunque `Elemento` original fue borrado, y empate `puntaje/bonus/perfectas` muestra dos `posicion=1`
- [x] 8.2 Pulir estados vacíos/skeletons/toasts y navegación completa: skeletons en listas, empty "No hay eventos — Crear tu primer evento" CTA, toast éxito/error, modal confirm para eliminar/desactivar/cancelar, snake_case aliases y `es-AR`; verificar sin eventos muestra CTA navegable y acción destructiva pide confirmación
- [x] 8.3 Integración y docs: `docker compose up --build` (api, postgres, minio, frontend), `npm run check` (svelte-check 0 errors), `npm run lint` (prettier+eslint pass), Playwright `tests/admin-panel.spec.ts` (login→crear evento→añadir 15 preguntas→confirmar→operacion mock Hub→resultado) y `WebApplicationFactory` flujo admin; actualizar `context/roadmap.md` y `README.md` con estado `admin-panel-ui`; verificar `openspec validate --change admin-panel-ui --strict` pasa sin warnings

## Workflow follow-up

- Archivar el change tras review (`openspec archive admin-panel-ui`).
- Verificar `openspec/specs/admin-panel/spec.md` sincronizado en `openspec/specs/`.

