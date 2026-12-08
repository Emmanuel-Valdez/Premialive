# Diseño: question-bank

## Context

Ver `proposal.md` — Why. Estado actual relevante:

- `ApplicationDbContext` ya tiene `DbSet<Pregunta>` con `EventoId` obligatorio FK a `Evento`, `OrganizadorId`, `HasQueryFilter(x => x.OrganizadorId == CurrentOrganizadorId)`, índice en `EventoId` y `OrganizadorId`. Entidad `Pregunta` tiene `Enunciado`, `Opciones` (List<string> mapeada a jsonb), `CorrectaIdx`, `Categoria`, `Dificultad`, `Estado`, `Explicacion`, navegación a `Evento`. No hay banco independiente ni join N:M.
- `Evento` tiene `Estado` (Borrador→Programado→EnPreparacion→EnVivo→Finalizado→Archivado/Cancelado), `CantidadPreguntas`, `OrganizadorId`.
- `Participant-registration` cerró registro y `CodigoAcceso`; `add-auth` cerró JWT con `CurrentOrganizadorAccessor`.
- Tests usan `LiveContestFactory` + `TestAuthHelper` (JWT organizador). No hay helpers de pregunta.
- Decisiones ya resueltas en `context/contest.md` (atributos, selección aleatoria equilibrada 15-20, congelación al confirmar, opciones barajadas por participante server-side) y `context/domain-model.md` (banco por organizador, Evento N:M Pregunta congelado).

Restricciones: monolito modular, .NET 10, PostgreSQL 16, EF Core/Npgsql, Docker Compose, sin microservicios, sin Identity para preguntas, Ley 25.326 no aplica aquí pero sí multi-tenancy.

## Goals / Non-Goals

**Goals:**
- Banco por organizador aislado (CRUD + filtros + paginación) reutilizable entre eventos.
- Categorización y dificultad con validación y búsqueda.
- Importación CSV masiva con reporte de errores.
- Selección aleatoria equilibrada (sin repetir) de 15-20 preguntas por evento y gestión manual (quitar/reordenar) antes de congelar.
- Congelación server-authoritative: una vez `en_preparacion`/`en_vivo` nadie modifica el set; el snapshot queda inmutable para `contest-realtime`.
- Opciones barajables por participante preservando `correcta_idx` server-side (preparado, no implementado aquí).

**Non-Goals:**
- UI, upload MinIO, tiempo real, scoring, favoritos, premios, exportación.

## Decisions

### 1. Migrar Pregunta a banco por organizador + join EventoPregunta N:M

**Decision:** Crear entidad `EventoPregunta` con PK compuesta `(EventoId, PreguntaId)`, FKs a `Evento` y `Pregunta`, campos `Orden int`, `SnapshotEnunciado`, `SnapshotOpciones` (jsonb), `SnapshotCorrectaIdx`, `SnapshotCategoria/Dificultad` para congelar texto al momento de seleccionar. Hacer `Pregunta.EventoId` nullable ( `int?` ) y deprecar su uso (migración altera columna a nullable, mantiene datos existentes migrando 1:N actual a `EventoPregunta` vía data migration). `Pregunta.OrganizadorId` queda como owner real y con `HasQueryFilter`.

**Alternativas:**
- Mantener 1:N directo (`Pregunta.EventoId` obligatorio): impide reutilizar pregunta entre eventos y rompe `context/domain-model.md: Organizador 1:N Pregunta`. Descartado.
- Duplicar pregunta por evento (clone): contamina banco y pierde trazabilidad. Descartado.
- Solo campo `EventoIds int[]` en Pregunta: viola normalización y dificulta query de selección/congelado. Descartado.

Join N:M con snapshot es el patrón usado en VaultShop para favoritos y es el que permite congelar sin copiar toda la pregunta pero preservando integridad si el organizador edita la pregunta del banco después (el evento congelado no cambia).

**Índices:** `EventoPregunta` con `HasIndex(x => x.EventoId)`, `HasIndex(x => x.PreguntaId)`, PK compuesta unique.

### 2. Validaciones y tipos de Pregunta

**Decision:** `CrearPreguntaRequest` con `[Required] Enunciado (max 2000)`, `[Required] Opciones (2..5, cada una 1..500)`, `[Required] CorrectaIdx (0..Opciones.Count-1)`, `Categoria` string opcional max 100, `Dificultad` enum string `facil|medio|dificil` (default `medio`), `Estado` `borrador|publicada|archivada` (default `publicada`), `Explicacion` opcional max 2000, `ImagenUrl` opcional URL. Validación via DataAnnotations + lógica en servicio (si `Categoria` vacía se normaliza a null).

**Alternativas:**
- Enum C# para Categoria: cierra extensión por organizador (tienda de ropa vs otra). String libre es más agnóstico. Preferido string.
- Dificultad como int 1-3: menos legible para API y filtros. String enum es más expresivo.

`Opciones` se persiste como `jsonb` ( `HasColumnType("jsonb")` ) ya existente para `List<string>`; EF Npgsql lo serializa.

### 3. CRUD con JWT y HasQueryFilter

**Decision:** `PreguntasController` con `[Authorize]` y `CurrentOrganizadorAccessor`. `GET /api/preguntas` acepta `?buscar` (enunciado/categoria), `?categoria`, `?dificultad`, `?estado`, `?page`/`pageSize` (default 20, max 100). Usa `AsNoTracking()` + `HasQueryFilter` para tenant; `PlatformAdmin` hace `IgnoreQueryFilters()`. `POST/PUT/DELETE` validan ownership y retornan `201/200/204` y `404` cross-tenant (no `403` para no enumerar).

**Alternativa:** Endpoint `GET /api/eventos/{id}/preguntas/banco` para banco: confunde banco global con selección por evento. Mantener `/api/preguntas` global y `/api/eventos/{id}/preguntas` para selección es más RESTful.

### 4. Importación CSV

**Decision:** `POST /api/preguntas/import` con `multipart/form-data` (`file`), `text/csv` max 2MB, 1000 filas max. Parsing server-side con `CsvHelper` o split manual (evitar dependencia pesada si se puede con `TextFieldParser`). Columnas: `enunciado,opciones,correcta_idx,categoria,dificultad,explicacion` donde `opciones` es pipe-separated `A|B|C|D`. Fila inválida no aborta todo: se acumulan `errores` y se crean válidas en transacción (una por fila o bulk). Respuesta `200 { total, creadas, errores }`. Validar cabecera case-insensitive.

**Alternativas:**
- JSON bulk import: más técnico para organizador no técnico. CSV es más amigable para Excel/Sheets.
- Transacción all-or-nothing: frustrante si 1 fila mala rechaza 500 buenas. Mejor partial success.

### 5. Selección aleatoria equilibrada

**Decision:** `POST /api/eventos/{eventoId}/preguntas/seleccion` body `{ cantidad: int 15..20, categoria?: string, dificultad?: string }`. Servicio: carga banco del organizador filtrado, agrupa por `(categoria,dificultad)` para equilibrar, hace shuffle en memoria (C# `Random.Shared` + `OrderBy(_ => Guid.NewGuid())` tras `ToList()` filtrado) y toma `cantidad` sin repetir. Si `cantidad > disponibles` → `409 seleccion_insuficiente`. Borra `EventoPregunta` previas no congeladas y recrea con `orden` secuencial y snapshot actual de cada Pregunta. Transacción.

**Alternativas:**
- `ORDER BY RANDOM()` en Postgres: correcto pero costoso con 10k+ filas y no permite equilibrio ponderado. Mejor shuffle en memoria tras filtrar (50-2000 preguntas típico, OK).
- Algoritmo ponderado complejo en SQL: YAGNI para MVP. Equilibrio simple por round-robin de grupos es suficiente (tomar 1 de cada grupo hasta llenar).

### 6. Congelación

**Decision:** Añadir `Evento.PreguntasCongeladas bool` (default false) o derivar de `Estado`. Regla: si `Evento.Estado` en `EnPreparacion`/`EnVivo` → `PreguntasCongeladas = true` automáticamente en el handler de `PATCH /estado`. Además, `PreguntasCongeladas` bloquea `POST /seleccion`, `DELETE /{preguntaId}`, `PUT /orden`. `GET /api/eventos/{id}` expone el flag. Snapshot en `EventoPregunta` garantiza que aunque el organizador edite la pregunta del banco después, el evento en vivo ve el snapshot original.

**Alternativas:**
- Solo check de `Estado` sin flag: funciona pero si el evento vuelve a `Borrador` desde `Programado` debería poder editar; con flag se puede resetear a `false` al volver a `Borrador`. Más explícito.
- Congelar por timestamp `CongeladoEn`: opcional, pero bool es suficiente para MVP.

### 7. Orden y reemplazo manual

**Decision:** `DELETE /api/eventos/{eventoId}/preguntas/{preguntaId}` quita solo del evento (no borra del banco) si no congelado. `PUT /api/eventos/{eventoId}/preguntas/orden` con `int[] preguntaIds` reordena `EventoPregunta.Orden`. Validar que lista coincide con las actuales.

**Alternativa:** `PATCH` individual por fila: más requests. Bulk reorder es más eficiente.

### 8. Tests

**Decision:** `TestData.CrearPreguntaAsync(organizador, categoria, dificultad)` helper que hace `POST /api/preguntas` con JWT. No crear preguntas directo en DB en tests de API (excepto setup legacy). Factory expone `PreguntasApiTests` (CRUD 201/400/404, filtros, paginación, cross-tenant 404), `PreguntasImportTests` (CSV válido/inválido), `EventoPreguntasTests` (selección aleatoria, congelación 409, orden, tenant), y `MultiTenancy` con dos organizadores y bancos separados.

## Risks / Trade-offs

- **Migración de EventoId nullable** → datos existentes 1:N se pierden si no se migran a `EventoPregunta`. Mitigación: data migration en `Up()` que inserta `EventoPregunta` por cada `Pregunta` con `EventoId not null`, copiando snapshot y orden por `CreatedAt`.
- **CSV inyection** → validar `correcta_idx` y longitud de opciones; limitar tamaño 2MB.
- **Enumeración de banco cross-tenant** → `HasQueryFilter` + `404` no `403`; test cross-tenant obligatorio.
- **Random fairness** → shuffle en memoria es OK para 2000 filas; si banco >10k, paginar o usar SQL `TABLESAMPLE`.
- **InMemory no soporta jsonb/ORDER BY RANDOM** → tests usan SQLite/InMemory con `List<string>` serializada; lógica de selección testeada en servicio, no en SQL.
- **Snapshot vs live edit** → si organizador edita pregunta tras congelar, el evento no cambia (correcto para fairness). Documentar.
- **Evento vuelve a borrador** → debe permitir descongelar (`PreguntasCongeladas=false`) para re-editar antes de re-programar.

## Migration Plan

1. DTOs `CrearPreguntaRequest`, `ActualizarPreguntaRequest`, `PreguntaResponse`, `ImportarPreguntasResponse`, `SeleccionPreguntasRequest` + validaciones.
2. Entidad `EventoPregunta` + `Evento.PreguntasCongeladas`, actualización `Pregunta.EventoId` a nullable, Fluent en `ApplicationDbContext` (PK compuesta, índices, QueryFilter para Pregunta y EventoPregunta via join).
3. Migración `AddQuestionBank` con `AlterColumn EventoId nullable`, `CreateTable EventoPregunta`, `UpdateData` migrando existentes, índices.
4. `IPreguntaService`/`PreguntaService` con CRUD, Import, Seleccion, Orden, Congelacion.
5. `PreguntasController` + endpoints en `EventosController` para selección/gestión por evento, registro en `Program.cs`.
6. `EventoService.PatchEstadoAsync` setea `PreguntasCongeladas` según transición.
7. Tests helpers + suites, `dotnet build`, `dotnet test`, `docker compose config`.

Rollback: `dotnet ef database update <prev>` revierte tabla y columna; borrar controllers/servicios no afecta `Participante`/`Organizador`.

## Open Questions

Ninguna bloqueante. Imagen por URL vs MinIO queda para `media-upload`; aquí `imagen_url` opcional string. Equilibrio fino de selección (peso por dificultad) se itera tras feedback de primer concurso real.
