# Spec Delta — winner-and-prizes

## Purpose

Permite identificar, confirmar y premiar al ganador del concurso y sortear un premio de consuelo auditable, gestionando el ciclo de vida de la entrega hasta el archivado del evento.

## ADDED Requirements

### Requirement: Identificación determinística del ganador principal

El sistema SHALL calcular el ganador principal al `finalizado` usando `RankingService.GetRankingAsync` con desempate `puntaje_total → bonus_total → perfectas → empate compartido`, sin re-sortear, y exponerlo vía `GET /api/eventos/{id}/resultado`.

#### Scenario: Ganador único por mayor puntaje

- **WHEN** evento 10 está `finalizado` con ranking A:1500, B:1200, C:900
- **THEN** `GET /resultado` retorna `ganador_principal.participante_id=A` con `puntaje_total=1500` y `posicion=1`

#### Scenario: Desempate por bonus

- **WHEN** A y B empatan `puntaje=1200` pero `bonus A=250` vs `B=200`
- **THEN** `ganador_principal` es A y ranking lista A antes que B

#### Scenario: Empate compartido expone múltiples ganadores

- **WHEN** A y B empatan en `puntaje, bonus, perfectas`
- **THEN** ambos comparten `posicion=1` y `GET /resultado` retorna `ganadores=[A,B]` con `empate_compartido=true` y el siguiente es `posicion=3`

#### Scenario: Evento no finalizado bloquea resultado

- **WHEN** se invoca `GET /resultado` con evento en `en_vivo` o `en_preparacion`
- **THEN** se retorna `409 concurso_no_finalizado` y no se expone ganador

#### Scenario: Aislamiento por evento

- **WHEN** organizador A consulta `GET /api/eventos/10/resultado` (evento de A) y `GET /api/eventos/11/resultado` (evento de B)
- **THEN** cada uno ve solo ganadores de su evento y cross-tenant retorna `404`

### Requirement: Ganador con sus 3 favoritos snapshot inmutable

El sistema SHALL incluir en `GET /resultado` y `GET /premios` los 3 favoritos del ganador con `ElementoSnapshot { nombre, descripcion, imagen_principal, precio, moneda, categoria }` inmutable aunque el `Elemento` original haya sido borrado (`SET NULL`).

#### Scenario: Ganador muestra 3 favoritos con snapshot

- **WHEN** ganador Juan P. tiene favoritos posiciones 1,2,3 con snapshots guardados
- **THEN** `GET /resultado` retorna `ganador_principal.favoritos=[ {posicion:1, snapshot:{nombre, precio...}}, ...]` y `premio_descripcion` es la 1ra preferencia

#### Scenario: Snapshot sobrevive a borrado de elemento

- **WHEN** el `Elemento` de la 1ra preferencia se elimina tras `finalizado`
- **THEN** `GET /resultado` sigue mostrando la tarjeta con `imagen_principal` thumb y datos congelados, sin 404

#### Scenario: Ranking completo incluye favoritos del top

- **WHEN** se invoca `GET /ranking` tras `finalizado`
- **THEN** cada entry expone opcionalmente `favoritos_snapshot` si el cliente tiene permiso organizador y el evento está finalizado

### Requirement: Confirmación del ganador por operador

El sistema SHALL exigir `POST /api/eventos/{id}/premios/ganador/confirmar` (JWT owner o `PlatformAdmin` transversal, 404 cross-tenant) solo en `finalizado`, persistir `ganador_participante_id, ganador_confirmado_at, ganador_confirmado_por` y crear `PremioEntrega` tipo `principal` en `pendiente`, broadcastear `ganador_confirmado`, y ser idempotente.

#### Scenario: Confirmación exitosa broadcastea y congela ranking

- **WHEN** organizador owner envía `POST /premios/ganador/confirmar` para evento 10 `finalizado` con ganador A
- **THEN** se guarda `ganador_confirmado_at=now`, `ganador_confirmado_por=userId`, se crea `PremioEntrega { tipo:principal, estado:pendiente, descripcion: snapshot 1ra preferencia }`, se broadcastea `ganador_confirmado { evento_id:10, ganador:A }` a `evento_10`, y `GET /eventos/10` expone `ganador_confirmado=true`

#### Scenario: Idempotencia

- **WHEN** se re-envía `POST /confirmar` ya confirmado con mismo ganador
- **THEN** se retorna `200` con mismo `ganador_confirmado_at` sin duplicar `PremioEntrega`

#### Scenario: Estado inválido rechaza

- **WHEN** se intenta `POST /confirmar` con evento en `en_vivo` o `borrador`
- **THEN** se retorna `409 evento_no_disponible` con `concurso_no_finalizado`

#### Scenario: Cross-tenant 404 y sin JWT 401

- **WHEN** organizador B intenta confirmar ganador de evento 10 (de A) o se invoca sin JWT
- **THEN** se retorna `404` (no 403) o `401` respectivamente y no se confirma

#### Scenario: PlatformAdmin transversal

- **WHEN** `PlatformAdmin` invoca `POST /confirmar` sobre cualquier evento `finalizado`
- **THEN** se confirma usando `IgnoreQueryFilters` y queda registrado `ganador_confirmado_por`

### Requirement: Sorteo de consuelo elegible y aleatorio auditable

El sistema SHALL permitir `POST /api/eventos/{id}/premios/consuelo/sortear` solo si `ganador_confirmado==true`, `consuelo_habilitado==true` y no sorteado previo, seleccionar elegibles `count(Respuestas) >= consuelo_min_respuestas` (default `cantidad_preguntas`) excluyendo ganador principal, sortear uno con `RandomNumberGenerator` y persistir `consuelo_ganador_id, consuelo_sorteado_at, consuelo_sorteo_seed, consuelo_snapshot_json` y crear `PremioEntrega` tipo `consuelo`.

#### Scenario: Sorteo exitoso con elegibles

- **WHEN** evento 10 tiene 100 participantes con `>=15 respuestas`, ganador A excluido, `consuelo_min_respuestas=15`, y owner envía `POST /consuelo/sortear`
- **THEN** se elige 1 ganador aleatorio entre 99 elegibles, se guarda `consuelo_ganador_id`, `consuelo_sorteado_at`, `consuelo_elegibles_count=99`, se crea `PremioEntrega { tipo:consuelo, estado:pendiente, descripcion: premio_consuelo }` y se broadcastea `consuelo_sorteado`

#### Scenario: Ya sorteado bloquea sin forzar

- **WHEN** se re-envía `POST /consuelo/sortear` ya sorteado sin `?forzar=true`
- **THEN** se retorna `409 ya_sorteado` y no se re-sortea

#### Scenario: Sin elegibles

- **WHEN** no hay participantes con `>= min_respuestas` excluyendo ganador
- **THEN** se retorna `409 sin_elegibles` y no se crea premio

#### Scenario: Consuelo deshabilitado

- **WHEN** `consuelo_habilitado==false` y se intenta sortear
- **THEN** se retorna `409 consuelo_no_habilitado`

#### Scenario: Ganador principal excluido

- **WHEN** ganador A también cumple `>= min_respuestas`
- **THEN** A nunca aparece en `consuelo_snapshot_json` ni puede ser sorteado

#### Scenario: Cross-tenant 404

- **WHEN** organizador B intenta sortear consuelo de evento 10
- **THEN** se retorna `404`

### Requirement: Re-sorteo y descarte de consuelo auditables

El sistema SHALL permitir re-sorteo solo con `POST /premios/consuelo/sortear?forzar=true` preservando historial, y descarte explícito `POST /premios/consuelo/descartar` para permitir archivado sin consuelo.

#### Scenario: Re-sorteo con forzar auditable

- **WHEN** organizador envía `POST /consuelo/sortear?forzar=true` tras sorteo previo
- **THEN** se ejecuta nuevo sorteo crypto con nuevo `seed`, se sobrescribe `consuelo_ganador_id`, se guarda historial previo en `PremioEntrega.notas` y `GET /premios` expone `consuelo_sorteos_previos` count

#### Scenario: Descarte permite archivar

- **WHEN** organizador envía `POST /premios/consuelo/descartar` (evento finalizado, ganador confirmado, consuelo habilitado)
- **THEN** se marca `consuelo_descartado_at=now` y `PATCH /estado archivado` ya no exige sorteo

### Requirement: Ciclo de vida de entrega del premio

El sistema SHALL gestionar `PremioEntrega` con estados secuenciales `pendiente → contactado → reservado → en_preparacion → entregado` vía `PATCH /api/eventos/{id}/premios/{premioId}/estado { estado }`, validar transición de a un paso, listar `GET /premios` y exponer en `GET /resultado`.

#### Scenario: Avance secuencial válido

- **WHEN** premio principal en `pendiente` y owner envía `PATCH .../estado { estado:"contactado" }`
- **THEN** pasa a `contactado` y `GET /premios` refleja `estado=contactado, updated_at=now`

#### Scenario: Salto inválido

- **WHEN** se intenta `pendiente → entregado` directo
- **THEN** se retorna `409 transicion_invalida` y no cambia

#### Scenario: Regressión no permitida

- **WHEN** premio en `reservado` y se intenta volver a `pendiente`
- **THEN** se retorna `409 transicion_invalida`

#### Scenario: Listar premios aislado por tenant

- **WHEN** organizador A lista `GET /premios` de evento 10 (de A)
- **THEN** ve 1-2 premios (principal + consuelo si sorteado); organizador B recibe `404`

#### Scenario: Premio archivado bloquea cambios

- **WHEN** evento pasa a `archivado` y se intenta `PATCH /premios/{id}/estado`
- **THEN** se retorna `409 evento_archivado`

### Requirement: Exportaciones de ranking, resultado y premios

El sistema SHALL exponer `GET /api/eventos/{id}/ranking/export?format=csv`, `GET /resultado/export?format=csv` y `GET /premios/export?format=csv` (JWT owner o `PlatformAdmin`, 404 cross-tenant) con `Content-Disposition: attachment; filename=...csv` y columnas `posicion, participante, email, puntaje_total, bonus_total, perfectas, premio, estado_premio`.

#### Scenario: Export ranking CSV

- **WHEN** owner envía `GET /ranking/export?format=csv` tras `finalizado`
- **THEN** se descarga CSV con header `posicion,participante_id,nombre,puntaje_total,bonus_total,perfectas` ordenado por desempate

#### Scenario: Export premios incluye estados

- **WHEN** se invoca `GET /premios/export?format=csv` con principal `entregado` y consuelo `pendiente`
- **THEN** CSV contiene filas `principal, ganador A, pendiente→entregado` y `consuelo, ganador B, pendiente`

#### Scenario: Sin JWT 401 y cross-tenant 404

- **WHEN** se invoca export sin JWT o sobre evento ajeno
- **THEN** se retorna `401` o `404` y no se expone CSV

#### Scenario: Evento no finalizado export ranking vacío o 409

- **WHEN** se invoca `GET /ranking/export` con evento en `en_vivo`
- **THEN** se retorna `409 concurso_no_finalizado` o CSV vacío según `GET /ranking` base (consistente con `resultado`)

### Requirement: Aislamiento multi-tenant y auditoría

Todas las operaciones de premios SHALL resolver `organizador_id` del JWT, filtrar por él (`HasQueryFilter` en `PremioEntrega` vía `Evento`), retornar `404` cross-tenant (no `403`), y registrar `ganador_confirmado_por, ganador_confirmado_at, consuelo_sorteado_at, consuelo_sorteo_seed`.

#### Scenario: Tenant A no ve premios de B

- **WHEN** organizador B intenta `GET /api/eventos/10/premios` (evento 10 de A)
- **THEN** recibe `404` sin revelar existencia de premios

#### Scenario: Auditoría de confirmación

- **WHEN** se confirma ganador
- **THEN** `GET /eventos/{id}` expone `ganador_confirmado_por` y `ganador_confirmado_at` (UTC) y `GET /premios` expone `created_at, updated_at, seed`


