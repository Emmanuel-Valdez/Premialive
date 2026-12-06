## 1. Dependencias y modelo de datos

- [x] 1.1 Agregar paquetes `Microsoft.AspNetCore.Identity.EntityFrameworkCore` a `LiveContest.Infrastructure` y `Microsoft.AspNetCore.Authentication.JwtBearer` a `LiveContest.Api`; verificar con `dotnet restore api/LiveContest.sln` y `dotnet build api/LiveContest.sln` sin errores.
- [x] 1.2 Agregar `UserId` (string nullable, unico) y `Activo` (bool, default true) a `Organizador` y hacer que `ApplicationDbContext` herede de `IdentityDbContext`; verificar que el build compila y que los query filters existentes siguen configurados.
- [x] 1.3 Configurar el indice unico y la relacion de `Organizador.UserId` con `AspNetUsers`; generar la migracion `AddAuth` con `dotnet ef migrations add AddAuth`; verificar que la migracion incluye las tablas de Identity y las columnas `user_id`/`activo` sin alterar tablas de eventos/participantes.

## 2. Servicio de autenticacion

- [x] 2.1 Crear DTOs de auth (`RegistroOrganizadorRequest`, `LoginRequest`, `AuthResponse`, `UsuarioResponse`) con validaciones de nombre, slug, email y password; verificar que el build compila y que los DataAnnotations rechazan password corta o sin numeros.
- [x] 2.2 Implementar `IAuthService`/`AuthService` con registro atomico (usuario + organizador en una transaccion) y deteccion de email/slug duplicados; verificar con tests de integracion de registro exitoso, duplicado y rollback.
- [x] 2.3 Implementar la emision de JWT (claims `sub`, `email`, `role`, `organizador_id`, expiracion 1 hora, firma desde configuracion); verificar que el token emitido contiene los claims esperados.
- [x] 2.4 Implementar el login con `SignInManager` y lockout de Identity (5 fallos, 15 minutos) y rechazo de organizadores inactivos; verificar con tests que credenciales invalidas retornan 401, 5 fallos bloquean la cuenta y un inactivo no puede loguearse.
- [x] 2.5 Crear `AuthController` con `POST /api/auth/registro`, `POST /api/auth/login` y `GET /api/auth/me`; verificar con tests HTTP que registro retorna 201, login 200, `/me` 200 autenticado y 401 sin token.

## 3. Identity, roles y seed

- [x] 3.1 Configurar Identity (password minima 8 con digito, sin mayuscula/simbolo obligatorio), lockout (5 intentos, 15 minutos), roles `Organizador` y `PlatformAdmin`, y autenticacion JWT Bearer en `Program.cs`; verificar que un endpoint protegido responde 401 sin token y 200 con token valido.
- [x] 3.2 Implementar seed idempotente: asegurar roles, crear organizador de prueba y admin solo si no hay usuarios, con credenciales sobrescribibles por `SEED_*`; verificar con un test que un segundo arranque no duplica usuarios y que las credenciales por defecto permiten login.
- [x] 3.3 Configurar rate limiting nativo por IP para `/api/auth/login` (10/min) y `/api/auth/registro` (5/min), con limites por configuracion y respuesta 429 con `Retry-After`; verificar con tests que dentro del limite pasa y al exceder retorna 429.

## 4. Tenant y autorizacion

- [x] 4.1 Reemplazar el middleware de `X-Organizador-Id` por la resolucion del tenant desde el claim `organizador_id` en `CurrentOrganizadorAccessor` (via `IHttpContextAccessor`) y quitar la propiedad mutable del contrato; verificar que el header ya no otorga acceso y que el claim si filtra los datos.
- [x] 4.2 Proteger `EventosController` con `[Authorize]`, validar que el `organizador_id` del cuerpo coincida con el token y asegurar que el listado solo devuelve eventos propios; verificar con tests de 401, 404 cruzado y lista filtrada.
- [x] 4.3 Proteger `OrganizadoresController` con `PlatformAdmin`, eliminar `POST /api/organizadores` y eliminar la cuenta de Identity al borrar un organizador; verificar con tests de 403 para rol Organizador, 405 en POST, 204 en delete y cuenta eliminada.
- [x] 4.4 Implementar `PATCH /api/organizadores/{id}/activo` con `{ activo: bool }` solo para `PlatformAdmin`, y asegurar que todo organizador nuevo se crea activo; verificar con tests de desactivacion, reactivacion, 403 y 404.
- [x] 4.5 Rechazar con 401 los tokens vigentes de organizadores inactivos en el evento `OnTokenValidated` de JWT (consulta indexada por `organizador_id`); verificar con un test que un token emitido antes de desactivar deja de funcionar en la siguiente request.

## 5. Tests

- [x] 5.1 Actualizar `LiveContestFactory` con configuracion JWT de test y `TestData` para registrar un organizador, hacer login y devolver un cliente autenticado; verificar que `dotnet test api/LiveContest.sln` compila y los helpers se usan en todos los tests.
- [x] 5.2 Agregar `AuthApiTests` cubriendo registro, login, `/me`, token invalido/expirado, lockout, rate limiting, organizador inactivo y seed; verificar que los tests nuevos pasan con `dotnet test`.
- [x] 5.3 Actualizar `OrganizadoresApiTests`, `EventosApiTests`, `MultiTenancyTests` y `FlujoCompletoTests` para usar JWT en lugar del header; verificar que toda la suite pasa con `dotnet test api/LiveContest.sln`.

## 6. Configuracion y cierre

- [x] 6.1 Documentar y agregar `JWT_KEY`, `JWT_ISSUER`, `JWT_AUDIENCE`, `RATE_LIMIT_LOGIN`, `RATE_LIMIT_REGISTRO` y `SEED_*` en `.env.example`, `docker-compose.yml` y `README.md`; verificar que `docker compose config` resuelve las variables y que la API arranca con ellas.
- [x] 6.2 Verificacion final: `dotnet build api/LiveContest.sln`, `dotnet test api/LiveContest.sln` y arranque de la API contra una base limpia aplicando la migracion `AddAuth`; verificar manualmente 429 al exceder login, 401 con usuario inactivo y login normal de un organizador activo.
