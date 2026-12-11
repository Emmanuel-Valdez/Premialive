# Modelo de dominio

## Entidades principales

```
┌──────────────────┐       ┌──────────────────┐
│  Organizator     │       │  Evento          │
├──────────────────┤       ├──────────────────┤
│ id               │──1:N──│ id               │
│ nombre           │       │ organizator_id   │
│ slug             │       │ nombre           │
│ contacto         │       │ slug             │
│ datos fiscales   │       │ estado           │
│ config visual    │       │ config visual    │
└──────────────────┘       │ fecha/hora       │
                           │ duracion         │
                           │ cant. preguntas  │
                           │ reglas           │
                            │ premio           │
                            │ premio_consuelo  │
                            │ consuelo_habilitado │
                            │ consuelo_min_respuestas │
                            │ galeria_id       │
                            │ banco_preguntas  │
                           └────────┬─────────┘
                                    │
              ┌─────────────────────┼───────────────────────┐
              │                     │                       │
              ▼                     ▼                       ▼
   ┌─────────────────┐   ┌──────────────────┐   ┌──────────────────┐
   │ Participante     │   │ Pregunta         │   │ Elemento         │
   ├─────────────────┤   ├──────────────────┤   ├──────────────────┤
   │ id              │   │ id               │   │ id               │
   │ evento_id       │   │ evento_id        │   │ organizador_id   │
   │ nombre          │   │ enunciado        │   │ nombre           │
   │ email           │   │ opciones[]       │   │ descripcion      │
   │ telefono (opt)  │   │ correcta_idx     │   │ imagenes[]       │
   │ acepto B&C      │   │ categoria        │   │ precio (opt)     │
   │ consentimiento  │   │ dificultad       │   │ moneda (opt)     │
   │   comercial     │   │ estado           │   │ enlace_ext (opt) │
   │ codigo acceso   │   │ explicacion(opt) │   │ categoria (opt)  │
   │ created_at      │   └──────────────────┘   │ posicion (opt)   │
   └────────┬────────┘                           └──────────────────┘
            │
            │                    ┌──────────────────────────────────┐
            ▼                    │ Respuesta                        │
   ┌─────────────────┐          ├──────────────────────────────────┤
   │ Favorito        │          │ id                               │
   ├─────────────────┤          │ participante_id                  │
   │ participante_id │          │ pregunta_id                      │
   │ elemento_id     │          │ opcion_elegida                   │
   │ posicion (1-3)  │          │ correcta (bool)                  │
   │ evento_id       │          │ puntos_obtenidos                 │
   └─────────────────┘          │ timestamp_respuesta              │
                                │ tiempo_restante                  │
                                └──────────────────────────────────┘
```

## Estados del evento

```
borrador ──▶ programado ──▶ en_preparacion ──▶ en_vivo ──▶ finalizado ──▶ archivado
    │                            │                 │            │
    │                            │                 │            └──▶ seleccion de
    │                            │                 │                  ganador y
    │                            │                 │                  gestion de
    │                            │                 │                  premio
    │                            │                 │
    │                            │                 └──▶ cancelado
    │                            │
    └────────────────────────────┘
              (se puede volver atras mientras no este en_vivo)
```

## Estados del premio / entrega

```
pendiente ──▶ contactado ──▶ reservado ──▶ en_preparacion ──▶ entregado
```

## Estados del consentimiento

```
activo ──▶ revocado
  │
  └── registrara: fecha_hora, finalidad, version_texto, organizador_id
```

## Multi-tenancy

- Cada entidad pertenece a un organizador.
- Las consultas y exportaciones filtran por organizador autenticado.
- Los datos de participantes nunca cruzan fronteras de organizador.
- La plataforma tiene acceso transversal solo para administracion y soporte.

### Isolacion de datos por organizador

```
┌─────────────────────────────────────────────────────────┐
│  Organizador A (ej: Ukiyo)                              │
│  ┌───────────────────────────────────────────────────┐ │
│  │  Sus eventos                                      │ │
│  │  Sus participantes                                │ │
│  │  Sus elementos de galeria                         │ │
│  │  Sus preguntas                                    │ │
│  │  Sus metricas                                     │ │
│  │  Sus ganadores                                    │ │
│  └───────────────────────────────────────────────────┘ │
│  No puede ver datos del Organizador B                  │
└─────────────────────────────────────────────────────────┘

┌─────────────────────────────────────────────────────────┐
│  Organizador B (ej: Otra tienda)                        │
│  ┌───────────────────────────────────────────────────┐ │
│  │  Sus eventos                                      │ │
│  │  Sus participantes                                │ │
│  │  Sus elementos de galeria                         │ │
│  │  Sus preguntas                                    │ │
│  │  Sus metricas                                     │ │
│  │  Sus ganadores                                    │ │
│  └───────────────────────────────────────────────────┘ │
│  No puede ver datos del Organizador A                  │
└─────────────────────────────────────────────────────────┘
```

**Ventajas**:
- Cada organizador ve solo sus datos.
- Puedes segmentar y exportar por organizador.
- Si consigues mas clientes, cada uno tiene su espacio aislado.
- Facilita cumplimiento legal (datos personales por organizador).

## Relaciones clave

| Desde            | Hacia              | Cardinalidad | Nota                                    |
|------------------|--------------------|--------------|-----------------------------------------|
| Organizador      | Evento             | 1:N          |                                         |
| Organizador      | Banco de preguntas | 1:N          | Preguntas reutilizables entre eventos   |
| Organizador      | Elemento           | 1:N          | Galeria por organizador                 |
| Evento           | Participante       | 1:N          |                                         |
| Evento           | Pregunta           | N:M          | Subset congelado del banco al confirmar |
| Participante     | Respuesta          | 1:N          | Una por pregunta                        |
| Participante     | Favorito           | 1:3          | Exactamente 3, ordenados                |
| Evento           | Premio             | 1:1          | Configurable por evento                 |
| Evento           | Metricas           | 1:N          | Por evento, agregadas                   |

### Campos y entidades implementados en catalog-and-favorites (08/12/2026)

- **Evento.CatalogoHabilitado `bool` default `false`** (`HasDefaultValue(false)`), expuesto como `catalogo_habilitado` en `EventoResponse`; toggle solo en `borrador`/`programado` →409 `evento_no_disponible`, no se resetea al cambiar estado (solo bloquea favoritos por `Estado`).
- **Elemento**: `CreatedAt/UpdatedAt`, índices `Categoria`, `Estado`; `Imagenes List<string>` jsonb (http/https ≤5, 2048), validación `precio/moneda` acoplados, `posicion` orden manual.
- **Favorito**: `ParticipanteId+Posicion` unique ya existente + índices `EventoId`, `ParticipanteId`; `ElementoSnapshot` JSON (`nombre, descripcion, imagen_principal, precio, moneda, categoria`) inmutable, `ElementoId` `SET NULL` al eliminar elemento, bloqueo server-authoritative por `Estado`/`CatalogoHabilitado`.
- **ElementoImpresion / ElementoClick**: tablas ligeras (`Id, ElementoId, EventoId, ParticipanteId, CreatedAt`), índices `(EventoId,ElementoId)` + `(ParticipanteId)` y unique `(ParticipanteId,ElementoId,EventoId)` idempotente; `MetricaCatalogoService` agrupa votos `3/2/1` (`popularidad`) y cuenta `impresiones`/`clics`, `tasa_completitud`, export CSV.

### Campos y entidades implementados en winner-and-prizes (11/12/2026)

- **Evento (ampliado)**: `GanadorParticipanteId int? FK`, `GanadorConfirmadoAt/Por`, `ConsueloGanadorId`, `ConsueloSorteadoAt`, `ConsueloSorteoSeed` (Base64 32 bytes crypto), `ConsueloSnapshotJson` (elegibles ids jsonb), `ConsueloDescartadoAt`; expuestos snake_case `ganador_confirmado`, `consuelo_habilitado`, etc. en `EventoResponse`/`ContestController` `GetEstado`/`GetResultado`.
- **PremioEntrega**: `Id, EventoId, ParticipanteId, OrganizadorId (denormalizado), Tipo (principal|consuelo), Estado (pendiente→contactado→reservado→en_preparacion→entregado), DescripcionPremio (1ra preferencia snapshot), FavoritoSnapshotJson, Notas (audit re-sorteo), CreatedAt/UpdatedAt`; `HasQueryFilter(OrganizadorId==Current)`, índices `EventoId/ParticipanteId/OrganizadorId`, unique `ux_premio_evento_tipo`, FK `Evento CASCADE`/`Participante RESTRICT`.
- **Servicios**: `WinnerService` (ranking desempate `puntaje→bonus→perfectas`, `empate_compartido` `posicion=1,1,3`), `ConsueloService` (`RandomNumberGenerator.GetInt32`, `min>=ConsueloMinRespuestas` default `CantidadPreguntas`, excluye ganador), `PremioEntregaService` (secuencial `+1`, bloqueo `archivado` 409).
- **Regla archivado**: `archivado` solo si `ganador_confirmado` y si `consuelo_habilitado` entonces `consuelo_sorteado||descartado`; tras `archivado` bloquea `PATCH` premios 409 `evento_archivado`.

## Supuestos de modelo

- Un participante puede inscribirse en multiples eventos (pero cada inscripcion es independiente).
- Los favoritos se conservan aunque el elemento se elimine o modifique luego (snapshot — `ElementoSnapshot` JSON, `ElementoId` puede quedar `null` tras `DELETE /elementos/{id}`).
- El banco de preguntas puede compartirse entre eventos del mismo organizador.
- Los elementos de galeria pertenecen al organizador, no al evento (reutilizables) — `HasQueryFilter` por `organizador_id`, `PlatformAdmin` con `IgnoreQueryFilters`.
- Cada métrica (`impresiones`/`clics`/`votos 1ra/2da/3ra`/`popularidad`) es por evento + elemento, aislada por organizador.
