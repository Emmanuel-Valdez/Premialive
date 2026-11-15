# project-structure Specification

## Purpose

Establece la estructura del proyecto LiveContest con frontend (SvelteKit) y backend (ASP.NET Core API), incluyendo configuracion de build, dependencias base, y convenciones de codigo para desarrollo incremental.

## Requirements

### Requirement: Estructura de directorios del proyecto

El sistema DEBE organizar el codigo en dos proyectos principales: `frontend/` para SvelteKit y `api/` para ASP.NET Core API, ambos en la raiz del repositorio.

#### Scenario: Estructura base creada
- **WHEN** se inicializa el proyecto
- **THEN** existen los directorios `frontend/` y `api/` en la raiz

#### Scenario: Frontend SvelteKit configurado
- **WHEN** se inspecciona `frontend/`
- **THEN** contiene un proyecto SvelteKit valido con `package.json`, `svelte.config.js`, y estructura estandar de SvelteKit

#### Scenario: Backend ASP.NET Core configurado
- **WHEN** se inspecciona `api/`
- **THEN** contiene un proyecto ASP.NET Core 10 con `.csproj`, `Program.cs`, y estructura de solucion

### Requirement: Configuracion de build y dependencias

El sistema DEBE tener las dependencias minimas configuradas para ambos proyectos, sin dependencias innecesarias.

#### Scenario: Dependencias de frontend
- **WHEN** se ejecuta `npm install` en `frontend/`
- **THEN** se instalan SvelteKit y dependencias minimas sin errores

#### Scenario: Dependencias de backend
- **WHEN** se ejecuta `dotnet restore` en `api/`
- **THEN** se restauran paquetes NuGet de ASP.NET Core 10, EF Core, y Npgsql sin errores

#### Scenario: Build de frontend
- **WHEN** se ejecuta `npm run build` en `frontend/`
- **THEN** se genera el build de produccion sin errores

#### Scenario: Build de backend
- **WHEN** se ejecuta `dotnet build` en `api/`
- **THEN** se compila el proyecto sin errores ni warnings criticos

### Requirement: Variables de entorno

El sistema DEBE cargar configuracion desde variables de entorno, con un archivo `.env.example` que documente todas las variables necesarias.

#### Scenario: Archivo de ejemplo existente
- **WHEN** se inspecciona la raiz del repositorio
- **THEN** existe `.env.example` con todas las variables documentadas (ConnectionStrings, MinIO, etc.)

#### Scenario: Variables cargadas en backend
- **WHEN** el backend inicia con variables de entorno configuradas
- **THEN** la aplicacion lee correctamente ConnectionStrings, MinIO config, y otros settings

#### Scenario: Variables cargadas en frontend
- **WHEN** el frontend inicia con variables de entorno configuradas
- **THEN** la aplicacion lee correctamente la URL del API y otros settings publicos

### Requirement: Convenciones de codigo

El proyecto DEBE seguir convenciones de codigo consistentes en ambos lados (frontend y backend).

#### Scenario: Backend sigue convenciones .NET
- **WHEN** se revisa el codigo del backend
- **THEN** sigue convenciones estandar de .NET (naming, estructura de proyectos, inyeccion de dependencias)

#### Scenario: Frontend sigue convenciones SvelteKit
- **WHEN** se revisa el codigo del frontend
- **THEN** sigue convenciones estandar de SvelteKit (estructura de rutas, componentes, stores)

#### Scenario: Codigo en espanol
- **WHEN** se revisan comentarios y nombres de dominio
- **THEN** la documentacion y nombres de dominio estan en espanol (Argentina)
