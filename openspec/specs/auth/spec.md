# auth Specification

## Purpose

Define la autenticacion y autorizacion de organizadores y administradores de plataforma mediante cuentas de ASP.NET Core Identity y tokens JWT, incluyendo el registro publico, el seed inicial, los roles y la resolucion del organizador autenticado para el aislamiento de datos.

## Requirements

### Requirement: Registro publico de organizador

El sistema DEBE permitir que cualquier organizador se registre publicamente en `POST /api/auth/registro` con nombre, slug, email, password y datos de contacto. El registro DEBE crear en una sola operacion atomica la cuenta de usuario y el organizador asociado.

#### Scenario: Registro exitoso
- **WHEN** se envia `POST /api/auth/registro` con nombre, slug unico, email unico y password valida
- **THEN** se crea el organizador y su cuenta, se retorna 201 con el ID del organizador y el email, y el organizador puede iniciar sesion

#### Scenario: Email ya registrado
- **WHEN** se envia `POST /api/auth/registro` con un email que ya tiene cuenta
- **THEN** se retorna 409 Conflict con mensaje de error claro

#### Scenario: Slug ya registrado
- **WHEN** se envia `POST /api/auth/registro` con un slug que ya existe
- **THEN** se retorna 409 Conflict sin crear cuenta ni organizador

#### Scenario: Password invalida
- **WHEN** se envia `POST /api/auth/registro` con password de menos de 8 caracteres o sin numeros
- **THEN** se retorna 400 Bad Request con los requisitos de password

#### Scenario: Fallo parcial evitado
- **WHEN** falla la creacion de la cuenta despues de validar los datos
- **THEN** no queda ningun organizador creado (rollback atomico)

### Requirement: Inicio de sesion

El sistema DEBE permitir iniciar sesion en `POST /api/auth/login` con email y password, y DEBE retornar un token JWT de acceso junto con su fecha de expiracion.

#### Scenario: Login exitoso
- **WHEN** se envia `POST /api/auth/login` con email y password correctos
- **THEN** se retorna 200 con un token JWT valido y la fecha de expiracion

#### Scenario: Credenciales invalidas
- **WHEN** se envia `POST /api/auth/login` con email inexistente o password incorrecta
- **THEN** se retorna 401 Unauthorized sin revelar cual de los dos datos es incorrecto

#### Scenario: Password nunca expuesta
- **WHEN** se inspeccionan las respuestas de registro, login o consulta de usuario
- **THEN** ninguna respuesta incluye la password ni su hash

### Requirement: Bloqueo temporal por intentos fallidos

El sistema DEBE bloquear temporalmente la cuenta durante 15 minutos despues de 5 intentos fallidos consecutivos de login, y DEBE reiniciar el contador tras un login exitoso.

#### Scenario: Bloqueo tras cinco fallos
- **WHEN** se envian 5 intentos de login con password incorrecta para la misma cuenta
- **THEN** la cuenta queda bloqueada por 15 minutos

#### Scenario: Login correcto durante el bloqueo
- **WHEN** se intenta iniciar sesion con la password correcta mientras la cuenta esta bloqueada
- **THEN** se retorna 401 Unauthorized y no se emite token hasta que expire el bloqueo

#### Scenario: Login exitoso reinicia el contador
- **WHEN** un usuario con menos de 5 fallos inicia sesion correctamente
- **THEN** el contador de intentos fallidos vuelve a cero

#### Scenario: Mensaje sin enumeracion
- **WHEN** una cuenta esta bloqueada
- **THEN** la respuesta no revela si el email existe ni el estado de bloqueo

### Requirement: Token JWT con identidad y tenant

El sistema DEBE emitir tokens JWT firmados con expiracion de 1 hora, incluyendo los claims `sub` (usuario), `email`, `role` y, para el rol `Organizador`, `organizador_id`. El sistema NUNCA DEBE aceptar identidad o tenant informados por el cliente fuera del token.

#### Scenario: Acceso con token valido
- **WHEN** se envia una request autenticada con `Authorization: Bearer <token>`
- **THEN** el sistema valida la firma y la expiracion y resuelve la identidad del usuario

#### Scenario: Sin token
- **WHEN** se accede a un endpoint protegido sin cabecera `Authorization`
- **THEN** se retorna 401 Unauthorized

#### Scenario: Token expirado
- **WHEN** se accede a un endpoint protegido con un token vencido
- **THEN** se retorna 401 Unauthorized

#### Scenario: Token con firma invalida
- **WHEN** se accede con un token firmado por una clave desconocida o manipulado
- **THEN** se retorna 401 Unauthorized

#### Scenario: Tenant no viene del cliente
- **WHEN** una request autenticada incluye el header `X-Organizador-Id` o un `organizador_id` distinto al del token
- **THEN** el sistema ignora o rechaza ese valor y usa exclusivamente el `organizador_id` del token

### Requirement: Limite de intentos por IP

El sistema DEBE limitar por direccion IP los intentos de login a 10 por minuto y los de registro a 5 por minuto, con limites configurables, y DEBE retornar 429 Too Many Requests al excederlos.

#### Scenario: Login dentro del limite
- **WHEN** una IP realiza 10 o menos intentos de login en un minuto
- **THEN** las requests se procesan normalmente

#### Scenario: Login por encima del limite
- **WHEN** una IP supera los 10 intentos de login en un minuto
- **THEN** se retorna 429 Too Many Requests con header `Retry-After`

#### Scenario: Registro por encima del limite
- **WHEN** una IP supera los 5 registros en un minuto
- **THEN** se retorna 429 Too Many Requests y no se crea ningun organizador

#### Scenario: Limites configurables
- **WHEN** se ajustan los limites por configuracion
- **THEN** el sistema aplica los nuevos valores sin cambiar codigo

### Requirement: Roles Organizador y PlatformAdmin

El sistema DEBE definir los roles `Organizador` y `PlatformAdmin`. El rol `Organizador` DEBE acceder solo a sus propios datos y el rol `PlatformAdmin` DEBE gestionar organizadores de forma transversal.

#### Scenario: Organizador en gestion de organizadores
- **WHEN** un usuario con rol `Organizador` intenta listar, crear, editar o eliminar organizadores
- **THEN** se retorna 403 Forbidden

#### Scenario: PlatformAdmin en gestion de organizadores
- **WHEN** un usuario con rol `PlatformAdmin` lista organizadores
- **THEN** se retorna la lista completa paginada

#### Scenario: PlatformAdmin sin datos de tenant
- **WHEN** un usuario con rol `PlatformAdmin` intenta leer eventos o participantes
- **THEN** el sistema no le asigna un organizador y no retorna datos de ningun tenant

### Requirement: Organizador inactivo sin acceso

El sistema DEBE rechazar el login de un organizador con `activo = false` y DEBE invalidar sus tokens vigentes en la siguiente request. Al reactivarlo, el acceso se restablece.

#### Scenario: Login de organizador inactivo
- **WHEN** un organizador desactivado intenta iniciar sesion con credenciales correctas
- **THEN** se retorna 401 Unauthorized y no se emite token

#### Scenario: Token previo a la desactivacion
- **WHEN** un organizador es desactivado y usa un token emitido antes de la desactivacion
- **THEN** la siguiente request autenticada se rechaza con 401 Unauthorized

#### Scenario: Reactivacion
- **WHEN** un `PlatformAdmin` reactiva al organizador
- **THEN** el organizador puede volver a iniciar sesion y obtener un token nuevo

### Requirement: Consulta del usuario autenticado

El sistema DEBE exponer `GET /api/auth/me` para que el usuario autenticado consulte su identidad, rol y, si corresponde, los datos basicos de su organizador.

#### Scenario: Usuario autenticado consulta su perfil
- **WHEN** se envia `GET /api/auth/me` con un token valido
- **THEN** se retorna 200 con `id`, `email`, `role` y, para organizadores, `organizador_id` y nombre del organizador

#### Scenario: Consulta sin autenticacion
- **WHEN** se envia `GET /api/auth/me` sin token
- **THEN** se retorna 401 Unauthorized

### Requirement: Politica de password

El sistema DEBE exigir passwords de al menos 8 caracteres que incluyan letras y numeros, y DEBE almacenarlas exclusivamente como hash mediante ASP.NET Core Identity (PBKDF2).

#### Scenario: Password demasiado corta
- **WHEN** se registra un organizador con password de 7 caracteres o menos
- **THEN** se retorna 400 Bad Request indicando el minimo de 8 caracteres

#### Scenario: Password sin numeros
- **WHEN** se registra un organizador con password que solo contiene letras
- **THEN** se retorna 400 Bad Request indicando que debe incluir numeros

#### Scenario: Password almacenada como hash
- **WHEN** se inspecciona la base de datos
- **THEN** la password no aparece en texto plano y solo existe su hash

### Requirement: Seed inicial idempotente

El sistema DEBE crear, solo cuando no existan usuarios, un organizador de prueba y un admin de plataforma, y DEBE permitir sobrescribir sus credenciales mediante configuracion.

#### Scenario: Base vacia
- **WHEN** la aplicacion inicia con la base sin usuarios
- **THEN** se crean el organizador de prueba y el admin de plataforma con sus roles y el organizador asociado

#### Scenario: Reinicio sin duplicados
- **WHEN** la aplicacion se reinicia con los seeds ya creados
- **THEN** no se duplican usuarios, organizadores ni roles

#### Scenario: Credenciales configurables
- **WHEN** se definen credenciales de seed por variables de entorno
- **THEN** el seed usa esas credenciales en lugar de los valores por defecto

### Requirement: Resolucion del organizador autenticado

El sistema DEBE resolver el organizador actual a partir del claim `organizador_id` del token. Si el claim no existe, el sistema DEBE tratar la sesion como sin tenant y no retornar datos de ningun organizador.

#### Scenario: Organizador autenticado
- **WHEN** un usuario con claim `organizador_id` consulta datos multi-tenant
- **THEN** las consultas se filtran automaticamente por ese organizador

#### Scenario: Claim ausente
- **WHEN** un usuario sin claim `organizador_id` consulta datos multi-tenant
- **THEN** no se retorna ningun registro de ningun organizador
