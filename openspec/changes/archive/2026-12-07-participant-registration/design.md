# Diseño: participant-registration

## Context

Ver `proposal.md` — Why. Estado actual relevante:

- `ApplicationDbContext` hereda de `IdentityDbContext`, tiene `DbSet<Participante>` con índices `EventoId+Email` único, `CodigoAcceso` único, `OrganizadorId`, y `HasQueryFilter(x => x.OrganizadorId == CurrentOrganizadorId)` (deny-by-default). Entidad `Participante` ya existe con `CodigoAcceso` pero sin flujo de creación.
- `CurrentOrganizadorAccessor` lee `organizador_id` del JWT; `Program.cs` tiene `AddAuthentication(JwtBearer)`, `AddRateLimiter` (login/registro organizador), `UseForwardedHeaders`, HSTS.
- `Eventos` tienen `Estado` (borrador → programado → en_preparacion → en_vivo → finalizado → archivado / cancelado) y `OrganizadorId`.
- Tests usan `LiveContestFactory` + `TestAuthHelper` con JWT; no hay helpers de participante.
- Decisiones de producto ya resueltas en `context/participants.md` (dos consentimientos, anti-duplicación, sin cuenta permanente) y `context/auth.md` (código opaco por evento).

Restricciones: monolito modular, .NET 10, PostgreSQL 16, deploy Docker Compose, sin microservicios ni Identity para participantes, mobile-first, Ley 25.326.

## Goals / Non-Goals

**Goals:**
- Registro público por evento que genere `CodigoAcceso` único y herede `organizador_id` sin confiar en cliente.
- Autenticación de participante via código opaco (header `X-Participant-Code` o query `codigo`) para `GET/PUT /me`.
- Anti-duplicación `evento_id+email` con respuesta idempotente (409 con estado o 200).
- Consentimientos separados (B&C obligatorio, comercial opcional) con auditoría mínima.
- Listado/búsqueda de participantes por organizador autenticado (JWT) aislado por tenant.
- Rate limiting por IP para registro de participantes sin afectar el de organizadores.

**Non-Goals:**
- UI SvelteKit, QR, favoritos, preguntas, tiempo real, exportación CSV completa.
- Tabla separada `Consentimiento` con historial completo (segunda etapa).
- Recuperación de código por email, 2FA, o multi-código por evento.
- Rate limiting por email o device fingerprint.

## Decisions

### 1. Código opaco GUID v4 base64url (no JWT)

**Decision:** `CodigoAcceso` = `Guid.NewGuid().ToString("N")` + 8 chars aleatorios o `RandomNumberGenerator.GetBytes(24)` base64url (32+ chars, 192 bits). Índice único en DB, no secuencial, sin firma.

**Alternativas:**
- JWT para participante: añade claims y expiración pero requiere clave, validación y expiración que no se quiere para un código de acceso permanente al evento. Descartado.
- Secuencial `P-0001`: predecible y enumerable. Descartado.
- Hash de email: reversible y colisionable si cambia email. Descartado.

GUID/base64url es opaco, suficiente entropía para 2000 participantes, validable con índice único, simple de generar server-side.

### 2. Dos sistemas de auth paralelos (JWT organizador + código participante)

**Decision:** `ParticipantAuthHandler` custom (o middleware) que resuelve `Participante` por `X-Participant-Code` / `?codigo=` sin tocar `JwtBearer`. Registrado como esquema `ParticipantCode`, no interfiere con `CurrentOrganizadorAccessor` (que sigue siendo null para requests de participante, por lo que los query filters no devuelven datos de tenant — correcto, el participante ve solo su fila via `CodigoAcceso` directo).

**Alternativas:**
- Reusar JWT con claim `participante_id`: obligaría a emitir JWT sin Identity y mezclar roles. Descartado.
- Poner `CodigoAcceso` en claim JWT de organizador: mezcla tenant. Descartado.
- Un solo middleware que detecta ambos: acopla dos flujos distintos. Descartado.

Separación clara: organizadores usan `Authorization: Bearer`, participantes usan `X-Participant-Code`. Listado de participantes por organizador sigue usando JWT y query filters.

### 3. Validación de estado del evento

**Decision:** `ParticipanteService.RegistroAsync` carga `Evento` por `eventoId`, valida `Estado` en `{borrador, programado, en_preparacion}`; si `en_vivo/finalizado/archivado/cancelado` → `409` `evento_no_disponible_para_registro`. No confía en query param `organizador_id`.

**Alternativa:** permitir registro siempre y cerrar en `Program.cs` via policy: menos explícito y esparce lógica. Descartado.

Esto implementa `context/contest.md: entrada cerrada` (countdown 1 min).

### 4. Anti-duplicación idempotente

**Decision:** `EventoId+Email` único ya en DB (índice). Si existe, retornar `409 Conflict` con `error: email_duplicado` y `details: { participante_id, evento_id }` sin exponer `CodigoAcceso` de otro. Alternativa idempotente: retornar `200` con `participante_existente` si el cliente reintenta con mismos datos (útil para mobile con retry). Se implementa `409` como primario y se documenta `200` como opción si el cliente envía `Idempotency-Key`.

**Alternativas:**
- `Upsert` silencioso: oculta duplicado y puede sobrescribir consentimiento. Descartado.
- Permitir duplicados y filtrar después: rompe métricas y export. Descartado.

Se deja `409` para MVP; el cliente muestra "ya estás registrado, revisá tu email".

### 5. Consentimientos en la misma entidad

**Decision:** `Participante.BasesAceptadas` bool obligado, `BasesVersion` string, `ConsentimientoComercial` bool, `ConsentimientoVersion`, `ConsentimientoFecha`, `IpOrigen`, `UserAgent` en la misma tabla. Validación DataAnnotations: `[Required]` para `BasesAceptadas==true`, `ConsentimientoComercial` independiente. Textos legales no se generan, se registra versión provista por organizador (via `Evento.BasesVersion` o request).

**Alternativas:**
- Tabla `Consentimiento` separada con historial: más normalizado pero YAGNI para MVP (se puede migrar después sin breaking). Diferido.
- Solo bool sin versión/fecha: incumple auditoría 25.326. Descartado.

MVP simple, auditable, segunda etapa migra a tabla histórica sin cambiar API.

### 6. Listado por organizador con JWT y paginación

**Decision:** `GET /api/eventos/{eventoId}/participantes` con `[Authorize]` (JWT). Valida que `evento.OrganizadorId == claim organizador_id` o es `PlatformAdmin`; si no, `404`. Query `?buscar=&consentimiento_comercial=&page=&pageSize=` con `AsNoTracking` y `HasQueryFilter` ya filtra por `organizador_id`. `PlatformAdmin` usa `IgnoreQueryFilters` para transversal.

**Alternativa:** endpoint `GET /api/participantes?evento_id=` sin validar evento: permite enumerar todos los participantes del tenant sin chequear ownership del evento. Menos seguro. Descartado.

### 7. Rate limiting específico para participantes

**Decision:** nuevo policy `RateLimitPolicies.ParticipanteRegistro` 20/min por IP (configurable `RATE_LIMIT_PARTICIPANT_REGISTRO`), `FixedWindow`, `429` + `Retry-After`. Separado de `Login`/`Registro` de organizadores para no bloquear login de organizadores si hay spike de inscripciones.

**Alternativas:**
- Reusar policy `Registro` (5/min): demasiado restrictivo para picos de 2000 inscripciones en minutos. Descartado.
- Sin rate limit: vulnerable a spam y enumeración. Descartado.

### 8. DTOs y validaciones

**Decision:** `RegistroParticipanteRequest` con `[Required] Nombre, [EmailAddress] Email, Telefono opcional, [Range(true)] BasesAceptadas, BasesVersion, ConsentimientoComercial, ConsentimientoVersion`. `ParticipanteResponse` expone `Id, EventoId, Nombre, Email, Telefono, BasesAceptadas, ConsentimientoComercial, CodigoAcceso (solo en registro, no en listado), CreatedAt`. `ActualizarParticipanteRequest` para `PUT /me` (nombre/telefono/consentimiento).

**Alternativa:** exponer `CodigoAcceso` siempre en listado: filtra código a organizador pero no necesario. Solo en `POST /registro` y `GET /me`.

### 9. Tests con código opaco

**Decision:** `TestData`/`TestAuthHelper` extiende helpers: `RegistrarParticipanteAsync(eventoId)` que hace `POST /registro` y retorna `CodigoAcceso`; `CrearClienteParticipanteAsync(codigo)` que setea `X-Participant-Code`. No generar códigos a mano en tests (duplicaría lógica).

**Reuso:** `LiveContestFactory` ya inyecta JWT de organizador para crear eventos; el registro de participante es público y no necesita JWT.

## Risks / Trade-offs

- **Enumeración por 409** → `email_duplicado` revela que email ya está inscripto en ese evento. Mitigación: respuesta genérica `409` sin confirmar email fuera de contexto de evento, y rate limit 20/min. Aceptado para UX (participante sabe si ya se registró).
- **Código robado** → quien tiene `CodigoAcceso` puede ver/actualizar datos del participante. Mitigación: expiración implícita al archivar evento, HTTPS obligatorio, no exponer código en listado, rate limit en `GET /me`. Sin refresh en MVP.
- **ForwardedHeaders ya aplicado** → rate limit por IP ya ve IP real, no necesita cambio.
- **InMemory no aplica unique** → validaciones de duplicado deben estar en servicio, no solo en índice. Índices se validan en PostgreSQL/migración (ya existen).
- **Participante sin query filter en /me** → se hace lookup directo por `CodigoAcceso` con índice único, no por `organizador_id`, por lo que no depende del filter nulo.
- **Conciliación con favoritos/preguntas** → el participante se crea antes de que existan favoritos; `CodigoAcceso` se usa luego en `catalog-and-favorites` y `contest-realtime` sin cambios.

## Migration Plan

1. Crear DTOs `RegistroParticipanteRequest`, `ParticipanteResponse`, `ActualizarParticipanteRequest` con validaciones.
2. Crear `IParticipanteService`/`ParticipanteService` con `RegistroAsync`, `ObtenerPorCodigoAsync`, `ActualizarAsync`, `ListarPorEventoAsync`, generación de `CodigoAcceso`, validación de estado de evento, anti-duplicación y auditoría de consentimiento.
3. Crear `ParticipantesController` con `POST /api/eventos/{eventoId}/participantes/registro` (AllowAnonymous + RateLimit), `GET /api/participantes/me` y `PUT /api/participantes/me` (ParticipantCode), `GET /api/eventos/{eventoId}/participantes` ([Authorize] organizador).
4. Configurar auth de participante: `AddAuthentication().AddScheme<ParticipantCode>` o middleware simple, registrar en `Program.cs` sin interferir JWT, añadir policy `ParticipanteRegistro`.
5. Verificar `ApplicationDbContext` índices ya existen; si se añaden columnas (`BasesVersion`, etc.) generar migración `AddParticipantRegistration` y aplicarla al iniciar.
6. Actualizar tests (`LiveContestFactory`, `TestData`, `ParticipantesApiTests`, `MultiTenancy`) para usar registro público y código opaco.
7. Documentar `RATE_LIMIT_PARTICIPANT_REGISTRO` en `.env.example` y `docker-compose.yml`.
8. Rollback: revertir migración (solo si se añadieron columnas), borrar `ParticipantesController` y servicio; datos de organizadores/eventos no se ven afectados (participantes son nuevos).

## Open Questions

Ninguna bloqueante. Recuperación de `CodigoAcceso` por email y tabla `Consentimiento` histórica quedan para segunda etapa.
