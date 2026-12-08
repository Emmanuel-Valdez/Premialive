# Propuesta: question-bank

## Why

Sin banco de preguntas no hay concurso: la API aún no permite a un organizador crear, curar ni seleccionar preguntas para sus eventos. `mvp-foundation` dejó la entidad `Pregunta` con `evento_id` directo (1:N) y `participant-registration` cerró el flujo de inscriptos, pero falta el contenido del concurso. Este change implementa las decisiones ya resueltas en `context/contest.md` (banco de preguntas, selección aleatoria, congelación) y `context/domain-model.md` para habilitar el pipeline `banco → selección → congelado → contest-realtime`. Es el prerrequisito de `catalog-and-favorites`, `media-upload` y `contest-realtime`.

El banco debe ser **por organizador** (multi-tenant aislado), con categoría y dificultad, reutilizable entre eventos del mismo organizador, y con selección aleatoria equilibrada de 15-20 preguntas por evento que luego quede **congelada** al confirmar el evento. Sin esto el operador no puede preparar un evento real.

## What Changes

- Migrar `Pregunta` de 1:N directo (`EventoId` obligatorio) a **banco por organizador**: `OrganizadorId` obligatorio + `EventoId` nullable (legacy, se depreca), añadir índices por `organizador_id`, `categoria`, `dificultad`, `estado` y crear join `EventoPregunta` (`evento_id`, `pregunta_id`, `orden`, `snapshot_enunciado/opciones`) para el conjunto congelado por evento.
- Agregar CRUD de banco por organizador con JWT: `POST /api/preguntas`, `GET /api/preguntas` (paginado, filtros `buscar`/`categoria`/`dificultad`/`estado`), `GET /api/preguntas/{id}`, `PUT /api/preguntas/{id}`, `DELETE /api/preguntas/{id}`. Validar `enunciado` requerido, `opciones` 2..5, `correcta_idx` dentro de rango, `dificultad` en {facil,medio,dificil}, `categoria` opcional, `explicacion` y `imagen_url` opcionales. Todo aislado por `organizador_id` del token via `HasQueryFilter`; `PlatformAdmin` transversal con `IgnoreQueryFilters`.
- Agregar `POST /api/preguntas/import` (multipart `file` CSV) para importación masiva: columnas `enunciado,opciones (pipe-separated),correcta_idx,categoria,dificultad,explicacion`. Validar fila por fila, retornar `{ total, creadas, errores: [{fila,motivo}] }`, transaccional por lote (crear válidas, reportar inválidas). Rate-limit no necesario; validar tamaño max 2MB y mime `text/csv`.
- Agregar selección aleatoria para evento: `POST /api/eventos/{eventoId}/preguntas/seleccion` con body `{ cantidad: 15..20, categoria?, dificultad? }` que elige aleatoriamente del banco del organizador con equilibrio de categorías/dificultades, sin repetir, crea/reescribe `EventoPregunta` con `orden` y snapshot. Y `GET /api/eventos/{eventoId}/preguntas` y `DELETE /api/eventos/{eventoId}/preguntas/{preguntaId}` (quitar del evento) y `PUT /api/eventos/{eventoId}/preguntas/orden` para reemplazo manual antes de congelar.
- Implementar **congelación**: al pasar evento a `en_preparacion`/`en_vivo` el conjunto queda congelado (`Evento.PreguntasCongeladas = true` o existencia de `EventoPregunta` bloquea). Si `congeladas=true`, `POST /seleccion`, `DELETE` y `PUT /orden` retornan `409 preguntas_congeladas`. El evento expone `preguntas_congeladas` en `GET /api/eventos/{id}`. Las opciones pueden barajarse por participante en `contest-realtime` sin alterar el snapshot (correcta_idx permanece server-side).
- Mantener multi-tenancy: todas las queries de banco y de selección validan `evento.OrganizadorId == claim` o `PlatformAdmin`; si no, `404`. Un organizador nunca ve preguntas de otro.
- Actualizar `EventoService`/`PreguntaService` con validaciones de estado de evento (en `en_vivo`/`finalizado`/`archivado`/`cancelado` no se puede modificar selección).
- Tests de integración para CRUD, filtros, import, selección aleatoria, congelación y tenant isolation.

## Capabilities

### New Capabilities

- `question-bank`: banco de preguntas por organizador (CRUD, categorización, dificultad, importación CSV), selección aleatoria equilibrada por evento, gestión de `EventoPregunta` y congelación al confirmar evento según `context/contest.md`.

### Modified Capabilities

- `data-model`: `Pregunta` pasa de `evento_id` obligatorio a banco por `organizador_id`; se añade `EventoPregunta` (N:M congelado) y campo `Evento.PreguntasCongeladas`. Se documenta snapshot y orden.
- `event-management`: el evento expone si sus preguntas están congeladas y valida transiciones que bloquean selección.
- `auth`: reutiliza JWT de organizador existente; no se añade auth de participante.

## No-objetivos

- UI de banco de preguntas en SvelteKit, galería/admin panel (change `admin-panel-ui`).
- Selección de 3 favoritos, snapshot de favoritos o métricas de catálogo (change `catalog-and-favorites`).
- Upload/procesamiento de imágenes a MinIO, optimización WebP/AVIF (change `media-upload`); aquí `imagen_url` es solo string externa si se quiere.
- Lógica de concurso en tiempo real, SignalR `ContestHub`, cálculo de puntuación, ranking, countdown, reconexión (change `contest-realtime`).
- 20 preguntas diferentes por participante (modalidad individual/asincrónica) — futura, NO MVP (`context/contest.md: Estrategia futura`).
- Exportación a CSV/Excel de preguntas, gestión de premios, ganador/sorteo (changes `admin-panel-ui`/`winner-and-prizes`).
- Tabla separada de auditoría de consentimientos o recuperación de `CodigoAcceso` (ya resuelto).
- Rate limiting específico para preguntas (no necesario en MVP).

## Impact

- **API**: nuevo `PreguntasController` (`/api/preguntas` CRUD + `/import`), endpoints en `EventosController` o `EventoPreguntasController` (`POST /eventos/{id}/preguntas/seleccion`, `GET/DELETE/PUT /eventos/{id}/preguntas`), actualización de `Program.cs` (registro de servicios).
- **Core**: DTOs `CrearPreguntaRequest`, `ActualizarPreguntaRequest`, `PreguntaResponse`, `ImportarPreguntasResponse`, `SeleccionPreguntasRequest`; interfaz `IPreguntaService`/`PreguntaService`; entidad `EventoPregunta`; `Pregunta.Categoria/Dificultad/Estado` ya existen pero se documentan enums y validaciones; `Evento.PreguntasCongeladas`.
- **Infrastructure**: `ApplicationDbContext` (índices `OrganizadorId`, `Categoria`, `Dificultad`, `Estado`, join `EventoPregunta` con PK compuesta `EventoId+PreguntaId`, `HasQueryFilter` ya filtra), migración `AddQuestionBank`, `EventoPregunta` snapshot.
- **Tests**: `PreguntasApiTests`, `PreguntasImportTests`, `EventoPreguntasTests`, `MultiTenancy` de preguntas, actualización de `FlujoCompletoTests` (`crear pregunta → seleccionar para evento → verificar congelación`).
- **Configuración**: sin variables nuevas; reutiliza `CurrentOrganizadorAccessor` y query filters existentes.
- **Reuso**: patrón de `ParticipanteService` y `EventoService` (ownership por `organizador_id`, validación de estado).
- **Riesgo**: volumen 15-20 preguntas por evento × muchos eventos → índice por organizador + paginación; selección aleatoria debe evitar `ORDER BY RANDOM()` costoso en Postgres con >10k filas (usar `OFFSET random` o C# shuffle tras `ToList` filtrado; documentado en design).

## Referencias

- `context/contest.md` — atributos de pregunta, selección aleatoria, congelación, estrategia temporal.
- `context/domain-model.md` — entidad `Pregunta` y relación `Organizador 1:N Pregunta`, `Evento N:M Pregunta` congelado.
- `context/roadmap.md` — Change 4, depende de `participant-registration`.
- `context/technical.md` — monolito modular, EF Core + Npgsql, JSONB para opciones.
- `openspec/specs/data-model/spec.md`, `openspec/specs/event-management/spec.md`, `openspec/specs/auth/spec.md`.
