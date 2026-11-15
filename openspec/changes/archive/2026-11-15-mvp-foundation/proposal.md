## Why

Necesitamos construir la fundacion tecnica de LiveContest, la plataforma multi-organizador para concursos interactivos en tiempo real. Sin esta base, no podemos implementar las funcionalidades del MVP (concursos, catalogos, participantes, etc.).

Esta foundation establece la estructura del proyecto, el modelo de datos, la API base, y la configuracion de deploy. Es el primer paso incremental antes de construir funcionalidades especificas.

Ver `context/vision.md` para el alcance completo del proyecto y `context/technical.md` para decisiones de arquitectura.

## What Changes

- **Estructura del proyecto**: Setup de SvelteKit (frontend) + ASP.NET Core 10 API (backend) con organizacion modular
- **Modelo de datos**: Schema de PostgreSQL con entidades core (Organizador, Evento, Participante, Pregunta, Elemento, Favorito, Respuesta)
- **API base**: Endpoints basicos para gestion de organizadores y eventos, health checks, configuracion de CORS y seguridad
- **Docker Compose**: 4 contenedores (frontend, api, postgres, minio) configurados para deploy detras de Nginx
- **.gitignore**: Configuracion para excluir archivos sensibles (.env, secrets, build artifacts, node_modules, etc.)
- **Configuracion inicial**: Variables de entorno, connection strings, configuracion de MinIO, logging

## Capabilities

### New Capabilities

- `project-structure`: Estructura del proyecto, configuracion de build, dependencias base, y convenciones de codigo para frontend (SvelteKit) y backend (ASP.NET Core)
- `data-model`: Modelo de datos relacional con entidades core del dominio, migraciones de PostgreSQL, y configuracion de EF Core
- `organizer-management`: API para gestion de organizadores (CRUD), base del sistema multi-tenancy con isolation de datos
- `event-management`: API para gestion de eventos (CRUD), configuracion basica de eventos, estados del evento
- `deployment`: Configuracion de Docker Compose con 4 contenedores, variables de entorno, y setup para deploy detras de Nginx

### Modified Capabilities

(Ninguna - este es el primer change del proyecto)

## Impact

**Codigo nuevo**:
- `frontend/` - Proyecto SvelteKit completo
- `api/` - Proyecto ASP.NET Core API completo
- `docker-compose.yml` - Configuracion de 4 contenedores
- `.gitignore` - Reglas de exclusion del repositorio
- `.env.example` - Plantilla de variables de entorno

**Dependencias**:
- Frontend: SvelteKit, Tailwind CSS (o similar)
- Backend: ASP.NET Core 10, EF Core 10, Npgsql, MinIO SDK, SignalR
- Dev: Docker, Docker Compose

**Infraestructura**:
- PostgreSQL 16 (contenedor Docker)
- MinIO (contenedor Docker)
- Nginx reverse proxy (ya existente en el servidor)

**Sistemas afectados**:
- Repositorio Git (nuevo proyecto)
- Servidor Ubuntu VPS (deploy de 4 contenedores nuevos)

## No-objetivos

- **No implementar logica de concurso en tiempo real**: Solo la estructura base y APIs CRUD. La mecanica de concursos (SignalR, sincronizacion, scoring) viene en changes posteriores.
- **No implementar panel administrativo completo**: Solo endpoints basicos para organizadores y eventos. El UI del admin viene despues.
- **No implementar gestion de participantes, catalogos, o preguntas**: Solo las entidades en la base de datos, sin logica de negocio completa.
- **No implementar autenticacion/autorizacion completa**: Solo la estructura basica. Auth detallado (roles, permisos, JWT) viene en un change posterior.
- **No implementar subida/procesamiento de imagenes**: Solo la configuracion de MinIO. La logica de imagenes viene despues.
- **No migrar datos de Ukiyo**: Solo la estructura. La importacion de datos existentes es un change separado.
