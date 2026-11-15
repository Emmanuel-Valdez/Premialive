## 1. Configuracion Inicial del Repositorio

- [x] 1.1 Crear archivo `.gitignore` en la raiz con exclusiones para: `.env*`, `node_modules/`, `bin/`, `obj/`, `.svelte-kit/`, `dist/`, `build/`, `.vs/`, `.idea/`, `*.user`, `*.suo`, `*.cache`, `*.log`, `postgres-data/`, `minio-data/`. **Verificar:** Ejecutar `git status` despues de crear archivos temporales y confirmar que son ignorados.

- [x] 1.2 Crear archivo `.env.example` en la raiz con variables documentadas: `POSTGRES_DB=livecontest`, `POSTGRES_USER=livecontest`, `POSTGRES_PASSWORD=`, `MINIO_ROOT_USER=`, `MINIO_ROOT_PASSWORD=`, `MINIO_ENDPOINT=minio:9000`, `MINIO_ACCESS_KEY=`, `MINIO_SECRET_KEY=`, `MINIO_BUCKET=livecontest`, `CONNECTIONSTRINGS__DEFAULTCONNECTION=Host=postgres;Database=livecontest;Username=livecontest;Password=`, `API_URL=http://localhost:5000`, `FRONTEND_URL=http://localhost:3000`. **Verificar:** El archivo existe y tiene todas las variables comentadas con descripciones.

- [x] 1.3 Crear archivo `README.md` en la raiz con: descripcion breve del proyecto, link a `/context` para documentacion, instrucciones de setup rapido (copiar `.env.example` a `.env`, `docker compose up`), y estructura del proyecto. **Verificar:** El README es claro y permite a un nuevo desarrollador levantar el proyecto.

## 2. Estructura del Proyecto Backend (ASP.NET Core)

- [x] 2.1 Crear solucion .NET con 3 proyectos: `api/LiveContest.Api` (Web API), `api/LiveContest.Core` (Class Library), `api/LiveContest.Infrastructure` (Class Library). **Verificar:** Ejecutar `dotnet build api/LiveContest.sln` y confirmar que compila sin errores.

- [x] 2.2 Configurar referencias entre proyectos: Api referencia Core e Infrastructure; Infrastructure referencia Core. **Verificar:** Las referencias estan correctas en los archivos `.csproj` y el build funciona.

- [x] 2.3 Agregar paquetes NuGet a Infrastructure: `Npgsql.EntityFrameworkCore.PostgreSQL` (v10), `Microsoft.EntityFrameworkCore.Design` (v10), `Minio` (ultima version estable). **Verificar:** Ejecutar `dotnet restore` en Infrastructure y confirmar que instala sin errores.

- [x] 2.4 Agregar paquetes NuGet a Api: `Microsoft.AspNetCore.SignalR` (incluido en ASP.NET Core 10), referencia a Core e Infrastructure. **Verificar:** El proyecto Api compila y tiene acceso a SignalR.

- [x] 2.5 Crear estructura de carpetas en Api: `Controllers/`, `Hubs/`, `Middleware/`, `Properties/`. En Core: `Entities/`, `Services/`, `Interfaces/`, `DTOs/`. En Infrastructure: `Data/`, `Repositories/`, `Migrations/`, `Services/`. **Verificar:** Las carpetas existen y tienen archivos `.gitkeep` si estan vacias.

- [x] 2.6 Crear archivo `api/Program.cs` con configuracion basica: builder de ASP.NET Core, registro de servicios (DbContext, CORS, controllers), middleware pipeline (HTTPS, routing, CORS), y configuracion de variables de entorno. **Verificar:** Ejecutar `dotnet run` en Api y confirmar que inicia sin errores (aunque no haga nada util todavia).

## 3. Modelo de Datos y Base de Datos

- [x] 3.1 Crear entidad `Organizador` en `Core/Entities/Organizador.cs` con propiedades: `Id` (int), `Nombre` (string), `Slug` (string), `ContactoEmail` (string), `ContactoTelefono` (string, nullable), `DatosFiscales` (string, nullable), `ConfigVisual` (JSON string, nullable), `CreatedAt` (DateTime), `UpdatedAt` (DateTime). **Verificar:** La entidad compila y tiene todas las propiedades.

- [x] 3.2 Crear entidad `Evento` en `Core/Entities/Evento.cs` con propiedades: `Id` (int), `OrganizadorId` (int), `Nombre` (string), `Slug` (string), `Estado` (enum: Borrador, Programado, EnPreparacion, EnVivo, Finalizado, Archivado, Cancelado), `ConfigVisual` (JSON string, nullable), `FechaHora` (DateTime), `DuracionSegundos` (int), `CantidadPreguntas` (int), `Reglas` (JSON string, nullable), `Premio` (string, nullable), `PremioConsuelo` (string, nullable), `ConsueloHabilitado` (bool), `ConsueloMinRespuestas` (int), `CreatedAt` (DateTime), `UpdatedAt` (DateTime). **Verificar:** La entidad compila y tiene todas las propiedades.

- [x] 3.3 Crear entidades restantes en `Core/Entities/`: `Participante`, `Pregunta`, `Elemento`, `Favorito`, `Respuesta` con todas las propiedades segun `context/domain-model.md`. **Verificar:** Todas las entidades compilan y tienen las propiedades correctas.

- [x] 3.4 Crear enum `EstadoEvento` en `Core/Entities/EstadoEvento.cs` con valores: Borrador, Programado, EnPreparacion, EnVivo, Finalizado, Archivado, Cancelado. **Verificar:** El enum compila y tiene todos los valores.

- [x] 3.5 Crear `ApplicationDbContext` en `Infrastructure/Data/ApplicationDbContext.cs` que herede de `DbContext` con `DbSet<>` para cada entidad. Configurar relaciones y constraints en `OnModelCreating`. **Verificar:** El DbContext compila y tiene DbSets para todas las entidades.

- [x] 3.6 Configurar query filters globales para multi-tenancy en `OnModelCreating`: todas las entidades con `OrganizadorId` deben filtrar automaticamente por el organizador del contexto actual. **Verificar:** Los query filters estan configurados (se puede validar inspeccionando el modelo).

- [x] 3.7 Configurar indices unicos en `OnModelCreating`: `Slug` unico por `OrganizadorId` en Evento; `Email` unico por `EventoId` en Participante; `CodigoAcceso` unico en Participante. **Verificar:** Las constraints unicas estan configuradas.

- [x] 3.8 Crear migracion inicial con `dotnet ef migrations add InitialCreate` en el proyecto Infrastructure. **Verificar:** Se genera el archivo de migracion en `Infrastructure/Migrations/` sin errores.

- [x] 3.9 Aplicar migracion a base de datos PostgreSQL con `dotnet ef database update` usando connection string de `.env`. **Verificar:** La base de datos se crea con todas las tablas, indices, y constraints (se puede validar con `psql` o similar).

## 4. API de Organizadores

- [x] 4.1 Crear DTOs en `Core/DTOs/Organizador/`: `CrearOrganizadorRequest`, `ActualizarOrganizadorRequest`, `OrganizadorResponse`, `OrganizadorListResponse`. **Verificar:** Los DTOs compilan y tienen las propiedades necesarias.

- [x] 4.2 Crear interfaz `IOrganizadorService` en `Core/Interfaces/` con metodos: `CrearAsync`, `ObtenerPorIdAsync`, `ListarAsync`, `ActualizarAsync`, `EliminarAsync`. **Verificar:** La interfaz compila y define todos los metodos.

- [x] 4.3 Implementar `OrganizadorService` en `Infrastructure/Services/OrganizadorService.cs` con logica CRUD basica usando DbContext. Incluir validacion de slug unico. **Verificar:** El servicio compila y implementa todos los metodos de la interfaz.

- [x] 4.4 Registrar `IOrganizadorService` en el contenedor de DI en `Program.cs` con `AddScoped<IOrganizadorService, OrganizadorService>()`. **Verificar:** El servicio se registra y se puede inyectar en controllers.

- [x] 4.5 Crear `OrganizadoresController` en `Api/Controllers/OrganizadoresController.cs` con endpoints: `POST /api/organizadores`, `GET /api/organizadores`, `GET /api/organizadores/{id}`, `PUT /api/organizadores/{id}`, `DELETE /api/organizadores/{id}`. **Verificar:** El controller compila y tiene todos los endpoints.

- [x] 4.6 Implementar validacion de datos en el controller: nombre requerido, slug con formato valido (solo minusculas, numeros, guiones), email con formato valido. Retornar 400 con detalles de validacion. **Verificar:** Enviar requests con datos invalidos y confirmar que retorna 400.

- [x] 4.7 Probar endpoint `POST /api/organizadores` con datos validos usando Postman o curl. **Verificar:** Retorna 201 con el ID del organizador creado y los datos.

- [x] 4.8 Probar endpoint `GET /api/organizadores` y `GET /api/organizadores/{id}`. **Verificar:** Retornan listas paginadas y detalles individuales correctamente.

- [x] 4.9 Probar validacion de slug unico: crear dos organizadores con el mismo slug. **Verificar:** El segundo retorna 409 Conflict.

- [x] 4.10 Probar endpoint `DELETE /api/organizadores/{id}` con organizador que no tiene eventos. **Verificar:** Retorna 204 No Content y el organizador se elimina.

## 5. API de Eventos

- [x] 5.1 Crear DTOs en `Core/DTOs/Evento/`: `CrearEventoRequest`, `ActualizarEventoRequest`, `EventoResponse`, `EventoListResponse`, `CambiarEstadoRequest`. **Verificar:** Los DTOs compilan y tienen las propiedades necesarias.

- [x] 5.2 Crear interfaz `IEventoService` en `Core/Interfaces/` con metodos: `CrearAsync`, `ObtenerPorIdAsync`, `ListarAsync`, `ActualizarAsync`, `EliminarAsync`, `CambiarEstadoAsync`. **Verificar:** La interfaz compila y define todos los metodos.

- [x] 5.3 Implementar `EventoService` en `Infrastructure/Services/EventoService.cs` con logica CRUD y transiciones de estado segun reglas de `context/admin.md`. **Verificar:** El servicio compila y implementa todos los metodos.

- [x] 5.4 Registrar `IEventoService` en el contenedor de DI en `Program.cs`. **Verificar:** El servicio se registra correctamente.

- [x] 5.5 Crear `EventosController` en `Api/Controllers/EventosController.cs` con endpoints: `POST /api/eventos`, `GET /api/eventos`, `GET /api/eventos/{id}`, `PUT /api/eventos/{id}`, `DELETE /api/eventos/{id}`, `PATCH /api/eventos/{id}/estado`. **Verificar:** El controller compila y tiene todos los endpoints.

- [x] 5.6 Implementar filtrado por organizador en `GET /api/eventos`: si se pasa `organizador_id`, filtrar por ese organizador. **Verificar:** El filtrado funciona correctamente.

- [x] 5.7 Implementar transiciones de estado en `PATCH /api/eventos/{id}/estado`: validar que la transicion sea valida segun `context/admin.md`. **Verificar:** Transiciones validas funcionan, invalidas retornan 400.

- [x] 5.8 Probar creacion de evento con `POST /api/eventos`. **Verificar:** Retorna 201 con el evento creado en estado "borrador".

- [x] 5.9 Probar transicion de estado de "borrador" a "programado". **Verificar:** El evento cambia de estado correctamente.

- [x] 5.10 Probar eliminacion de evento en estado "borrador". **Verificar:** Retorna 204 y el evento se elimina.

## 6. Health Checks

- [x] 6.1 Crear endpoint `/health/live` en Api que retorne 200 OK si el servicio esta vivo. **Verificar:** `curl http://localhost:5000/health/live` retorna 200.

- [x] 6.2 Crear endpoint `/health/ready` en Api que verifique conexion a PostgreSQL y retorne 200 si esta listo, 503 si no. **Verificar:** Con base de datos conectada retorna 200, sin conexion retorna 503.

- [x] 6.3 Configurar health checks de ASP.NET Core en `Program.cs` con `AddHealthChecks()` y mapear endpoints. **Verificar:** Los endpoints responden correctamente.

## 7. Estructura del Proyecto Frontend (SvelteKit)

- [x] 7.1 Crear proyecto SvelteKit en `frontend/` con `npm create svelte@latest frontend`. Seleccionar: Skeleton project, TypeScript, ESLint, Prettier. **Verificar:** El proyecto se crea y `npm install` funciona.

- [x] 7.2 Configurar SvelteKit para consumir API backend: crear `frontend/src/lib/api.ts` con funcion base para requests a `/api/*`. **Verificar:** La configuracion existe y puede hacer requests al backend.

- [x] 7.3 Configurar variables de entorno en SvelteKit: crear `frontend/.env` con `PUBLIC_API_URL=http://localhost:5000`. **Verificar:** La variable se carga y se puede acceder desde el codigo.

- [x] 7.4 Crear pagina de inicio en `frontend/src/routes/+page.svelte` con mensaje de bienvenida y link a documentacion. **Verificar:** `npm run dev` en frontend muestra la pagina en `http://localhost:5173`.

- [x] 7.5 Configurar Tailwind CSS en frontend (opcional, si se desea usar). **Verificar:** Tailwind esta configurado y se puede usar en componentes.

## 8. Docker Compose

- [x] 8.1 Crear `docker-compose.yml` en la raiz con 4 servicios: `frontend`, `api`, `postgres`, `minio`. **Verificar:** El archivo existe y tiene la estructura basica.

- [x] 8.2 Configurar servicio `postgres`: imagen `postgres:16`, variables de entorno desde `.env`, volumen `postgres-data:/var/lib/postgresql/data`, healthcheck con `pg_isready`. **Verificar:** `docker compose up postgres` inicia PostgreSQL correctamente.

- [x] 8.3 Configurar servicio `minio`: imagen `minio/minio`, comando `server /data --console-address ":9001"`, variables de entorno desde `.env`, volumen `minio-data:/data`, healthcheck con `curl`. **Verificar:** `docker compose up minio` inicia MinIO correctamente.

- [x] 8.4 Crear `api/Dockerfile` con multi-stage build: stage 1 (build) usa `mcr.microsoft.com/dotnet/sdk:10`, stage 2 (runtime) usa `mcr.microsoft.com/dotnet/aspnet:10`. Exponer puerto 5000. **Verificar:** El Dockerfile existe y tiene la estructura correcta.

- [x] 8.5 Configurar servicio `api` en docker-compose: build desde `api/Dockerfile`, puertos `5000:5000`, variables de entorno desde `.env`, depende de `postgres` y `minio` con condition `service_healthy`. **Verificar:** `docker compose up api` compila y inicia el backend.

- [x] 8.6 Crear `frontend/Dockerfile` con multi-stage build: stage 1 (build) usa `node:20`, stage 2 (runtime) usa `node:20-slim`. Exponer puerto 3000. **Verificar:** El Dockerfile existe y tiene la estructura correcta.

- [x] 8.7 Configurar servicio `frontend` en docker-compose: build desde `frontend/Dockerfile`, puertos `3000:3000`, variable `PUBLIC_API_URL=http://api:5000`, depende de `api`. **Verificar:** `docker compose up frontend` compila y inicia el frontend.

- [x] 8.8 Crear red Docker `livecontest-network` en docker-compose y conectar todos los servicios. **Verificar:** Los servicios pueden comunicarse entre si usando nombres de servicio (ej: `api` puede conectar a `postgres:5432`).

- [x] 8.9 Probar `docker compose up` con los 4 servicios. **Verificar:** Todos los servicios inician correctamente y pueden comunicarse entre si.

- [x] 8.10 Probar acceso a servicios: `http://localhost:3000` (frontend), `http://localhost:5000/health/live` (API), `http://localhost:9000` (MinIO API). **Verificar:** Todos responden correctamente.

## 9. Configuracion de Nginx (Reverse Proxy)

- [x] 9.1 Crear directorio `nginx/` con archivo `nginx.conf` o `default.conf` con configuracion de reverse proxy. **Verificar:** El archivo existe y tiene la estructura basica.

- [x] 9.2 Configurar routing en Nginx: `/` → `frontend:3000`, `/api/*` → `api:5000`, `/images/*` → `minio:9000`. **Verificar:** La configuracion existe y tiene las reglas de routing.

- [x] 9.3 Configurar WebSocket upgrade en Nginx para `/hub/*`: headers `Upgrade`, `Connection`, `Host`, y proxy pass a `api:5000`. **Verificar:** La configuracion de WebSocket existe.

- [x] 9.4 Documentar como integrar esta configuracion con Nginx existente en el servidor VPS (no desplegar todavia, solo documentar). **Verificar:** Existe documentacion clara de como integrar.

## 10. Testing y Verificacion Final

- [x] 10.1 Crear pruebas de integracion basicas para API de Organizadores: crear, listar, obtener, actualizar, eliminar. **Verificar:** Las pruebas existen y pasan.

- [x] 10.2 Crear pruebas de integracion basicas para API de Eventos: crear, listar, cambiar estado, eliminar. **Verificar:** Las pruebas existen y pasan.

- [x] 10.3 Probar flujo completo: crear organizador, crear evento para ese organizador, listar eventos del organizador. **Verificar:** El flujo funciona end-to-end.

- [x] 10.4 Probar multi-tenancy: crear dos organizadores, verificar que cada uno solo ve sus propios eventos. **Verificar:** La isolation funciona correctamente.

- [x] 10.5 Probar Docker Compose completo: `docker compose down`, `docker compose up`, verificar que todos los servicios inician y pueden comunicarse. **Verificar:** El deploy funciona correctamente.

- [x] 10.6 Verificar que `.gitignore` excluye correctamente: `.env`, `node_modules/`, `bin/`, `obj/`, `.svelte-kit/`, `dist/`. **Verificar:** `git status` no muestra estos archivos despues de crearlos.

- [x] 10.7 Documentar en `README.md` los siguientes pasos: como desarrollar localmente (sin Docker), como usar Docker Compose, como desplegar en el VPS. **Verificar:** La documentacion existe y es clara.

- [x] 10.8 Hacer commit inicial de todo el codigo al repositorio Git. **Verificar:** El commit existe y no incluye archivos ignorados.
