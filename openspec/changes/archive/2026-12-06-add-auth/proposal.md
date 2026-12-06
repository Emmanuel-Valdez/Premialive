# Propuesta: add-auth

## Why

La API hoy no tiene autenticacion real: cualquier cliente puede crear organizadores y el tenant se elige con un header `X-Organizador-Id` puesto a mano (`api/LiveContest.Api/Program.cs:75`). Sin identidad verificada no se puede garantizar el aislamiento multi-organizador ni habilitar los cambios siguientes (registro de participantes, banco de preguntas, concurso en vivo).

Este change implementa las decisiones ya resueltas en `context/auth.md`: Identity + JWT para organizadores y admins, y reemplaza el header placeholder por el `organizador_id` del token.

## What Changes

- Agregar registro publico de organizadores (`POST /api/auth/registro`) que crea en una sola operacion el organizador y su cuenta de Identity.
- Agregar login (`POST /api/auth/login`) que devuelve un JWT con claims `sub`, `email`, `role` y `organizador_id`.
- Agregar consulta del usuario autenticado (`GET /api/auth/me`).
- Configurar ASP.NET Core Identity (password hashing PBKDF2, politica de password minima: 8 caracteres, letras y numeros) y JWT Bearer.
- Bloquear temporalmente la cuenta 15 minutos tras 5 intentos fallidos de login.
- Limitar por IP los intentos de login (10/min) y registro (5/min), devolviendo 429 al exceder.
- Agregar `activo` al organizador y un endpoint de `PlatformAdmin` para desactivar/reactivar; un organizador inactivo no puede loguearse y sus tokens dejan de servir.
- Definir roles `Organizador` y `PlatformAdmin`.
- Sembrar el primer organizador de prueba y el primer admin de plataforma si la base esta vacia.
- Proteger `api/eventos` y `api/organizadores` con `[Authorize]`; el tenant sale del claim `organizador_id`, no del request.
- **BREAKING**: eliminar el header `X-Organizador-Id` como fuente de tenant.
- **BREAKING**: `POST /api/organizadores` deja de ser publico. La creacion de organizadores ocurre solo por `/api/auth/registro`; el resto de `/api/organizadores` queda para `PlatformAdmin`.
- Actualizar los tests de integracion para autenticarse con JWT en lugar del header.

## Capabilities

### New Capabilities

- `auth`: registro, login, JWT, roles, seed inicial y resolucion del organizador autenticado.

### Modified Capabilities

- `organizer-management`: la creacion de organizadores pasa a ser via registro publico; las rutas de gestion requieren `PlatformAdmin`; eliminar un organizador elimina tambien su cuenta.
- `event-management`: todas las rutas requieren JWT; el organizador se toma del token y se ignora/valida contra el `organizador_id` recibido.
- `data-model`: `Organizador` incorpora el vinculo unico a la cuenta de Identity y el schema suma las tablas de Identity.

## No-objetivos

- Autenticacion de participantes por codigo de acceso (change `participant-registration`).
- UI de login o pantallas de administracion en SvelteKit (change `admin-panel-ui`).
- Refresh tokens, 2FA, OAuth, recuperacion de password por email y multiples usuarios por organizador (`context/auth.md` los deja fuera del MVP).
- Permisos granulares por accion o auditoria de acciones.
- Acceso de `PlatformAdmin` a datos de participantes de otros organizadores.

## Impact

- **API**: `Program.cs` (Identity, JWT, rate limiting, middleware de tenant, seeds), controladores `OrganizadoresController` y `EventosController`, nuevo `AuthController`.
- **Core**: entidad `Organizador` (nuevos `UserId` y `Activo`), DTOs de auth, interfaces de servicio.
- **Infrastructure**: `ApplicationDbContext` (IdentityDbContext, configuracion de `Organizador.UserId`), `OrganizadorService`, `AuthService`, nueva migracion EF Core.
- **Tests**: `LiveContestFactory`, `TestData` y los tests de API/multi-tenancy pasan a usar JWT.
- **Configuracion**: nuevas variables `JWT_KEY`, `JWT_ISSUER`, `JWT_AUDIENCE`, `RATE_LIMIT_LOGIN`, `RATE_LIMIT_REGISTRO` y `SEED_*` en `.env.example` y `docker-compose.yml`.
- **Dependencias**: `Microsoft.AspNetCore.Identity.EntityFrameworkCore`, `Microsoft.AspNetCore.Authentication.JwtBearer`, `Microsoft.EntityFrameworkCore.InMemory` (ya usado por tests).
- **Reuso**: VaultShop ya tiene ASP.NET Core Identity configurado (sin JWT); se puede portar la configuracion de Identity, roles y seed. JWT Bearer y el rate limiter son nuevos.

## Referencias

- `context/auth.md` — decisiones de autenticacion y autorizacion.
- `context/domain-model.md` — entidad Organizador y multi-tenancy.
- `context/roadmap.md` — Change 2.
- `openspec/specs/organizer-management/spec.md`, `openspec/specs/event-management/spec.md`, `openspec/specs/data-model/spec.md`.
