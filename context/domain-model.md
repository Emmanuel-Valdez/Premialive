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

## Supuestos de modelo

- Un participante puede inscribirse en multiples eventos (pero cada inscripcion es independiente).
- Los favoritos se conservan aunque el elemento se elimine o modifique luego (snapshot).
- El banco de preguntas puede compartirse entre eventos del mismo organizador.
- Los elementos de galeria pertenecen al organizador, no al evento (reutilizables).
