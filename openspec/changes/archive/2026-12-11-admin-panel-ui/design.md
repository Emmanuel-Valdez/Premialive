# Design — admin-panel-ui

## Context

Estado al 09/12/2026: backend completo (7 changes archivados, 196 tests, 3 migraciones). `contest-realtime` dejó `ContestHub` en `/hub/contest` con grupos `evento_{id}`, auth mixta JWT/ParticipantCode, timers server-side y endpoints `POST /concurso/*` + `GET /estado/ranking/resultado`. `frontend` solo tiene `+page.svelte` placeholder, `lib/api.ts` mínimo, `env.ts PUBLIC_API_URL` y Tailwind v4. Falta todo el panel: login, CRUD organizadores/eventos/preguntas/elementos, preparación con congelación, métricas y sobre todo operación en vivo. Restricciones: SvelteKit 3 + Svelte 5 runes, Node 22 en Docker (`adapter-node`), Nginx reverse proxy ya rutea `/`, `/api/*` y `/hub/*`, mobile-first 3G argentino, multi-tenant `HasQueryFilter` (404 cross-tenant, `PlatformAdmin` transversal). Ver propuesta — Why/What Changes — y `context/admin.md` para maquetación de `OPERACION EN VIVO` (timer 35s, `1102/1247`, TOP 5, controles).

## Goals / Non-Goals

**Goals:**
- Shell SvelteKit con auth JWT, guards y layout responsive por rol que consume APIs existentes sin nuevos requisitos de specs backend.
- CRUDs completos para organizadores (PlatformAdmin), eventos (estados + duplicar), preguntas (filtros/import/congelar), elementos (CSV/MinIO/orden) y consulta/exports de participantes y métricas.
- Panel operación en vivo con cliente SignalR `@microsoft/signalr` suscrito a `ContestHub`, timers server-authoritative, controles operador y post-concurso preview ganador + 3 favoritos snapshot.
- Aislamiento multi-tenant en UI (no revelar existencia cross-tenant) y experiencia mobile-first con skeletons/toasts.

**Non-Goals:**
- Confirmación formal del ganador / sorteo consuelo / máquina `pendiente→entregado` (next `winner-and-prizes`).
- RBAC granular editor/operador/solo-lectura, 2FA/OAuth, audit-logging, i18n o app nativa.
- Integraciones ecommerce/email, analíticas avanzadas, pagos o Redis backplane multi-instancia.

## Decisions

### 1. Estructura de rutas `(admin)` con layout guard y stores runes (no SvelteKit hooks server-side)

**Decisión:** `src/routes/(auth)/login/+page.svelte` + `src/routes/(admin)/+layout.svelte` (guard) + `src/routes/(admin)/{organizadores,eventos,preguntas,elementos,participantes,metricas}/+page.svelte` y `/admin/eventos/[id]/{editar,preparacion,operacion,resultado}/+page.svelte`. `+layout.svelte` verifica `localStorage.getItem("token")` en `$effect`, decodifica payload (sin librería, `atob`) para `role` y expiración, redirige a `/login?redirect=...` si falta/expirado, y renderiza `Sidebar` (links filtrados por `role`) + `Topbar` + `<slot>`. Auth en `src/lib/stores/auth.svelte.ts` con `auth = $state<{ token, role, organizadorId, email } | null>` y helpers `login(email,password)`, `logout()`, `isPlatformAdmin = $derived(...)`. `src/lib/api.ts` se amplía a `apiFetch(path, init)` que inyecta `Authorization: Bearer ${token}` y en 401 hace `logout()` + `goto("/login")`.

**Alternativas:** `hooks.server.ts` con cookies httpOnly + SSR — más seguro pero requiere manejo de SSR/CSR para `PUBLIC_API_URL` y no aporta para MVP (JWT 1h en localStorage es patrón ya usado en `add-auth` y aceptado para organizadores). `adapter-auto` con `svelte-kit sync` + `load` functions — innecesario porque el panel es SPA tras login; SSR solo para landing pública futura.

### 2. Cliente SignalR en `src/lib/contestHub.ts` con `HubConnectionBuilder` y reconexión backoff

**Decisión:** Singleton `createContestHub(eventoId, getToken)` que hace `new HubConnectionBuilder().withUrl(\`\${PUBLIC_API_URL}/hub/contest?access_token=\${token}\`, { accessTokenFactory: getToken }).withAutomaticReconnect([0,1000,2000,4000,10000]).build()`. Expone `connect()`, `onCountdown(cb)`, `onQuestionStarted(cb)`, `onQuestionEnded(cb)`, `onRankingUpdated(cb)`, `onContestEnded(cb)`, `rejoin(lastIdx)`. En `operacion/+page.svelte` un `ContestStore` (`$state` con `estado, countdownRestante, pregunta{indice,enunciado,opciones,imagen,tiempoTotal,inicia,expira}, conectados, respondieron, top5, pausado`) suscribe esos eventos y computa `tiempoRestante = max(0, expira - Date.now())` con `setInterval(250ms)` solo para barra visual (validación real sigue server-side). Controles llaman `apiFetch` REST (`POST /concurso/iniciar`) no Hub `Invoke`, para respetar owner check 404/409 del backend.

**Alternativas:** Usar `fetch` polling a `GET /concurso/estado` cada 1s — mayor latencia y no cumple `contest.md` (<500 ms) ni broadcast `question_started`. Usar `WebSocket` crudo — reinventa reconexión/backoff ya resuelto por SignalR. Usar `facade` `ContestService` en frontend con `EventSource` — unidireccional, no permite `Rejoin`.

### 3. Formularios con validación client-side + server mapping snake_case

**Decisión:** Cada form (`EventoForm.svelte`, `PreguntaForm.svelte`, `ElementoForm.svelte`) tiene `errors = $state<Record<string,string>>`, valida requerido/formato antes de enviar, y al recibir 400 mapea `details: { field: msg }` a `errors` (backend ya devuelve snake_case). Para eventos, campos anidados `config_visual` y `consuelo_*` se serializan tal cual (`color_primario`, `consuelo_habilitado`). Duplicar: `const src = await apiFetch(`/api/eventos/${id}`); await apiFetch("/api/eventos", {method:"POST", body: JSON.stringify({...src, slug: slugNuevo, nombre: src.nombre+" (copia)"})})` — sin endpoint nuevo. Import CSV: parsea en cliente con `split("\n")` validando 1000 filas/2 MB y envía línea a línea o a `POST /elementos/import` con `Content-Type: text/csv` según header detectado.

**Alternativas:** Librería `zod`/`superforms` — añade bundle para validaciones simples ya cubiertas por backend. Endpoint `POST /eventos/{id}/duplicar` backend — útil pero no requerido ahora; se deja como extensión sin romper UI.

### 4. Estado local con runes y paginación URL-synced

**Decisión:** Cada lista (`EventosList`, `PreguntasList`) usa `page = $state(Number($page.url.searchParams.get("page") ?? 1))` y `filters = $state({buscar, estado, categoria...})`, con `$effect` que hace `apiFetch(\`/api/eventos?${new URLSearchParams({page, buscar, estado})}\`)` y actualiza `total, items`. Cambiar filtro resetea `page=1` y pushea `goto(\`?${params}\`, {replaceState:true})` para bookmarking. Skeleton `{#if loading}` + empty `{#else if items.length===0}` + tabla. Métricas y ranking usan `derived` para `popularidad = votos_1ra*3 + votos_2da*2 + votos_3ra`.

**Alternativas:** Store global para cada entidad (Redux-like) — overkill para CRUD paginado; piezas locales son más simples y testeables. `SvelteKit load` con `+page.server.ts` — requiere SSR y token en cookies, no alineado con JWT localStorage.

### 5. Seguridad frontend: 404 cross-tenant y PlatformAdmin transversal

**Decisión:** En cada `catch` de `apiFetch` si `status===404` mostrar "No encontrado" genérico sin distinguir si existe en otro tenant; si `403` mostrar "Sin permisos". Sidebar no renderiza "Organizadores" si `role!==PlatformAdmin`, pero además `organizadores/+page.svelte` hace guard secundario `if(!isPlatformAdmin) goto("/admin/eventos")`. Rate-limits del backend (`media_upload` 20/min, `contest_answer` 30/min) no afectan al panel; solo se muestra `Retry-After` en toast si ocurre.

**Alternativas:** Mostrar 403 explícito cross-tenant — viola `organizer-management` que exige 404 para no revelar existencia.

### 6. Styling y deploy: Tailwind v4 + adapter-node + Nginx `/hub`

**Decisión:** Reusa `app.css` + Tailwind (ya instalado) con componentes propios (`Button`, `Card`, `Badge`, `Modal`, `Toast`) sin añadir UI kit pesado. `Dockerfile` frontend ya usa `adapter-node` y `PUBLIC_API_URL=http://api:5000` en compose; en dev `PUBLIC_API_URL=http://localhost:5000`. Nginx ya tiene `location /hub/ { proxy_pass http://api:5000; proxy_http_version 1.1; proxy_set_header Upgrade $http_upgrade; proxy_set_header Connection "upgrade"; }` documentado en `contest-realtime` migration plan — se valida con `docker compose up` y `curl -i /hub/contest/negotiate`.

**Alternativas:** `SkeletonUI` — tentador pero añade dependencia y no aporta para MVP; componentes custom son suficientes y más livianos para mobile.

## Risks / Trade-offs

- **SignalR reconexión detrás de Nginx corta Upgrade header → `101 Switching Protocols` falla** → Mitigación: validar plantilla `nginx/nginx.conf` con `map $http_upgrade` y test manual `wscat -c ws://localhost/hub/contest`.
- **Barra de progreso drift si reloj cliente desincronizado → timer muestra 2s de más/menos** → Mitigación: calcular `serverDelta = Date.now() - serverTimeHeader` al conectar (si backend envía `Date` header) y usar `serverNow = Date.now() - serverDelta`; sigue sendo visual, validación real server-side.
- **15 preguntas × `opciones_barajadas` distintas por participante → 2.000 `SendAsync` individuales pueden saturar UI si se suscribe a cada `ranking_updated` →** Mitigación: panel solo escucha `ranking_updated` agregado (no por respuesta), y throttlea renders con `requestAnimationFrame`.
- **CSV import 1000 filas síncrono bloquea UI** → Mitigación: chunk 50 filas con `await Promise.allSettled(chunk)` y barra progreso; abortable con `AbortController`.
- **JWT en localStorage expuesto a XSS** → Mitigación MVP: CSP `default-src 'self'` y `script-src` sin `unsafe-inline` vía SvelteKit `hooks` CSP header; futuro `httpOnly` cookie es no-objetivo declarado.
- **Duplicar sin endpoint backend puede fallar si validación slug cambia** → Mitigación: UI maneja 409 y sugiere slug incremental (`evento-copia-2`).

## Migration Plan

1. Instalar cliente SignalR: `npm i @microsoft/signalr` en `frontend/`; no cambia `api`.
2. Crear `src/lib/{auth.svelte.ts, contestHub.ts, csv.ts}` y `src/routes/(admin)/+layout.svelte` con guard; `apiFetch` ampliado.
3. Implementar rutas en orden: `login` → `eventos` (CRUD+estados) → `preguntas` (filtros+selección/congelar) → `elementos` (import/MinIO) → `participantes`/`metricas` → `operacion` (SignalR) → `resultado` preview.
4. Validar `docker compose up --build` (frontend :3000, api :5000, postgres, minio) y `npm run check` (`svelte-check`) sin errores TS; `npm run lint`.
5. Tests: `npm run test` si existe + Playwright `npx playwright test` contra `http://localhost:3000` con `WebApplicationFactory` mockeando JWT y Hub fake.
6. Rollback: revert `frontend/` (sin migración DB); `/hub/contest` queda mapeado aunque panel no se use (sin impacto). Nginx `/hub` se mantiene (idempotente).

## Open Questions

- ¿Se añadirá `POST /api/eventos/{id}/duplicar` backend para copiar galería y media sin round-trip cliente? Propuesta lo deja como helper opcional; no cambia specs si se mantiene duplicar client-side.
- ¿Formato exacto de export `participantes` incluye `codigo_acceso` completo o truncado por GDPR? `auth.md` y `Ley 25.326` sugieren truncado en UI pero completo en CSV export con permiso `PlatformAdmin`/organizador owner — se define en `admin-panel` spec como truncado en tabla, completo en export autenticado.

