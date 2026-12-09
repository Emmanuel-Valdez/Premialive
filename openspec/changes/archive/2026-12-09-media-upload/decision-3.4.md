# Decisión 3.4 — Banner/Fondo/Logos

**Opción elegida:** No se crearon endpoints dedicados `POST /api/eventos/{eventoId}/banner`, `/fondo` ni `POST /api/organizadores/me/logo` en este alcance.

**Justificación:** El modelo `MediaAsset` genérico ya cubre `tipo=evento_banner|evento_fondo|organizador_logo` con `entidad_id` opcional y aislado por `organizador_id` + `HasQueryFilter`. Un organizador puede subir via `POST /api/media/upload` con `tipo=evento_banner` y `entidad_id=eventoId` (validado por `ValidarOwnershipAsync` que verifica `Evento.OrganizadorId == organizadorId`). Es idempotente, reutiliza `IImageProcessingService` y `IImageStorageService`, y evita proliferación de tablas/columnas (`Evento.BannerObjectKey`/`Organizador.LogoObjectKey`) en este MVP.

**Fallback de lectura:** `GET /api/eventos/{id}` no expone aún `banner_url` dedicada; la URL se obtiene listando `GET /api/media?tipo=evento_banner&entidad_id={id}` y usando `MediaResponse.url_publica` / `variantes.webp`. Si en el futuro se requiere exponer `banner_url` directo en `EventoResponse`, se puede resolver desde `MediaAsset` en `EventoService` sin nueva migración (misma tabla).

**Alternativa descartada:** Crear columnas `BannerObjectKey`/`FondoObjectKey` + endpoints dedicados implicaba duplicar validación de ownership y variant handling ya resuelto en `MediaService`.

**Verificación:** `POST /api/media/upload` con JWT, `tipo=evento_banner`, `entidad_id` propio → 201 con variantes; cross-tenant → 404; `GET /api/media?tipo=evento_banner` filtra correcto.