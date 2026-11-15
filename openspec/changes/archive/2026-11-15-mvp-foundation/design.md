## Context

Este es el primer change del proyecto LiveContest. No existe codigo previo, solo especificaciones en `/context` y un repositorio vacio con OpenSpec configurado.

El equipo tiene experiencia solida con ASP.NET Core (VaultShop), PostgreSQL, MinIO, y Docker Compose. El servidor Ubuntu VPS ya tiene Nginx configurado como reverse proxy y corre otros proyectos con el mismo stack.

Restricciones clave:
- Stack decidido: SvelteKit + ASP.NET Core 10 + SignalR + PostgreSQL 16 + MinIO
- Deploy: 4 contenedores Docker detras de Nginx existente
- Multi-tenancy con isolation de datos por organizador
- Idioma del dominio: español (Argentina)

Ver `proposal.md` para motivacion y `context/technical.md` para arquitectura completa.

## Goals / Non-Goals

**Goals:**
- Establecer estructura de proyecto funcional que permita desarrollo incremental
- Crear modelo de datos con entidades core y migraciones aplicadas
- Implementar APIs CRUD basicas para organizadores y eventos
- Configurar Docker Compose con 4 contenedores que corran localmente y en el VPS
- Proveer .gitignore completo para exclusion de archivos sensibles
- Permitir que el equipo pueda construir funcionalidades sobre esta base en changes posteriores

**Non-Goals:**
- Implementar logica de negocio de concursos (tiempo real, scoring, sincronizacion)
- Implementar autenticacion/autorizacion completa (solo estructura basica)
- Implementar panel administrativo con UI
- Implementar gestion de imagenes (solo configuracion de MinIO)
- Optimizar para 2.000 concurrentes (solo estructura, no tuning de performance)
- Migrar datos de Ukiyo o integrarse con sistemas existentes

## Decisions

### 1. Estructura del proyecto: Monorepo con frontend y backend separados

**Decision:** Usar un monorepo con dos proyectos principales: `frontend/` (SvelteKit) y `api/` (ASP.NET Core), ambos en la raiz del repositorio.

**Alternativas consideradas:**
- **Monorepo con proyectos anidados**: `apps/web`, `apps/api`, `packages/shared`. Mas complejo, innecesario para este alcance.
- **Repositorios separados**: Frontend y backend en repos distintos. Dificulta desarrollo coordinado, requiere mas infra de CI/CD.
- **Solo backend con frontend embebido**: ASP.NET Core sirve el frontend. Menos flexibilidad, no permite escalar frontend independientemente.

**Racional:** Monorepo simple con 2 proyectos es suficiente para el alcance del MVP. Permite desarrollo coordinado, CI/CD unificado, y separacion clara de responsabilidades. La estructura es similar a VaultShop (que tiene un solo proyecto .NET) pero con frontend separado.

### 2. Backend: ASP.NET Core 10 con estructura de 3 capas

**Decision:** Organizar el backend en 3 proyectos .NET:
- `LiveContest.Api`: API web, controladores, SignalR hubs, middleware
- `LiveContest.Core`: Logica de negocio, servicios, interfaces
- `LiveContest.Infrastructure`: EF Core, repositorios, acceso a MinIO, email

**Alternativas consideradas:**
- **Single project**: Todo en un proyecto. Mas simple pero dificulta testing y separacion de responsabilidades.
- **Clean Architecture con 5+ proyectos**: Domain, Application, Infrastructure, Presentation, etc. Over-engineering para MVP.
- **Vertical Slice Architecture**: Organizar por features en lugar de capas. Mas complejo de entender para equipos acostumbrados a capas.

**Racional:** 3 capas es el balance correcto para MVP. Separa responsabilidades sin over-engineering. El equipo ya conoce este patron de VaultShop. Permite testing unitario de Core sin dependencias de Infrastructure.

### 3. Base de datos: PostgreSQL 16 con EF Core y migraciones

**Decision:** Usar PostgreSQL 16 con EF Core 10 y migraciones code-first. Todas las entidades tienen `organizador_id` para multi-tenancy.

**Alternativas consideradas:**
- **SQL Server**: Mas familiar para equipos .NET, pero requiere licencia y no corre en Docker Linux.
- **MySQL**: Popular pero menos features que Postgres (JSONB, por ejemplo).
- **MongoDB**: Flexible pero pierde ventajas de relacional (joins, transacciones).
- **Multi-database por organizador**: Cada organizador tiene su propia DB. Mas complejo de operar, innecesario para MVP.

**Racional:** PostgreSQL es la eleccion obvia. Ya lo usa VaultShop, corre en Docker, tiene JSONB para flexibilidad, y escala bien. Multi-tenancy con `organizador_id` es mas simple de operar que multi-database.

### 4. Multi-tenancy: Filtro global con query filter de EF Core

**Decision:** Implementar multi-tenancy con query filters globales de EF Core. Cada consulta filtra automaticamente por `organizador_id` del usuario autenticado.

**Alternativas consideradas:**
- **Filtro manual en cada repositorio**: Cada metodo debe filtrar manualmente. Propenso a errores, facil olvidarlo.
- **Separar schemas por organizador**: Cada organizador tiene su schema. Mas complejo, innecesario para MVP.
- **Separar databases por organizador**: Cada organizador tiene su DB. Mas complejo de operar, backup, migraciones.

**Racional:** Query filters de EF Core son la forma idiomatica de implementar multi-tenancy. Automatico, centralizado, dificil de olvidar. El equipo ya uso patrones similares en VaultShop (aunque no multi-tenancy).

### 5. API REST: Controllers con patrones estandar

**Decision:** Usar controllers de ASP.NET Core con rutas REST estandar (`/api/organizadores`, `/api/eventos`). Retornar DTOs, no entidades directamente.

**Alternativas consideradas:**
- **Minimal APIs**: Menos boilerplate, pero menos estructurado para APIs grandes.
- **MediatR con CQRS**: Mas estructurado, pero over-engineering para CRUD simple.
- **Retornar entidades directamente**: Mas simple, pero expone estructura interna y dificulta evolucion.

**Racional:** Controllers son el patron estandar de ASP.NET Core, el equipo los conoce bien. DTOs permiten evolucionar la API sin romper cambios en entidades. Para MVP, CRUD simple no necesita CQRS.

### 6. Docker Compose: 4 contenedores separados

**Decision:** Usar 4 contenedores separados: frontend, api, postgres, minio. Cada uno con su propio Dockerfile y configuracion.

**Alternativas consideradas:**
- **3 contenedores (frontend+api juntos)**: Menos containers, pero no permite escalar frontend y api independientemente.
- **5+ contenedores (separar servicios de API)**: Over-engineering para MVP.
- **Usar imagenes publicas sin build**: Menos control, no permite personalizar configuracion.

**Racional:** 4 contenedores es el balance correcto. Permite escalar frontend y api independientemente, facilita debugging, y es similar a la arquitectura de VaultShop (que tiene web + postgres + minio).

### 7. Frontend: SvelteKit con estructura estandar

**Decision:** Usar SvelteKit con estructura estandar de rutas, componentes, y stores. Configurar para consumir API REST del backend.

**Alternativas consideradas:**
- **Next.js (React)**: Mas popular, pero el equipo decidio SvelteKit por rendimiento y bundles pequenos.
- **Vue.js/Nuxt**: Menos popular que React, no aporta ventajas significativas sobre SvelteKit.
- **SPA pura (sin SSR)**: Menos SEO, pero mas simple. Sin embargo, SvelteKit permite ambos modos.

**Racional:** SvelteKit fue decidido en `context/technical.md`. Ofrece SSR/SSG flexible, bundles pequenos, y es ideal para UIs reactivas en tiempo real (ranking, temporizadores).

### 8. .gitignore: Exhaustivo para .NET, Node, Docker, y secrets

**Decision:** Crear `.gitignore` que excluya: archivos `.env*`, `node_modules/`, `bin/`, `obj/`, `.svelte-kit/`, `dist/`, volumenes Docker, archivos de build, logs, y configuracion local de IDEs.

**Alternativas consideradas:**
- **Gitignore minimo**: Solo `node_modules` y `.env`. Riesgo de commitear archivos de build o secrets.
- **Usar gitignore de GitHub para .NET y Node**: Bueno pero no cubre Docker y configuracion especifica.
- **No usar gitignore**: Inaceptable, riesgo alto de commitear secrets.

**Racional:** Gitignore exhaustivo es esencial para evitar commitear secrets o archivos de build. El equipo ya tiene experiencia con esto en VaultShop.

### 9. Variables de entorno: Archivo `.env.example` documentado

**Decision:** Crear `.env.example` con todas las variables necesarias documentadas, incluyendo valores de ejemplo. No commitear `.env` real.

**Alternativas consideradas:**
- **Documentar variables en README**: Facil de olvidar, no es machine-readable.
- **Usar Azure Key Vault o similar**: Over-engineering para MVP.
- **Hardcodear valores de desarrollo**: Riesgoso, dificil de cambiar entre ambientes.

**Racional:** `.env.example` es el estandar de la industria. Documenta todas las variables, permite copiar a `.env`, y se puede commitear sin riesgo. El equipo ya usa este patron en VaultShop.

### 10. Health checks: Endpoints estandar para liveness y readiness

**Decision:** Implementar `/health/live` (liveness) y `/health/ready` (readiness) en el backend. Docker Compose usa estos endpoints para health checks.

**Alternativas consideradas:**
- **Solo liveness**: Mas simple, pero no diferencia entre "vivo" y "listo para recibir trafico".
- **Health checks complejos con dependencias**: Over-engineering para MVP.
- **No implementar health checks**: Inaceptable para deploy en Docker.

**Racional:** Health checks son esenciales para Docker Compose y Kubernetes. El patron de 2 endpoints (live/ready) es estandar. El equipo ya lo uso en VaultShop.

## Risks / Trade-offs

### Riesgo 1: Complejidad inicial alta para un "foundation"

**Riesgo:** Estamos configurando mucho (4 contenedores, 3 capas backend, multi-tenancy, health checks) antes de tener funcionalidad visible.

**Mitigacion:** 
- Esta inversion inicial permite desarrollo rapido en changes posteriores.
- El equipo ya conoce el stack de VaultShop, reduce riesgo.
- Una vez configurado, agregar features es rapido.

**Trade-off:** Mas trabajo inicial vs. velocidad futura. Aceptamos el trabajo inicial.

### Riesgo 2: Multi-tenancy con query filters puede tener fugas

**Riesgo:** Si se olvida aplicar el query filter en alguna consulta, se pueden filtrar datos de otros organizadores.

**Mitigacion:**
- Query filters globales de EF Core se aplican automaticamente a todas las consultas.
- Tests de integracion que validen isolation entre organizadores.
- Code review enfocado en consultas raw SQL (si las hay).

**Trade-off:** Automatico pero requiere disciplina. Aceptamos el riesgo con mitigaciones.

### Riesgo 3: 4 contenedores pueden ser overkill para desarrollo local

**Riesgo:** Levantar 4 contenedores para desarrollo local puede ser lento y consumir recursos.

**Mitigacion:**
- Docker Compose permite levantar solo los servicios necesarios (ej: `docker compose up postgres minio` para backend).
- Perfiles de Docker Compose para diferentes escenarios (dev, test, prod).
- Documentacion clara de como desarrollar localmente.

**Trade-off:** Mas recursos vs. entorno consistente. Aceptamos el trade-off por consistencia.

### Riesgo 4: SvelteKit es menos popular que React, puede haber menos librerias

**Riesgo:** Si necesitamos una libreria especifica (ej: componente de ranking en vivo), puede no existir para Svelte.

**Mitigacion:**
- SvelteKit permite usar librerias de JavaScript vanilla.
- Para UI components, SkeletonUI es maduro.
- El equipo puede implementar componentes custom si es necesario.

**Trade-off:** Menos librerias vs. mejor rendimiento. Aceptamos el trade-off, el equipo puede implementar custom.

### Riesgo 5: EF Core query filters pueden tener performance impact

**Riesgo:** Aplicar query filters automaticamente en todas las consultas puede tener overhead de performance.

**Mitigacion:**
- Para MVP, el impacto es minimo (pocos datos, pocos concurrentes).
- Si hay problemas de performance, se puede optimizar con indices y queries especificas.
- Load testing antes de eventos reales para validar.

**Trade-off:** Conveniencia vs. performance. Aceptamos el trade-off para MVP, optimizamos despues si es necesario.

### Riesgo 6: Migraciones de base de datos pueden ser conflictivas en equipo

**Riesgo:** Si multiples desarrolladores crean migraciones en paralelo, pueden tener conflictos al mergear.

**Mitigacion:**
- Convencion de nombres de migraciones descriptiva.
- Coordinacion en el equipo para evitar conflictos.
- Si hay conflictos, regenerar migraciones (es facil con EF Core).

**Trade-off:** Riesgo de conflictos vs. versionado de schema. Aceptamos el riesgo, es manejable.
