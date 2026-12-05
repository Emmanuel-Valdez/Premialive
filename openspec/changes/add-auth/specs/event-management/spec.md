## ADDED Requirements

### Requirement: Autenticacion obligatoria en endpoints de eventos

El sistema DEBE exigir un token JWT valido en todos los endpoints de `api/eventos`. El organizador propietario se DEBE resolver desde el claim `organizador_id`, nunca desde el cuerpo o query string de la request.

#### Scenario: Request valida
- **WHEN** un organizador autenticado envia una request a `api/eventos`
- **THEN** el sistema usa el `organizador_id` del token para todas las operaciones

#### Scenario: Sin token
- **WHEN** se envia cualquier request a `api/eventos` sin token
- **THEN** se retorna 401 Unauthorized

#### Scenario: Rol PlatformAdmin
- **WHEN** un usuario `PlatformAdmin` sin `organizador_id` intenta acceder a `api/eventos`
- **THEN** no se retorna ningun evento de ningun organizador

#### Scenario: Intento de acceso cruzado
- **WHEN** un organizador intenta obtener, modificar o eliminar un evento de otro organizador
- **THEN** se retorna 404 Not Found

## MODIFIED Requirements

### Requirement: Crear evento

El sistema DEBE permitir a un organizador autenticado crear un nuevo evento con nombre, slug, fecha/hora, duracion, configuracion visual, y reglas basicas. El organizador propietario se toma del token; el `organizador_id` del cuerpo, si se envia, DEBE coincidir con el del token.

#### Scenario: Creacion exitosa
- **WHEN** un organizador autenticado envia POST `/api/eventos` con datos validos (nombre, slug, fecha_hora) y un `organizador_id` igual al de su token
- **THEN** se crea el evento en estado "borrador", se retorna 201 con el ID generado

#### Scenario: Slug duplicado dentro del mismo organizador
- **WHEN** se intenta crear un evento con un slug que ya existe para ese organizador
- **THEN** se retorna 409 Conflict

#### Scenario: Slug permitido en diferentes organizadores
- **WHEN** dos organizadores diferentes crean eventos con el mismo slug
- **THEN** ambos se crean exitosamente (el slug es unico por organizador, no global)

#### Scenario: Organizador inexistente
- **WHEN** se envia un `organizador_id` que no corresponde a ningun organizador registrado
- **THEN** se retorna 400 Bad Request

#### Scenario: Organizador distinto al del token
- **WHEN** se envia un `organizador_id` que no coincide con el claim del token
- **THEN** se retorna 400 Bad Request y no se crea el evento

#### Scenario: Datos invalidos
- **WHEN** se envian datos invalidos (nombre vacio, fecha en el pasado, duracion <= 0)
- **THEN** se retorna 400 Bad Request con detalles de validacion

### Requirement: Listar eventos

El sistema DEBE permitir a un organizador autenticado listar exclusivamente sus propios eventos, con filtros por estado y busqueda por nombre. El filtro por organizador DEBE salir del token; un `organizador_id` distinto en la query no DEBE revelar datos de otro organizador.

#### Scenario: Listado de todos los eventos
- **WHEN** un organizador autenticado envia GET `/api/eventos`
- **THEN** se retorna la lista paginada de todos sus eventos

#### Scenario: Filtrar por organizador
- **WHEN** un organizador envia GET `/api/eventos?organizador_id=<su_id>`
- **THEN** se retornan solo eventos de ese organizador

#### Scenario: Filtro por otro organizador
- **WHEN** un organizador envia GET `/api/eventos?organizador_id=<otro_id>`
- **THEN** se retorna una lista vacia, sin datos del otro organizador

#### Scenario: Filtrar por estado
- **WHEN** se envia GET `/api/eventos?estado=borrador`
- **THEN** se retornan solo eventos propios en estado "borrador"

#### Scenario: Busqueda por nombre
- **WHEN** se envia GET `/api/eventos?buscar=navidad`
- **THEN** se retornan eventos propios cuyo nombre contenga "navidad"

#### Scenario: Paginacion
- **WHEN** se envia GET `/api/eventos?page=2&pageSize=10`
- **THEN** se retornan 10 eventos propios de la pagina 2
