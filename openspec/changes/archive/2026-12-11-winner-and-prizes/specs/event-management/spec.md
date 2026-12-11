# Spec Delta — event-management

## ADDED Requirements

### Requirement: Estado de premios expuesto en el evento

El sistema SHALL exponer en `GET /api/eventos/{id}` y `GET /api/eventos/{id}/concurso/estado` los flags `ganador_participante_id, ganador_confirmado (bool), ganador_confirmado_at, ganador_confirmado_por, consuelo_habilitado, consuelo_sorteado (bool), consuelo_ganador_id, consuelo_sorteado_at, premios_count` calculados desde `Evento` y `PremioEntrega`, aislados por tenant.

#### Scenario: Evento finalizado sin confirmar

- **WHEN** evento 10 está `finalizado` sin `ganador_confirmado`
- **THEN** `GET /eventos/10` retorna `estado:"finalizado", ganador_confirmado:false, ganador_participante_id:<ganador_calculado>` con ganador sugerido pero no oficial

#### Scenario: Tras confirmar expone oficial

- **WHEN** se confirma ganador A y se sortea consuelo B
- **THEN** `GET /concurso/estado` retorna `ganador_confirmado:true, ganador_participante_id:A, consuelo_sorteado:true, consuelo_ganador_id:B`

#### Scenario: Cross-tenant 404

- **WHEN** organizador B consulta `GET /eventos/10` de A
- **THEN** retorna `404` y no expone flags de premios

### Requirement: Reglas de archivado post-concurso

El sistema SHALL permitir `PATCH /api/eventos/{id}/estado { estado:"archivado" }` solo si `Estado==finalizado` y `ganador_confirmado==true`; si `consuelo_habilitado==true` además exige `consuelo_sorteado==true` o `consuelo_descartado==true`. Tras `archivado` bloquea `POST /premios/*` y `PATCH /premios/*`.

#### Scenario: Archivado exitoso tras premios completos

- **WHEN** evento `finalizado` con ganador confirmado y consuelo sorteado (o descartado) y owner envía `PATCH /estado archivado`
- **THEN** pasa a `archivado` con `200`

#### Scenario: Archivado sin confirmar bloqueado

- **WHEN** se intenta archivar `finalizado` sin `ganador_confirmado`
- **THEN** retorna `409 premios_no_confirmados` y no archiva

#### Scenario: Consuelo habilitado exige sorteo o descarte

- **WHEN** evento `finalizado` con `consuelo_habilitado=true`, ganador confirmado, sin sorteo ni descarte y se intenta archivar
- **THEN** retorna `409 consuelo_pendiente`

#### Scenario: Archivado bloquea gestión premios

- **WHEN** evento ya `archivado` y se intenta `POST /premios/consuelo/sortear` o `PATCH /premios/{id}/estado`
- **THEN** retorna `409 evento_archivado`

#### Scenario: PlatformAdmin puede archivar transversal

- **WHEN** `PlatformAdmin` invoca `PATCH /estado archivado` sobre cualquier evento que cumple condiciones
- **THEN** archiva usando `IgnoreQueryFilters`

## MODIFIED Requirements

### Requirement: Cambiar estado del evento

El sistema SHALL (DEBE) permitir transiciones de estado según las reglas definidas en `context/admin.md`.

#### Scenario: Transicion de borrador a programado
- **WHEN** se envia PATCH `/api/eventos/{id}/estado` con `{"estado": "programado"}` y el evento tiene configuracion minima
- **THEN** el evento cambia a estado "programado"

#### Scenario: Transicion de programado a borrador
- **WHEN** se envia PATCH `/api/eventos/{id}/estado` con `{"estado": "borrador"}` y el evento esta en "programado"
- **THEN** el evento vuelve a estado "borrador"

#### Scenario: Transicion invalida
- **WHEN** se intenta cambiar de "borrador" a "en_vivo" directamente
- **THEN** se retorna 400 Bad Request con mensaje de transicion invalida

#### Scenario: Transicion a en_preparacion
- **WHEN** se envia PATCH `/api/eventos/{id}/estado` con `{"estado": "en_preparacion"}` y faltan menos de 30 minutos para el inicio
- **THEN** el evento cambia a estado "en_preparacion"

#### Scenario: Cancelar evento
- **WHEN** se envia PATCH `/api/eventos/{id}/estado` con `{"estado": "cancelado"}` y el evento esta en "programado" o "en_preparacion"
- **THEN** el evento cambia a estado "cancelado"

#### Scenario: Transición a archivado requiere premios confirmados
- **WHEN** se envía PATCH `/api/eventos/{id}/estado` con `{"estado": "archivado"}` y el evento está `finalizado` sin `ganador_confirmado`
- **THEN** se retorna `409 premios_no_confirmados`; si `consuelo_habilitado` sin sorteo ni descarte, `409 consuelo_pendiente`
