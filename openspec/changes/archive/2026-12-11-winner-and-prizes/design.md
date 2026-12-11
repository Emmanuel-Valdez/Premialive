# Design — winner-and-prizes

## Context

Ver `proposal.md — Why`: el concurso ya corre 60s countdown → 15×35s+4s → `finalizado` con `RankingService` (`puntaje→bonus→perfectas`) y `GET /resultado` preview con `Favorito.ElementoSnapshot` inmutable (`SET NULL`, thumb/webp MinIO). `Evento` ya tiene `CountdownStartedAt, ContestStartedAt, PreguntaActual*`, `Premio, PremioConsuelo, ConsueloHabilitado/MinRespuestas, TiempoPorPreguntaSec` y `ContestService` con `IContestStateStore` single-instance y `ContestHub` grupos `evento_{id}`. `admin-panel-ui` ya muestra `resultado` con ganador sugerido y top10. Falta formalizar: persistir ganador oficial, sorteo consuelo auditable entre `>= N` respuestas, y ciclo `PremioEntrega pendiente→entregado` antes de `archivado`, sin romper `contest-realtime` ni aislamiento `HasQueryFilter/IgnoreQueryFilters` existente. Stack fijo: ASP.NET 10 API + SvelteKit + SignalR + PostgreSQL 16 jsonb + MinIO, monolito modular, Docker Compose 4 contenedores, Nginx `/hub` con `Upgrade/Connection`.

## Goals / Non-Goals

**Goals:**
- Confirmación server-authoritative idempotente con auditoría (`por/at`) y `PremioEntrega` principal en `pendiente` + broadcast `ganador_confirmado`.
- Sorteo consuelo crypto-auditable (`RandomNumberGenerator`) con elegibilidad configurable, snapshot y re-sorteo con `?forzar`.
- Máquina `PremioEntrega` `pendiente→entregado` transicional de a un paso, listable y exportable CSV con tenant 404 (no 403).
- `finalizado → archivado` bloqueado hasta `ganador_confirmado` y `consuelo_sorteado|descartado`.
- Frontend amplia `resultado` sin re-escribir `admin-panel-ui`: confirmar, sortear, gestionar estados, exportar, suscribir broadcasts.
- Migración `AddWinnerAndPrizes` nullable reversible, 0 downtime para eventos ya `finalizado`.

**Non-Goals:**
- Cambiar fórmula `ScoringService` ni desempate, ni ranking `batch` distinto a `AddContestRealtime`.
- Reparto automático entre empates compartidos (ya exponen `posicion` igual; queda nota manual).
- Integraciones ecommerce/email-marketing/analytics/payment/multi-language/mobile/2FA/audit completa — ver `proposal.md — No-objetivos`.
- Redis backplane o múltiples instancias — sigue `IContestStateStore ConcurrentDictionary` single-instance.

## Decisions

### Decisión 1: `PremioEntrega` entidad separada + columnas resumen en `Evento` (híbrido)
- **Elegido:** nueva tabla `premio_entregas` (`tipo, estado, descripcion, snapshot_json`) con `organizador_id` denormalizado desde `Evento` + columnas resumen en `Evento` (`ganador_participante_id, ganador_confirmado_at/por, consuelo_ganador_id, consuelo_sorteado_at/seed/snapshot_json/descartado_at`) para queries rápidas `GET /eventos` sin join y para `HasQueryFilter` simple (`premio_entregas.organizador_id == CurrentOrganizadorId`). `PremioEntrega` referencia `Evento` CASCADE y `Participante` RESTRICT.
- **Alternativas:** solo columnas en `Evento` (no escala a 2 premios, pierde historial estados), solo tabla sin columnas (obliga join por cada `GET /eventos` y `PATCH archivado` requiere subquery). Descartadas.
- **Justificación:** monolito modular — una entidad dominio clara facilita `RankingService` ya existente + `WinnerService`; migración nullable no rompe datos (ver Context).

### Decisión 2: Sorteo con `System.Security.Cryptography.RandomNumberGenerator.GetInt32` + `consuelo_snapshot_json` + `seed` auditado
- **Elegido:** `RandomNumberGenerator.GetInt32(elegibles.Count)` para elegir índice, persistir `seed =  RandomNumberGenerator.GetBytes(32) → Base64` y `snapshot_json = elegibles ids ordenados` (jsonb) + `consuelo_elegibles_count`. Re-sorteo solo `?forzar=true` guarda previo `ganador_id` en `PremioEntrega.notas` con timestamp.
- **Alternativas:** `new Random()` (predecible, no auditable, mismo bug que sorteos anteriores), `Guid.NewGuid()` orden (sesgado, no uniforme), librería externa `Random.org` (dependencia externa, latencia AR). Descartadas.
- **Justificación:** Ley 25.326 exige trazabilidad de sorteos con datos personales; seed + snapshot permite re-auditar sin exponer datos a terceros. Sin pago ni latencia extra.

### Decisión 3: Confirmación idempotente vía `WinnerService` reutilizando `RankingService`, no recalcular ranking nuevo
- **Elegido:** `WinnerService.ConfirmarAsync` hace `ranking = await _ranking.GetRankingAsync(eventoId)` (agrupación `Participante` + `Respuestas` + `AsignarPosiciones`) y toma `ranking.First()` (o todos con `posicion==1` para empates). Si `PremioEntrega principal` ya existe, retorna mismo. Transacción `Serializable` con `SELECT ... FOR UPDATE` implícito vía `SaveChanges` + check `GanadorParticipanteId` antes de insertar para evitar race doble confirmación.
- **Alternativas:** recalcular con SQL crudo `GROUP BY` distinto (duplica lógica, diverge de `RankingService`), crear ranking nuevo materializado (over-engineering). Descartadas.
- **Justificación:** misma fuente de verdad que `ContestService` y `admin-panel-ui`; evita inconsistencia `finalizado` vs `archivado`.

### Decisión 4: Elegibles consuelo = `HAVING count(respuestas) >= consuelo_min_respuestas` con `consuelo_min_respuestas` default `cantidad_preguntas`
- **Elegido:** query `Participantes.Where(p=>p.EventoId==eventoId).Where(p=>p.Respuestas.Count >= min).Where(p=>p.Id != ganadorId).ToListAsync()`, `min = evento.ConsueloMinRespuestas >0 ? evento.ConsueloMinRespuestas : evento.CantidadPreguntas`. Si `consuelo_min_respuestas==0`, elegibles = todos excepto ganador.
- **Alternativas:** exigir `count == cantidad_preguntas` fijo (no permite “al menos N” de `contest.md`), exigir tiempo de respuesta (no pedido). Descartadas.
- **Justificación:** configurable por evento en `context/contest.md`, ya expuesto en `Evento`.

### Decisión 5: Estados `PremioEntrega` con `enum EstadoPremio` y validador `PremioEntregaService.CanTransition(origen,destino)` secuencial estricto, expone `PATCH /premios/{id}/estado`
- **Elegido:** `bool IsValid(EstadoPremio from, EstadoPremio to) => (int)to == (int)from +1` (pending 0→1→2→3→4). No permite saltos ni regreso, simple de testear. `PlatformAdmin` usa `IgnoreQueryFilters` pero mismo validador.
- **Alternativas:** máquina con `Stateless` librería (overkill), permitir saltos con `force` (pierde auditoría `pendiente→entregado` de `domain-model.md`). Descartadas.
- **Justificación:** `domain-model.md` define 5 estados lineales; transición de a uno es trazable para operador logístico.

### Decisión 6: Broadcast reutiliza `ContestHub` + `IContestNotifier` existente, sin nuevo Hub
- **Elegido:** ampliar `IContestNotifier` con `BroadcastGanadorConfirmado(eventoId, payload)` y `BroadcastConsueloSorteado`, implementado en `ContestHubNotifier` que hace `Clients.Group($"evento_{eventoId}").SendAsync("ganador_confirmado", payload)` y `SendAsync("consuelo_sorteado")`. `PremiosController` inyecta `IContestNotifier` y `IContestStateStore` para verificar conexiones pero no necesita `LoopTask`.
- **Alternativas:** crear `PremiosHub` separado (duplica auth mixta JWT/ParticipantCode, grupos), usar `SSE` (no bidireccional). Descartadas.
- **Justificación:** `technical.md` ya decidió SignalR grupos `evento_{id}`; reutiliza auth `ContestHub` (`OnConnectedAsync` valida JWT/ParticipantCode) y Nginx `/hub` ya configurado.

### Decisión 7: Export CSV streaming con `StringBuilder` + `Response.Body` y `Content-Disposition`, aislado por tenant, sin librería Excel
- **Elegido:** `GET /premios/export?format=csv` y `.../ranking/export` hacen owner check (`Evento.OrganizadorId == CurrentOrganizadorId || PlatformAdmin IgnoreQueryFilters` → `404` si falla) y escriben `text/csv; charset=utf-8` con `BOM \uFEFF` + `es-AR` `;` vs `,` según `Accept-Language`? Se fija `,` para compat Excel, header `posicion,participante_id,nombre,email,puntaje_total,bonus_total,perfectas,premio,estado_premio`. Usa `await using writer` sobre `Response.BodyWriter` para no buffer entero en memoria (escala a 2.000 filas).
- **Alternativas:** ` ClosedXML / EPPlus` (pesado, no pedido), guardar archivo temporal MinIO (innecesario). Descartadas.
- **Justificación:** `catalog-and-favorites` ya exporta `GET /metricas/catalogo/export?format=csv` con mismo patrón; consistencia.

### Decisión 8: Frontend Svelte 5 amplia `src/routes/admin/eventos/[id]/resultado/+page.svelte` existente, no nueva ruta
- **Elegido:** `+page.ts` loader hace `apiFetch /resultado, /ranking, /premios, /eventos/{id}` en paralelo; `+page.svelte` muestra `GanadorCard` (nombre, `puntaje/bonus/perfectas`, 3 `FavoritoSnapshot` thumb/webp o fallback `ElementoSnapshot` si `thumb` null), botón `Confirmar ganador` (disables si ya confirmado, modal confirm), `ConsueloCard` (elegibles badge `99`, botón `Sortear`, `Re-sortear?forzar`, `Descartar`), `Tabla Premios` con `<select>` estado que hace `PATCH` secuencial y toast. Suscribe `contestHub.on("ganador_confirmado", ...)` y `onConsueloSorteado` para banner si el operador deja pestaña abierta.
- **Alternativas:** ruta nueva `/premios` (fragmenta navegación), modal global (más esfuerzo). Descartadas.

## Risks / Trade-offs

- **Race doble confirmación / doble sorteo** → Mitigación: transacción `Serializable` + check previo `GanadorParticipanteId != null`/`ConsueloSorteadoAt != null` antes de insertar; índice único `ux_premio_evento_tipo` en `premio_entregas` como segunda barrera; reintento con `409 ya_confirmado/ya_sorteado`.
- **Sorteo percibido injusto (Random vs crypto)** → Mitigación: `RandomNumberGenerator` documentado en `GET /premios` como `seed` + `snapshot_json` + `sorteado_at`; frontend muestra “Sorteo auditado” y permite descargar snapshot.
- **Evento `finalizado` sin `PremioEntrega` por eventos viejos pre-migración** → Mitigación: migración deja `NULL` y `GET /resultado` sigue mostrando ganador sugerido; `PATCH archivado` permite `?allow_legacy=true` para `PlatformAdmin` (warning toast) sin bloquear archivos históricos.
- **HasQueryFilter en `PremioEntrega` vía `organizador_id` denormalizado puede desincronizarse si `Evento.OrganizadorId` cambiara** → Mitigación: `OrganizadorId` nunca cambia tras crear `Evento` (validado en `EventosController`), y se setea al crear `PremioEntrega` desde `Evento.OrganizadorId` en misma transacción; no hay update de `organizador_id`.
- **Broadcast a 2.000 conexiones puede bloquear request HTTP** → Mitigación: `BroadcastGanadorConfirmado` es `await Clients.Group(...).SendAsync` no iterando `SendToConnectionAsync` por cada; SignalR ya resuelve fan-out. No bloquea más que `ranking_updated` ya existente.
- **CSV de 2.000 filas con snapshots puede ser 2-3 MB, timeout Nginx** → Mitigación: streaming chunked, `proxy_read_timeout 3600s` ya en `admin-panel-ui`, `Content-Length` no requerido.
- **Re-sorteo con `forzar` puede generar reclamo legal** → Mitigación: audit trail en `PremioEntrega.notas` + `consuelo_sorteos_previos` expuesto; UI exige segundo modal “¿Re-sortear? Esta acción queda registrada”.

## Migration Plan

1. **Migrations:** `dotnet ef migrations add AddWinnerAndPrizes` con `Up` que `AddColumn` 8 columnas `Eventos` nullable + `CreateTable premio_entregas` con `HasQueryFilter`, índices, FKs. `Down` revierte. Se prueba con `ApplicationDbContextModelSnapshot` igual que `AddContestRealtime` (jsonb vs `HasConversion` InMemory).
2. **Seed/Deploy:** `Program.cs` ya `MigrateAsync` al iniciar — sin seed nuevo. Docker `api` reinicia y aplica migración; no requiere `MinIO` ni `frontend` rebuild más que assets.
3. **Compatibilidad:** `GET /eventos`, `GET /ranking`, `GET /resultado` existentes siguen retornando 200; nuevos campos `ganador_*` son `null/false` para eventos no confirmados. Frontend viejo (`main`) ignora campos nuevos (extra JSON).
4. **Rollback:** `dotnet ef database update <prev>` o `Down` en nueva release; si ya se confirmaron ganadores, rollback pierde `premio_entregas` — se documenta y se hace backup `pg_dump` previo deploy.
5. **Verification:** `FlujoCompletoConcursoTests` ampliado hasta `archivado` (ver tasks); `openspec validate winner-and-prizes --strict` sin warnings.

## Open Questions

- Ninguna bloqueante. Diferible: ¿Exponer `GET /api/eventos/{id}/premios` paginado si hay >2 premios por múltiples sorteos futuros? MVP tiene 1-2 filas, se deja sin paginación y se evalúa si se añade 2º/3º puesto.
