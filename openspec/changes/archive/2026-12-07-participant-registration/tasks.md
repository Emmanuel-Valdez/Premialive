## 1. Modelo y DTOs

- [x] 1.1 Crear DTOs `RegistroParticipanteRequest` (nombre, email, telefono opcional, bases_aceptadas, bases_version, consentimiento_comercial opcional, consentimiento_version), `ParticipanteResponse` y `ActualizarParticipanteRequest` con DataAnnotations (`[Required]`, `[EmailAddress]`, `bases_aceptadas == true`); verificar que el build compila y que validaciones rechazan email inválido o bases false con 400.
- [x] 1.2 Verificar `Participante` en `ApplicationDbContext`: índices únicos `EventoId+Email` y `CodigoAcceso` ya existen, `OrganizadorId` con query filter, y añadir columnas de auditoría (`BasesVersion`, `ConsentimientoVersion`, `ConsentimientoFecha`, `IpOrigen`, `UserAgent`) si no existen; generar migración `AddParticipantRegistration` si hubo cambios y verificar que `dotnet ef migrations add` no altera tablas de organizadores/eventos.

## 2. Servicio de participantes

- [x] 2.1 Implementar `IParticipanteService`/`ParticipanteService` con `RegistroAsync(eventoId, request, ip, userAgent, ct)`: validar evento existe y está en `borrador`/`programado`/`en_preparacion`, heredar `organizador_id` del evento, detectar duplicado `evento_id+email` (409), generar `CodigoAcceso` único (GUID/base64url 32+ chars, reintentar si colisiona por índice único), persistir con auditoría y retornar `ParticipanteResponse` con código solo en registro; verificar con test de registro exitoso y duplicado.
- [x] 2.2 Implementar `ObtenerPorCodigoAsync(codigo, ct)` y `ActualizarAsync(codigo, request, ip, ct)`: lookup por `CodigoAcceso` con índice único (sin query filter), validar código presente, actualizar solo `nombre`/`telefono`/`consentimiento_comercial` (email inmutable), registrar `consentimiento_fecha`/`ip`; verificar que sin código retorna null y con código válido retorna datos propios.
- [x] 2.3 Implementar `ListarPorEventoAsync(eventoId, buscar, consentimientoComercial, page, pageSize, organizadorIdClaim, esPlatformAdmin, ct)`: validar ownership del evento (`evento.OrganizadorId == claim` o PlatformAdmin), filtrar por `buscar` (nombre/email) y `consentimiento_comercial`, paginar, no exponer `CodigoAcceso` en listado, usar `HasQueryFilter` para tenant; verificar que cross-tenant retorna 404 y que listado filtra correctamente.

## 3. Autenticación y controladores

- [x] 3.1 Crear autenticación de participante via código opaco: handler `ParticipantCode` que lee `X-Participant-Code` o `?codigo=`, resuelve `Participante` por `CodigoAcceso` (AsNoTracking, IgnoreQueryFilters), setea `ClaimsPrincipal` con `participante_id`/`evento_id`, y registra esquema sin interferir JWT; verificar que `GET /api/participantes/me` sin código da 401 y con código válido da 200.
- [x] 3.2 Crear `ParticipantesController` con `POST /api/eventos/{eventoId}/participantes/registro` (AllowAnonymous, RateLimit `ParticipanteRegistro`), `GET /api/participantes/me` y `PUT /api/participantes/me` (requiere ParticipantCode), y `GET /api/eventos/{eventoId}/participantes` (`[Authorize]` JWT, valida ownership y delega a servicio); verificar con tests que estados `en_vivo` bloquean registro (409) y que listado requiere JWT.
- [x] 3.3 Configurar `Program.cs`: registrar `AddAuthentication().AddScheme<ParticipantCode>()`, `AddRateLimiter` policy `ParticipanteRegistro` (20/min, configurable `RATE_LIMIT_PARTICIPANT_REGISTRO`, 429 + Retry-After), mantener `UseForwardedHeaders` antes de limiter, y documentar coexistencia JWT (organizador) + código (participante); verificar que build compila y que `dotnet build` no rompe JWT existente.

## 4. Configuración y documentación

- [x] 4.1 Documentar y agregar `RATE_LIMIT_PARTICIPANT_REGISTRO` en `.env.example` (default 20) y `docker-compose.yml` (api.environment), actualizar `README.md` con sección de registro de participantes (endpoints, CodigoAcceso, consentimientos); verificar que `docker compose config` resuelve y que `dotnet build` no requiere cambios en otros contenedores.

## 5. Tests

- [x] 5.1 Actualizar `LiveContestFactory` y `TestData`/`TestAuthHelper` con helpers de participante: `RegistrarParticipanteAsync(eventoId, email)`, `CrearClienteParticipante(codigo)`, `ListarParticipantesComoOrganizador(eventoId)`; verificar que `dotnet test` compila y que helpers se usan en todos los tests nuevos.
- [x] 5.2 Agregar `ParticipantesApiTests` cubriendo registro 201/400/404/409, CodigoAcceso único, estado de evento bloqueante, auth via header y query (200/401), actualización `PUT /me` (200/401), y rate limiting 429 con Retry-After; verificar que la suite nueva pasa con `dotnet test`.
- [x] 5.3 Agregar `ParticipantesMultiTenancyTests` y actualizar `FlujoCompletoTests`: dos organizadores con eventos distintos, cada uno solo lista sus participantes, cross-tenant 404, mismo email en eventos distintos permite duplicado, y flujo `registrar organizador -> crear evento -> registrar participante -> GET /me -> PUT /me -> listar como organizador`; verificar que toda la suite pasa.

## 6. Verificación final

- [x] 6.1 Verificación: `dotnet build api/LiveContest.sln`, `dotnet test api/LiveContest.sln` (44+ nuevos), `docker compose config` resuelve `RATE_LIMIT_PARTICIPANT_REGISTRO`, y smoke manual contra InMemory: registrar participante (201 + codigo), re-registrar mismo email (409), GET /me con código (200), sin código (401), con código inválido (401), PUT /me actualiza, listar como organizador propietario (200) y como otro organizador (404), y registrar en evento en_vivo (409).
