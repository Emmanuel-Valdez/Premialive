# PremiaLive

Repositorio público: https://github.com/Emmanuel-Valdez/Premialive
Plataforma web multi-organizador para organizar concursos interactivos en vivo. Mobile-first, server-authoritative, agnostica a cualquier marca o rubro.

Toda la documentacion de producto y arquitectura esta en [`/context`](context/).

## Stack

- **Frontend:** SvelteKit (TypeScript)
- **Backend:** ASP.NET Core 10 API + SignalR
- **Database:** PostgreSQL 16
- **Storage:** MinIO
- **Deploy:** Docker Compose (4 contenedores) detras de Nginx

## Setup rapido

```bash
cp .env.example .env      # completar los valores vacios
docker compose up --build
```

La API aplica las migraciones de EF Core al iniciar (si la base esta vacia).

Servicios:

| Servicio  | URL                       |
|-----------|---------------------------|
| Frontend  | http://localhost:3000     |
| API       | http://localhost:5000     |
| API health| http://localhost:5000/health/live |
| MinIO API | http://localhost:9000     |
| MinIO consola | http://localhost:9001 |

## Variables de entorno (Auth)

Todas las variables se definen en `.env` (copiar desde `.env.example`) y son consumidas por `docker-compose.yml` → `api.environment`. La API valida al arrancar que `JWT_KEY` tenga **>=32 bytes** y que los passwords de seed esten definidos.

### JWT

| Variable | Default (compose) | Descripcion |
|----------|-------------------|-------------|
| `JWT_KEY` | *(sin default, obligatorio)* | Clave HS256 para firmar/validar JWT. Generar con `openssl rand -base64 48`. Debe tener >=32 bytes UTF-8; si falta o es corta la API lanza `InvalidOperationException` y no arranca (solo `Testing` inyecta clave propia). Ejemplo: `JWT_KEY=$(openssl rand -base64 48)` |
| `JWT_ISSUER` | `LiveContest` (`${JWT_ISSUER:-LiveContest}`) | `iss` del token. |
| `JWT_AUDIENCE` | `LiveContest` (`${JWT_AUDIENCE:-LiveContest}`) | `aud` del token. |

Tokens expiran en **1 hora** (`exp` + `ClockSkew = 0`). Claims incluidos: `sub`, `email`, `role`, `organizador_id`.

### Rate limiting

| Variable | Default | Descripcion |
|----------|---------|-------------|
| `RATE_LIMIT_LOGIN` | `10` (`${RATE_LIMIT_LOGIN:-10}`) | Requests/min por IP para `POST /api/auth/login`. Al exceder retorna `429 Too Many Requests` con header `Retry-After`. |
| `RATE_LIMIT_REGISTRO` | `5` (`${RATE_LIMIT_REGISTRO:-5}`) | Requests/min por IP para `POST /api/auth/registro`. |
| `RATE_LIMIT_PARTICIPANT_REGISTRO` | `20` (`${RATE_LIMIT_PARTICIPANT_REGISTRO:-20}`) | Requests/min por IP para `POST /api/eventos/{eventoId}/participantes/registro` (registro público de participantes). Al exceder retorna `429` con `Retry-After`. Coexiste con los limiters de `login`/`registro` organizador sin interferir. |

Configurables sin rebuild (leer en `Program.cs:LeerLimite`).

### Registro de participantes

El funnel `registro → código → sala de espera` habilita inscripciones públicas por evento sin cuenta permanente (Ley 25.326). Ver `context/participants.md`, `openspec/specs/participant-management/spec.md` y `openspec/changes/participant-registration/design.md`.

**Endpoints**

| Método | Ruta | Auth | Descripción |
|--------|------|------|-------------|
| `POST` | `/api/eventos/{eventoId}/participantes/registro` | `AllowAnonymous` + `RateLimit ParticipanteRegistro` (20/min por IP, `RATE_LIMIT_PARTICIPANT_REGISTRO`) | Crea participante, hereda `organizador_id` del evento, genera `CodigoAcceso` (32 chars base64url 192 bits, IR úu único). Retorna `201` con `id`, `evento_id`, `codigo_acceso`, `created_at`. `400` si `bases_aceptadas=false` o email inválido; `404` si evento no existe; `409 email_duplicado` si `evento_id+email` ya existe (no crea duplicado); `409 evento_no_disponible_para_registro` si estado es `en_vivo/finalizado/archivado/cancelado` (abierto solo en `borrador/programado/en_preparacion`, ver `context/contest.md`). Registra `bases_version`, `consentimiento_comercial/version`, `consentimiento_fecha=now`, `ip_origen`, `user_agent`. |
| `GET` | `/api/participantes/me` | `ParticipantCode` (`X-Participant-Code` header o `?codigo=` query) | Retorna datos propios (`id`, `evento_id`, `nombre`, `email`, `telefono`, `bases_aceptadas`, `bases_version`, `consentimiento_comercial`, `consentimiento_version`, `codigo_acceso`, `created_at`). `401 codigo_requerido` sin código, `401 codigo_invalido` si no existe. Resuelto por `ParticipantCodeAuthenticationHandler` (`IgnoreQueryFilters`, índice único). |
| `PUT` | `/api/participantes/me` | `ParticipantCode` | Actualiza `nombre`/`telefono`/`consentimiento_comercial` (`email` inmutable). Registra `consentimiento_fecha=now` e `ip_origen`. `401` sin código. |
| `GET` | `/api/eventos/{eventoId}/participantes` | `JWT Bearer` (`Organizador` propietario o `PlatformAdmin`) | Lista paginada (`page`/`pageSize` default 20, `buscar` por nombre/email case-ins, `?consentimiento_comercial=true/false`). No expone `codigo_acceso` en listado. Valida `evento.OrganizadorId == claim` o `PlatformAdmin` (usa `IgnoreQueryFilters` para transversal); cross-tenant → `404` (no `403` para no revelar existencia); sin JWT → `401`. |

**CodigoAcceso**

- Token opaco 32 chars base64url de 24 bytes (`RandomNumberGenerator.GetBytes(24)`, 192 bits) + fallback GUID, no secuencial, índice único `IX_Participantes_CodigoAcceso`. Generado en `ParticipanteService` con reintento ante colisión por índice único y verificación previa.
- Autenticación dual coexistente en `Program.cs`: `AddAuthentication(JwtBearer).AddJwtBearer().AddScheme<ParticipantCode>` — `JWT` para organizadores y código para participantes sin mezclar claims ni interferir con `CurrentOrganizadorAccessor` (`HasQueryFilter OrganizadorId == CurrentOrganizadorId`). `UseForwardedHeaders` antes de `UseRateLimiter` para IP real detrás de Nginx.

**Consentimientos y anti-duplicación**

- Dos consentimientos independientes: `bases_aceptadas` obligatorio (`[Required][Range(true)]` → `400` si `false`) + `bases_version`; `consentimiento_comercial` opcional + `consentimiento_version`, `consentimiento_fecha`, `ip_origen`, `user_agent` para auditoría 25.326. Persistidos en `Participantes` (migración `20261207052705_AddParticipantRegistration`: `BasesVersion`, `ConsentimientoVersion`, `ConsentimientoFecha`, `IpOrigen`, `UserAgent`). Índice único `EventoId+Email` impide duplicados; `409` con `{ evento_id, email }` sin exponer código ajeno; mismo email en eventos distintos permite duplicado con distinto código.

Ver hardening (ForwardedHeaders, HSTS, CORS) en [`plan/hardening-add-auth.md`](plan/hardening-add-auth.md) y decisiones en `context/participants.md`.

### Seed inicial

Solo se ejecutan si la base esta **vacia** (sin usuarios en `AspNetUsers`). Si ya hay usuarios, el seed no crea ni sobrescribe.

| Variable | Default (compose) | Descripcion |
|----------|-------------------|-------------|
| `SEED_ORGANIZADOR_EMAIL` | `organizador@test.com` | Email del organizador demo. |
| `SEED_ORGANIZADOR_PASSWORD` | *(obligatorio, `:?`)* | Password del organizador demo. Requerido; `docker compose` falla si esta vacia. Cambiar en produccion. |
| `SEED_ORGANIZADOR_NOMBRE` | `Organizador Demo` | Nombre visible. |
| `SEED_ORGANIZADOR_SLUG` | `demo` | Slug unico (validado). |
| `SEED_ADMIN_EMAIL` | `admin@livecontest.com` | Email del `PlatformAdmin` seed. |
| `SEED_ADMIN_PASSWORD` | *(obligatorio, `:?`)* | Password del admin. Requerido; falla si esta vacia. |

Ejemplo `.env` (desarrollo):

```env
JWT_KEY=dev-super-secret-key-with-at-least-32-bytes!!
JWT_ISSUER=LiveContest
JWT_AUDIENCE=LiveContest
RATE_LIMIT_LOGIN=10
RATE_LIMIT_REGISTRO=5
RATE_LIMIT_PARTICIPANT_REGISTRO=20
SEED_ORGANIZADOR_EMAIL=organizador@test.com
SEED_ORGANIZADOR_PASSWORD=Password123!
SEED_ORGANIZADOR_NOMBRE=Organizador Demo
SEED_ORGANIZADOR_SLUG=demo
SEED_ADMIN_EMAIL=admin@livecontest.com
SEED_ADMIN_PASSWORD=AdminPass123!
```

### Cambios breaking (add-auth)

- **`X-Organizador-Id` eliminado** — usar `Authorization: Bearer <JWT>`. El tenant se resuelve desde el claim `organizador_id` via `ICurrentOrganizadorAccessor` (`IHttpContextAccessor`), no desde header. Requests sin token → `401`.
- **`POST /api/organizadores` eliminado** — retorna `405`. La unica via de alta es `POST /api/auth/registro` (crea Identity + Organizador en transaccion). `GET/PUT/DELETE /api/organizadores` requieren rol `PlatformAdmin`.
- **Tokens expiran en 1h**; un organizador desactivado (`PATCH /api/organizadores/{id}/activo` solo `PlatformAdmin`) invalida tokens vigentes en la siguiente request — `OnTokenValidated` consulta `organizador_id` y retorna `401` si `activo=false`.
- `GET /api/eventos` y `GET /api/auth/me` ahora requieren JWT; sin token → `401`.

Ver hardening adicional (ForwardedHeaders para rate-limit detras de Nginx, HSTS, headers `X-Content-Type-Options`/`X-Frame-Options`, CORS estricto, validacion de seed) en [`plan/hardening-add-auth.md`](plan/hardening-add-auth.md).

## Desarrollo local (sin Docker)

Backend:

```bash
cd api
dotnet restore
dotnet build
dotnet run --project LiveContest.Api
```

Requiere PostgreSQL y MinIO accesibles (pueden levantarse solos con `docker compose up postgres minio`).

Frontend:

```bash
cd frontend
npm install
npm run dev
```

El frontend de desarrollo queda en `http://localhost:5173`.

### Migraciones

```bash
# Aplicar migraciones a la base configurada en CONNECTIONSTRINGS__DEFAULTCONNECTION
dotnet ef database update --project api/LiveContest.Infrastructure

# Crear una migracion nueva
dotnet ef migrations add NombreMigracion --project api/LiveContest.Infrastructure
```

## Tests

```bash
dotnet test api/LiveContest.sln     # integracion API (EF Core InMemory)
cd frontend && npm run check        # type-check de SvelteKit
```

## Deploy en VPS

1. Copiar el repositorio y el `.env` de produccion al servidor.
2. `docker compose up -d --build`.
3. Verificar `docker compose ps` y `curl http://localhost:5000/health/ready`.
4. Integrar `nginx/default.conf` con el Nginx existente (ver `nginx/README.md`).
5. Terminar HTTPS con Certbot en el Nginx del host.

Los datos persisten en los volumenes `postgres-data` y `minio-data`; `docker compose down` no los borra.

## Estructura del proyecto

```
api/                      # ASP.NET Core 10
  LiveContest.Api/        # Web API, controllers, hubs, middleware
  LiveContest.Core/       # Entidades, DTOs, interfaces de servicios
  LiveContest.Infrastructure/  # EF Core, DbContext, servicios, MinIO
frontend/                 # SvelteKit
context/                  # Especificacion de producto y arquitectura
openspec/                 # Planificacion spec-driven (changes, specs)
nginx/                    # Reverse proxy config
```

## Documentacion

- [`context/vision.md`](context/vision.md) — alcance y etapas
- [`context/domain-model.md`](context/domain-model.md) — entidades y relaciones
- [`context/contest.md`](context/contest.md) — mecanica del concurso y puntuacion
- [`context/technical.md`](context/technical.md) — arquitectura completa
- [`context/roadmap.md`](context/roadmap.md) — orden de implementacion

## Seguridad en produccion

Los valores por defecto de `SEED_ORGANIZADOR_PASSWORD` y `SEED_ADMIN_PASSWORD` son inseguros. En cualquier despliegue real, definir ambas variables en `.env` con passwords fuertes antes de arrancar la API. La API falla al iniciar si no estan definidas (`:?` en `docker-compose.yml`).

`JWT_KEY` debe generarse con `openssl rand -base64 48` y tener **>=32 bytes**; si falta o es corta la API no arranca en dev/prod. `JWT_ISSUER`/`JWT_AUDIENCE` tienen default `LiveContest` pero se recomienda explicitarlos. Ver seccion [Variables de entorno (Auth)](#variables-de-entorno-auth) y [`plan/hardening-add-auth.md`](plan/hardening-add-auth.md) para HSTS, `ForwardedHeaders` y CORS.

## Panel administrativo (admin-panel-ui — completado 10/12/2026)

**Estado:** Completado — 21/21 tasks. `admin-panel-ui` consume todas las APIs previas (`auth`, `question-bank`, `catalog-and-favorites`, `media-upload`, `contest-realtime`) y expone panel SvelteKit con SignalR.

- **Shell y auth:** SvelteKit 3 + Svelte 5 runes, `src/lib/stores/auth.svelte.ts` (`$state` token/role/organizadorId, `login`/`logout`, `isPlatformAdmin`), `src/lib/api.ts` (`Authorization: Bearer`, 401→logout+`/login`, 409/400 con `details`), `src/routes/(auth)/login/+page.svelte` (`?redirect=`), `src/routes/(admin)/+layout.svelte` (guard `$effect`, `Sidebar` filtrado por `role`, `Topbar`, `Toast`, `Modal`, responsive <768px).
- **Gestión:** organizadores solo `PlatformAdmin` (`/admin/organizadores`), eventos CRUD/estados/duplicar (`/admin/eventos` + `EventoForm`), preguntas CRUD/import CSV (`/admin/preguntas` + `PreguntaForm`), elementos CRUD/import/MinIO/thumb (`/admin/elementos` + `ElementoForm`), preparación evento 15 preguntas congelables (`/admin/eventos/[id]/preparacion`), participantes (`/admin/eventos/[id]/participantes` + export CSV), métricas (`/admin/eventos/[id]/metricas` con `popularidad 3/2/1` + ranking).
- **Operación en vivo:** `src/lib/contestHub.ts` (`HubConnectionBuilder` `/hub/contest` con `accessTokenFactory`, `withAutomaticReconnect([0,1000,2000,4000,10000])`, `connect/rejoin/on*`), `src/lib/stores/contest.svelte.ts` (`tiempoRestante` `setInterval 250ms` server-authoritative), `src/routes/admin/eventos/[id]/operacion/+page.svelte` (`EN_VIVO`, `conectados/respondieron`, `Pregunta 7/15` + barra `18s/35s`, `TOP 5`, controles `POST /concurso/iniciar|pausar|reanudar|siguiente|cancelar` + `Rejoin`).
- **Post-concurso:** `src/routes/admin/eventos/[id]/resultado/+page.svelte` (`GET /resultado` ganador + 3 `Favorito.ElementoSnapshot` thumb inmutable `SET NULL` + ranking `empate_compartido` + export).
- **Infra:** `docker-compose.yml` (api, postgres, minio, frontend `PUBLIC_API_URL=http://api:5000`), `frontend/Dockerfile` (`adapter-node` Node 22), `nginx/default.conf` (`location /hub/` con `proxy_http_version 1.1`, `Upgrade`, `Connection "upgrade"`, `proxy_read_timeout 3600s`). Validado con `docker compose config` y `npm run check` 0 errors / `npm run lint` 0 errors / `npm run build` OK.
- **Tests:** Playwright `frontend/tests/admin-panel.spec.ts` (login→crear evento→añadir 15 preguntas→confirmar→operación mock Hub sin `correcta_idx`→resultado + guard `PlatformAdmin`), `WebApplicationFactory` flujo admin en `api/LiveContest.Tests/FlujoCompletoTests` y `FlujoCompletoConcursoTests` (15 preguntas + countdown 60s + scoring 150/133 + ranking desempate + rate-limit).

Ver `context/admin.md`, `context/roadmap.md` (Change 8), `openspec/changes/admin-panel-ui/` y `openspec/specs/admin-panel/spec.md`.

## Proximo paso

`winner-and-prizes` (identificación ganador con desempate, confirmación operador, sorteo consuelo aleatorio, gestión premios `pendiente→contactado→entregado`, exportación resultados) — depende de `admin-panel-ui`. `contest-realtime`, `catalog-and-favorites`, `media-upload` y `admin-panel-ui` ya completados (196 tests + panel operativo). Ejecutar `openspec archive admin-panel-ui` tras review y luego `/opsx-propose winner-and-prizes`.

Ver roadmap completo en `context/roadmap.md`.
