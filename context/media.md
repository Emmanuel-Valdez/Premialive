# Gestion de imagenes y archivos

## Tipos de imagenes

| Uso                      | Dimensiones sugeridas   | Nota                              |
|--------------------------|-------------------------|-----------------------------------|
| Logo organizador         | 200x200 a 500x500      | PNG con transparencia posible     |
| Banner evento            | 1200x400 a 1920x600    | Hero image                        |
| Fondo evento             | 1920x1080              | Mobile-first: considerar crop     |
| Imagen de elemento       | 800x800 a 1200x1200    | Galeria de producto               |
| Imagen de pregunta       | 800x600 a 1200x900     | Opcional en la pregunta           |
| Miniaturas               | 150x150 a 300x300      | Auto-generadas                    |

## Formatos admitidos

### Upload

- JPEG/JPG.
- PNG.
- WebP.
- GIF (solo si es necesario, considerar peso).
- **NO** SVG para fotos (solo para logos/iconos si se implementa).

### Almacenamiento y serving

- **WebP** como formato principal (soporte amplio, buena compresion).
- **AVIF** como formato alternativo si el navegador lo soporta.
- **JPEG fallback** para navegadores muy antiguos.
- `<picture>` o Content-Negotiation para servir el optimo.

## Limites

| Limite              | Valor           | Nota                                 |
|---------------------|-----------------|--------------------------------------|
| Tamano maximo upload| 10 MB           | Antes de procesamiento               |
| Resolucion maxima   | 4000x4000 px    | Imagenes mas grandes se downsamplean |
| Tipos permitidos    | jpg, png, webp  | Validar extension + magic bytes      |

## Procesamiento pipeline

```
Upload original
    │
    ▼
Validacion (tipo, tamano, contenido)
    │
    ▼
Almacenamiento original (backup)
    │
    ▼
Generacion de variantes:
    ├── WebP optimizado (calidad 80-85%)
    ├── AVIF optimizado (si herramienta disponible)
    ├── Miniatura 300x300 (WebP)
    └── Fallback JPEG (si el original no es JPEG)
    │
    ▼
Registro en BD (paths a cada variante)
    │
    ▼
Disponible para servir
```

## Herramientas de procesamiento

### Opciones a evaluar

| Herramienta          | Tipo           | Pros                         | Contras                    |
|----------------------|----------------|------------------------------|----------------------------|
| Sharp (Node.js)      | Libreria       | Rapido, maduro, WebP/AVIF    | Requiere compilacion nativa|
| Libvips (CLI)        | CLI            | Muy rapido, bajo uso de RAM  | Requiere instalacion       |
| ImageMagick (CLI)    | CLI            | Versatil, muchos formatos    | Mas lento, pesado          |
| Cloudinary/Imgix     | SaaS           | Sin procesamiento local      | Costo, dependencia externa |
| Squoosh (lib)        | Libreria       | Buena calidad                | Menos automatizable        |

**Recomendacion inicial**: Sharp si el backend es Node.js. Alternativa: Libvips via CLI.

## Almacenamiento

### Estrategia

- **NO** guardar imagenes en la base de datos.
- Almacenar en sistema de archivos o storage externo.

### Opciones

| Opcion                | Pros                        | Contras                      |
|-----------------------|-----------------------------|------------------------------|
| Filesystem local      | Simple, sin dependencias    | No escala, no CDN            |
| S3/MinIO              | Escalable, CDN-ready        | Complejidad, costo           |
| Cloudinary/Imgix      | Optimizacion automatica     | Costo mensual                |

**Recomendacion MVP**: filesystem local con estructura organizada. Migrar a S3-compatible en segunda etapa si es necesario.

### Estructura de directorios

```
uploads/
  organizadores/
    {organizador_id}/
      logo/
        original.{ext}
        variants/
          webp/
          avif/
          thumb/
      eventos/
        {evento_id}/
          banner/
          fondo/
      elementos/
        {elemento_id}/
          original.{ext}
          variants/
            webp/
            avif/
            thumb/
      preguntas/
        {pregunta_id}/
          original.{ext}
          variants/
            webp/
            thumb/
```

## Reutilizacion entre eventos

- Las imagenes de elementos pertenecen al organizador, se reutilizan.
- Las imagenes de evento (banner, fondo) son especificas del evento.
- Las imagenes de preguntas pertenecen al banco del organizador.

## Validacion de contenido

- Validar extension de archivo.
- Validar magic bytes (no confiar solo en extension).
- Validar que sea realmente una imagen (intento de parseo).
- Rechazar archivos con metadata sospechosa (ej. Polyglot files).

## Optimizacion

- **Compresion con perdida controlada**: calidad 80-85% para WebP/JPEG.
- **Strip metadata**: EXIF y otros datos innecesarios.
- **Resize**: si la imagen es mas grande que lo necesario, redimensionar.
- **Lazy loading**: en el frontend, usar `loading="lazy"` para imagenes fuera del viewport.

## Criterios de aceptacion

- [ ] Se pueden subir imagenes en JPEG, PNG, WebP.
- [ ] Se valida tipo, tamano y contenido.
- [ ] Se generan variantes WebP, AVIF (si disponible), miniaturas.
- [ ] Las imagenes se almacenan fuera de la base de datos.
- [ ] La estructura de directorios es organizada por organizador/recurso.
- [ ] Las imagenes de elementos se reutilizan entre eventos.
- [ ] El frontend sirve el formato optimo segun el navegador.
- [ ] Las imagenes se optimizan automaticamente (compresion, resize).
