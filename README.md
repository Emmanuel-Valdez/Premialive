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

Configurables sin rebuild (leer en `Program.cs:LeerLimite`).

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

## Proximo paso

El change `add-auth` esta en progreso (tasks 1-3.3 completas, tasks 4.1-6.2 pendientes). Para terminarlo:

1. Revisar el plan detallado en [`plan/plan-add-auth-completion.md`](plan/plan-add-auth-completion.md).
2. En otra sesion, implementar las tasks 4.1-6.2 siguiendo ese plan.
3. Una vez cerrado `add-auth` (build + tests + verificacion manual), pasar al siguiente change del roadmap: `participant-registration`.
