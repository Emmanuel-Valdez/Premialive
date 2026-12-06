# organizer-management Specification

## Purpose

Provee la API para gestion de organizadores (CRUD), estableciendo la base del sistema multi-tenancy con isolation de datos. Cada organizador representa una tienda, empresa, o entidad que puede crear y gestionar sus propios concursos.

## Requirements

### Requirement: Desactivar y reactivar organizador

El sistema DEBE permitir a un `PlatformAdmin` desactivar y reactivar organizadores mediante `PATCH /api/organizadores/{id}/activo`. Todo organizador nuevo se crea activo, y uno inactivo no puede iniciar sesion ni usar tokens vigentes.

#### Scenario: Desactivacion exitosa
- **WHEN** un `PlatformAdmin` envia PATCH `/api/organizadores/{id}/activo` con `{ "activo": false }`
- **THEN** el organizador queda inactivo y se retorna 200 con `activo: false`

#### Scenario: Reactivacion exitosa
- **WHEN** un `PlatformAdmin` envia PATCH `/api/organizadores/{id}/activo` con `{ "activo": true }`
- **THEN** el organizador queda activo y se retorna 200 con `activo: true`

#### Scenario: Rol Organizador
- **WHEN** un usuario con rol `Organizador` intenta desactivar o reactivar un organizador
- **THEN** se retorna 403 Forbidden

#### Scenario: Organizador inexistente
- **WHEN** se intenta desactivar o reactivar un organizador que no existe
- **THEN** se retorna 404 Not Found

### Requirement: Crear organizador

El sistema DEBE crear organizadores exclusivamente mediante el registro publico `POST /api/auth/registro`, que crea de forma atomica el organizador y su cuenta de Identity. El endpoint `POST /api/organizadores` deja de existir como via de creacion.

#### Scenario: Creacion exitosa
- **WHEN** se envia `POST /api/auth/registro` con datos validos (nombre, slug, email, password, contacto)
- **THEN** se crea el organizador con su cuenta asociada, se retorna el ID generado y el slug es unico

#### Scenario: Slug duplicado
- **WHEN** se intenta registrar un organizador con un slug que ya existe
- **THEN** se retorna 409 Conflict con mensaje de error claro

#### Scenario: Ruta de creacion legacy
- **WHEN** se envia `POST /api/organizadores`
- **THEN** se retorna 405 Method Not Allowed y no se crea ningun organizador

#### Scenario: Datos invalidos
- **WHEN** se envian datos invalidos (nombre vacio, slug con caracteres invalidos, email invalido)
- **THEN** se retorna 400 Bad Request con detalles de validacion

### Requirement: Listar organizadores

El sistema DEBE permitir listar todos los organizadores con paginacion y busqueda basica, exclusivamente al rol `PlatformAdmin`.

#### Scenario: Listado sin filtros
- **WHEN** un `PlatformAdmin` autenticado envia GET `/api/organizadores`
- **THEN** se retorna lista paginada de organizadores (default: 20 por pagina)

#### Scenario: Busqueda por nombre
- **WHEN** un `PlatformAdmin` envia GET `/api/organizadores?buscar=ukiyo`
- **THEN** se retornan solo organizadores cuyo nombre o slug contengan "ukiyo"

#### Scenario: Paginacion
- **WHEN** un `PlatformAdmin` envia GET `/api/organizadores?page=2&pageSize=10`
- **THEN** se retornan 10 organizadores de la pagina 2

#### Scenario: Rol Organizador
- **WHEN** un usuario con rol `Organizador` envia GET `/api/organizadores`
- **THEN** se retorna 403 Forbidden

#### Scenario: Sin autenticacion
- **WHEN** se envia GET `/api/organizadores` sin token
- **THEN** se retorna 401 Unauthorized

### Requirement: Obtener organizador por ID

El sistema DEBE permitir obtener los detalles de un organizador especifico por su ID al rol `PlatformAdmin`. Un organizador consulta sus propios datos basicos mediante `GET /api/auth/me`.

#### Scenario: Organizador existente
- **WHEN** un `PlatformAdmin` envia GET `/api/organizadores/{id}` con un ID valido
- **THEN** se retornan los detalles completos del organizador

#### Scenario: Organizador inexistente
- **WHEN** un `PlatformAdmin` envia GET `/api/organizadores/{id}` con un ID que no existe
- **THEN** se retorna 404 Not Found

#### Scenario: Rol Organizador
- **WHEN** un usuario con rol `Organizador` envia GET `/api/organizadores/{id}`
- **THEN** se retorna 403 Forbidden, incluso si el ID es el de su propio organizador

### Requirement: Actualizar organizador

El sistema DEBE permitir actualizar los datos de un organizador existente exclusivamente al rol `PlatformAdmin`.

#### Scenario: Actualizacion exitosa
- **WHEN** un `PlatformAdmin` envia PUT `/api/organizadores/{id}` con datos validos
- **THEN** se actualiza el organizador y se retorna 200 con los datos actualizados

#### Scenario: Slug duplicado al actualizar
- **WHEN** se intenta cambiar el slug a uno que ya existe en otro organizador
- **THEN** se retorna 409 Conflict

#### Scenario: Organizador inexistente
- **WHEN** se intenta actualizar un organizador que no existe
- **THEN** se retorna 404 Not Found

#### Scenario: Rol Organizador
- **WHEN** un usuario con rol `Organizador` envia PUT `/api/organizadores/{id}`
- **THEN** se retorna 403 Forbidden

### Requirement: Eliminar organizador

El sistema DEBE permitir eliminar un organizador solo si no tiene eventos asociados y exclusivamente al rol `PlatformAdmin`. La eliminacion DEBE eliminar tambien la cuenta de Identity asociada para evitar logins huerfanos.

#### Scenario: Eliminacion exitosa
- **WHEN** un `PlatformAdmin` envia DELETE `/api/organizadores/{id}` y el organizador no tiene eventos
- **THEN** se eliminan el organizador y su cuenta, y se retorna 204 No Content

#### Scenario: Organizador con eventos
- **WHEN** se intenta eliminar un organizador que tiene eventos asociados
- **THEN** se retorna 409 Conflict con mensaje indicando que tiene eventos asociados

#### Scenario: Organizador inexistente
- **WHEN** se intenta eliminar un organizador que no existe
- **THEN** se retorna 404 Not Found

#### Scenario: Rol Organizador
- **WHEN** un usuario con rol `Organizador` envia DELETE `/api/organizadores/{id}`
- **THEN** se retorna 403 Forbidden

### Requirement: Validacion de datos

El sistema DEBE validar todos los datos de entrada antes de procesarlos.

#### Scenario: Nombre requerido
- **WHEN** se envia un organizador sin nombre
- **THEN** se retorna 400 con error de validacion "El nombre es requerido"

#### Scenario: Slug con formato valido
- **WHEN** se envia un slug con caracteres invalidos (espacios, especiales)
- **THEN** se retorna 400 con error de validacion "El slug solo puede contener letras minusculas, numeros y guiones"

#### Scenario: Email de contacto valido
- **WHEN** se envia un email de contacto con formato invalido
- **THEN** se retorna 400 con error de validacion "El email no tiene formato valido"

### Requirement: Respuestas en formato JSON

El sistema DEBE retornar todas las respuestas en formato JSON con estructura consistente.

#### Scenario: Respuesta exitosa
- **WHEN** se realiza una operacion exitosa
- **THEN** la respuesta incluye los datos en formato JSON con Content-Type: application/json

#### Scenario: Respuesta de error
- **WHEN** ocurre un error
- **THEN** la respuesta incluye un objeto JSON con `error`, `message`, y `details` (si aplica)

#### Scenario: Estructura consistente
- **WHEN** se inspeccionan las respuestas
- **THEN** todas siguen la misma estructura (data para exito, error para fallos)
