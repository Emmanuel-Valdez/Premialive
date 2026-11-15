# Nginx reverse proxy

`default.conf` es una configuracion de referencia para correr LiveContest detras del Nginx
existente en el VPS. No se despliega automaticamente: el Nginx del servidor es compartido con
otros proyectos.

## Integracion con el Nginx existente

1. Copiar `default.conf` a `/etc/nginx/sites-available/livecontest.conf`.
2. Ajustar `server_name` al dominio real (por ejemplo `concurso.tudominio.com`).
3. Si el Nginx existente ya escucha en el puerto 80/443 para otros sitios, mantener este bloque
   como un `server` adicional y dejar que el `server_name` haga el routing por dominio.
4. Crear el symlink: `ln -s /etc/nginx/sites-available/livecontest.conf /etc/nginx/sites-enabled/`.
5. Validar y recargar: `nginx -t && systemctl reload nginx`.

## Supuestos

- El `docker compose` corre en el mismo host que Nginx y los contenedores publican los puertos
  `3000` (frontend), `5000` (api) y `9000` (minio). Los `upstream` resuelven los nombres de
  servicio de Docker, por lo que este archivo debe usarse dentro de la red de Docker o
  reemplazar los `server ...` por `127.0.0.1:PUERTO`.
- HTTPS se termina en el Nginx existente (Certbot u otro). Este bloque solo escucha HTTP.
- `/api/` y `/hub/` van al mismo backend porque el API y SignalR comparten proceso.
- `/images/` proxya MinIO. Si se usa un dominio/CDN para assets, reemplazar ese bloque.
- `proxy_read_timeout 3600s` en `/hub/` mantiene vivas las conexiones WebSocket de SignalR.

## Verificacion local

```bash
docker compose up -d
curl http://localhost:3000/
curl http://localhost:5000/health/live
curl http://localhost:9000/minio/health/live
```
