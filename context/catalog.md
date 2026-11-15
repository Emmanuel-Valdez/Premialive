# Catalogo y favoritos

## Galeria de elementos

### Atributos

| Campo          | Requerido | Nota                                      |
|----------------|-----------|-------------------------------------------|
| Nombre         | Si        |                                           |
| Descripcion    | Si        |                                           |
| Imagenes[]     | Si        | Una o varias (URL externa o MinIO)        |
| Precio         | No        |                                             |
| Moneda         | No        | Solo si hay precio                        |
| Enlace externo | No        | URL a tienda, landing, etc.               |
| Categoria      | No        | Para filtrado y organizacion              |
| Posicion       | No        | Para ordenamiento manual                  |
| Estado         | Si        | activo / inactivo                         |
| organizador_id | Si        | Asociado a un organizador/tienda          |

### Propietario

Los elementos pertenecen al **organizador**, no al evento. Se reutilizan entre eventos.

### Isolacion por organizador

- Cada organizador tiene su propia galeria de elementos.
- Los elementos NO se mezclan entre organizadores.
- Un organizador solo puede ver, editar y usar sus propios elementos.
- Las metricas de elementos (impresiones, clicks, votos) estan asociadas al organizador.

## Imagenes de elementos

### Dos fuentes de imagenes

1. **Referencia por URL externa**: Si la imagen ya existe en otra plataforma (ej: Ukiyo), solo se guarda la URL. No se descarga ni se copia.
   - Ventaja: no duplicar storage, rapido de configurar.
   - Desventaja: depende de que la URL siga disponible.
   - Uso: `imagen.url_externa = "https://ukiyostudio.evaldez.ar/images/producto-123.webp"`

2. **Upload a MinIO**: Si es una imagen nueva o se quiere independencia de URLs externas.
   - Se procesa, optimiza y almacena en MinIO.
   - Ventaja: control total, optimizacion, CDN.
   - Desventaja: requiere upload y storage.
   - Uso: `imagen.object_key = "organizadores/{org_id}/elementos/{elem_id}/img-001.webp"`

### Estrategia recomendada

- **MVP**: permitir ambas fuentes. El organizador elige caso por caso.
- **Si importa desde Ukiyo**: referenciar URLs existentes (rapido, sin duplicar).
- **Si crea elementos nuevos**: subir a MinIO (independiente).
- **Segunda etapa**: opcion de "importar y copiar a MinIO" para independence total.

### Modelo de datos

```
elemento_imagen:
  id
  elemento_id
  posicion           # orden de la imagen
  fuente             # "externa" | "minio"
  url_externa        # si fuente = "externa"
  object_key         # si fuente = "minio" (path en MinIO)
  url_publica        # URL final para mostrar (generada segun fuente)
```

Ver `media.md` para detalles de procesamiento y storage.

## Importacion de elementos

### MVP

1. **Alta manual**: formulario en panel admin.
2. **CSV**: importacion masiva con mapeo de columnas.
   - Columnas esperadas: nombre, descripcion, precio, moneda, enlace, categoria, imagenes (URLs o paths).
   - Validacion de formato y tipos.
   - Reporte de errores por fila.

### Segunda etapa

3. **API de ecommerce**: integracion con plataformas como Shopify, Tiendanube, WooCommerce.
   - Via API oficial de cada plataforma.
   - Sincronizacion manual o programada.
   - No scraping: solo APIs documentadas y autorizadas.

### Limitaciones de scraping

- No se puede asumir que cualquier tienda permite scraping.
- Problemas legales, de terminos de servicio y tecnicos (anti-bot, CAPTCHA).
- Alternativa valida: que el organizador exporte CSV desde su plataforma y lo importe.

## Imagenes de elementos

- Upload directo o via URL externa.
- Si es URL externa: descargar, procesar, almacenar internamente.
- No depender de URLs externas (pueden romperse).
- Ver `media.md` para detalles de procesamiento.

## Favoritos

### Mecanica

1. El participante explora la galeria.
2. Puede abrir detalles de cada elemento.
3. Selecciona exactamente **3 favoritos**.
4. Los ordena: 1ra, 2da, 3ra preferencia.
5. Una vez confirmada la seleccion, accede a la sala de espera.

### Restricciones

- La seleccion debe completarse **antes** de comenzar el concurso.
- Se conservan incluso si el elemento se modifica o elimina despues (snapshot).
- Si el catalogo esta desactivado para el evento, este paso se omite.

### Datos a conservar

```
favorito:
  participante_id
  elemento_id        # referencia al elemento
  posicion           # 1, 2 o 3
  evento_id
  elemento_snapshot  # nombre, imagen principal al momento de elegir (por si cambia)
```

### Regla del premio

- **Configurable por evento.**
- Caso Ukiyo: el ganador recibe su 1ra preferencia.
- Las otras 2 preferencias se conservan como alternativas e info comercial.
- La regla no esta hardcodeada: puede ser "el ganador elige entre sus 3", "premio fijo", etc.

## Metricas comerciales

### Por evento

| Metrica                          | Descripcion                                   |
|----------------------------------|-----------------------------------------------|
| Participantes inscriptos         | Total de registros                            |
| Favoritos completados            | Cuantos completaron la seleccion de 3         |
| Impresiones de ficha             | Cuantas veces se abrio un detalle             |
| Clics en enlace externo          | Cuantas veces se hizo click en "ver mas"      |
| Votos como 1ra preferencia       | Cuantos lo eligieron como favorito #1         |
| Votos como 2da preferencia       | Cuantos lo eligieron como favorito #2         |
| Votos como 3ra preferencia       | Cuantos lo eligieron como favorito #3         |
| Popularidad ponderada            | Score combinado de las 3 posiciones           |

### Popularidad ponderada

```
score = (votos_1ra * 3) + (votos_2da * 2) + (votos_3ra * 1)
```

Pesos: 3/2/1. Alternativa: 5/3/1 para diferenciar mas. Decision pendiente para MVP.

### Reportes

- Ranking de elementos por popularidad.
- Distribucion de votos por elemento.
- Tasa de completitud de favoritos (inscriptos que completaron vs total).
- Elementos mas clickeados (interes comercial).

## Criterios de aceptacion

- [ ] Se pueden crear/editar/eliminar elementos manualmente.
- [ ] Se pueden importar elementos via CSV.
- [ ] Las imagenes externas se descargan y almacenan internamente.
- [ ] El catalogo es activable/desactivable por evento.
- [ ] El participante selecciona 3 favoritos ordenados.
- [ ] La seleccion se bloquea al comenzar el concurso.
- [ ] Los favoritos se conservan como snapshot aunque cambie el elemento.
- [ ] Se registran metricas de impresion, click y votacion.
- [ ] La regla del premio es configurable por evento.
- [ ] Se pueden exportar metricas de popularidad.
