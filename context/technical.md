# Arquitectura tecnica

## Principios

- **Monolito modular**: no microservicios. Modulos bien definidos dentro de una sola aplicacion.
- **Separacion frontend/backend**: API REST o GraphQL, comunicacion en tiempo real aparte.
- **Server-authoritative**: el servidor es la fuente de verdad para tiempos, puntuacion y estado.
- **Mobile-first**: disenado para navegadores moviles.
- **Escalabilidad horizontal**: poder escalar instancias si es necesario.

## Stack decidido

### Frontend: SvelteKit

**Justificacion:**
- Bundles pequenos (compila a vanilla JS, sin virtual DOM).
- Curva de aprendizaje baja, desarrollo rapido.
- Ideal para UIs reactivas en tiempo real (ranking, temporizadores).
- SSR/SSG integrado (bueno para SEO de landing de eventos).
- Mobile-first nativo (PWA o hidratacion selectiva).

**Nota:** Para el panel admin, si SkeletonUI no alcanza, se puede complementar con componentes custom o evaluar React solo para esa parte (pero intentar primero todo en Svelte).

### Backend: ASP.NET Core API (.NET 10)

**Justificacion:**
- Experiencia existente del equipo (VaultShop usa ASP.NET Core 10).
- Reutilizacion de patrones: EF Core, PostgreSQL/Npgsql, MinIO, Docker Compose, health checks, rate limiting.
- SignalR nativo para tiempo real (ver abajo).
- Rendimiento excelente para APIs REST.
- Ecosistema maduro y seguro.
- Integracion natural con el stack de infraestructura ya establecido.

**Estructura propuesta (similar a VaultShop):**
```
LiveContest.Api/           # ASP.NET Core API + SignalR hubs
LiveContest.Core/          # Logica de negocio, servicios
LiveContest.Infrastructure/# EF Core, repos, MinIO, email
LiveContest.Models/        # Entidades, DTOs
LiveContest.Tests/         # xUnit + Moq
```

### Tiempo real: SignalR

**Justificacion:**
- Nativo de ASP.NET Core (como todo el backend).
- Hubs con grupos: un grupo por evento (`ContestHub` con `Groups.AddToGroupAsync(connectionId, eventId)`).
- Reconexión automatica con manejo de estado.
- Integrado con el sistema de auth (puedes usar el mismo JWT/cookies).
- Escalable: si necesitas multiples instancias, usa Redis backplane.
- Bien documentado, probado en produccion.

**Patron de uso:**
```csharp
public class ContestHub : Hub
{
    public async Task JoinEvent(string eventId)
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, eventId);
    }
    
    public async Task SubmitAnswer(string eventId, int questionId, int optionIndex)
    {
        // Validar, calcular puntos, broadcast al grupo
        await Clients.Group(eventId).SendAsync("AnswerResult", ...);
    }
}
```

### Base de datos: PostgreSQL 16

**Justificacion:**
- Mismo stack que VaultShop (Npgsql, EF Core).
- JSONB para campos flexibles.
- Escala bien a 2000 concurrentes.
- Herramientas maduras.

### Storage: MinIO

**Justificacion:**
- Ya lo usas en VaultShop.
- S3-compatible.
- Mismo patrón de `IImageStorageService` reutilizable.
- Buckets separados por organizador para aislamiento.

### Base de datos

#### Opciones

| Opcion         | Tipo          | Pros                           | Contras                        |
|----------------|---------------|--------------------------------|--------------------------------|
| PostgreSQL     | Relacional    | Robusto, JSONB, escalable      | Requiere tuning                |
| MySQL          | Relacional    | Popular, rapido                | Menos features que Postgres    |
| MongoDB        | NoSQL         | Flexible, JSON-native          | Menos consistente, joins dificiles|
| SQLite         | Relacional    | Simple, embebido               | No soporta concurrencia alta   |

#### Recomendacion

**PostgreSQL** para MVP y mas alla:
- Soporta JSONB para datos flexibles.
- Escala bien a 2.000 concurrentes.
- Herramientas maduras (migraciones, ORMs).
- Soporte para pub/sub nativo ( LISTEN/NOTIFY ) si necesitas tiempo real sin Redis.

### Cache y colas

#### MVP

- **Redis** (opcional): para cache de sesiones, ranking en vivo, colas de trabajos.
- Si el volumen es bajo, PostgreSQL puede manejar todo.
- **Batch inserts para respuestas**: acumular respuestas en memoria (`ConcurrentDictionary`) y flush a Postgres cada 2-5 segundos. Reduce carga de 2000 writes instantaneos a ~400-1000 writes batched.

#### Segunda etapa

- **Redis** para cache distribuido si escalas a multiples instancias.
- **SignalR Redis backplane** si necesitas multiples instancias del API.
- **Cola de trabajos** (Hangfire o Quartz.NET) para tareas pesadas (procesamiento de imagenes, exportaciones, reconciliacion de datos).

## Arquitectura general

```
┌──────────────────────────────────────────────────────────────┐
│                         CLIENTES                              │
│  SvelteKit (navegadores moviles, panel admin, operacion)    │
└──────────┬──────────────────────────────────┬────────────────┘
           │ HTTP/REST                        │ SignalR (WebSocket)
           ▼                                  ▼
┌──────────────────────┐          ┌────────────────────────────┐
│   API REST           │          │   SignalR Hub              │
│   (ASP.NET Core)     │          │   (ContestHub)             │
│                      │          │                            │
│  - Auth (JWT)        │◀────────▶│  - Grupos por evento       │
│  - CRUD eventos      │  shared  │  - Difusion de preguntas   │
│  - CRUD preguntas    │  state   │  - Recepcion de respuestas │
│  - CRUD elementos    │          │  - Rankings en vivo        │
│  - Exportaciones     │          │  - Reconexiones            │
│  - Health checks     │          │  - Countdown sincronizado  │
└──────────┬───────────┘          └──────────┬─────────────────┘
           │                                  │
           ▼                                  ▼
┌──────────────────────────────────────────────────────────────┐
│                    BASE DE DATOS (PostgreSQL 16)              │
│                                                               │
│  - Organizadores, Eventos, Participantes, Preguntas          │
│  - Respuestas (batch inserts), Favoritos, Metricas           │
└──────────────────────────────────────────────────────────────┘
           │
           ▼ (opcional para MVP, recomendado para escala)
┌──────────────────────┐
│   Redis              │
│   - Respuestas buffer│
│   - Ranking cache    │
│   - SignalR backplane│
└──────────────────────┘
```

## Deploy en servidor (Ubuntu VPS)

```
┌─────────────────────────────────────────────────────────┐
│                  Nginx (80/443 publico)                 │
│   /                → SvelteKit frontend (:3000 interno) │
│   /api/*           → ASP.NET Core API (:5000 interno)   │
│   /hub/*           → SignalR (WebSocket upgrade)        │
│   /images/*        → MinIO (:9000 interno, proxy)       │
└─────────────────────────────────────────────────────────┘
       │                    │                    │
       ▼                    ▼                    ▼
┌─────────────┐    ┌─────────────────┐    ┌──────────┐
│  SvelteKit  │    │  .NET API +     │    │  MinIO   │
│  Frontend   │    │  SignalR Hub    │    │  (S3)    │
│  (:3000)    │    │  (:5000)        │    │  (:9000) │
└─────────────┘    └────────┬────────┘    └──────────┘
                            │
                            ▼
                   ┌─────────────────┐
                   │  PostgreSQL 16  │
                   │  (:5432)        │
                   └─────────────────┘

Docker Compose: 4 contenedores
  1. frontend (SvelteKit)
  2. api (.NET API + SignalR)
  3. postgres
  4. minio

Separar frontend y backend permite:
- Escalar independientemente (ej: mas instancias de API si hay muchos concurrentes)
- Deploy independiente (frontend puede ser static/SSR, API es dinamica)
- Mejor aislamiento de recursos y logs
- Reutilizar el API para futuros clientes (mobile apps, otros frontends)
```

## Modulos del backend

```
LiveContest.Api/              # ASP.NET Core API + SignalR hubs
├── Controllers/              # REST endpoints
├── Hubs/                     # SignalR hubs (ContestHub)
├── Middleware/               # Auth, logging, errores, rate limiting
└── Program.cs                # Config, DI, pipeline

LiveContest.Core/             # Logica de negocio
├── Services/                 # Servicios de dominio
│   ├── ContestService        # Logica del concurso en vivo
│   ├── ScoringService        # Calculo de puntuacion
│   ├── EventService          # Gestion de eventos
│   ├── QuestionService       # Banco de preguntas
│   ├── ParticipantService    # Registro y gestion
│   ├── CatalogService        # Galeria de elementos
│   ├── FavoriteService       # Favoritos
│   ├── MetricsService        # Metricas y estadisticas
│   ├── MediaService          # Upload y procesamiento
│   └── ExportService         # Exportacion de datos
├── Interfaces/               # Contratos de servicios
└── Models/                   # DTOs, request/response objects

LiveContest.Infrastructure/   # Implementaciones externas
├── Data/                     # EF Core DbContext, repos
├── Migrations/               # Migraciones PostgreSQL
├── Storage/                  # IImageStorageService (MinIO)
├── Identity/                 # Auth, JWT, RBAC
└── BackgroundJobs/           # Hangfire/Quartz (si se usa)

LiveContest.Models/           # Entidades de dominio
├── Entities/                 # Organizer, Event, Participant, Question, etc.
├── Enums/                    # Estados, tipos
└── ValueObjects/             # Objetos de valor

LiveContest.Tests/            # xUnit + Moq
├── Unit/                     # Tests de servicios
├── Integration/              # Tests de API, DB
└── Load/                     # Scripts de load testing
```

### Senales de salud

Siguiendo el patron de VaultShop:
- `/health/live` — liveness (200 si el proceso responde).
- `/health/ready` — readiness (200/503, verifica DB + MinIO + SignalR).

## Requisitos no funcionales

### Rendimiento

- **Concurrentes**: 2.000 participantes simultaneos.
- **Latencia pregunta→respuesta**: < 500ms (ida y vuelta).
- **Actualizacion de ranking**: cada 2-5 segundos.
- **Tiempo de carga inicial**: < 3s en 3G.

### Seguridad

- **HTTPS** obligatorio.
- **Autenticacion** por JWT o session tokens.
- **Autorizacion** basada en roles (RBAC).
- **Validacion** de inputs en backend (nunca confiar en el cliente).
- **Proteccion contra inyeccion** (SQL, NoSQL, comandos).
- **Rate limiting** en endpoints sensibles (registro, respuestas).
- **CORS** configurado correctamente.
- **Headers de seguridad** (Helmet, CSP).
- **Datos personales** cifrados en transito y en reposo si es sensible.

### Disponibilidad

- **Uptime objetivo**: 99.5% (no critico para MVP).
- **Graceful degradation**: si cae el tiempo real, el API REST sigue funcionando.
- **Backups**: diarios de la base de datos.

### Escalabilidad

- **Horizontal**: poder agregar mas instancias del backend.
- **Sticky sessions**: si usas WebSocket, necesitas sesion persistente o Redis pub/sub.
- **CDN**: para imagenes y assets estaticos.

### Testing

- **Unit tests**: logica de negocio (scoring, validaciones).
- **Integration tests**: endpoints de API, flujos completos.
- **Load tests**: antes de cada evento real, simular 2.000 concurrentes.
- **E2E tests**: flujos criticos (registro, concurso, resultados).

## Criterios de aceptacion

- [ ] Arquitectura modular, no microservicios.
- [ ] Frontend y backend desacoplados.
- [ ] Tiempo real server-authoritative.
- [ ] Base de datos relacional (PostgreSQL recomendado).
- [ ] Imagenes fuera de la base de datos.
- [ ] Soporta 2.000 concurrentes (validado con load tests).
- [ ] Seguridad: HTTPS, auth, RBAC, validacion de inputs.
- [ ] Backups automaticos.
- [ ] Testing: unit, integration, load, E2E.
