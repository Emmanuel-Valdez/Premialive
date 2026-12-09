# data-model Specification

## Purpose

Define el modelo de datos relacional de LiveContest con las entidades core del dominio (Organizador, Evento, Participante, Pregunta, Elemento, Favorito, Respuesta), migraciones de PostgreSQL, y configuracion de EF Core para soportar multi-tenancy con isolation de datos por organizador.

## Requirements

### Requirement: Tablas de Identity

El sistema DEBE persistir las cuentas de organizadores y administradores usando el esquema de ASP.NET Core Identity en PostgreSQL, e incluir el vinculo unico entre cada organizador y su cuenta.

#### Scenario: Tablas de Identity presentes
- **WHEN** se inspecciona la base de datos
- **THEN** existen las tablas `AspNetUsers`, `AspNetRoles`, `AspNetUserRoles`, `AspNetUserClaims`, `AspNetUserLogins` y `AspNetUserTokens`

#### Scenario: Vinculo organizador-cuenta
- **WHEN** se inspecciona la tabla de organizadores
- **THEN** existe `user_id` con constraint UNIQUE y referencia a `AspNetUsers`

#### Scenario: Un usuario por organizador
- **WHEN** se intenta asociar una misma cuenta a dos organizadores
- **THEN** la base rechaza la operacion por la constraint unica

### Requirement: Entidades core del dominio

El sistema DEBE definir las siguientes entidades con sus atributos y relaciones segun `context/domain-model.md`:

- **Organizador**: id, user_id (unico, vinculo a la cuenta de Identity), activo (default true), nombre, slug, contacto, datos fiscales, config visual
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

#### Scenario: Organizador vinculado a su cuenta
- **WHEN** se inspecciona un organizador registrado
- **THEN** tiene un `user_id` unico que lo vincula a su cuenta de Identity

#### Scenario: Organizador activo por defecto
- **WHEN** se crea un organizador mediante registro
- **THEN** su campo `activo` queda en true

### Requirement: Migraciones de PostgreSQL

El sistema DEBE tener migraciones de EF Core que creen el schema completo en PostgreSQL 16, incluyendo las tablas de Identity y el vinculo `user_id` en organizadores.

#### Scenario: Migracion inicial creada
- **WHEN** se ejecuta `dotnet ef migrations add InitialCreate`
- **THEN** se genera la migracion con todas las tablas, indices, y constraints

#### Scenario: Migracion aplica correctamente
- **WHEN** se ejecuta `dotnet ef database update`
- **THEN** la base de datos PostgreSQL se crea con el schema completo sin errores

#### Scenario: Migraciones versionadas
- **WHEN** se inspecciona el directorio de migraciones
- **THEN** existen archivos de migracion versionados con timestamps

#### Scenario: Migracion de autenticacion
- **WHEN** se aplica la migracion de este change sobre una base existente
- **THEN** se agregan las tablas de Identity y las columnas `user_id` y `activo` sin perder datos de organizadores, eventos ni participantes

### Requirement: Indices y performance

El sistema DEBE definir indices para optimizar las consultas mas frecuentes.

#### Scenario: Indices en campos de busqueda
- **WHEN** se inspeccionan las tablas en PostgreSQL
- **THEN** existen indices en: email (Participante), slug (Evento, Organizador), estado (Evento), organizador_id (todas las entidades multi-tenancy)

#### Scenario: Indices unicos
- **WHEN** se inspeccionan las constraints
- **THEN** existen constraints UNIQUE en: slug (Evento por organizador), email (Participante por evento), codigo_acceso (Participante), user_id (Organizador)

### Requirement: Configuracion de EF Core

El sistema DEBE configurar EF Core con Npgsql para PostgreSQL, incluyendo el DbContext de Identity, la configuracion de entidades, y los patrones de repositorio.

#### Scenario: DbContext configurado
- **WHEN** se inicia el backend
- **THEN** el DbContext se registra en el contenedor de DI con conexion a PostgreSQL e incluye las tablas de Identity

#### Scenario: Entidades configuradas
- **WHEN** se inspecciona el DbContext
- **THEN** todas las entidades, incluidas las de Identity, estan configuradas con Fluent API o Data Annotations

#### Scenario: Patron de repositorio
- **WHEN** se inspecciona la arquitectura del backend
- **THEN** existe un patron de repositorio o similar para acceso a datos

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

### Requirement: Campos de sesión de concurso en Evento y Respuesta con puntuación

El sistema DEBE (MUST) SHALL persistir en `Evento` los campos de sesión `CountdownStartedAt (nullable)`, `ContestStartedAt (nullable)`, `PreguntaActualIndice (int nullable)`, `PreguntaActualIniciaEn (nullable)`, `PreguntaActualExpiraEn (nullable)` y `ContestPausado (bool)`, y en `Respuesta` los campos `PuntosObtenidos (int)`, `TiempoRestante (int)` y `TimestampRespuesta (UTC)`, con índice único `(participante_id, pregunta_id)` y `HasQueryFilter` heredado por participante/evento.

#### Scenario: Campos creados tras iniciar countdown

- **WHEN** se ejecuta `POST /concurso/iniciar` sobre evento 10
- **THEN** `CountdownStartedAt` queda con `now UTC`, `ContestStartedAt=null`, `PreguntaActualIndice=null` y `GET /eventos/10` los expone

#### Scenario: Avance de pregunta actualiza sesión

- **WHEN** Q1 inicia con `tiempo_total=35s`
- **THEN** `PreguntaActualIndice=0`, `PreguntaActualIniciaEn=now`, `PreguntaActualExpiraEn=now+35s`, `ContestStartedAt` ya fijado

#### Scenario: Respuesta guarda puntuación

- **WHEN** participante responde Q1 correctamente con `tiempo_restante=20` y `tiempo_total=30`
- **THEN** se crea `Respuesta` con `PuntosObtenidos=133`, `TiempoRestante=20`, `TimestampRespuesta=now`, `Correcta=true`

#### Scenario: Índice único evita duplicados

- **WHEN** se intenta insertar segunda `Respuesta` con mismo `participante_id=5` y `pregunta_id=101`
- **THEN** la DB rechaza con violación de índice único y la API retorna `409 ya_respondido`

#### Scenario: Migración crea campos nullable sin romper datos existentes

- **WHEN** se aplica migración `AddContestRealtime` sobre BD con eventos y respuestas previas
- **THEN** los nuevos campos quedan `NULL/0` para filas existentes y no se pierde data
