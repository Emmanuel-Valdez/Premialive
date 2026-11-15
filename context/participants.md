# Participantes, registro y consentimiento

## Registro

### Mecanica

- El participante ingresa por enlace unico o QR por evento.
- No se requiere cuenta permanente.
- La inscripcion es **especifica al evento**.
- Al registrarse, recibe un codigo/token de acceso al evento.

### Datos requeridos

| Campo                                    | Requerido | Nota                                     |
|------------------------------------------|-----------|------------------------------------------|
| Nombre                                   | Si        |                                          |
| Email                                    | Si        | Validar formato                          |
| Telefono                                 | No        |                                          |
| Aceptacion de bases y condiciones        | Si        | Checkbox obligatorio                     |
| Consentimiento comercial                 | No        | Checkbox opcional, independiente         |

### Anti-duplicacion

- Mismo email + mismo evento = inscripcion duplicada.
- Estrategia: si ya existe, mostrar estado actual en lugar de re-registrar.
- Alternativa: permitir re-ingresar con email (sin password, solo verificacion).

### Vinculacion de datos

```
participante:
  id
  evento_id              # pertenece a un evento
  organizador_id         # hereda del evento (para隔离)
  nombre
  email
  telefono
  bases_aceptadas        # bool
  bases_version          # version del texto aceptado
  consentimiento_comercial  # bool
  consentimiento_fecha   # timestamp
  consentimiento_version # version del texto aceptado
  codigo_acceso          # token unico para el evento
  created_at
```

## Consentimiento

### Principio clave

**Dos consentimientos independientes:**

1. **Consentimiento de participacion**: aceptar bases y condiciones del concurso. Obligatorio.
2. **Consentimiento comercial**: aceptar recibir comunicaciones/promociones del organizador. Opcional.

Nunca mezclar: participar no implica aceptar marketing.

### Datos del consentimiento

```
consentimiento:
  id
  participante_id
  organizador_id
  tipo              # "participacion" | "comercial"
  estado            # "activo" | "revocado"
  version_texto     # que version del texto acepto
  fecha_hora        # cuando lo acepto
  finalidad         # texto libre o enum
  ip_origen         # para auditoria
  user_agent        # para auditoria
```

### Revocacion

- El participante puede revocar el consentimiento comercial en cualquier momento.
- Se registra: fecha de revocacion, estado anterior.
- Historial completo (no borrar registros).

### Isolacion entre organizadores

- Los datos de participantes de un organizador NO son accesibles por otro.
- Los consentimientos son especificos por organizador.
- La base comercial de Ukiyo NO incluye participantes de otros organizadores automaticamente.

## Legislacion argentina

### Ley 25.326 de Proteccion de Datos Personales

Aspectos relevantes:

- **Consentimiento informado**: el participante debe saber que datos se recogen y para que.
- **Finalidad clara**: los datos se usan solo para lo que se informo.
- **Derecho de acceso, rectificacion y supresion**: el participante puede pedir ver, corregir o borrar sus datos.
- **Sensibilidad**: email y telefono son datos personales, no sensibles.
- **Transferencia**: si se comparten datos con terceros (ej. email marketing), debe informarse.

### Consideraciones practicas

- Incluir politica de privacidad visible durante el registro.
- Permitir exportacion de datos del participante (derecho de acceso).
- Los textos legales no se generan automaticamente: el organizador los provee.
- El sistema solo registra version y aceptacion.

### Nota

Esto no constituye asesoramiento juridico. Se recomienda revision legal profesional antes del lanzamiento.

## Consulta y exportacion

### Para el organizador

- Listar participantes de sus eventos.
- Buscar por nombre, email.
- Filtrar por: evento, estado de consentimiento comercial.
- Exportar a CSV/Excel: nombre, email, telefono, consentimiento, fecha.

### Para la plataforma

- Ver todos los participantes (solo admin de plataforma para soporte).
- No exponer datos entre organizadores.

## Criterios de aceptacion

- [ ] El registro funciona con solo navegador movil.
- [ ] No se requiere instalar app.
- [ ] Los datos minimos son: nombre, email, aceptacion de B&C.
- [ ] El consentimiento comercial es independiente y opcional.
- [ ] No se permiten inscripciones duplicadas (mismo email + evento).
- [ ] Los datos estan vinculados al evento y organizador.
- [ ] Un organizador no puede ver datos de otro.
- [ ] Se puede exportar la lista de participantes.
- [ ] Se registra version y fecha de cada consentimiento.
- [ ] El consentimiento comercial puede revocarse.
- [ ] Los textos legales los provee el organizador, no se auto-generan.
