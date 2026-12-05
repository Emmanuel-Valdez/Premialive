# Roadmap de cambios

Este documento define el orden propuesto de cambios (changes) para construir PremiaLive de forma incremental.

Cada change se implementa con `/opsx-propose` y `/opsx-apply`, siguiendo el flujo de OpenSpec.

## Change 1: mvp-foundation (completado)

**Estado:** Completado — 68/68 tasks. Commit inicial `47aec6a`.

**Incluye:**
- Estructura del proyecto (SvelteKit + ASP.NET Core 10)
- Modelo de datos con 7 entidades core
- APIs CRUD basicas para organizadores y eventos
- Docker Compose con 4 contenedores
- .gitignore y configuracion inicial
- Health checks basicos

**NO incluye:**
- Autenticacion/autorizacion
- Logica de concursos en tiempo real
- Panel administrativo con UI
- Gestion de participantes, catalogos, preguntas
- Subida/procesamiento de imagenes

**Notas de implementacion:** Node 22 en Docker (SvelteKit exige `>=22.17`); la API aplica migraciones EF al iniciar; tests de integracion con EF Core InMemory (`api/LiveContest.Tests`).

**Ver:** `openspec/changes/mvp-foundation/`

---

## Change 2: add-auth (siguiente despues de mvp-foundation)

**Estado:** Planificado, pendiente de proponer con `/opsx-propose`

**Incluye:**
- ASP.NET Core Identity para organizadores y admins
- JWT Bearer tokens para API
- Registro y login de organizadores
- Roles basicos: Organizador, PlatformAdmin
- Seed del primer organizador y admin
- Autorizacion basada en claims (`organizador_id`)
- Integracion con query filters de multi-tenancy

**Ver:** `context/auth.md` para detalles de decision

**Depende de:** mvp-foundation (necesita la estructura del proyecto y modelo de datos)

---

## Change 3: participant-registration (despues de add-auth)

**Estado:** Pendiente de planificar

**Incluye:**
- Registro de participantes por evento (sin cuenta permanente)
- Generacion de `CodigoAcceso` unico
- Autenticacion de participantes via codigo
- API para registro y actualizacion de datos
- Validacion de consentimiento (B&C, comercial)
- Anti-duplicacion (mismo email + evento)

**Ver:** `context/participants.md` para especificaciones

**Depende de:** add-auth (para tener auth de organizadores funcionando)

---

## Change 4: question-bank (despues de participant-registration)

**Estado:** Pendiente de planificar

**Incluye:**
- API CRUD de preguntas (banco de preguntas por organizador)
- Categorizacion y dificultad
- Importacion de preguntas (CSV o manual)
- Seleccion aleatoria de preguntas para evento
- Congelacion de preguntas al confirmar evento

**Ver:** `context/contest.md` para mecanica de preguntas

**Depende de:** participant-registration (para tener participantes registrados)

---

## Change 5: catalog-and-favorites (despues de question-bank)

**Estado:** Pendiente de planificar

**Incluye:**
- API CRUD de elementos de galeria (por organizador)
- Imagenes: referencia por URL externa o upload a MinIO
- Seleccion de 3 favoritos ordenados por participante
- Snapshot de favoritos al momento de elegir
- Metricas de elementos (impresiones, clicks, votos)

**Ver:** `context/catalog.md` para especificaciones

**Depende de:** question-bank (para tener preguntas y participantes)

---

## Change 6: media-upload (despues de catalog-and-favorites)

**Estado:** Pendiente de planificar

**Incluye:**
- Upload de imagenes a MinIO
- Procesamiento y optimizacion (WebP, AVIF, miniaturas)
- Validacion de archivos (tipo, tamano, contenido)
- API para gestion de imagenes (upload, delete, listar)
- Integracion con elementos de galeria y preguntas

**Ver:** `context/media.md` para especificaciones

**Depende de:** catalog-and-favorites (para tener elementos que usan imagenes)

---

## Change 7: contest-realtime (despues de media-upload)

**Estado:** Pendiente de planificar

**Incluye:**
- SignalR Hub para tiempo real (`ContestHub`)
- Countdown de 1 minuto antes de iniciar
- Sincronizacion de preguntas (broadcast a todos)
- Recepcion de respuestas concurrentes
- Calculo de puntuacion en servidor
- Ranking en vivo
- Reconexion de participantes
- Entrada cerrada (no se puede sumar despues del countdown)

**Ver:** `context/contest.md` para mecanica de concurso

**Depende de:** media-upload (para tener imagenes, preguntas, participantes, catalogos)

---

## Change 8: admin-panel-ui (despues de contest-realtime)

**Estado:** Pendiente de planificar

**Incluye:**
- UI de SvelteKit para panel administrativo
- Gestion de organizadores (solo PlatformAdmin)
- Gestion de eventos (CRUD, configuracion)
- Gestion de preguntas (banco, seleccion)
- Gestion de catalogos (elementos, imagenes)
- Panel de operacion en vivo (durante concurso)
- Estadisticas y metricas
- Exportacion de datos

**Ver:** `context/admin.md` para especificaciones

**Depende de:** contest-realtime (para tener toda la logica de negocio funcionando)

---

## Change 9: winner-and-prizes (despues de admin-panel-ui)

**Estado:** Pendiente de planificar

**Incluye:**
- Identificacion de ganador (mayor puntaje, desempate)
- Mostrar ganador con sus 3 favoritos
- Confirmacion de ganador por operador
- Sorteo de consuelo (entre los que completaron todas las respuestas)
- Gestion de premios (estados: pendiente, contactado, entregado)
- Exportacion de resultados

**Ver:** `context/contest.md` para mecanica de ganadores

**Depende de:** admin-panel-ui (para tener panel de operacion)

---

## Cambios futuros (post-MVP)

Estos cambios vienen despues del MVP completo:

- **integrations-ecommerce**: Integracion con Shopify, Tiendanube, WooCommerce
- **email-marketing**: Integracion con herramientas de email marketing
- **advanced-analytics**: Analiticas avanzadas, reportes personalizados
- **payment-integration**: Cobro de entrada a participantes (si aplica)
- **multi-language**: Soporte para multiples idiomas (internacionalizacion)
- **mobile-app**: App nativa (React Native o similar)
- **advanced-auth**: 2FA, OAuth (Google, etc.), recuperacion de password
- **audit-logging**: Auditoria de acciones administrativas

---

## Principios de implementacion

1. **Incremental**: Cada change es funcional por si solo. Se puede probar y validar antes de continuar.

2. **Testeable**: Cada change incluye tests (unit, integration) para validar que funciona.

3. **Documentado**: Cada change tiene proposal, specs, design, y tasks en OpenSpec.

4. **Verificable**: Al finalizar cada change, se hace un deploy de prueba y se valida que funciona.

5. **Ordenado por dependencias**: No implementar un change si depende de otro que no esta completo.

---

## Comandos utiles

```bash
# Crear nuevo change
/opsx-propose <nombre-del-change>

# Implementar change
/opsx-apply <nombre-del-change>

# Ver estado de changes
openspec list --json
openspec status --change <nombre>

# Archivar change completado
/opsx-archive <nombre-del-change>
```

---

## Nota importante

Este roadmap es una guia, no esta grabado en piedra. El orden puede ajustarse segun:
- Prioridades del negocio
- Feedback de usuarios
- Dificultad tecnica
- Dependencias descubiertas durante implementacion

Lo importante es mantener el enfoque incremental y verificar que cada change funciona antes de continuar.

## Estado actual (05/12/2026)

- Change `mvp-foundation`: completado y archivado.
- Change `add-auth`: **en progreso** (tasks 1-3.3 completas, tasks 4.1-6.2 pendientes).
- Plan de cierre disponible en [`plan/plan-add-auth-completion.md`](../plan/plan-add-auth-completion.md).
- Repositorio publico: https://github.com/Emmanuel-Valdez/Premialive
- **Proximo paso:** revisar el plan creado para terminar `add-auth` e iniciar la implementacion en otra sesion.
