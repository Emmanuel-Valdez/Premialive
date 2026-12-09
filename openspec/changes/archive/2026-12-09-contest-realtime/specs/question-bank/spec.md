# Spec Delta — question-bank

## ADDED Requirements

### Requirement: Barajado de opciones por participante manteniendo correspondencia correcta

El sistema DEBE (MUST) SHALL barajar el orden de `opciones` por participante de forma determinística (seed = `participante_id + pregunta_id`) al emitir `question_started` y al exponer preguntas del evento durante `en_vivo`, guardando el mapeo `índice_barajado → índice_real` server-side para validar respuestas, sin mutar el snapshot congelado de `EventoPregunta`.

#### Scenario: Mismo participante siempre ve mismo orden para misma pregunta

- **WHEN** participante 5 recibe Q1 dos veces (reconexión) con opciones reales `[A,B,C]` (`correcta_idx=1`)
- **THEN** ambas veces recibe idéntico `opciones_barajadas` (ej `[C,A,B]`) y el mapeo `2 → 1` se mantiene

#### Scenario: Participantes distintos ven órdenes distintos

- **WHEN** participantes 5 y 6 reciben Q1
- **THEN** `opciones_barajadas` de 5 ≠ `opciones_barajadas` de 6 (probabilísticamente) pero ambos mapean su correcta a `B`

#### Scenario: Respuesta se valida contra índice real

- **WHEN** participante 5 envía `opcion_idx_barajado=2` que mapea a `correcta_idx=1`
- **THEN** se marca `Correcta=true`

#### Scenario: Snapshot no mutado

- **WHEN** se lista `GET /api/eventos/{id}/preguntas` fuera de concurso (borrador/programado)
- **THEN** se retorna `opciones` en orden original del snapshot, sin barajar
