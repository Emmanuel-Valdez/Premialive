# Spec Delta — data-model

## ADDED Requirements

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
