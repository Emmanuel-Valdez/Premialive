# Autenticacion y Autorizacion

## Decisiones resueltas

### Organizadores (tiendas/empresas)

**Modelo:**
- Cuenta unica por organizador (no multiples usuarios por organizador)
- Email + password con hash (ASP.NET Core Identity)
- JWT Bearer tokens para API
- Flujo de registro publico (cualquier organizador puede registrarse)
- El primer organizador se crea con seed en la base de datos

**Password hashing:**
- ASP.NET Core Identity (PBKDF2 por defecto, muy seguro)
- Sin 2FA por ahora (se puede agregar despues si crece la plataforma)

**Autorizacion:**
- Roles basicos: `Organizador` (accede solo a sus datos)
- Claims en JWT: `organizador_id`, `email`, `role`
- Multi-tenancy: cada organizador solo ve sus propios datos (filter por `organizador_id`)

### Admin de plataforma

**Modelo:**
- Mismo sistema de Identity pero con rol `PlatformAdmin`
- El primer admin se crea con seed (igual que el primer organizador)
- Acceso transversal a todos los organizadores (solo para soporte y gestion)

**Autorizacion:**
- Rol: `PlatformAdmin`
- Claims: `role: PlatformAdmin`
- Puede ver/gestionar todos los organizadores (pero no datos de participantes de otros organizadores, salvo soporte)

### Participantes

**Modelo:**
- **NO tienen cuenta permanente**
- Se registran por evento con: nombre, email, telefono (opcional)
- Se genera un `CodigoAcceso` unico (token) por evento
- Autenticacion via ese codigo, no password
- Despues del evento, no tienen "cuenta" que persista

**Autorizacion:**
- Tabla `Participante` con campo `CodigoAcceso` (token unico)
- Se autentican enviando el codigo en el header o query param
- Solo pueden ver/modificar sus propios datos (respuestas, favoritos)
- Sin JWT, sin Identity framework (mas simple, no necesitan cuenta permanente)

## Implementacion tecnica

### Para organizadores y admins

**Stack:**
- ASP.NET Core Identity (built-in)
- Entity Framework Core para persistencia de usuarios
- JWT Bearer tokens para API
- Tablas de Identity en PostgreSQL (AspNetUsers, AspNetRoles, etc.)

**Endpoints:**
- `POST /api/auth/registro` - Registro de nuevo organizador
- `POST /api/auth/login` - Login, retorna JWT
- `POST /api/auth/refresh` - Refresh token (opcional, para sesiones largas)
- `POST /api/auth/logout` - Invalidar token (opcional, tokens son stateless)
- `GET /api/auth/me` - Obtener datos del usuario autenticado

**Flujo:**
1. Organizador se registra con email + password
2. Hace login, recibe JWT
3. Incluye JWT en header `Authorization: Bearer <token>` en cada request
4. API valida token, extrae `organizador_id` del claim
5. Query filters de EF Core filtran automaticamente por `organizador_id`

### Para participantes

**Stack:**
- Tabla `Participante` con campo `CodigoAcceso` (GUID o token unico)
- Sin Identity framework
- Autenticacion simple via codigo

**Endpoints:**
- `POST /api/participantes/registro` - Registro en un evento, retorna `CodigoAcceso`
- `GET /api/participantes/me?codigo={codigo}` - Obtener datos del participante
- `PUT /api/participantes/me?codigo={codigo}` - Actualizar datos del participante

**Flujo:**
1. Participante se registra en un evento (nombre, email, telefono)
2. Sistema genera `CodigoAcceso` unico (ej: GUID)
3. Participante recibe el codigo (por email o lo guarda)
4. Incluye el codigo en cada request (header `X-Participant-Code` o query param)
5. API valida el codigo, busca al participante
6. Solo puede ver/modificar sus propios datos

## Seed inicial

Al iniciar la aplicacion por primera vez:
1. Crear un organizador de prueba (ej: `organizador@test.com` / `Password123!`)
2. Crear un admin de plataforma (ej: `admin@livecontest.com` / `AdminPass123!`)
3. Estos seeds solo se ejecutan si la base de datos esta vacia

## Riesgos y consideraciones

### Seguridad

**Riesgo:** Passwords debiles
**Mitigacion:** Validar fortaleza de password en registro (minimo 8 caracteres, letras y numeros)

**Riesgo:** Tokens JWT robados
**Mitigacion:** Usar HTTPS siempre, tokens con expiracion corta (1 hora), refresh tokens opcionales

**Riesgo:** Codigo de participante adivinado
**Mitigacion:** Usar GUIDs o tokens largos (256 bits), no secuencias predecibles

### Performance

**Riesgo:** Validacion de JWT en cada request es costosa
**Mitigacion:** JWT es stateless, validacion es rapida (solo verifica firma). No requiere lookup en DB.

**Riesgo:** Busqueda de participante por codigo en cada request
**Mitigacion:** Indice en `CodigoAcceso`, cache en memoria si es necesario

### Escalabilidad

**Riesgo:** Si crece la plataforma, puede necesitar 2FA o OAuth
**Mitigacion:** ASP.NET Core Identity soporta 2FA y providers externos (Google, etc.). Se puede agregar despues.

**Riesgo:** Si hay muchos participantes, la tabla `Participante` puede crecer mucho
**Mitigacion:** Indice en `EventoId` + `CodigoAcceso`, particion por evento si es necesario

## Que NO incluye MVP

- 2FA (Two-Factor Authentication)
- OAuth/external providers (Google, Facebook, etc.)
- Recuperacion de password por email (se puede agregar despues)
- multiples usuarios por organizador
- Permisos granulares (ej: "solo puede ver participantes, no editar")
- Auditoria de acciones (quien hizo que, cuando)

## Que se puede agregar despues

- 2FA para organizadores (si manejan datos mas sensibles)
- OAuth (login con Google, etc.)
- Recuperacion de password por email
- multiples usuarios por organizador con roles granulares
- Auditoria de acciones
- Rate limiting por usuario (ademas del global)
