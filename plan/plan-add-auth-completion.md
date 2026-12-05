# Plan: Cierre de Change `add-auth`

**Objetivo:** Terminar todas las tasks pendientes (4.1 → 6.2) para que `add-auth` quede funcional, testeado y documentado, listo para commitear y pasar al siguiente change (`participant-registration`).

## Estado actual (HEAD master)
- 39f0ae5 docs: archive mvp-foundation and sync main specs (último commit "puro")
- Working tree con cambios sin commitear (modified + untracked files de `add-auth`)
- `dotnet` no está en PATH en este entorno, pero el código compila en Windows con `dotnet build api/LiveContest.sln`
- Docker Desktop no está corriendo (`docker: failed to connect to the docker API`)

## Roadmap de tasks pendientes (según `openspec/changes/add-auth/tasks.md`)

| # | Task | Qué hacer | Archivos clave |
|---|------|-----------|----------------|
| **4.1** | Reemplazar middleware `X-Organizador-Id` por claim `organizador_id` | 1. Crear `CurrentOrganizadorAccessor` que lea el claim `organizador_id` del JWT (via `IHttpContextAccessor`) <br> 2. Remover el middleware `Use(async (context, next) => { ... X-Organizador-Id ... })` de `Program.cs` <br> 3. Verificar que los query filters de EF Core filtran automáticamente por `organizador_id` de la cuenta de Identity <br> 4. Test: sin header, sin claim → 401; con token válido → filtro por organizador | `Program.cs` (remover middleware), `CurrentOrganizadorAccessor.cs` (nuevo), `Infrastructure/Data/ApplicationDbContext.cs` (already heredando `IdentityDbContext`) |
| **4.2** | Proteger `EventosController` con `[Authorize]` y filtrar solo eventos propios | 1. Agregar `[Authorize]` a `EventosController` (o a nivel de clase) <br> 2. Validar que el `organizador_id` del cuerpo/token coincide con el del organizador autenticado <br> 3. El listado (`Listar`) debe devolver solo eventos del organizador del token <br> 4. Tests: 401 sin token, 404 cruzado (intentar ver eventos de otro organizador), lista filtrada correcta | `api/LiveContest.Api/Controllers/EventosController.cs` |
| **4.3** | Proteger `OrganizadoresController` con `PlatformAdmin`, eliminar `POST /api/organizadores` público, borrar cuenta Identity al eliminar organizador | 1. Agregar roles/autorización: `Organizador` → solo lecturas; `PlatformAdmin` → CRUD completo <br> 2. Quitar o proteger `POST /api/organizadores` (hoy es público) <br> 3. Cuando se borra un organizador, también borrar su fila en `AspNetUsers` (o inactivarlo) <br> 4. Tests: 403 para rol Organizador en endpoints de admin, 405 en POST si no es PlatformAdmin, 204 en DELETE y cuenta eliminada | `api/LiveContest.Api/Controllers/OrganizadoresController.cs`, `Infrastructure/Data/SeedData.cs`, `Program.cs` (autorización) |
| **4.4** | `PATCH /api/organizadores/{id}/activo` solo PlatformAdmin, nuevo organizador activo por defecto | 1. Crear endpoint `PATCH /api/organizadores/{id}/activo` con `{ activo: bool }` <br> 2. Solo `PlatformAdmin` puede cambiar el estado <br> 3. Organizador nuevo se crea `activo: true` (ya hace SeedData) <br> 4. Test: 403 para Organizador, 404 si no existe, 200 al cambiar, y que un organizador inactivo no pueda loguearse | `api/LiveContest.Api/Controllers/OrganizadoresController.cs` (nuevo endpoint), `AuthService.cs` (verificar activo al login) |
| **4.5** | Rechazar tokens vigentes de organizadores inactivos en `OnTokenValidated` de JWT | 1. En el `JwtBearerOptions`, suscribirse a `Events = new JwtBearerEvents { OnTokenValidated = contexto => { ... consultar db por organizador_id y activo ... } }` <br> 2. Si el organizador está inactivo, invalidar el token (`context.Fail("Organizador inactivo")`) <br> 3. Test: token emitido antes de desactivar deja de servir en la siguiente request | `api/LiveContest.Api/Program.cs` (configurar `OnTokenValidated`), `Infrastructure/Data/ApplicationDbContext.cs` (query por organizador + activo) |
| **5.1** | Actualizar `LiveContestFactory` con configuración JWT de test y `TestData` | 1. Agregar helper `AuthHelper.LoginAsync(client, email, password)` usando `HttpClient` <br> 2. `TestData` que registre un organizador y devuelva un cliente autenticado (con JWT en header) <br> 3. Verificar que `dotnet test api/LiveContest.sln` compile y los helpers se usen en todos los tests | `api/LiveContest.Tests/LiveContestFactory.cs`, `api/LiveContest.Tests/TestData.cs` (si existe) |
| **5.2** | Agregar `AuthApiTests` cubriendo registro, login, `/me`, token invalido/expirado, lockout, rate limiting, organizador inactivo y seed | 1. Tests de integración con `WebApplicationFactory` <br> 2. Cubrir: registro exitoso (201), duplicado (401), login (200), /me 200/401, credenciales inválidas (401), lockout después de 5 fallos (401), rate limit 429 con `Retry-After`, organizador inactivo (401) <br> 3. Verificar que los tests pasan con `dotnet test` | `api/LiveContest.Tests/AuthApiTests.cs` (ya existe, ver contenido abajo) |
| **5.3** | Actualizar `OrganizadoresApiTests`, `EventosApiTests`, `MultiTenancyTests` y `FlujoCompletoTests` para usar JWT | 1. Revisar cada file de tests y reemplazar el uso del header `X-Organizador-Id` por la obtención de JWT + login <br> 2. Asegurar que `MultiTenancyTests` filtre por `organizador_id` del claim <br> 3. Verificar que toda la suite pasa con `dotnet test api/LiveContest.sln` | `api/LiveContest.Tests/OrganizadoresApiTests.cs`, `api/LiveContest.Tests/EventosApiTests.cs`, `api/LiveContest.Tests/MultiTenancyTests.cs`, `api/LiveContest.Tests/FlujoCompletoTests.cs` |
| **6.1** | Documentar y agregar variables en `.env.example`, `docker-compose.yml` y `README.md` | 1. Agregar a `.env.example`: `JWT_KEY`, `JWT_ISSUER`, `JWT_AUDIENCE`, `RATE_LIMIT_LOGIN`, `RATE_LIMIT_REGISTRO`, `SEED_ORGANIZADOR_EMAIL`, `SEED_ORGANIZADOR_PASSWORD`, `SEED_ADMIN_EMAIL`, `SEED_ADMIN_PASSWORD` <br> 2. Verificar que `docker compose config` resuelve todas las variables <br> 3. Actualizar `README.md` con sección de variables de entorno para auth | `.env.example`, `docker-compose.yml`, `README.md` |
| **6.2** | Verificación final: `dotnet build`, `dotnet test`, arranque de API contra base limpia | 1. `dotnet build api/LiveContest.sln` sin errores <br> 2. `dotnet test api/LiveContest.sln` todos los tests pasan <br> 3. Aplicar migración `AddAuth` sobre base limpia: `dotnet ef database update` <br> 4. Arranque manual: registrar organizador, login, crear evento, listar eventos filtrados, verificar 429 al exceder login, 401 con usuario inactivo <br> 5. Documentar hallazgos en `openspec/changes/add-auth/VERIFICACION.txt` | `openspec/changes/add-auth/VERIFICACION.txt` (nuevo) |

## Detalle de archivos a tocar / crear

### Files ya existen (solo modificar)
1. `api/LiveContest.Api/Program.cs` - Remover middleware `X-Organizador-Id`, agregar `OnTokenValidated`, configurar autorización en controllers
2. `api/LiveContest.Api/Controllers/EventosController.cs` - Agregar `[Authorize]`, validar `organizador_id` del claim
3. `api/LiveContest.Api/Controllers/OrganizadoresController.cs` - Agregar roles (`[Authorize]`, `[Authorize(Roles = "PlatformAdmin")]`), quitar/Proteger `POST`, agregar endpoint `PATCH /{id}/activo`
4. `api/LiveContest.Api/Controllers/AuthController.cs` - Ya está hecho (registro/login/me con rate limiting)
5. `api/LiveContest.Infrastructure/Data/ApplicationDbContext.cs` - Ya heredando `IdentityDbContext`, agregar query filter o índice único en `UserId`
6. `api/LiveContest.Infrastructure/Services/AuthService.cs` - Ya implementado (registro transaccional, JWT, login con `SignInManager`)
7. `api/LiveContest.Core/Entities/Organizador.cs` - Ya tiene `UserId` (nullable, unique) y `Activo` (bool, default true)
8. `api/LiveContest.Core/Exceptions/DomainExceptions.cs` - Ya tiene `EmailDuplicadoException`, `SlugDuplicadoException`, `RegistroFallidoException`
9. `api/LiveContest.Infrastructure/Data/SeedData.cs` - Ya idempotente con `SEED_*`
10. `api/LiveContest.Api/RateLimitPolicies.cs` - Ya configurado (login 10/min, registro 5/min)
11. `docker-compose.yml` - Ya tiene `SEED_*`, `JWT_KEY/ISSUER/AUDIENCE` pasan por vars de entorno
12. `.env.example` - Ya tiene las variables, solo hacer check de coherencia
13. `openspec/changes/add-auth/tasks.md` - Already has checkboxes ✅ para 1-3.3, pendientes 4-6.2
14. `openspec/changes/add-auth/proposal.md` - Ya aprobado

### Files a crear / modificar drásticamente
15. `CurrentOrganizadorAccessor.cs` - **NUEVO** - Interfaz y implementación que lea `organizador_id` del claim JWT (no header). Ubicación sugerida: `api/LiveContest.Core/Interfaces/CurrentOrganizadorAccessor.cs` o dentro de `Interfaces/`.
16. `api/LiveContest.Api/Program.cs` (modificaciones finales) - Remover el middleware de `X-Organizador-Id`, agregar política de token validate inactivos
17. `api/LiveContest.Tests/AuthApiTests.cs` - Revisar/agregar tests JWT (ya existe esqueleto en git status untracked)
18. `api/LiveContest.Tests/OrganizadoresApiTests.cs` - Reemplazar header por JWT
19. `api/LiveContest.Tests/EventosApiTests.cs` - Reemplazar header por JWT + filtro organizador
20. `api/LiveContest.Tests/MultiTenancyTests.cs` - Reemplazar header por claim
21. `api/LiveContest.Tests/FlujoCompletoTests.cs` - Reemplazar header + login helper
22. `api/LiveContest.Tests/LiveContestFactory.cs` - Agregar `AuthHelper.LoginAsync` y `TestData` con usuario JWT
23. `openspec/changes/add-auth/VERIFICACION.txt` - Nuevo archivo de verificación final

### Configuración de variables de entorno
24. `.env.example` - Verificar que todas las vars estén y tengan valores de ejemplo claros
25. `docker-compose.yml` - Ya expone las vars, checkear que `SEED_ORGANIZADOR_PASSWORD` no tenga quotes problemáticas
26. `README.md` - Agregar sección "Variables de entorno" con los nuevos `JWT_*` y `SEED_*`

## Orden de ejecución recomendado

1. **Compilar primero**: `dotnet build api/LiveContest.sln` — asegurar que no haya errores de sintaxis después de los cambios
2. **Identity + DB**: `dotnet ef migrations add AddAuth` (ya existe la migración 20261115152311, verificar que aplica sobre DB limpia)
3. **Tocar Program.cs**: quitar middleware header, agregar OnTokenValidated
4. **Tocar controllers**: agregar `[Authorize]` + roles, quitar `POST /api/organizadores` público, agregar `PATCH /{id}/activo`
5. **Crear `CurrentOrganizadorAccessor`** y actualizar query filters
6. **Tests**: correr `dotnet test` iterativamente, ir corrigiendo los que fallan por falta de JWT
7. **Variables de entorno**: completar `.env.example` y `docker-compose.yml`
8. **Verificación final**: script manual o `VERIFICACION.txt`

## Checklist de "done" para commitear

- [ ] `dotnet build api/LiveContest.sln` limpio
- [ ] `dotnet test api/LiveContest.sln` todos los tests pasan (incluyendo AuthApiTests, OrganizadoresApiTests, EventosApiTests, MultiTenancyTests, FlujoCompletoTests)
- [ ] `docker compose up --build` levanta los 4 contenedores y `curl http://localhost:5000/health/ready` devuelve 200
- [ ] Flujo manual probado:
  - `POST /api/auth/registro` → 201, crea organizador + usuario Identity
  - `POST /api/auth/login` → 200, JWT con claims `sub`, `email`, `role`, `organizador_id`
  - `GET /api/auth/me` → 200 con token, 401 sin token
  - `POST /api/auth/registro` con email duplicado → 409
  - Login con organizador inactivo → 401
  - Exceder rate limit login → 429 con `Retry-After`
  - `GET /api/eventos` sin token → 401
  - `GET /api/eventos` con token de organizador A → solo devuelve sus eventos
  - `PATCH /api/organizadores/{id}/activo` PlatformAdmin → cambia estado, token viejo invalida
  - `DELETE /api/organizadores/{id}` PlatformAdmin → borra organizador + usuario Identity
- [ ] `CurrentOrganizadorAccessor` lee claim `organizador_id` y ya no usa header `X-Organizador-Id`
- [ ] Todos los tests de multi-tenancy filtran por `organizador_id` del claim, no por header
- [ ] `.env.example` y `docker-compose.yml` tienen todas las vars necesarias para correr `add-auth` en otro lado
- [ ] `VERIFICACION.txt` en `openspec/changes/add-auth/` registrado con hallazgos

## Riesgos / Consideraciones

1. **Quebrantamiento de cambio breaking**: Quitar `X-Organizador-Id` rompe cualquier cliente que hoy usa ese header. Documentar en `README.md` y en el propio change el breaking note.
2. **Tests que hoy usan header**: Tienen que migrarse a login + JWT o fallarán. Planear tiempo de migración de tests.
3. **`OnTokenValidated` y performance**: Consultar BD en cada request validando `organizador_id` + `activo`. Considerar cache en memoria (IMemoryCache) si la consulta se vuelve cuello de botella.
4. **Seed idempotente**: El `SeedData` ya chequea `if (await userManager.Users.AnyAsync(ct)) return;` — asegurar que en Docker compose la DB no trae datos previos no deseados.
5. **Rate limiting vs login**: El login tiene límite 10/min por IP. En pruebas locales con IP compartido puede ser restrictivo. Considerar eximir IP `127.0.0.1` en desarrollo (configurar en `Program.cs` o via env).

## Próximo change después del cierre

Una vez commiteado `add-auth` completo, el siguiente change en roadmap es:
```
participant-registration  (Change 3)
- Registro de participantes por evento (sin cuenta permanente)
- Generacion de CodigoAcceso unico
- Autenticacion de participantes via codigo
```