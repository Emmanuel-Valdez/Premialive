# catalog-and-favorites Specification

## Purpose

Habilitar la galería de elementos por organizador (CRUD, filtros, importación CSV, imágenes por URL externa, orden y estado), el flag `catalogo_habilitado` por evento, la selección de exactamente 3 favoritos ordenados por participante con snapshot inmutable y bloqueo server-authoritative, y las métricas comerciales ponderadas (impresiones, clics, votos 1ra/2da/3ra, popularidad 3/2/1) con export, aislado por `organizador_id` según `context/catalog.md` y `context/domain-model.md`.

## Requirements

### Requirement: CRUD de elementos por organizador

El sistema DEBE permitir a un organizador autenticado con JWT gestionar su galería via `/api/elementos` (POST, GET, GET/{id}, PUT/{id}, DELETE/{id}) aislado por `organizador_id` del token, paginado y con validaciones de `nombre`, `precio/moneda`, `enlace_ext`, `categoria`, `posicion`, `estado` e `imagenes`.

#### Scenario: Creación exitosa
- **WHEN** se envía `POST /api/elementos` con JWT organizador A y body `{ nombre:"Remera Ukiyo", descripcion:"Algodón", precio: 10000, moneda:"ARS", enlace_externo:"https://tienda.com/p/1", categoria:"remeras", posicion:1, estado:"activo", imagenes:["https://cdn.com/img1.webp"] }`
- **THEN** se crea el elemento con `organizador_id` del token y se retorna `201` con `id`, `organizador_id`, `nombre`, `descripcion`, `precio`, `moneda`, `enlace_ext`, `categoria`, `posicion`, `estado`, `imagenes` y `created_at`

#### Scenario: Validación nombre requerido
- **WHEN** se envía `POST /api/elementos` sin `nombre` o con `nombre` vacío
- **THEN** se retorna `400` con error de validación y no se crea

#### Scenario: Validación precio/moneda acoplados
- **WHEN** se envía `precio: 100` sin `moneda` o `moneda: "ARS"` sin `precio` o `precio: -5`
- **THEN** se retorna `400` con error `precio_invalido` o `moneda_invalida`

#### Scenario: Validación URL
- **WHEN** se envía `enlace_externo: "not-a-url"` o `imagenes: ["ftp://..."]`
- **THEN** se retorna `400` con error de URL

#### Scenario: Listado paginado del catálogo propio
- **WHEN** se envía `GET /api/elementos?page=1&pageSize=20` con JWT organizador A que tiene 5 elementos
- **THEN** se retorna `200` con lista paginada de solo 5 elementos de A ordenados por `posicion ASC`

#### Scenario: Obtener, actualizar y eliminar propio
- **WHEN** se envía `GET /api/elementos/{id}`, `PUT /api/elementos/{id}` con `nombre` actualizado, o `DELETE /api/elementos/{id}` sobre elemento propio
- **THEN** se retorna `200` (GET/PUT) o `204` (DELETE) y los cambios se persisten

#### Scenario: Cross-tenant
- **WHEN** organizador B intenta `GET/PUT/DELETE /api/elementos/{id}` de un elemento de A
- **THEN** se retorna `404 Not Found` (no `403`)

#### Scenario: Sin JWT
- **WHEN** se envía cualquier request a `/api/elementos` sin token
- **THEN** se retorna `401 Unauthorized`

#### Scenario: PlatformAdmin transversal
- **WHEN** un `PlatformAdmin` lista o lee cualquier elemento
- **THEN** se retorna el elemento sin filtro de tenant (usa `IgnoreQueryFilters`)

### Requirement: Filtros y búsqueda de elementos

El sistema DEBE permitir filtrar y buscar en `GET /api/elementos` por `buscar` (nombre/descripción/categoría), `categoria` y `estado`, combinables y case-insensitive.

#### Scenario: Filtro por categoría
- **WHEN** se envía `GET /api/elementos?categoria=remeras`
- **THEN** se retornan solo elementos de ese organizador con `categoria=remeras`

#### Scenario: Filtro por estado
- **WHEN** se envía `GET /api/elementos?estado=activo`
- **THEN** se retornan solo elementos con `estado=activo`

#### Scenario: Búsqueda por texto
- **WHEN** se envía `GET /api/elementos?buscar=algodon`
- **THEN** se retornan elementos cuyo `nombre`, `descripcion` o `categoria` contengan "algodon" case-insensitive

#### Scenario: Filtro combinado
- **WHEN** se envía `GET /api/elementos?categoria=remeras&estado=activo&buscar=ukiyo`
- **THEN** se retornan solo los que cumplen todos los filtros

### Requirement: Importación masiva de elementos via CSV

El sistema DEBE permitir importar elementos masivamente via `POST /api/elementos/import` con `multipart/form-data` (`file` CSV), validando por fila y retornando resumen con errores sin abortar todo el lote.

#### Scenario: Importación válida
- **WHEN** se envía `POST /api/elementos/import` con CSV de 2 filas válidas `nombre,descripcion,precio,moneda,enlace_externo,categoria,posicion,estado,imagenes` con `imagenes` pipe-separated `https://cdn.com/a.webp|https://cdn.com/b.webp`
- **THEN** se crean 2 elementos del organizador y se retorna `200 { total:2, creados:2, errores:[] }`

#### Scenario: Fila inválida reportada
- **WHEN** se envía CSV con 1 fila válida y 1 fila sin `nombre` o con `precio` no numérico
- **THEN** se crea 1 elemento y se retorna `200 { total:2, creados:1, errores:[{fila:2,motivo:"nombre_requerido"}] }`

#### Scenario: MIME o tamaño inválido
- **WHEN** se envía archivo no CSV o >2MB o >1000 filas
- **THEN** se retorna `400` con error `formato_invalido` o `archivo_muy_grande`

### Requirement: Flag catalogo_habilitado por evento

El sistema DEBE permitir configurar si un evento usa catálogo via `Evento.CatalogoHabilitado` (`catalogo_habilitado` en API), solo editable en `borrador`/`programado`, y exponerlo en el evento.

#### Scenario: Crear evento con catálogo habilitado
- **WHEN** se envía `POST /api/eventos` con `catalogo_habilitado: true` y JWT organizador
- **THEN** se crea el evento con `catalogo_habilitado=true` y `GET /api/eventos/{id}` lo expone

#### Scenario: Toggle en estado no permitido
- **WHEN** se intenta `PUT /api/eventos/{id}` con `catalogo_habilitado:false` sobre evento en `en_preparacion` o `en_vivo`
- **THEN** se retorna `409` con `evento_no_disponible`

#### Scenario: Catálogo deshabilitado omite favoritos
- **WHEN** un evento tiene `catalogo_habilitado=false`
- **THEN** el flujo de participante no requiere favoritos y `POST /api/participantes/me/favoritos` retorna `409 catalogo_no_habilitado`

### Requirement: Catálogo público para participante

El sistema DEBE permitir a un participante autenticado via `CodigoAcceso` listar el catálogo activo del organizador de su evento.

#### Scenario: Listar catálogo con código válido
- **WHEN** un participante con `X-Participant-Code` válido envía `GET /api/eventos/{eventoId}/catalogo` donde `eventoId` es su evento y `catalogo_habilitado=true`
- **THEN** se retorna `200` con lista paginada de elementos `activos` del organizador del evento, con filtros `buscar`/`categoria` y orden por `posicion`

#### Scenario: Código inválido
- **WHEN** se envía `GET /api/eventos/{eventoId}/catalogo` sin código o con código de otro evento
- **THEN** se retorna `401` o `404` y no se exponen elementos

#### Scenario: Cross-tenant en catálogo público
- **WHEN** participante del organizador A intenta listar catálogo de evento del organizador B
- **THEN** se retorna `404`

### Requirement: Selección de 3 favoritos ordenados con snapshot

El sistema DEBE permitir a un participante con `CodigoAcceso` seleccionar exactamente 3 favoritos ordenados via `POST /api/participantes/me/favoritos` con snapshot inmutable, reemplazarlos antes del bloqueo, y listarlos.

#### Scenario: Selección exitosa
- **WHEN** un participante de un evento con `catalogo_habilitado=true` en `borrador` envía `POST /api/participantes/me/favoritos` con `{ elemento_ids: [10,20,30] }` donde los 3 existen y pertenecen al organizador del evento
- **THEN** se crean 3 registros `Favorito` con `posicion 1,2,3`, `evento_id` del participante, `elemento_snapshot` con `nombre` e `imagen_principal` al momento, y se retorna `201` con lista ordenada

#### Scenario: Cantidad inválida
- **WHEN** se envía `elemento_ids` con 2 o 4 ids o con duplicados
- **THEN** se retorna `400` con `favoritos_invalidos` (exactamente 3 distintos)

#### Scenario: Elemento no encontrado o de otro organizador
- **WHEN** se envía un `elemento_id` inexistente o que pertenece a otro organizador
- **THEN** se retorna `404`

#### Scenario: Elemento inactivo
- **WHEN** se intenta seleccionar un elemento con `estado=inactivo`
- **THEN** se retorna `400` con `elemento_no_disponible`

#### Scenario: Reemplazo antes de bloqueo
- **WHEN** se envía `POST /me/favoritos` por segunda vez antes de `en_preparacion`
- **THEN** se reemplazan los 3 previos (se borran y se crean 3 nuevos con nuevo orden)

#### Scenario: Listar favoritos propios
- **WHEN** se envía `GET /api/participantes/me/favoritos` con código válido
- **THEN** se retorna `200` con lista de 3 ordenada por `posicion`, cada item con `elemento_id`, `posicion`, `elemento_snapshot`

#### Scenario: Cross-tenant en favoritos
- **WHEN** participante de evento A intenta usar `elemento_id` de organizador B
- **THEN** se retorna `404`

### Requirement: Snapshot inmutable de favoritos

El sistema DEBE conservar el snapshot del elemento al momento de seleccionar favoritos, aunque el elemento se modifique o elimine después.

#### Scenario: Edición posterior no afecta snapshot
- **WHEN** el organizador edita `PUT /api/elementos/{id}` cambiando `nombre` de "Remera A" a "Remera B" después de que un participante lo seleccionó como favorito
- **THEN** `GET /api/participantes/me/favoritos` sigue mostrando `snapshot.nombre = "Remera A"` (original)

#### Scenario: Eliminación no borra favorito
- **WHEN** el organizador elimina `DELETE /api/elementos/{id}` un elemento que era favorito de un participante
- **THEN** el favorito permanece con `elemento_id` null (SET NULL) pero `elemento_snapshot` intacto y se sigue listando

### Requirement: Bloqueo server-authoritative de favoritos

El sistema DEBE bloquear toda creación o modificación de favoritos cuando el evento pasa a `en_preparacion`, `en_vivo`, `finalizado`, `archivado` o `cancelado`, y cuando `catalogo_habilitado=false`.

#### Scenario: Bloqueo automático al pasar a en_preparacion
- **WHEN** el organizador envía `PATCH /api/eventos/{id}/estado` con `{"estado":"en_preparacion"}` y luego un participante intenta `POST /api/participantes/me/favoritos`
- **THEN** se retorna `409` con `favoritos_bloqueados` y no se modifica nada

#### Scenario: Bloqueo en en_vivo y estados finales
- **WHEN** se intenta `POST`, `DELETE` o re-seleccionar favoritos con evento en `en_vivo`, `finalizado`, `archivado` o `cancelado`
- **THEN** se retorna `409 favoritos_bloqueados`

#### Scenario: Catálogo no habilitado bloquea
- **WHEN** se intenta `POST /api/participantes/me/favoritos` con evento `catalogo_habilitado=false`
- **THEN** se retorna `409 catalogo_no_habilitado`

### Requirement: Tracking de impresiones y clics

El sistema DEBE permitir registrar impresiones de ficha y clics en enlace externo por participante/elemento/evento y contabilizarlos para métricas.

#### Scenario: Registrar impresión
- **WHEN** un participante con código válido envía `POST /api/participantes/me/elementos/{elementoId}/impresion` para un elemento de su evento
- **THEN** se registra la impresión y se retorna `204`; un segundo POST del mismo participante+elemento es idempotente (no duplica si se usa unique constraint)

#### Scenario: Registrar click
- **WHEN** se envía `POST /api/participantes/me/elementos/{elementoId}/click`
- **THEN** se registra el click y se retorna `204`

#### Scenario: Elemento de otro evento
- **WHEN** se intenta registrar impresión de un elemento que no pertenece al organizador del evento del participante
- **THEN** se retorna `404`

### Requirement: Métricas de catálogo por evento

El sistema DEBE exponer métricas agregadas por evento para el organizador via `GET /api/eventos/{eventoId}/metricas/catalogo` con votos por posición, popularidad ponderada `3/2/1`, impresiones, clics, tasa de completitud y ranking, y export CSV.

#### Scenario: Métricas básicas con votos
- **WHEN** un evento tiene 3 elementos y 2 participantes: P1 con favoritos [10(1),20(2),30(3)], P2 con [10(1),30(2),20(3)], y el organizador envía `GET /api/eventos/{eventoId}/metricas/catalogo` con JWT propietario
- **THEN** se retorna `200` con `total_participantes=2`, `participantes_con_favoritos=2`, `tasa_completitud=1.0`, y ranking: elemento 10 con `votos_1ra=2,votos_2da=0,votos_3ra=0,popularidad=6`, etc., ordenado por `popularidad DESC`

#### Scenario: Popularidad ponderada
- **WHEN** se calcula popularidad de un elemento con `votos_1ra=3, votos_2da=1, votos_3ra=2`
- **THEN** `popularidad = 3*3 + 1*2 + 2*1 = 13` según `context/open-questions.md:6`

#### Scenario: Impresiones y clics en métricas
- **WHEN** se registraron 5 impresiones y 2 clics para elemento 10
- **THEN** métricas retornan `impresiones=5, clics_externos=2`

#### Scenario: Cross-tenant en métricas
- **WHEN** organizador B intenta `GET /api/eventos/{eventoAId}/metricas/catalogo`
- **THEN** se retorna `404`

#### Scenario: Export CSV
- **WHEN** se envía `GET /api/eventos/{eventoId}/metricas/catalogo/export?format=csv` con JWT propietario
- **THEN** se retorna `200` con `Content-Type: text/csv` y filas `elemento_id,nombre,impresiones,clics,votos_1ra,votos_2da,votos_3ra,popularidad` ordenadas por popularidad

### Requirement: Aislamiento multi-tenant y validación de estado para catálogo y favoritos

El sistema DEBE garantizar que cada organizador solo vea y modifique su catálogo y las métricas de sus eventos, y que los participantes solo vean el catálogo de su evento.

#### Scenario: Catálogo aislado
- **WHEN** organizador A tiene 5 elementos y B tiene 3, y A lista `GET /api/elementos`
- **THEN** A ve 5, B ve 3, nunca cruzados

#### Scenario: Métricas aisladas
- **WHEN** organizador A tiene evento con favoritos y B tiene otro evento
- **THEN** cada uno solo ve métricas de su evento

#### Scenario: Participante solo ve su catálogo
- **WHEN** participante de evento A lista `GET /api/eventos/{eventoAId}/catalogo`
- **THEN** ve solo elementos de organizador A; si intenta `eventoBId` ve `404`
