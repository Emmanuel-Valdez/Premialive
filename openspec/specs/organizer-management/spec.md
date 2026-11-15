# organizer-management Specification

## Purpose

Provee la API para gestion de organizadores (CRUD), estableciendo la base del sistema multi-tenancy con isolation de datos. Cada organizador representa una tienda, empresa, o entidad que puede crear y gestionar sus propios concursos.

## Requirements

### Requirement: Crear organizador

El sistema DEBE permitir crear un nuevo organizador con nombre, slug unico, contacto, datos fiscales opcionales, y configuracion visual basica.

#### Scenario: Creacion exitosa
- **WHEN** se envia POST `/api/organizadores` con datos validos (nombre, slug, contacto)
- **THEN** se crea el organizador, se retorna 201 con el ID generado, y el slug es unico

#### Scenario: Slug duplicado
- **WHEN** se intenta crear un organizador con un slug que ya existe
- **THEN** se retorna 409 Conflict con mensaje de error claro

#### Scenario: Datos invalidos
- **WHEN** se envian datos invalidos (nombre vacio, slug con caracteres invalidos)
- **THEN** se retorna 400 Bad Request con detalles de validacion

### Requirement: Listar organizadores

El sistema DEBE permitir listar todos los organizadores con paginacion y busqueda basica.

#### Scenario: Listado sin filtros
- **WHEN** se envia GET `/api/organizadores`
- **THEN** se retorna lista paginada de organizadores (default: 20 por pagina)

#### Scenario: Busqueda por nombre
- **WHEN** se envia GET `/api/organizadores?buscar=ukiyo`
- **THEN** se retornan solo organizadores cuyo nombre o slug contengan "ukiyo"

#### Scenario: Paginacion
- **WHEN** se envia GET `/api/organizadores?page=2&pageSize=10`
- **THEN** se retornan 10 organizadores de la pagina 2

### Requirement: Obtener organizador por ID

El sistema DEBE permitir obtener los detalles de un organizador especifico por su ID.

#### Scenario: Organizador existente
- **WHEN** se envia GET `/api/organizadores/{id}` con un ID valido
- **THEN** se retornan los detalles completos del organizador

#### Scenario: Organizador inexistente
- **WHEN** se envia GET `/api/organizadores/{id}` con un ID que no existe
- **THEN** se retorna 404 Not Found

### Requirement: Actualizar organizador

El sistema DEBE permitir actualizar los datos de un organizador existente.

#### Scenario: Actualizacion exitosa
- **WHEN** se envia PUT `/api/organizadores/{id}` con datos validos
- **THEN** se actualiza el organizador y se retorna 200 con los datos actualizados

#### Scenario: Slug duplicado al actualizar
- **WHEN** se intenta cambiar el slug a uno que ya existe en otro organizador
- **THEN** se retorna 409 Conflict

#### Scenario: Organizador inexistente
- **WHEN** se intenta actualizar un organizador que no existe
- **THEN** se retorna 404 Not Found

### Requirement: Eliminar organizador

El sistema DEBE permitir eliminar un organizador solo si no tiene eventos asociados.

#### Scenario: Eliminacion exitosa
- **WHEN** se envia DELETE `/api/organizadores/{id}` y el organizador no tiene eventos
- **THEN** se elimina el organizador y se retorna 204 No Content

#### Scenario: Organizador con eventos
- **WHEN** se intenta eliminar un organizador que tiene eventos asociados
- **THEN** se retorna 409 Conflict con mensaje indicando que tiene eventos asociados

#### Scenario: Organizador inexistente
- **WHEN** se intenta eliminar un organizador que no existe
- **THEN** se retorna 404 Not Found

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
