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

Los valores por defecto de `SEED_ORGANIZADOR_PASSWORD` y `SEED_ADMIN_PASSWORD` son inseguros. En cualquier despliegue real, definir ambas variables en `.env` con passwords fuertes antes de arrancar la API. La API falla al iniciar si no estan definidas.

## Proximo paso

El change `add-auth` esta en progreso (tasks 1-3.3 completas, tasks 4.1-6.2 pendientes). Para terminarlo:

1. Revisar el plan detallado en [`plan/plan-add-auth-completion.md`](plan/plan-add-auth-completion.md).
2. En otra sesion, implementar las tasks 4.1-6.2 siguiendo ese plan.
3. Una vez cerrado `add-auth` (build + tests + verificacion manual), pasar al siguiente change del roadmap: `participant-registration`.
