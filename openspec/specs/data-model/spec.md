# data-model Specification

## Purpose

Define el modelo de datos relacional de LiveContest con las entidades core del dominio (Organizador, Evento, Participante, Pregunta, Elemento, Favorito, Respuesta), migraciones de PostgreSQL, y configuracion de EF Core para soportar multi-tenancy con isolation de datos por organizador.

## Requirements

### Requirement: Entidades core del dominio

El sistema DEBE definir las siguientes entidades con sus atributos y relaciones segun `context/domain-model.md`:

- **Organizador**: id, nombre, slug, contacto, datos fiscales, config visual
- **Evento**: id, organizador_id, nombre, slug, estado, config visual, fecha/hora, duracion, cantidad de preguntas, reglas, premio, premio_consuelo, consuelo_habilitado, consuelo_min_respuestas, galería_id, banco_preguntas
- **Participante**: id, evento_id, organizador_id, nombre, email, telefono, acepto B&C, consentimiento comercial, codigo_acceso, created_at
- **Pregunta**: id, evento_id, enunciado, opciones[], correcta_idx, categoria, dificultad, estado, explicacion
- **Elemento**: id, organizador_id, nombre, descripcion, imagenes[], precio, moneda, enlace_ext, categoria, posicion, estado
- **Favorito**: id, participante_id, elemento_id, posicion (1-3), evento_id, elemento_snapshot
- **Respuesta**: id, participante_id, pregunta_id, opcion_elegida, correcta, puntos_obtenidos, timestamp_respuesta, tiempo_restante

#### Scenario: Entidades definidas en el modelo
- **WHEN** se inspeccionan las entidades del dominio en el backend
- **THEN** existen las 7 entidades core con todos los atributos especificados

#### Scenario: Relaciones entre entidades
- **WHEN** se inspeccionan las relaciones
- **THEN** las relaciones siguen el modelo: Organizador 1:N Evento, Evento 1:N Participante, Participante 1:N Respuesta, Participante 1:3 Favorito, etc.

### Requirement: Migraciones de PostgreSQL

El sistema DEBE tener migraciones de EF Core que creen el schema completo en PostgreSQL 16.

#### Scenario: Migracion inicial creada
- **WHEN** se ejecuta `dotnet ef migrations add InitialCreate`
- **THEN** se genera la migracion con todas las tablas, indices, y constraints

#### Scenario: Migracion aplica correctamente
- **WHEN** se ejecuta `dotnet ef database update`
- **THEN** la base de datos PostgreSQL se crea con el schema completo sin errores

#### Scenario: Migraciones versionadas
- **WHEN** se inspecciona el directorio de migraciones
- **THEN** existen archivos de migracion versionados con timestamps

### Requirement: Isolacion multi-tenancy

El sistema DEBE garantizar que todos los datos esten asociados a un organizador y que las consultas filtren por organizador autenticado.

#### Scenario: Campo organizador_id en entidades
- **WHEN** se inspeccionan las entidades Evento, Participante, Pregunta, Elemento
- **THEN** todas tienen un campo `organizador_id` que las vincula a un organizador

#### Scenario: Filtro global por organizador
- **WHEN** se realizan consultas a entidades multi-tenancy
- **THEN** las consultas incluyen automaticamente el filtro por organizador autenticado

#### Scenario: Imposibilidad de acceso cruzado
- **WHEN** un organizador intenta acceder a datos de otro organizador
- **THEN** el sistema retorna 404 o 403, nunca los datos de otro organizador

### Requirement: Indices y performance

El sistema DEBE definir indices para optimizar las consultas mas frecuentes.

#### Scenario: Indices en campos de busqueda
- **WHEN** se inspeccionan las tablas en PostgreSQL
- **THEN** existen indices en: email (Participante), slug (Evento, Organizador), estado (Evento), organizador_id (todas las entidades multi-tenancy)

#### Scenario: Indices unicos
- **WHEN** se inspeccionan las constraints
- **THEN** existen constraints UNIQUE en: slug (Evento por organizador), email (Participante por evento), codigo_acceso (Participante)

### Requirement: Configuracion de EF Core

El sistema DEBE configurar EF Core con Npgsql para PostgreSQL, incluyendo DbContext, configuracion de entidades, y patrones de repositorio.

#### Scenario: DbContext configurado
- **WHEN** se inicia el backend
- **THEN** el DbContext se registra en el contenedor de DI con conexion a PostgreSQL

#### Scenario: Entidades configuradas
- **WHEN** se inspecciona el DbContext
- **THEN** todas las entidades estan configuradas con Fluent API o Data Annotations

#### Scenario: Patron de repositorio
- **WHEN** se inspecciona la arquitectura del backend
- **THEN** existe un patron de repositorio o similar para acceso a datos
