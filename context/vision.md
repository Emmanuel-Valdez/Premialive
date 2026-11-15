# Vision y alcance

## Que es

Plataforma web para organizar concursos interactivos en vivo.
Agnostica a cualquier marca, tienda o rubro.
Primer caso de uso: Ukiyo, pero desacoplada de su catalogo, identidad e infraestructura.

## Principios

- **Multi-organizador**: cada organizador tiene sus datos aislados.
- **Eventos independientes**: cada evento tiene su propia identidad, contenido, preguntas, reglas y premios.
- **Reutilizable**: al finalizar un evento, se crea otro sin modificar codigo.
- **Plantillas**: los eventos pueden reutilizar configuraciones anteriores.
- **Mobile-first**: disenado para navegador movil, sin instalar app.
- **Server-authoritative**: el servidor controla tiempos, puntuacion y estado.

## Alcance por etapas

### MVP

- Registro de participantes (sin cuenta permanente).
- Galeria de elementos con seleccion de 3 favoritos ordenados (opcional, activable por evento).
- Banco de preguntas con seleccion aleatoria.
- Concurso en vivo sincronizado: 15-20 preguntas, ~10 min.
- Puntuacion por respuesta correcta + bonificacion por velocidad.
- Ranking en vivo.
- Identificacion del ganador.
- Panel administrativo basico.
- Panel de operacion en vivo.
- Gestion de premio post-concurso.
- Exportacion de resultados.

### Segunda etapa

- Integraciones con plataformas de ecommerce (API).
- Importaciones avanzadas de catalogo.
- Automatizaciones comerciales.
- Integracion con herramientas de email marketing.
- Analiticas ampliadas.
- Modalidades de concurso adicionales.

### Evolucion futura

- Herramientas multi-organizador mas completas.
- Nuevas mecanicas de concurso.
- Modalidades asincronicas o individuales.
- Posibles modelos de suscripcion o cobro por evento.

## Que NO es

- No es una app de ecommerce.
- No depende del catalogo ni la identidad de Ukiyo.
- No es un sistema de gestion de contenidos general.
- No es una herramienta de marketing automation (aunque puede alimentar datos para eso).
- No requiere cuenta permanente de usuario.
