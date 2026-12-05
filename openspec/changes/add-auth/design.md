# Diseño: add-auth

## Context

Ver `proposal.md` — Why. El estado actual relevante:

- `api/LiveContest.Api/Program.cs` no tiene autenticacion; el tenant se setea desde el header `X-Organizador-Id` en un middleware (`Program.cs:75`).
- `ICurrentOrganizadorAccessor` es un servicio scoped con una propiedad mutable (`api/LiveContest.Core/Interfaces/ICurrentOrganizadorAccessor.cs`).
- `ApplicationDbContext` hereda de `DbContext` y aplica query filters por `CurrentOrganizadorId` (deny-by-default cuando es null).
- `Organizador` no tiene vinculo a una cuenta de usuario.
- Los tests de integracion usan el header placeholder (`api/LiveContest.Tests/TestData.cs`).
- Decisiones de producto ya resueltas en `context/auth.md`.

Restricciones: monolito modular, .NET 10, PostgreSQL 16, deploy en Docker Compose, sin microservicios ni servicios externos de identidad.

## Goals / Non-Goals

**Goals:**

- Identidad verificada de organizadores y admins con Identity + JWT.
- Registro atomico cuenta + organizador.
- Tenant resuelto exclusivamente desde el token, sin cambios en los query filters existentes.
- Seam de autorizacion por roles que soporte el panel admin futuro sin rehacer el modelo.

**Non-Goals:**

- Autenticacion de participantes (`participant-registration`).
- Refresh tokens, revocacion de tokens, 2FA, OAuth.
- UI de login o gestion de usuarios.
- Acceso transversal de `PlatformAdmin` a datos de participantes.
- Multiples usuarios por organizador.

## Decisions

### 1. Identity + JWT Bearer

**Decision:** ASP.NET Core Identity para cuentas y hashing, JWT Bearer para la API.

**Alternativas:**

- Cookies de sesion: simples para web, pero CSRF y complicaciones con SignalR/futuros clientes moviles. Descartado.
- Tabla de tokens propia: reinventa hashing, validacion y lockout. Descartado.

Identity ya resuelve hashing PBKDF2, validacion de password y persistencia; JWT mantiene la API stateless y sirve para SvelteKit, futuros clientes y SignalR.

### 2. Vinculo 1:1 `Organizador.UserId`

**Decision:** columna `user_id` nullable y UNIQUE en `Organizador`, FK a `AspNetUsers`.

**Alternativas:**

- Tabla intermedia organizador-usuario: prepara multi-usuario, pero `context/auth.md` lo excluye del MVP. Descartado.
- Solo claim en el usuario (sin columna): obliga a buscar el organizador por claim en cada operacion y no permite integridad referencial. Descartado.

Nullable para no romper organizadores existentes de `mvp-foundation`; los registros nuevos siempre la setean. PostgreSQL permite multiples NULL en un indice UNIQUE.

### 3. Registro atomico

**Decision:** `POST /api/auth/registro` crea usuario y organizador dentro de una transaccion del mismo `ApplicationDbContext` (que pasa a heredar de `IdentityDbContext`). Si falla cualquier paso, rollback completo.

**Alternativa:** crear el organizador y luego el usuario sin transaccion: deja organizadores huerfanos ante fallos. Descartado.

### 4. Tenant desde claims, sin middleware extra

**Decision:** `CurrentOrganizadorAccessor` pasa a leer `organizador_id` desde `IHttpContextAccessor`. Se elimina el middleware de `X-Organizador-Id` y la propiedad mutable del contrato.

**Alternativas:**

- Mantener el middleware y solo cambiar la fuente: funciona, pero agrega un paso de pipeline y estado mutable innecesario. Descartado.
- Pasar el organizador por parametro a cada servicio: mas explicito, pero obliga a tocar todos los servicios y controladores existentes. Descartado.

Los query filters de EF Core no cambian: siguen leyendo `CurrentOrganizadorId`. `PlatformAdmin` no tiene claim `organizador_id`, por lo que el accessor queda null y los filtros no devuelven datos de ningun tenant (comportamiento deny-by-default ya existente).

### 5. Roles con atributos `[Authorize]`

**Decision:** `[Authorize]` en controladores de eventos y `[Authorize(Roles = "PlatformAdmin")]` en gestion de organizadores. Sin policies custom todavia.

**Alternativa:** policies nombradas por permiso: utiles cuando existan roles granulares (admin.md los menciona como futuro), pero YAGNI para dos roles. Se pueden introducir despues sin cambiar los claims.

### 6. Rutas y flujo de creacion

**Decision:** `POST /api/auth/registro` es la unica via de alta. Se elimina `POST /api/organizadores`; `OrganizadorService.CrearAsync` queda como logica reutilizada por el servicio de auth. `GET/PUT/DELETE /api/organizadores` quedan para `PlatformAdmin`.

**Alternativa:** mantener `POST /api/organizadores` para que `PlatformAdmin` cree organizadores sin cuenta: genera organizadores sin login y no hay flujo MVP para asignarles usuario. Descartado.

### 7. Delecion de organizador

**Decision:** al eliminar un organizador, el servicio elimina primero la cuenta de Identity y luego el organizador, en una transaccion. Si tiene eventos, se rechaza antes de tocar la cuenta.

**Alternativa:** FK con `ON DELETE CASCADE` desde organizador a `AspNetUsers`: funciona en Postgres, pero mezcla el ciclo de vida de Identity con el dominio y complica el orden con `AspNetUserRoles`. Descartado.

### 8. Configuracion JWT y seed

**Decision:**

- `JWT_KEY` obligatoria fuera de Development/Testing; `JWT_ISSUER`/`JWT_AUDIENCE` con defaults `LiveContest`; expiracion 1 hora.
- Seed idempotente: crea roles siempre; crea usuarios solo si no existe ningun usuario. Credenciales por defecto segun `context/auth.md`, sobrescribibles con `SEED_ORGANIZADOR_EMAIL/PASSWORD` y `SEED_ADMIN_EMAIL/PASSWORD`.
- Password policy Identity: minimo 8, requiere digito; sin requerir mayuscula ni simbolo (coincide con `context/auth.md`).

**Alternativas:** clave JWT hardcodeada (insegura), seed en cada arranque por email (mas complejo y puede duplicar si se cambia el email) y policy default de Identity (exige mayuscula y simbolo, contradice la decision de producto). Descartadas.

### 9. Tests con JWT

**Decision:** `TestData` registra un organizador via `/api/auth/registro`, hace login y devuelve un `HttpClient` con `Authorization: Bearer`. `LiveContestFactory` inyecta `JWT_KEY`, issuer y audience de test.

**Alternativa:** generar tokens a mano en los tests: duplica la configuracion de firma y no valida el flujo real de login. Descartado.

**Reuso:** VaultShop ya tiene ASP.NET Core Identity configurado (sin JWT). Se puede portar la configuracion de Identity, roles, password policy y seed; JWT Bearer, rate limiting y el chequeo de `activo` se implementan en este change.

### 10. Bloqueo temporal con Identity

**Decision:** usar `SignInManager.CheckPasswordSignInAsync(..., lockoutOnFailure: true)` y las opciones de lockout de Identity: 5 intentos fallidos y 15 minutos de bloqueo.

**Alternativas:**

- Contadores propios de intentos: reimplementa lo que Identity ya trae y hay que persistirlos. Descartado.
- Solo rate limiting por IP: no protege una cuenta atacada desde muchas IPs. Descartado.
- Bloqueo permanente: requiere intervencion manual de soporte para cada caso. Descartado para el MVP.

### 11. Rate limiting nativo de ASP.NET Core

**Decision:** usar el middleware `AddRateLimiter` con ventanas fijas por IP: 10 requests/minuto para login y 5 para registro, configurables con `RATE_LIMIT_LOGIN`/`RATE_LIMIT_REGISTRO`, devolviendo 429 con `Retry-After`.

**Alternativas:**

- Paquete `AspNetCoreRateLimit`: agrega dependencia para algo que el framework ya resuelve. Descartado.
- Limitar solo en Nginx: no es testeable en la API, se saltea en desarrollo y no protege otros despliegues. Descartado.
- Captcha: agrega friccion y dependencia externa para un flujo de organizadores de bajo volumen. Descartado.

Nota: el limite por IP puede afectar a varios organizadores detras de la misma red (oficina/NAT). Los limites son holgados para ese caso y configurables; los participantes no usan estos endpoints.

### 12. Desactivacion con `activo` y validacion en cada request

**Decision:** agregar `Organizador.Activo` (default true). El login rechaza inactivos y el evento `OnTokenValidated` de JWT consulta el organizador por ID y rechaza el token con 401 si esta inactivo. `PlatformAdmin` desactiva/reactiva via `PATCH /api/organizadores/{id}/activo`.

**Alternativas:**

- Chequear `activo` solo en el login: un token ya emitido sigue sirviendo hasta 1 hora, justo lo que se quiere cortar. Descartado.
- Lista de revocacion de tokens: resuelve lo mismo con mas infraestructura (Redis/tabla de tokens). Diferido.
- Security stamp de Identity: tambien requiere lookup por request y esta pensado para cookies; no aporta sobre el chequeo directo. Descartado.

Trade-off: una consulta indexada extra por request autenticada. Es aceptable porque solo los organizadores usan JWT y el volumen es bajo; si crece, se puede cachear el flag o migrar a un security stamp.

### 13. Endpoint separado para activar/desactivar

**Decision:** `PATCH /api/organizadores/{id}/activo` con `{ "activo": bool }`, solo `PlatformAdmin`.

**Alternativa:** agregar `activo` al `PUT` existente: obliga a reenviar todos los datos para un cambio de estado y mezcla edicion con moderacion. Descartado.

## Risks / Trade-offs

- **Token robado o reutilizado** → HTTPS obligatorio, expiracion 1 hora, sin refresh token en MVP. Aceptado.
- **Seed con credenciales conocidas** → en produccion se deben definir `SEED_*` por entorno; documentar en `.env.example` y README. Si no se definen, las credenciales por defecto solo son aceptables en desarrollo.
- **`JWT_KEY` rotada invalida sesiones activas** → aceptable en MVP; los usuarios vuelven a loguearse.
- **Query filter dependiente de `HttpContext`** → no funciona fuera de un request (jobs, SignalR futuro). Cuando aparezca `contest-realtime`, el hub debera resolver el tenant explicitamente. Anotado como deuda.
- **InMemory no aplica constraints UNIQUE** → los tests de duplicados dependen de las validaciones del servicio, no del indice. Los indices se validan en PostgreSQL/migracion.
- **Organizadores previos sin `user_id`** → no podran loguearse hasta que se les asocie cuenta; es esperable en datos de desarrollo.
- **Lockout usado para bloquear a un organizador** → bloqueo de 15 minutos, rate limiting por IP y respuesta generica sin revelar estado. Aceptado.
- **Rate limit por IP afecta redes compartidas** → limites holgados y configurables; solo aplican a login/registro de organizadores, no al trafico de participantes.
- **Consulta extra por request para validar `activo`** → indice por ID ya existente; volumen de organizadores bajo. Si crece, cachear el flag o migrar a security stamp.

## Migration Plan

1. Agregar paquetes de Identity EF Core y JWT Bearer a `Infrastructure`/`Api`.
2. Cambiar `ApplicationDbContext` a `IdentityDbContext` y configurar `Organizador.UserId` (nullable, unique, FK) y `Organizador.Activo` (default true).
3. Generar migracion `AddAuth` con `dotnet ef migrations add AddAuth` y aplicarla al iniciar (el pipeline ya migra en `Program.cs`).
4. Configurar Identity (password policy, lockout), JWT, rate limiting, roles y seed en `Program.cs`.
5. Reemplazar el middleware de header por el accessor basado en claims y el chequeo de `activo` en `OnTokenValidated`.
6. Aplicar `[Authorize]` a controladores y ajustar servicios.
7. Actualizar tests y `.env.example`/`docker-compose.yml`.
8. Rollback: revertir la migracion `AddAuth` y el deploy anterior; los datos de eventos no se ven afectados porque `user_id` es nullable y `activo` tiene default. Las cuentas creadas en la version nueva se pierden, pero no hay datos de participantes aun.

## Open Questions

Ninguna que bloquee la implementacion. La rotacion de `JWT_KEY` y el flujo de recuperacion de password quedan para `advanced-auth`.
