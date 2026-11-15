# Panel administrativo y operacion

## Panel administrativo

### Funcionalidades

#### Gestion de organizadores (solo admin de plataforma)

- Crear, editar, desactivar organizadores.
- Asignar usuarios administradores al organizador.
- Configuracion global del organizador: logo, colores, datos de contacto.

#### Gestion de eventos

- Crear evento nuevo (desde cero o desde plantilla).
- Editar evento en estado borrador o programado.
- Duplicar evento existente (copia completa con preguntas, config, galeria).
- Archivar evento finalizado.
- Cancelar evento (si no se va a realizar).

**Configuracion del evento:**
- Nombre, descripcion.
- Fecha y hora de inicio.
- Duracion total.
- Cantidad de preguntas.
- Tiempo por pregunta.
- Activar/desactivar catalogo.
- Activar/desactivar favoritos.
- Configuracion de puntuacion (base, factor de velocidad).
- Regla del premio.
- Bases y condiciones (texto).
- Texto de consentimiento comercial.
- Identidad visual: colores, logo, banner, fondo.

#### Administracion de galeria

- Alta, edicion, eliminacion de elementos.
- Importacion CSV.
- Gestion de imagenes (ver `media.md`).
- Ordenamiento manual.
- Asignacion a eventos (si la galeria es compartida).

#### Banco de preguntas

- Crear, editar, eliminar preguntas.
- Asignar categoria y dificultad.
- Subir imagen de pregunta (opcional).
- Estados: borrador, publicada, archivada.
- Filtrar por categoria, dificultad, estado.
- Importar preguntas desde CSV (evaluacion futura).

#### Preparacion del evento

1. Seleccionar banco de preguntas del organizador.
2. Seleccion aleatoria automatica (15-20).
3. Revision manual: ver las preguntas seleccionadas.
4. Reemplazar preguntas si es necesario.
5. Confirmar conjunto (queda congelado).

#### Gestion de premios

- Configurar premio del evento (descripcion, imagen, valor).
- La regla de asignacion es configurable.
- **Premio de consuelo** (opcional):
  - Descripcion del premio.
  - Minimo de respuestas para ser elegible (default: todas).
  - Se sortea entre los que completaron el minimo, excluyendo al ganador principal.

#### Consulta de participantes

- Ver lista de inscriptos por evento.
- Buscar por nombre, email.
- Filtrar por consentimiento comercial.
- Exportar.

#### Estadisticas

- Resumen por evento: inscriptos, activos, completaron favoritos, respuestas correctas promedio.
- Metricas de catalogo (ver `catalog.md`).
- Resultados del concurso: ranking, ganador, puntuaciones.
- Exportar resultados.

## Panel de operacion en vivo

### Vista durante el concurso

```
┌─────────────────────────────────────────────────────────────────┐
│  OPERACION EN VIVO — Evento: [nombre]                           │
├─────────────────────────────────────────────────────────────────┤
│                                                                  │
│  Estado: EN_VIVO     Participantes conectados: 1.247/1.500      │
│                                                                  │
│  ┌─────────────────────────────────────────────────────────┐    │
│  │  Pregunta 7/15                                          │    │
│  │  "¿Cual de estas prendas es de algodon organico?"       │    │
│  │                                                         │    │
│  │  ████████████████░░░░░░░░  Tiempo: 18s / 35s           │    │
│  │                                                         │    │
│  │  Respondieron: 1.102 / 1.247                           │    │
│  └─────────────────────────────────────────────────────────┘    │
│                                                                  │
│  ┌──────────────────┐  ┌────────────────────────────────────┐  │
│  │  TOP 5 RANKING   │  │  CONTROLES                         │  │
│  │                  │  │                                    │  │
│  │  1. Juan P. 850  │  │  [⏸ Pausar]  [▶ Siguiente]         │  │
│  │  2. Maria G. 820 │  │  [✕ Cancelar concurso]            │  │
│  │  3. Luis R. 790  │  │  [⚙ Incidente]                    │  │
│  │  4. Ana S. 775   │  │                                    │  │
│  │  5. Pedro M. 760 │  │                                    │  │
│  └──────────────────┘  └────────────────────────────────────┘  │
│                                                                  │
└─────────────────────────────────────────────────────────────────┘
```

### Funciones del operador

- **Iniciar concurso**: comienza la primera pregunta.
- **Pausar**: congela el temporizador (para incidentes).
- **Siguiente**: avanza a la siguiente pregunta manualmente (si es necesario).
- **Cancelar**: termina el concurso antes de tiempo.
- **Gestionar incidentes**: registrar problemas tecnicos.
- **Ver ranking en vivo**.
- **Ver cantidad de conectados y respondiendo**.
- **Ver pregunta actual y estado**.

### Post-concurso (operador)

- **Confirmar ganador principal**: valida el resultado y lo marca como confirmado.
- **Ver detalles del ganador**: nombre, puntaje, sus 3 favoritos.
- **Sorteo de consuelo** (si esta habilitado):
  - Boton "Realizar sorteo de consuelo".
  - Muestra al ganador del sorteo.
  - Permite re-sortear si es necesario.
- **Exportar resultados**: ranking completo, metricas, participantes.

## Roles y permisos

### Roles definidos

| Rol                      | Alcance                           | Permisos principales                      |
|--------------------------|-----------------------------------|-------------------------------------------|
| Admin de plataforma      | Todo el sistema                   | Gestionar organizadores, soporte, config  |
| Admin de organizador     | Su organizador                    | Todo dentro de su organizador             |
| Editor                   | Su organizador                    | Crear/editar eventos, preguntas, elementos|
| Operador de evento       | Evento especifico                 | Panel de operacion en vivo                |
| Solo lectura             | Su organizador                    | Ver datos, exportar, sin editar           |

### Permisos granulares (ejemplos)

- Crear evento: admin org, editor.
- Eliminar evento: solo admin org.
- Operar en vivo: admin org, editor, operador.
- Ver participantes con datos personales: admin org, editor.
- Exportar datos: admin org, editor.
- Gestionar organizadores: solo admin plataforma.

## Estados del evento

```
borrador ──▶ programado ──▶ en_preparacion ──▶ en_vivo ──▶ finalizado ──▶ archivado
    │              │               │               │             │
    │              │               │               │             └── gestion premio
    │              │               │               │
    │              │               │               └── cancelar (→ cancelado)
    │              │               │
    │              │               └── confirmar preguntas (congela)
    │              │
    │              └── se puede editar hasta aqui
    │
    └── edicion libre
```

### Transiciones validas

| Desde            | A                | Condicion                              |
|------------------|------------------|----------------------------------------|
| borrador         | programado       | Tiene config minima (nombre, fecha)    |
| programado       | en_preparacion   | Faltan < 30 min para el inicio         |
| programado       | borrador         | Todavia no esta en preparacion         |
| en_preparacion   | en_vivo          | Operador inicia el concurso            |
| en_preparacion   | cancelado        | Operador cancelo antes de iniciar      |
| en_vivo          | finalizado       | Ultimo pregunta cerro                  |
| en_vivo          | cancelado        | Operador cancelo durante el concurso   |
| finalizado       | archivado        | Admin decide archivar                  |

## Plantillas y duplicacion

### Duplicar evento

- Copia todas las configuraciones.
- Copia el conjunto de preguntas (ya congelado).
- NO copia participantes ni respuestas.
- NO copia metricas.
- Copia galeria si es especifica del evento.

### Plantillas

- Un evento archivado puede guardarse como plantilla.
- La plantilla incluye: config, reglas, puntuacion, identidad visual.
- NO incluye datos especificos de un evento (fechas, participantes).
- Al crear desde plantilla, se genera un nuevo evento en borrador.

## Criterios de aceptacion

- [ ] Se pueden gestionar organizadores (crear, editar, desactivar).
- [ ] Se pueden crear, editar, duplicar, archivar eventos.
- [ ] La configuracion del evento es completa (ver lista arriba).
- [ ] La identidad visual es personalizable por evento.
- [ ] El banco de preguntas es reutilizable entre eventos.
- [ ] La seleccion aleatoria de preguntas funciona con filtros.
- [ ] El conjunto de preguntas se congela al confirmar.
- [ ] El panel de operacion en vivo muestra estado en tiempo real.
- [ ] Los controles de operacion funcionan (iniciar, pausar, siguiente, cancelar).
- [ ] Los roles y permisos estan implementados y isolados.
- [ ] Se pueden consultar y exportar participantes.
- [ ] Se pueden consultar y exportar resultados.
- [ ] La duplicacion de eventos funciona correctamente.
- [ ] Las plantillas permiten reutilizar configuraciones.
