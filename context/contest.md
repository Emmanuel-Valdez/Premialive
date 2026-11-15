# Mecanica del concurso

## Flujo general

```
                    ANTES DEL CONCURSO
┌────────────────────────────────────────────────────┐
│  Participante ingresa por enlace/QR                │
│       │                                            │
│       ▼                                            │
│  Registro (nombre, email, tel opcional, B&C)       │
│       │                                            │
│       ▼                                            │
│  [Si evento tiene catalogo]                        │
│  Galeria → explorar detalles → 3 favoritos ordenados│
│       │                                            │
│       ▼                                            │
│  Sala de espera                                    │
│  (puede explorar, ver ranking previo, etc.)        │
└────────────────────────────────────────────────────┘
                         │
                    EL OPERADOR INICIA
                         │
                         ▼
┌────────────────────────────────────────────────────┐
│  COUNTDOWN DE 1 MINUTO                             │
│                                                    │
│  "El concurso comienza en 60..."                   │
│  Animacion de countdown, expectativa               │
│                                                    │
│  A partir de este momento:                         │
│  ✗ No se pueden registrar nuevos participantes     │
│  ✗ No se pueden cambiar favoritos                  │
│  ✓ Los registrados esperan en la sala              │
└────────────────────────────────────────────────────┘
                         │
                         ▼ (countdown llega a 0)
                    EN VIVO
┌────────────────────────────────────────────────────┐
│  Servidor inicia pregunta                          │
│       │                                            │
│       ▼                                            │
│  Todos reciben la misma pregunta (mismo orden)     │
│  (opciones pueden variar en orden por participante)│
│       │                                            │
│       ▼                                            │
│  Temporizador server-side (visible en cliente)     │
│       │                                            │
│       ▼                                            │
│  Participante envia 1 respuesta                    │
│       │                                            │
│       ▼                                            │
│  Servidor valida, calcula puntos, notifica         │
│       │                                            │
│       ▼                                            │
│  Transicion a siguiente pregunta                   │
│       │                                            │
│       ▼                                            │
│  Repetir hasta finalizar                           │
└────────────────────────────────────────────────────┘
                         │
                         ▼
                    FINALIZADO
┌────────────────────────────────────────────────────┐
│  1. Ranking final mostrado a todos                 │
│                                                    │
│  2. Anuncio del ganador:                           │
│     - Nombre, puntaje total                        │
│     - Sus 3 favoritos (1ra, 2da, 3ra preferencia) │
│     - Premio: recibe su 1ra preferencia            │
│                                                    │
│  3. Operador confirma al ganador en el panel admin │
│                                                    │
│  4. [Opcional] Sorteo de consuelo:                 │
│     - Entre participantes que completaron todas    │
│       las respuestas (o al menos N preguntas)      │
│     - Excluye al ganador principal                 │
│     - Premio de consuelo configurable por el       │
│       organizador                                  │
│     - Se muestra al ganador de consuelo            │
│                                                    │
│  5. Gestion post-concurso del premio               │
└────────────────────────────────────────────────────┘
```

## Final del concurso y ganadores

### Ganador principal

- Se muestra el ranking final a todos los participantes.
- Se anuncia al ganador (mayor puntaje, desempate segun reglas).
- Se muestran sus 3 favoritos (1ra, 2da, 3ra preferencia).
- El ganador recibe su **1ra preferencia** como premio.
- El operador confirma al ganador en el panel admin.

### Sorteo de consuelo (opcional)

**Objetivo**: premiar a otros participantes que completaron el concurso, incluso si no ganaron.

**Mecanica**:
1. El organizador configura un premio de consuelo al crear el evento.
2. Al finalizar el concurso, despues de confirmar al ganador principal:
   - Se listan los participantes elegibles: completaron **todas las respuestas** (o al menos N preguntas, configurable).
   - Se excluye al ganador principal.
   - Se realiza un sorteo aleatorio entre los elegibles.
   - Se muestra al ganador del sorteo de consuelo.
3. El ganador de consuelo recibe el premio configurado.

**Configuracion por evento**:
- `consuelo_habilitado`: bool (default: false).
- `consuelo_premio`: descripcion del premio (texto, imagen opcional).
- `consuelo_min_respuestas`: minimo de respuestas para ser elegible (default: todas).

**Ejemplo**:
- 1.500 participantes completaron el concurso.
- Ganador principal: Juan P. (excluido del sorteo).
- 1.499 elegibles para el sorteo de consuelo.
- Se sortea 1 ganador de consuelo: Maria G.
- Maria recibe el premio de consuelo configurado.

### Estados post-concurso

```
finalizado
    │
    ├─▶ ganador_confirmado (operador confirma al ganador principal)
    │       │
    │       └─▶ consuelo_sorteado (si esta habilitado)
    │               │
    │               └─▶ gestion_premios (contacto, entrega)
    │
    └─▶ archivado
```

## Politica de acceso

**Entrada cerrada.** No se permite incorporacion tardia.

- El registro y seleccion de favoritos estan abiertos hasta que el operador inicia el countdown.
- El countdown de 1 minuto es la senal de "prepararse, ya no se puede entrar".
- Al llegar a 0, el concurso arranca con los participantes registrados.
- Si un participante pierde conexion durante el concurso, puede reconectar (conserva sus respuestas previas), pero si nunca se registro, no puede sumarse.

## Banco de preguntas

### Atributos de cada pregunta

- Enunciado.
- Opciones de respuesta (2 a N opciones).
- Indice de la opcion correcta.
- Categoria.
- Nivel de dificultad (facil / medio / dificil).
- Estado: borrador, publicada, archivada.
- Explicacion posterior (opcional, para mostrar despues de responder).
- Imagen asociada (opcional).

### Seleccion para un evento

1. Al preparar el evento, se seleccionan aleatoriamente 15-20 preguntas del banco.
2. Criterios de seleccion: equilibrio de categorias y dificultades (configurable).
3. No puede haber preguntas repetidas.
4. El organizador revisa y puede reemplazar preguntas manualmente.
5. Una vez confirmado, el conjunto queda **congelado**.
6. Todos los participantes reciben las mismas preguntas en el mismo orden.
7. El orden de las opciones puede variar por participante (barajar), conservando la correspondencia correcta en backend.

### Estrategia futura (NO MVP)

- 20 preguntas diferentes por participante (modalidad individual/asincronica).

## Distribucion temporal

### Estrategia recomendada (10 minutos, 15 preguntas)

| Fase                        | Duracion    | Detalle                                |
|-----------------------------|-------------|----------------------------------------|
| Bienvenida y countdown      | 30s         | Sala de espera → countdown global      |
| Por pregunta                | 30-40s      | Lectura + respuesta                    |
| Transicion entre preguntas  | 3-5s        | Puntuacion parcial + ranking rapido    |
| Cierre y resultados         | 30-60s      | Ranking final + ganador                |

Total estimado: ~10 min con 15 preguntas de 35s c/u + transiciones.

### Configuracion por evento

- Duracion total objetivo: configurable.
- Tiempo por pregunta: configurable.
- Cantidad de preguntas: configurable (15-20 rango inicial).
- Tiempo de transicion: configurable.

## Sincronizacion

### Principio: server-authoritative

- El servidor decide cuando comienza y termina cada pregunta.
- El cliente solo muestra lo que el servidor indica.
- El cliente NO puede determinar ni modificar su propio puntaje o tiempo.
- Los temporizadores son referencias visuales; la validacion real es server-side.

### Mecanismo

```
┌──────────┐    "question_start(q3, t=35s)"    ┌──────────┐
│ Servidor │ ─────────────────────────────────▶│Cliente 1 │
│          │ ─────────────────────────────────▶│Cliente 2 │
│  clock   │ ─────────────────────────────────▶│Cliente 3 │
│          │                                   │  ...     │
│          │    "answer(q3, opcion=B)"         │          │
│          │ ◀─────────────────────────────────│Cliente 1 │
│          │ ◀─────────────────────────────────│Cliente 2 │
│          │                                   │          │
│          │    "question_end(q3)"             │          │
│          │ ─────────────────────────────────▶│Cliente 1 │
│          │ ─────────────────────────────────▶│Cliente 2 │
└──────────┘                                   └──────────┘
```

### Tecnologias a evaluar

- WebSocket (bidireccional, estado persistente).
- Server-Sent Events (SSE, unidireccional server→client, respuesta via HTTP POST).
- Alternativas: Socket.IO, Pusher, Ably.

Ver `technical.md` para evaluacion.

## Formula de puntuacion

### Propuesta base

```
puntos = respuesta_correcta ? (base + bonus_velocidad) : 0
```

Donde:
- `base` = 100 puntos por respuesta correcta.
- `bonus_velocidad` = `base * (tiempo_restante / tiempo_total_pregunta) * factor`
- `factor` = 0.5 (la bonificacion maxima es el 50% del puntaje base).

### Ejemplo con pregunta de 30s

| Momento de respuesta | Tiempo restante | Bonus  | Puntos totales |
|----------------------|-----------------|--------|----------------|
| Instantanea          | 30s             | 50     | 150            |
| A los 10s            | 20s             | 33     | 133            |
| A los 20s            | 10s             | 17     | 117            |
| En el ultimo segundo | 0s              | 0      | 100            |
| Fuera de tiempo      | 0s              | 0      | 0              |

### Alternativas evaluadas

| Formula                              | Pros                                | Contras                              |
|--------------------------------------|-------------------------------------|--------------------------------------|
| Lineal (propuesta arriba)            | Simple, predecible                  | Diferencia pequena entre rapido/lento|
| Cuadratica (bonus proporcional^2)    | Premiar mas al mas rapido           | Castiga mucho al que tarda           |
| Escalones (5 niveles de tiempo)      | Facil de explicar                   | Menos granular                       |
| Solo correcta (sin bonus)            | Maxima simplicidad                  | No desempata por velocidad           |

**Recomendacion MVP**: formula lineal con factor 0.5. Simple de explicar, suficiente diferenciacion.

### Respuestas no enviadas

- Si el participante no responde antes del cierre: 0 puntos.
- Se cuenta como "no respondida" para estadisticas.

### Reglas de desempate

1. Mayor puntaje total.
2. Mayor suma de bonus de velocidad (el que respondio mas rapido en promedio).
3. Mayor cantidad de respuestas perfectas (maximo bonus).
4. Si persiste el empate: se registra como empate compartido.

## Reconexion

### Escenario: participante pierde conexion durante una pregunta

1. Al reconectar, el servidor envia el estado actual (pregunta activa, tiempo restante).
2. Si la pregunta sigue abierta, el participante puede responder.
3. Si la pregunta ya cerro, se muestra la siguiente o el estado actual.
4. Las respuestas previas se conservan.

### Estrategia de reconexion

- Cliente detecta desconexion (ping/pong fallido).
- Reintento automatico con backoff exponencial (1s, 2s, 4s, max 10s).
- Al reconectar: handshake con `participant_id` + `event_id` + `last_question_seen`.
- Servidor envia estado comprimido (no todo el historial).

## Prevencion de manipulacion

- El cliente NUNCA calcula ni envia su propio puntaje.
- Cada respuesta se valida server-side contra la opcion correcta.
- Una sola respuesta valida por pregunta por participante (rechazar duplicados).
- Las respuestas fuera de tiempo se descartan.
- El `participant_id` se valida contra sesion/token de acceso al evento.

## Politica de incorporacion (resuelta)

**Decision: cerrada.** No se permite incorporacion tardia.

El operador inicia el concurso desde el panel admin, se dispara un countdown de 1 minuto con animaciones, y al llegar a 0 arranca la primera pregunta. Nadie puede sumarse despues de iniciado el countdown.

Ver "Flujo general" arriba para el detalle completo.

## Criterios de aceptacion

- [ ] El servidor controla inicio/fin de cada pregunta.
- [ ] El cliente no puede modificar su puntaje.
- [ ] Una sola respuesta valida por pregunta por participante.
- [ ] Respuestas duplicadas son rechazadas.
- [ ] Respuestas fuera de tiempo cuentan como no respondidas.
- [ ] Reconexion funciona sin perder respuestas previas.
- [ ] Ranking se actualiza en tiempo real.
- [ ] La formula de puntuacion es configurable por evento.
- [ ] El desempate sigue las reglas documentadas.
- [ ] El conjunto de preguntas queda congelado al confirmar el evento.
- [ ] Las opciones pueden barajarse por participante manteniendo correspondencia correcta.
