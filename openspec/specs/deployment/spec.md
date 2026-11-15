# deployment Specification

## Purpose

Configura el entorno de deploy con Docker Compose para ejecutar LiveContest en 4 contenedores separados (frontend, api, postgres, minio) detras de Nginx reverse proxy, incluyendo variables de entorno, redes, volumenes, y configuracion para el servidor Ubuntu VPS.

## Requirements

### Requirement: Docker Compose con 4 contenedores

El sistema DEBE definir un `docker-compose.yml` con 4 servicios: frontend (SvelteKit), api (ASP.NET Core), postgres (PostgreSQL 16), y minio (MinIO).

#### Scenario: Archivo docker-compose.yml existente
- **WHEN** se inspecciona la raiz del repositorio
- **THEN** existe `docker-compose.yml` con los 4 servicios definidos

#### Scenario: Servicio frontend
- **WHEN** se inspecciona el servicio frontend
- **THEN** usa la imagen build desde `frontend/Dockerfile`, expone el puerto 3000 internamente, y depende de api

#### Scenario: Servicio api
- **WHEN** se inspecciona el servicio api
- **THEN** usa la imagen build desde `api/Dockerfile`, expone el puerto 5000 internamente, depende de postgres y minio, y monta variables de entorno

#### Scenario: Servicio postgres
- **WHEN** se inspecciona el servicio postgres
- **THEN** usa imagen `postgres:16`, expone puerto 5432 internamente, usa volumen persistente `postgres-data`, y carga variables de entorno (POSTGRES_DB, POSTGRES_USER, POSTGRES_PASSWORD)

#### Scenario: Servicio minio
- **WHEN** se inspecciona el servicio minio
- **THEN** usa imagen `minio/minio`, expone puerto 9000 internamente, usa volumen persistente `minio-data`, y ejecuta con comando `server /data --console-address ":9001"`

### Requirement: Redes Docker

El sistema DEBE configurar una red Docker personalizada para comunicacion entre contenedores.

#### Scenario: Red personalizada definida
- **WHEN** se inspecciona docker-compose.yml
- **THEN** existe una red `livecontest-network` de tipo `bridge`

#### Scenario: Todos los servicios en la misma red
- **WHEN** se inspeccionan los servicios
- **THEN** todos estan conectados a `livecontest-network`

#### Scenario: Comunicacion entre servicios
- **WHEN** el servicio api intenta conectar a postgres
- **THEN** usa el hostname `postgres` (nombre del servicio) y puerto 5432

#### Scenario: Comunicacion con MinIO
- **WHEN** el servicio api intenta conectar a MinIO
- **THEN** usa el hostname `minio` y puerto 9000

### Requirement: Volumenes persistentes

El sistema DEBE configurar volumenes Docker para persistencia de datos.

#### Scenario: Volumen de PostgreSQL
- **WHEN** se inspecciona docker-compose.yml
- **THEN** existe volumen `postgres-data` montado en `/var/lib/postgresql/data` del contenedor postgres

#### Scenario: Volumen de MinIO
- **WHEN** se inspecciona docker-compose.yml
- **THEN** existe volumen `minio-data` montado en `/data` del contenedor minio

#### Scenario: Persistencia de datos
- **WHEN** se reinician los contenedores
- **THEN** los datos de PostgreSQL y MinIO se conservan

### Requirement: Variables de entorno

El sistema DEBE cargar variables de entorno desde un archivo `.env` en la raiz del repositorio.

#### Scenario: Archivo .env cargado
- **WHEN** se ejecuta `docker compose up`
- **THEN** se cargan variables desde `.env` (si existe)

#### Scenario: Variables para PostgreSQL
- **WHEN** se inspecciona el servicio postgres
- **THEN** tiene variables POSTGRES_DB, POSTGRES_USER, POSTGRES_PASSWORD desde .env

#### Scenario: Variables para MinIO
- **WHEN** se inspecciona el servicio minio
- **THEN** tiene variables MINIO_ROOT_USER, MINIO_ROOT_PASSWORD desde .env

#### Scenario: Variables para API
- **WHEN** se inspecciona el servicio api
- **THEN** tiene variables ConnectionStrings__DefaultConnection, ImageStorage__Minio__Endpoint, ImageStorage__Minio__AccessKey, etc. desde .env

#### Scenario: Variables para Frontend
- **WHEN** se inspecciona el servicio frontend
- **THEN** tiene variable PUBLIC_API_URL apuntando a la URL del API

### Requirement: Health checks

El sistema DEBE configurar health checks para los servicios criticos.

#### Scenario: Health check de PostgreSQL
- **WHEN** se inspecciona el servicio postgres
- **THEN** tiene healthcheck que ejecuta `pg_isready -U $POSTGRES_USER`

#### Scenario: Health check de MinIO
- **WHEN** se inspecciona el servicio minio
- **THEN** tiene healthcheck que verifica `curl -f http://localhost:9000/minio/health/live`

#### Scenario: Health check de API
- **WHEN** se inspecciona el servicio api
- **THEN** tiene healthcheck que verifica `curl -f http://localhost:5000/health/live`

#### Scenario: Dependencias con salud
- **WHEN** se inicia el servicio api
- **THEN** espera a que postgres y minio esten healthy antes de iniciar

### Requirement: Configuracion de Nginx

El sistema DEBE proveer configuracion de Nginx para reverse proxy detras del cual corren los contenedores.

#### Scenario: Configuracion de Nginx existente
- **WHEN** se inspecciona el directorio `nginx/`
- **THEN** existe `nginx.conf` o similar con configuracion para reverse proxy

#### Scenario: Routing a frontend
- **WHEN** se accede a la raiz `/`
- **THEN** Nginx rutea al contenedor frontend (puerto 3000)

#### Scenario: Routing a API
- **WHEN** se accede a `/api/*`
- **THEN** Nginx rutea al contenedor api (puerto 5000)

#### Scenario: Routing a MinIO
- **WHEN** se accede a `/images/*`
- **THEN** Nginx rutea al contenedor minio (puerto 9000)

#### Scenario: WebSocket upgrade
- **WHEN** se accede a `/hub/*` con upgrade de WebSocket
- **THEN** Nginx configura headers para WebSocket (Upgrade, Connection) y rutea al contenedor api

### Requirement: Build de imagenes

El sistema DEBE definir Dockerfiles para frontend y api.

#### Scenario: Dockerfile de frontend
- **WHEN** se inspecciona `frontend/Dockerfile`
- **THEN** usa imagen base node, copia package.json, instala dependencias, copia codigo, y ejecuta build

#### Scenario: Dockerfile de API
- **WHEN** se inspecciona `api/Dockerfile`
- **THEN** usa imagen base mcr.microsoft.com/dotnet/aspnet:10, copia .csproj, restaura paquetes, copia codigo, compila, y expone puerto 5000

#### Scenario: Build multi-stage
- **WHEN** se inspeccionan los Dockerfiles
- **THEN** usan multi-stage builds para minimizar tamano de imagenes finales

### Requirement: .gitignore para Docker y secrets

El sistema DEBE excluir archivos sensibles y de build del repositorio.

#### Scenario: Archivos .env excluidos
- **WHEN** se inspecciona .gitignore
- **THEN** excluye `.env`, `.env.local`, `.env.production`

#### Scenario: Volumenes excluidos
- **WHEN** se inspecciona .gitignore
- **THEN** excluye directorios de volumenes Docker si existen localmente

#### Scenario: Build artifacts excluidos
- **WHEN** se inspecciona .gitignore
- **THEN** excluye `node_modules/`, `bin/`, `obj/`, `.svelte-kit/`, `dist/`
