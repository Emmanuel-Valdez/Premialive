# Propuesta: participant-registration

## Why

Sin registro de participantes no hay concurso: la API aún no permite que una persona se inscriba a un evento por enlace/QR, ni que reciba un `CodigoAcceso` para luego autenticarse, contestar y elegir favoritos. `mvp-foundation` dejó la entidad `Participante` con `codigo_acceso` pero sin flujo; `add-auth` cerró el tenant de organizadores via JWT. Este change implementa las decisiones ya resueltas en `context/participants.md` y `context/domain-model.md` para habilitar el funnel `registro → codigo → sala de espera` antes de `question-bank`, `catalog-and-favorites` y `contest-realtime`.

El registro es el primer punto de contacto con datos personales (Ley 25.326): debe ser mobile-first, sin cuenta permanente, con consentimientos separados y anti-duplicación, y aislado por organizador.

## What Changes

- Agregar `POST /api/eventos/{eventoId}/participantes/registro` público (sin JWT de organizador) que crea un `Participante` vinculado a `evento_id` + `organizador_id` (heredado del evento), valida `nombre`, `email`, `bases_aceptadas=true` y genera `CodigoAcceso` único (GUID v4, 122 bits + entropía, almacenado con índice único).
- Generar `CodigoAcceso` como token opaco de 32+ caracteres (base64url o GUID sin guiones), no secuencial, con índice único en `Participante.CodigoAcceso`.
- Agregar autenticación de participantes via código: `GET /api/participantes/me` y `PUT /api/participantes/me` aceptan `X-Participant-Code` (header) o `?codigo=` (query) como bearer-participant; resuelven participante por `CodigoAcceso` y permiten ver/actualizar solo sus propios datos. Sin JWT, sin Identity.
- Validar consentimientos: `bases_aceptadas` obligatorio (400 si false), `bases_version` y `consentimiento_comercial` (opcional) con `consentimiento_version`, `consentimiento_fecha` y `ip_origen`/`user_agent` para auditoría. Los textos legales los provee el organizador, el sistema solo registra versión y aceptación.
- Anti-duplicación: `evento_id + email` único (índice ya existe en `ApplicationDbContext`). Si ya existe, retornar `409 Conflict` con payload del participante existente (sin exponer `CodigoAcceso` de otro) o `200` con estado actual según decisión de producto; nunca crear duplicado.
- Vincular `organizador_id` automáticamente desde `Evento.OrganizadorId` (no confiar en cliente). Heredar `organizador_id` para query filters y exportación.
- Respetar estado del evento: registro abierto solo en `borrador`, `programado` y `en_preparacion`; en `en_vivo`/`finalizado`/`archivado`/`cancelado` retornar `409` o `403` (no se puede sumar después del countdown — ver `context/contest.md: Política de acceso`).
- Agregar `GET /api/eventos/{eventoId}/participantes` protegido con JWT de organizador (`Organizador` → solo sus eventos, `PlatformAdmin` → transversal) para listar/buscar participantes por `nombre/email` y filtrar por `consentimiento_comercial`, paginado, y exportable (preparación para `ExportService`).
- Configurar rate limiting por IP para `POST /registro` (20/min configurable, `RATE_LIMIT_PARTICIPANT_REGISTRO`) con `429` + `Retry-After`.
- Middleware/handler `ParticipantAuth` que resuelve `Participante` por código sin interferir con `CurrentOrganizadorAccessor` (dos sistemas de auth paralelos).
- Actualizar tests de integración para usar `CodigoAcceso` en lugar de crear participantes directos en DB.

## Capabilities

### New Capabilities

- `participant-management`: registro público por evento, generación de `CodigoAcceso`, autenticación via código, consulta/actualización `me`, listado/búsqueda por organizador, anti-duplicación y consentimientos según `context/participants.md`.

### Modified Capabilities

- `event-management`: el evento expone si el registro está abierto según su `estado`; el listado de participantes depende del evento y hereda `organizador_id`.
- `data-model`: `Participante` ya existe pero se documenta el uso de `CodigoAcceso` único y la constraint `evento_id + email` única; se añade auditoría de consentimiento (`bases_version`, `consentimiento_version`, `ip_origen`).
- `auth`: se documenta la coexistencia de dos auth: JWT para organizadores y código opaco para participantes (sin Identity), sin mezclar claims.

## No-objetivos

- UI de registro en SvelteKit, QR/landing pública o flujo de favoritos (change `catalog-and-favorites`).
- Banco de preguntas, selección aleatoria o congelación (change `question-bank`).
- Lógica de concurso en tiempo real, SignalR, puntuación o ranking (change `contest-realtime`).
- Exportación a CSV/Excel completa, panel admin UI o gestión de premios (changes `admin-panel-ui` y `winner-and-prizes`).
- Recupero de `CodigoAcceso` por email, 2FA, OAuth, o múltiples códigos por participante para el mismo evento.
- Auditoría completa de consentimientos con tabla separada `Consentimiento` (se deja para segunda etapa; MVP registra en `Participante`).
- Rate limiting por email o fingerprint (solo por IP en MVP).
- Integraciones con email marketing o ecommerce.

## Impact

- **API**: nuevo `ParticipantesController` (`POST /registro`, `GET/PUT /me`, `GET /eventos/{id}/participantes`), nuevo `ParticipantAuthHandler`/`Middleware`, actualización de `Program.cs` (rate limiting, ForwardedHeaders ya existente).
- **Core**: DTOs `RegistroParticipanteRequest`, `ParticipanteResponse`, `ActualizarParticipanteRequest`; interfaz `IParticipanteService`; entidades `Participante` (uso de `CodigoAcceso`, `BasesVersion`, `ConsentimientoVersion` ya mapeadas o añadidas).
- **Infrastructure**: `ApplicationDbContext` (verificar índices únicos `EventoId+Email` y `CodigoAcceso` ya existen, `HasQueryFilter` por `organizador_id` ya filtra), `ParticipanteService` con generación de código, validaciones y transacciones, migraciones si se añaden columnas de auditoría.
- **Tests**: `LiveContestFactory`, `TestData`/`TestAuthHelper` extendidos con helpers de participante, `ParticipantesApiTests`, `MultiTenancy` de participantes.
- **Configuración**: nueva variable `RATE_LIMIT_PARTICIPANT_REGISTRO` en `.env.example` y `docker-compose.yml` (opcional, con default 20).
- **Reuso**: `CurrentOrganizadorAccessor` y query filters existentes para aislamiento; patrón `SeedData` y `AuthService` no se toca.
- **Riesgo**: volumen de participantes (50-2000) — `CodigoAcceso` como índice único + `EventoId+Email` evita colisiones; consultas paginadas.

## Referencias

- `context/participants.md` — mecánica de registro, consentimientos, anti-duplicación y legislación 25.326.
- `context/domain-model.md` — entidad `Participante`, relaciones, multi-tenancy y estados del evento.
- `context/contest.md` — política de acceso cerrada (countdown 1 min, nadie se suma después).
- `context/auth.md` — decisión de no usar Identity para participantes, código opaco por evento.
- `context/roadmap.md` — Change 3, depende de `add-auth`.
- `openspec/specs/data-model/spec.md`, `openspec/specs/event-management/spec.md`, `openspec/specs/auth/spec.md`.
