# Decisiones pendientes, riesgos y preguntas abiertas

## Decisiones resueltas

### 1. Stack tecnologico -- RESUELTO

**Decision:** SvelteKit (frontend) + ASP.NET Core 10 API (backend) + PostgreSQL + MinIO.

**Justificacion:**
- Equipo tiene experiencia solida con .NET (VaultShop: ASP.NET Core 10, EF Core, Npgsql, MinIO, Docker Compose).
- SvelteKit: bundles pequenos, ideal para UIs reactivas en tiempo real, SSR/SSG integrado.
- .NET API: reutiliza patrones de infra, health checks, rate limiting, auth.
- PostgreSQL y MinIO: mismo stack probado en produccion.

### 2. Tecnologia de tiempo real -- RESUELTO

**Decision:** SignalR (nativo de ASP.NET Core).

**Justificacion:**
- Nativo del stack .NET elegido.
- Hubs con grupos (un grupo por evento).
- Reconexión automatica.
- Integrado con auth (JWT/cookies).
- Escalable con Redis backplane si hace falta.
- Bien probado en produccion.

### 3. Regla del premio -- RESUELTO

**Decision:** El ganador recibe su 1ra preferencia (caso Ukiyo). Las otras 2 preferencias se conservan como alternativas e informacion comercial.

**Nota:** La regla es configurable por evento, pero el MVP implementa la 1ra preferencia como default.

### 4. Politica de incorporacion -- RESUELTO

**Decision:** Cerrada. Nadie se suma una vez que arranca el concurso.

**Mecanica de inicio:**
1. El operador inicia el concurso desde el panel admin.
2. Se dispara un countdown de 1 minuto para todos los participantes conectados.
3. Durante el countdown: animacion, expectativa, "el concurso comienza en...".
4. Al llegar a 0: arranca la primera pregunta.
5. Nadie puede sumarse despues de iniciado el countdown.

**Ventajas:**
- Todos arrancan en igualdad de condiciones.
- El countdown genera expectativa y da tiempo para prepararce.
- Simple de implementar: un flag `started_at` en el evento.

### 5. Formula de puntuacion -- RESUELTO

**Decision:** Lineal. `base=100 + bonus_velocidad(base * (tiempo_restante / tiempo_total) * 0.5)`.

**Ejemplo con pregunta de 30s:**
- Instantanea: 150 puntos (100 + 50 bonus).
- A los 15s: 125 puntos.
- A los 29s: 102 puntos.
- Fuera de tiempo: 0 puntos.

### 6. Pesos de popularidad ponderada -- RESUELTO

**Decision:** `score = votos_1ra * 3 + votos_2da * 2 + votos_3ra * 1`.

### 7. Almacenamiento de imagenes -- RESUELTO

**Decision:** MinIO (ya en uso en VaultShop). Buckets separados por organizador.

### 8. Deploy -- RESUELTO

**Decision:** Docker Compose con 4 contenedores en el servidor Ubuntu VPS existente.
- `frontend` (SvelteKit SSR/static).
- `api` (.NET API + SignalR).
- `postgres` (PostgreSQL 16).
- `minio` (storage de imagenes).

Detras de Nginx como reverse proxy (ya configurado en el servidor).

**Justificacion:** Separar frontend y backend permite escalar independientemente, deploy independiente, y reutilizar el API para futuros clientes o mobile apps.

### 9. Isolacion de datos por organizador -- RESUELTO

**Decision:** Todo asociado al organizador/tienda. Participantes, productos, estadisticas, metricas, todo separado por organizador.

**Justificacion:** Permite segmentar y exportar datos por organizador. Si se consiguen mas clientes, cada uno tiene su espacio aislado. Facilita cumplimiento legal y evita mezcla de datos.

### 10. Imagenes referenciables por URL -- RESUELTO

**Decision:** Las imagenes pueden ser referenciadas por URL externa (ej: de Ukiyo) o subidas a MinIO.

**Justificacion:** Ahorra tener que re-subir todo el catalogo existente. El organizador elige caso por caso: si ya existe en otra plataforma, referenciar; si es nueva, subir.

### 11. Sorteo de consuelo -- RESUELTO

**Decision:** Al finalizar el concurso, despues de confirmar al ganador principal, se puede hacer un sorteo entre los participantes que completaron todas las respuestas (o al menos N).

**Mecanica:**
- El organizador configura si habilita el sorteo de consuelo y que premio se entrega.
- Se sortea entre los que completaron el minimo de respuestas configurado.
- Se excluye al ganador principal.
- Se muestra al ganador del sorteo.

**Justificacion**: Incentiva a completar todas las respuestas, premio consuelo para participantes, engagement.

### 12. Autenticacion y autorizacion -- RESUELTO

**Decision:** Dos sistemas separados:

**Para organizadores y admins:**
- ASP.NET Core Identity (password hashing con PBKDF2)
- JWT Bearer tokens para API
- Cuenta unica por organizador (no multiples usuarios)
- Roles: Organizador, PlatformAdmin
- Flujo de registro publico + seed inicial
- Sin 2FA por ahora (se puede agregar despues)

**Para participantes:**
- Sin cuenta permanente
- Codigo de acceso unico por evento (token)
- Autenticacion via codigo, no password
- No usan Identity framework

**Ver:** `context/auth.md` para detalles completos.

### 13. Roadmap de cambios -- RESUELTO

**Decision:** Orden propuesto de changes:
1. `mvp-foundation` (completado, 68/68 tasks, archivado `2026-11-15-mvp-foundation`, commit `47aec6a`) - estructura, modelo de datos, APIs CRUD basicas
2. `add-auth` (completado, 21/21 tasks, archivado `2026-12-06-add-auth`, commit `9eaf5a8`) - Identity + JWT, RBAC, tenant por claim, hardenings H1-H5, specs sincronizados
3. `participant-registration` (siguiente) - registro de participantes
4. `question-bank` - banco de preguntas
5. `catalog-and-favorites` - catalogo y favoritos
6. `media-upload` - upload y procesamiento de imagenes
7. `contest-realtime` - logica de concurso en tiempo real (SignalR)
8. `admin-panel-ui` - panel administrativo con SvelteKit
9. `winner-and-prizes` - identificacion de ganador y sorteo de consuelo

**Ver:** `context/roadmap.md` para detalles de cada change.

---

## Riesgos tecnicos

### 1. Concurrencia alta (2.000 participantes)

**Riesgo**: El sistema no soporta la carga esperada.

**Mitigacion**:
- Load tests antes de cada evento real.
- Optimizar queries de base de datos.
- Cache de ranking en Redis si es necesario.
- Escalabilidad horizontal del backend.

**Probabilidad**: Media.

**Impacto**: Alto.

---

### 2. Sincronizacion de tiempo real

**Riesgo**: Participantes ven estados inconsistentes o desincronizados.

**Mitigacion**:
- Server-authoritative: el servidor decide todo.
- Reconexion robusta con handshake.
- Tests de sincronizacion con multiples clientes.

**Probabilidad**: Media.

**Impacto**: Alto.

---

### 3. Reconexion de participantes

**Riesgo**: Participantes pierden conexion y no pueden volver.

**Mitigacion**:
- Mecanismo de reconexion con backoff.
- Estado del servidor persistente (no perder respuestas).
- UI clara cuando hay problemas de conexion.

**Probabilidad**: Alta (especialmente en mobiles).

**Impacto**: Medio.

---

### 4. Procesamiento de imagenes

**Riesgo**: El procesamiento de imagenes es lento o consume muchos recursos.

**Mitigacion**:
- Procesamiento async (BackgroundService o Hangfire).
- Limites de tamano claros.
- Herramientas eficientes (.NET: ImageSharp o SkiaSharp).

**Probabilidad**: Baja.

**Impacto**: Medio.

---

### 5. Seguridad de datos personales

**Riesgo**: Fuga de datos o acceso no autorizado.

**Mitigacion**:
- Encriptacion en transito (HTTPS) y reposo si es sensible.
- RBAC estricto.
- Auditoria de accesos.
- Revision legal de politicas.

**Probabilidad**: Baja.

**Impacto**: Muy alto (legal, reputacional).

---

## Riesgos de negocio

### 1. Primer evento falla tecnicamente

**Riesgo**: El primer evento real tiene problemas tecnicos que dañan la reputacion.

**Mitigacion**:
- Load tests exhaustivos.
- Evento "beta" interno antes del real.
- Plan de contingencia (pausar, cancelar).
- Soporte tecnico durante el evento.

**Probabilidad**: Media.

**Impacto**: Alto.

---

### 2. Baja participacion

**Riesgo**: Los participantes se registran pero no completan el concurso.

**Mitigacion**:
- UX simple y rapida.
- Recordatorios antes del evento.
- Mecanica engaging (ranking en vivo).
- Premios atractivos.

**Probabilidad**: Media.

**Impacto**: Medio.

---

### 3. Organizadores no usan la plataforma

**Riesgo**: Despues de Ukiyo, otros organizadores no adoptan la plataforma.

**Mitigacion**:
- Plataforma realmente agnostica (no hardcodear Ukiyo).
- Documentacion clara.
- Soporte a organizadores.
- Precios competitivos.

**Probabilidad**: Media.

**Impacto**: Alto (si el objetivo es escalar).

---

## Supuestos razonables

1. **Conexion de participantes**: asumimos que la mayoria tiene conexion 3G/4G estable. Si no, la reconexion es critica.

2. **Dispositivos moviles**: asumimos que >90% de los participantes usan mobile. Mobile-first es correcto.

3. **Volumen inicial**: asumimos que los primeros eventos tendran <500 participantes. 2.000 es el objetivo, no el punto de partida.

4. **Complejidad de imagenes**: asumimos que el procesamiento no sera el cuello de botella. Si lo es, migrar a SaaS.

5. **Legislacion**: asumimos que la Ley 25.326 es suficiente. Si el negocio escala a otros paises, necesitaran cumplir GDPR u otras.

6. **Idioma**: asumimos que MVP es solo español. Internacionalizacion es segunda etapa.

---

## Preguntas abiertas

1. ¿Cual es el presupuesto mensual para infraestructura?
2. ¿Quien operara los eventos en vivo? ¿El equipo tecnico o el cliente?
3. ¿Se necesita integracion con algun sistema de pagos para cobrar entrada?
4. ¿Hay requisitos de accesibilidad (WCAG)?
5. ¿Se necesita soporte para multiples idiomas desde el inicio?
6. ¿Cual es el SLA esperado para eventos en vivo?
7. ¿Se integrara con alguna herramienta de email marketing desde el MVP?
8. ¿Se necesita API publica para terceros?
