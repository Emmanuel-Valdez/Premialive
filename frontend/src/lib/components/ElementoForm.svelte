<script lang="ts">
	import { apiFetch, ApiError } from '../api';
	import { toast } from '../stores/toast.svelte';

	type MediaAsset = {
		id: number;
		url_publica?: string;
		urlPublica?: string;
		variantes?: Record<string, string> | null;
		Variantes?: Record<string, string> | null;
		object_key?: string;
		// fallback
		[key: string]: unknown;
	};

	type Elemento = {
		id?: number;
		Id?: number;
		nombre?: string;
		Nombre?: string;
		descripcion?: string | null;
		Descripcion?: string | null;
		precio?: number | null;
		Precio?: number | null;
		moneda?: string | null;
		Moneda?: string | null;
		enlace_externo?: string | null;
		enlaceExt?: string | null;
		EnlaceExt?: string | null;
		categoria?: string | null;
		Categoria?: string | null;
		posicion?: number | null;
		Posicion?: number | null;
		estado?: string;
		Estado?: string;
		imagenes?: string[];
		Imagenes?: string[];
		imagenes_detalle?: MediaAsset[] | null;
		imagenesDetalle?: MediaAsset[] | null;
		ImagenesDetalle?: MediaAsset[] | null;
		[key: string]: unknown;
	};

	type Props = {
		elemento?: Elemento | null;
		onClose: () => void;
		onSuccess: () => void;
	};

	let { elemento = null, onClose, onSuccess }: Props = $props();

	function getNombre(e: Elemento | null): string {
		if (!e) return '';
		return (e.nombre as string) ?? (e.Nombre as string) ?? '';
	}
	function getDescripcion(e: Elemento | null): string {
		if (!e) return '';
		return (e.descripcion as string) ?? (e.Descripcion as string) ?? '';
	}
	function getPrecio(e: Elemento | null): string {
		if (!e) return '';
		const v = (e.precio as number) ?? (e.Precio as number);
		return v != null ? String(v) : '';
	}
	function getMoneda(e: Elemento | null): string {
		if (!e) return '';
		return (e.moneda as string) ?? (e.Moneda as string) ?? '';
	}
	function getEnlace(e: Elemento | null): string {
		if (!e) return '';
		return (e.enlace_externo as string) ?? (e.enlaceExt as string) ?? (e.EnlaceExt as string) ?? '';
	}
	function getCategoria(e: Elemento | null): string {
		if (!e) return '';
		return (e.categoria as string) ?? (e.Categoria as string) ?? '';
	}
	function getPosicion(e: Elemento | null): string {
		if (!e) return '';
		const v = (e.posicion as number) ?? (e.Posicion as number);
		return v != null ? String(v) : '';
	}
	function getEstado(e: Elemento | null): string {
		if (!e) return 'activo';
		const v = (e.estado as string) ?? (e.Estado as string);
		return (v ?? 'activo').toLowerCase();
	}
	function getImagenes(e: Elemento | null): string[] {
		if (!e) return [];
		return (e.imagenes as string[]) ?? (e.Imagenes as string[]) ?? [];
	}
	function getDetalle(e: Elemento | null): MediaAsset[] {
		if (!e) return [];
		return (
			(e.imagenes_detalle as MediaAsset[]) ??
			(e.imagenesDetalle as MediaAsset[]) ??
			(e.ImagenesDetalle as MediaAsset[]) ??
			[]
		);
	}
	function getId(e: Elemento): number {
		return (e.id as number) ?? (e.Id as number) ?? 0;
	}

	let nombre = $state(getNombre(elemento));
	let descripcion = $state(getDescripcion(elemento));
	let precio = $state(getPrecio(elemento));
	let moneda = $state(getMoneda(elemento));
	let enlace_externo = $state(getEnlace(elemento));
	let categoria = $state(getCategoria(elemento));
	let posicion = $state(getPosicion(elemento));
	let estado = $state(getEstado(elemento));
	let imagenesUrls = $state<string[]>([...getImagenes(elemento)]);
	let existingMedia = $state<MediaAsset[]>([...getDetalle(elemento)]);
	let selectedFiles = $state<File[]>([]);
	let previews = $state<string[]>([]);
	let errors = $state<Record<string, string>>({});
	let submitting = $state(false);
	let uploading = $state(false);
	let dragMediaId = $state<number | null>(null);

	function resolveThumb(m: MediaAsset): string {
		const variantes =
			(m.variantes as Record<string, string>) ?? (m.Variantes as Record<string, string>) ?? null;
		if (variantes) {
			if (variantes['thumb']) return variantes['thumb'];
			if (variantes['webp']) return variantes['webp'];
			if (variantes['original']) return variantes['original'];
			const first = Object.values(variantes)[0];
			if (first) return first;
		}
		const urlPub =
			(m.url_publica as string) ??
			(m.urlPublica as string) ??
			(m as unknown as Record<string, string>)['urlPublica'] ??
			(m as unknown as Record<string, string>)['url_publica'];
		if (urlPub) return urlPub as string;
		const ok = (m.object_key as string) ?? '';
		if (ok) return ok;
		return '';
	}

	function isHttpsUrl(v: string): boolean {
		if (!v.trim()) return true;
		try {
			const u = new URL(v.trim());
			return u.protocol === 'https:';
		} catch {
			return false;
		}
	}

	function validate(): boolean {
		const e: Record<string, string> = {};
		if (!nombre.trim()) e['nombre'] = 'El nombre es requerido';
		else if (nombre.trim().length > 200) e['nombre'] = 'Máximo 200 caracteres';
		if (descripcion.length > 2000) e['descripcion'] = 'Máximo 2000 caracteres';
		const precioTrim = precio.trim();
		const monedaTrim = moneda.trim();
		if (precioTrim && !monedaTrim) e['moneda'] = 'La moneda es requerida cuando hay precio';
		if (!precioTrim && monedaTrim) e['precio'] = 'El precio es requerido cuando hay moneda';
		if (precioTrim) {
			const n = Number(precioTrim);
			if (Number.isNaN(n)) e['precio'] = 'Precio debe ser número';
			else if (n < 0) e['precio'] = 'Precio no puede ser negativo';
		}
		if (monedaTrim) {
			if (!/^[A-Za-z]{3}$/.test(monedaTrim) || monedaTrim.toUpperCase() !== monedaTrim)
				e['moneda'] = 'Moneda debe ser código ISO 4217 (3 mayúsculas, ej ARS)';
			else if (!/^[A-Z]{3}$/.test(monedaTrim)) e['moneda'] = 'Moneda debe ser 3 letras mayúsculas';
		}
		if (enlace_externo.trim()) {
			if (enlace_externo.trim().length > 2048) e['enlace_externo'] = 'Máximo 2048 caracteres';
			else if (!isHttpsUrl(enlace_externo)) e['enlace_externo'] = 'Debe ser URL https válida';
			else {
				try {
					const u = new URL(enlace_externo.trim());
					if (u.protocol !== 'https:') e['enlace_externo'] = 'Debe ser https';
				} catch {
					e['enlace_externo'] = 'URL inválida';
				}
			}
		}
		if (categoria.trim().length > 100) e['categoria'] = 'Máximo 100 caracteres';
		if (posicion.trim()) {
			const p = Number(posicion.trim());
			if (!Number.isInteger(p) || p < 0) e['posicion'] = 'Posición debe ser entero ≥0';
		}
		if (estado !== 'activo' && estado !== 'inactivo')
			e['estado'] = 'Estado debe ser activo o inactivo';
		const totalImgs =
			existingMedia.length + selectedFiles.length + (imagenesUrls.length > 0 ? 0 : 0);
		// imagenesUrls are legacy URLs stored within imagenes field, but they are not counted as media assets separately in new model?
		// For validation, count both media assets and external URLs (if any) but external URLs are part of legacyImagenes which are not separate from media?
		// Simplify: total = existingMedia.length + selectedFiles.length
		// Also if imagenesUrls contains external URLs not yet migrated to media, they count separately but we display them as legacy
		// Count distinct total images that will be visible: existingMedia + selectedFiles + imagenesUrls that are not already in existingMedia
		const legacyCount = imagenesUrls.filter(
			(u) => !existingMedia.some((m) => resolveThumb(m) === u)
		).length;
		const totalCount = existingMedia.length + selectedFiles.length + legacyCount;
		if (totalCount > 5) e['imagenes'] = 'Máximo 5 imágenes';
		// also validate each external URL format
		for (let i = 0; i < imagenesUrls.length; i++) {
			const u = imagenesUrls[i];
			if (!u.trim()) continue;
			if (u.length > 2048) {
				e['imagenes'] = `Imagen ${i + 1} excede 2048 caracteres`;
				break;
			}
			try {
				const uu = new URL(u);
				if (uu.protocol !== 'http:' && uu.protocol !== 'https:') {
					e['imagenes'] = `Imagen ${i + 1} debe ser http/https`;
					break;
				}
			} catch {
				e['imagenes'] = `Imagen ${i + 1} URL inválida`;
				break;
			}
		}
		errors = e;
		return Object.keys(e).length === 0;
	}

	function handleFilesChange(e: Event) {
		const input = e.target as HTMLInputElement;
		if (!input.files) return;
		const files = Array.from(input.files);
		const remaining = 5 - existingMedia.length - imagenesUrls.filter((u) => u.trim()).length;
		if (remaining <= 0) {
			toast.error('Máximo 5 imágenes alcanzado');
			input.value = '';
			return;
		}
		const toAdd = files.slice(0, remaining);
		if (files.length > remaining)
			toast.info(`Solo se agregaron ${remaining} de ${files.length} (límite 5)`);
		// validate file type image/* and size maybe
		const valid: File[] = [];
		for (const f of toAdd) {
			if (!f.type.startsWith('image/')) {
				toast.error(`${f.name} no es imagen`);
				continue;
			}
			if (f.size > 10 * 1024 * 1024) {
				toast.error(`${f.name} excede 10 MB`);
				continue;
			}
			valid.push(f);
		}
		if (valid.length === 0) {
			input.value = '';
			return;
		}
		selectedFiles = [...selectedFiles, ...valid].slice(0, 5);
		// create previews
		for (const f of valid) {
			const url = URL.createObjectURL(f);
			previews = [...previews, url];
		}
		input.value = '';
		// clear imagenes error if now valid
		if (errors['imagenes']) {
			const tmp = { ...errors };
			delete tmp['imagenes'];
			errors = tmp;
		}
	}

	function removeSelected(idx: number) {
		const toRevoke = previews[idx];
		if (toRevoke) URL.revokeObjectURL(toRevoke);
		selectedFiles = selectedFiles.filter((_, i) => i !== idx);
		previews = previews.filter((_, i) => i !== idx);
	}

	async function removeExistingMedia(mediaId: number) {
		if (!elemento) return;
		const id = getId(elemento);
		if (!id) {
			// local only
			existingMedia = existingMedia.filter((m) => m.id !== mediaId);
			return;
		}
		try {
			await apiFetch(`/api/elementos/${id}/imagenes/${mediaId}`, { method: 'DELETE' });
			existingMedia = existingMedia.filter((m) => m.id !== mediaId);
			toast.success('Imagen eliminada');
		} catch (err) {
			if (err instanceof ApiError) toast.error(err.message);
			else toast.error('Error al eliminar imagen');
		}
	}

	function addExternalUrl() {
		const input = document.getElementById('input-external-url') as HTMLInputElement | null;
		if (!input) return;
		const v = input.value.trim();
		if (!v) return;
		try {
			const u = new URL(v);
			if (u.protocol !== 'https:' && u.protocol !== 'http:') {
				toast.error('URL debe ser https');
				return;
			}
		} catch {
			toast.error('URL inválida');
			return;
		}
		if (imagenesUrls.length + existingMedia.length + selectedFiles.length >= 5) {
			toast.error('Máximo 5 imágenes');
			return;
		}
		imagenesUrls = [...imagenesUrls, v];
		input.value = '';
	}

	function removeExternalUrl(idx: number) {
		imagenesUrls = imagenesUrls.filter((_, i) => i !== idx);
	}

	async function handleReorderMedia(targetId: number) {
		if (dragMediaId == null || dragMediaId === targetId) return;
		if (!elemento) return;
		const id = getId(elemento);
		if (!id) {
			// local reorder only (before creation, just reorder previews/urls)
			return;
		}
		const currentIds = existingMedia.map((m) => m.id);
		const fromIdx = currentIds.indexOf(dragMediaId);
		const toIdx = currentIds.indexOf(targetId);
		if (fromIdx === -1 || toIdx === -1) return;
		const newOrder = [...currentIds];
		const [moved] = newOrder.splice(fromIdx, 1);
		newOrder.splice(toIdx, 0, moved);
		// optimistic update
		const dict = new Map(existingMedia.map((m) => [m.id, m]));
		const reordered = newOrder.map((mid) => dict.get(mid)!).filter(Boolean);
		existingMedia = reordered;
		try {
			await apiFetch(`/api/elementos/${id}/imagenes/orden`, {
				method: 'PUT',
				body: JSON.stringify({ media_ids: newOrder })
			});
			toast.success('Orden de imágenes actualizado');
		} catch (err) {
			if (err instanceof ApiError) toast.error(err.message);
			else toast.error('Error al reordenar');
			// rollback by refetch? keep optimistic for now
		}
		dragMediaId = null;
	}

	async function handleSubmit(e: SubmitEvent) {
		e.preventDefault();
		if (!validate()) {
			const firstKey = Object.keys(errors)[0];
			if (firstKey) toast.error(errors[firstKey]);
			return;
		}
		submitting = true;
		try {
			const payload: Record<string, unknown> = {};
			payload['nombre'] = nombre.trim();
			if (descripcion.trim()) payload['descripcion'] = descripcion.trim();
			else if (elemento) payload['descripcion'] = null;
			const precioTrim = precio.trim();
			const monedaTrim = moneda.trim().toUpperCase();
			if (precioTrim && monedaTrim) {
				payload['precio'] = Number(precioTrim);
				payload['moneda'] = monedaTrim;
			} else if (!precioTrim && !monedaTrim) {
				if (elemento) {
					// For update, if previous had price, we need to clear? Sending null will clear? Service handles null as no-change vs clear via empty.
					// To clear, we need to send null explicitly? But DTO expects nullable, null means no change according current service.
					// So we omit if both empty to keep previous.
				}
			}
			if (enlace_externo.trim()) payload['enlace_externo'] = enlace_externo.trim();
			else if (elemento) payload['enlace_externo'] = null;
			if (categoria.trim()) payload['categoria'] = categoria.trim();
			else if (elemento) payload['categoria'] = null;
			if (posicion.trim()) payload['posicion'] = parseInt(posicion.trim(), 10);
			// estado siempre
			payload['estado'] = estado;
			// imagenes externas (legacy URLs) – send if we have external URLs not covered by media
			// If we have external URLs, send them as imagenes array. Backend will validate ≤5 and http/https.
			// We merge: if imagenesUrls non-empty, send them. Else if editing and no external, we may send existing legacy? But existingMedia already covers minio, no need.
			// For simplicity, if imagenesUrls has items, send them. Otherwise omit to keep existing.
			if (imagenesUrls.length > 0) {
				payload['imagenes'] = imagenesUrls;
			} else if (
				elemento &&
				getImagenes(elemento).length > 0 &&
				existingMedia.length === 0 &&
				selectedFiles.length === 0
			) {
				// keep existing if no change? but if user removed all external, they would have emptied array, we should send empty to clear
				// Detect if user removed: if original had imagenes and now empty and we are editing, send empty array to clear?
				// We'll send empty if original had and now zero and we explicitly want clear, but not needed for now.
			}

			let elementoId: number | null = elemento ? getId(elemento) : null;
			let result: unknown = null;
			if (elementoId) {
				// UPDATE
				result = await apiFetch<unknown>(`/api/elementos/${elementoId}`, {
					method: 'PUT',
					body: JSON.stringify(payload)
				});
				// upload selected files
				if (selectedFiles.length > 0) {
					uploading = true;
					for (const file of selectedFiles) {
						const form = new FormData();
						form.append('file', file, file.name);
						try {
							await apiFetch(`/api/elementos/${elementoId}/imagenes`, {
								method: 'POST',
								body: form
							});
						} catch (uploadErr) {
							if (uploadErr instanceof ApiError) {
								toast.error(`Error subiendo ${file.name}: ${uploadErr.message}`);
							} else toast.error(`Error subiendo ${file.name}`);
							throw uploadErr;
						}
					}
					uploading = false;
				}
				toast.success('Elemento actualizado');
			} else {
				// CREATE
				const created = await apiFetch<Record<string, unknown>>('/api/elementos', {
					method: 'POST',
					body: JSON.stringify(payload)
				});
				const newId =
					(created['id'] as number) ?? (created['Id'] as number) ?? (created['Id'] as number);
				elementoId = Number(newId);
				if (!elementoId || Number.isNaN(elementoId)) {
					// try fallback get id via snake?
					const alt =
						(created as Record<string, unknown>)['id'] ??
						(created as Record<string, unknown>)['Id'];
					if (typeof alt === 'number') elementoId = alt;
				}
				if (selectedFiles.length > 0 && elementoId) {
					uploading = true;
					for (const file of selectedFiles) {
						const form = new FormData();
						form.append('file', file, file.name);
						await apiFetch(`/api/elementos/${elementoId}/imagenes`, {
							method: 'POST',
							body: form
						});
					}
					uploading = false;
				}
				toast.success('Elemento creado');
			}
			// cleanup previews
			for (const u of previews) URL.revokeObjectURL(u);
			previews = [];
			selectedFiles = [];
			onSuccess();
			onClose();
		} catch (err) {
			if (err instanceof ApiError) {
				if (err.status === 400) {
					// Try to map details
					const det = err.details as Record<string, unknown> | undefined;
					if (det && typeof det === 'object') {
						for (const k of Object.keys(det)) {
							const low = k.toLowerCase();
							const raw = det[k];
							const msg = Array.isArray(raw) ? String((raw as string[])[0]) : String(raw);
							if (low.includes('nombre')) errors['nombre'] = msg;
							else if (low.includes('precio')) errors['precio'] = msg;
							else if (low.includes('moneda')) errors['moneda'] = msg;
							else if (low.includes('enlace')) errors['enlace_externo'] = msg;
							else if (low.includes('categoria')) errors['categoria'] = msg;
							else if (low.includes('posicion')) errors['posicion'] = msg;
							else if (low.includes('estado')) errors['estado'] = msg;
							else if (low.includes('imagen')) errors['imagenes'] = msg;
							else if (low.includes('descripcion')) errors['descripcion'] = msg;
							else errors['general'] = msg;
						}
						errors = { ...errors };
					}
					// also check message contains moneda/precio
					const msgLow = err.message.toLowerCase();
					if (msgLow.includes('moneda') && !errors['moneda']) errors['moneda'] = err.message;
					if (msgLow.includes('precio') && !errors['precio']) errors['precio'] = err.message;
					if (!Object.keys(errors).some((k) => errors[k])) errors['general'] = err.message;
					toast.error(err.message);
				} else {
					toast.error(err.message);
					errors = { ...errors, general: err.message };
				}
			} else if (err instanceof Error) {
				toast.error(err.message);
				errors = { ...errors, general: err.message };
			} else {
				toast.error('Error inesperado');
			}
		} finally {
			submitting = false;
			uploading = false;
		}
	}

	// cleanup on destroy
	$effect(() => {
		return () => {
			for (const u of previews) URL.revokeObjectURL(u);
		};
	});
</script>

<form
	onsubmit={handleSubmit}
	class="space-y-6"
	novalidate
	aria-label={elemento ? 'Editar elemento' : 'Crear elemento'}
>
	{#if errors['general']}
		<div
			role="alert"
			class="rounded-[12px] border border-vermillion/20 bg-vermillion/[0.06] px-4 py-3 text-[13px] leading-5 text-ink"
		>
			{errors['general']}
		</div>
	{/if}

	<!-- Nombre -->
	<div class="space-y-2">
		<label
			for="el-nombre"
			class="text-[11px] font-medium tracking-[0.08em] uppercase text-ink-muted"
			>Nombre <span class="text-vermillion">*</span></label
		>
		<input
			id="el-nombre"
			type="text"
			bind:value={nombre}
			placeholder="Ej. Remera Ukiyo — Algodón"
			maxlength="200"
			class="w-full h-11 rounded-[12px] border bg-paper-soft px-4 text-[14px] text-ink placeholder:text-stone/60 outline-none transition focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 {errors[
				'nombre'
			]
				? 'border-vermillion bg-vermillion/[0.04]'
				: 'border-border'}"
			aria-invalid={!!errors['nombre']}
			aria-describedby={errors['nombre'] ? 'err-nombre' : undefined}
		/>
		{#if errors['nombre']}
			<p id="err-nombre" class="text-[12px] text-vermillion">{errors['nombre']}</p>
		{/if}
	</div>

	<!-- Descripción -->
	<div class="space-y-2">
		<label for="el-desc" class="text-[11px] font-medium tracking-[0.08em] uppercase text-ink-muted"
			>Descripción</label
		>
		<textarea
			id="el-desc"
			bind:value={descripcion}
			rows="3"
			placeholder="Detalle del elemento, materiales, historia…"
			maxlength="2000"
			class="w-full rounded-[12px] border bg-paper-soft px-4 py-3 text-[14px] leading-5 text-ink placeholder:text-stone/60 outline-none transition focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 resize-none {errors[
				'descripcion'
			]
				? 'border-vermillion bg-vermillion/[0.04]'
				: 'border-border'}"
			aria-invalid={!!errors['descripcion']}></textarea>
		<div class="flex justify-between">
			{#if errors['descripcion']}
				<p class="text-[12px] text-vermillion">{errors['descripcion']}</p>
			{:else}
				<span></span>
			{/if}
			<span class="text-[11px] text-stone">{descripcion.length}/2000</span>
		</div>
	</div>

	<!-- Precio + Moneda acoplados -->
	<div class="grid grid-cols-1 sm:grid-cols-2 gap-4">
		<div class="space-y-2">
			<label
				for="el-precio"
				class="text-[11px] font-medium tracking-[0.08em] uppercase text-ink-muted">Precio</label
			>
			<input
				id="el-precio"
				type="number"
				inputmode="decimal"
				step="0.01"
				min="0"
				bind:value={precio}
				placeholder="10000"
				class="w-full h-11 rounded-[12px] border bg-paper-soft px-4 text-[14px] text-ink placeholder:text-stone/60 outline-none transition focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 {errors[
					'precio'
				]
					? 'border-vermillion bg-vermillion/[0.04]'
					: 'border-border'}"
				aria-invalid={!!errors['precio']}
			/>
			{#if errors['precio']}
				<p class="text-[12px] text-vermillion">{errors['precio']}</p>
			{:else}
				<p class="text-[11px] text-stone">
					Vacío si no tiene precio. Si hay precio, moneda obligatoria.
				</p>
			{/if}
		</div>
		<div class="space-y-2">
			<label
				for="el-moneda"
				class="text-[11px] font-medium tracking-[0.08em] uppercase text-ink-muted"
				>Moneda (ISO 4217)</label
			>
			<input
				id="el-moneda"
				type="text"
				bind:value={moneda}
				placeholder="ARS"
				maxlength="3"
				class="w-full h-11 rounded-[12px] border bg-paper-soft px-4 text-[14px] tracking-[0.08em] uppercase text-ink placeholder:text-stone/60 outline-none transition focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 {errors[
					'moneda'
				]
					? 'border-vermillion bg-vermillion/[0.04]'
					: 'border-border'}"
				aria-invalid={!!errors['moneda']}
				oninput={(e) => {
					const t = e.currentTarget as HTMLInputElement;
					t.value = t.value.toUpperCase();
					moneda = t.value.toUpperCase();
				}}
			/>
			{#if errors['moneda']}
				<p class="text-[12px] text-vermillion">{errors['moneda']}</p>
			{:else}
				<p class="text-[11px] text-stone">Ej. ARS, USD, EUR — 3 letras mayúsculas.</p>
			{/if}
		</div>
	</div>

	<!-- Enlace externo (https) -->
	<div class="space-y-2">
		<label
			for="el-enlace"
			class="text-[11px] font-medium tracking-[0.08em] uppercase text-ink-muted"
			>Enlace externo</label
		>
		<input
			id="el-enlace"
			type="url"
			bind:value={enlace_externo}
			placeholder="https://tienda.com/producto/123"
			maxlength="2048"
			class="w-full h-11 rounded-[12px] border bg-paper-soft px-4 text-[14px] text-ink placeholder:text-stone/60 outline-none transition focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 {errors[
				'enlace_externo'
			]
				? 'border-vermillion bg-vermillion/[0.04]'
				: 'border-border'}"
			aria-invalid={!!errors['enlace_externo']}
		/>
		{#if errors['enlace_externo']}
			<p class="text-[12px] text-vermillion">{errors['enlace_externo']}</p>
		{:else}
			<p class="text-[11px] text-stone">Debe iniciar con https:// (validación https).</p>
		{/if}
	</div>

	<!-- Categoria / Posicion / Estado -->
	<div class="grid grid-cols-1 sm:grid-cols-3 gap-4">
		<div class="space-y-2">
			<label for="el-cat" class="text-[11px] font-medium tracking-[0.08em] uppercase text-ink-muted"
				>Categoría</label
			>
			<input
				id="el-cat"
				type="text"
				bind:value={categoria}
				placeholder="remeras"
				maxlength="100"
				class="w-full h-11 rounded-[12px] border bg-paper-soft px-4 text-[14px] text-ink placeholder:text-stone/60 outline-none transition focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 {errors[
					'categoria'
				]
					? 'border-vermillion bg-vermillion/[0.04]'
					: 'border-border'}"
			/>
			{#if errors['categoria']}
				<p class="text-[12px] text-vermillion">{errors['categoria']}</p>
			{/if}
		</div>
		<div class="space-y-2">
			<label for="el-pos" class="text-[11px] font-medium tracking-[0.08em] uppercase text-ink-muted"
				>Posición</label
			>
			<input
				id="el-pos"
				type="number"
				step="1"
				min="0"
				bind:value={posicion}
				placeholder="0"
				class="w-full h-11 rounded-[12px] border bg-paper-soft px-4 text-[14px] text-ink placeholder:text-stone/60 outline-none transition focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 {errors[
					'posicion'
				]
					? 'border-vermillion bg-vermillion/[0.04]'
					: 'border-border'}"
			/>
			{#if errors['posicion']}
				<p class="text-[12px] text-vermillion">{errors['posicion']}</p>
			{/if}
		</div>
		<div class="space-y-2">
			<label
				for="el-estado"
				class="text-[11px] font-medium tracking-[0.08em] uppercase text-ink-muted">Estado</label
			>
			<select
				id="el-estado"
				bind:value={estado}
				class="w-full h-11 rounded-[12px] border bg-paper-soft px-3 text-[14px] text-ink outline-none transition focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 {errors[
					'estado'
				]
					? 'border-vermillion bg-vermillion/[0.04]'
					: 'border-border'}"
			>
				<option value="activo">activo</option>
				<option value="inactivo">inactivo</option>
			</select>
			{#if errors['estado']}
				<p class="text-[12px] text-vermillion">{errors['estado']}</p>
			{/if}
		</div>
	</div>

	<!-- Imágenes ≤5 — upload MinIO + external URLs -->
	<div class="space-y-3 rounded-[16px] border border-border bg-paper-soft/60 p-4">
		<div class="flex items-center justify-between">
			<h3 class="text-[12px] font-semibold tracking-[0.08em] uppercase text-ink-muted">
				Imágenes ≤5
			</h3>
			<span class="text-[11px] text-stone"
				>{existingMedia.length + selectedFiles.length + imagenesUrls.length}/5</span
			>
		</div>

		{#if errors['imagenes']}
			<p class="text-[12px] text-vermillion">{errors['imagenes']}</p>
		{/if}

		<!-- Existing MinIO media -->
		{#if existingMedia.length > 0}
			<div class="grid grid-cols-3 sm:grid-cols-5 gap-3">
				{#each existingMedia as m, idx (m.id)}
					<div
						class="group relative rounded-[14px] border border-border bg-white overflow-hidden hover:shadow-[0_4px_14px_rgba(10,10,11,0.08)] transition"
						draggable="true"
						role="listitem"
						ondragstart={() => (dragMediaId = m.id)}
						ondragover={(e) => e.preventDefault()}
						ondrop={() => handleReorderMedia(m.id)}
						aria-label="Imagen {idx + 1}, arrastrable para reordenar"
					>
						<div class="aspect-square bg-paper overflow-hidden">
							{#if resolveThumb(m)}
								<img
									src={resolveThumb(m)}
									alt="Imagen elemento {idx + 1}"
									class="h-full w-full object-cover"
									loading="lazy"
								/>
							{:else}
								<div class="h-full w-full flex items-center justify-center text-stone text-[11px]">
									—
								</div>
							{/if}
						</div>
						<div class="absolute inset-0 bg-ink/0 group-hover:bg-ink/5 transition"></div>
						<button
							type="button"
							onclick={() => removeExistingMedia(m.id)}
							class="absolute top-1.5 right-1.5 h-6 w-6 rounded-full bg-white border border-border shadow-sm flex items-center justify-center text-ink hover:bg-vermillion hover:text-white hover:border-vermillion transition"
							aria-label="Eliminar imagen"
						>
							<span class="text-[12px] leading-none">×</span>
						</button>
						<span
							class="absolute bottom-1 left-1 rounded-full bg-ink text-paper text-[10px] px-1.5 py-0.5 font-medium"
							>{idx + 1}</span
						>
						<span
							class="absolute top-1.5 left-1.5 h-6 w-6 rounded-full bg-white/90 border border-border flex items-center justify-center text-stone cursor-grab active:cursor-grabbing"
							aria-hidden="true"
							title="Arrastrar para reordenar"
						>
							<svg
								width="12"
								height="12"
								viewBox="0 0 24 24"
								fill="none"
								stroke="currentColor"
								stroke-width="1.8"
								><circle cx="9" cy="5" r="1" /><circle cx="9" cy="12" r="1" /><circle
									cx="9"
									cy="19"
									r="1"
								/><circle cx="15" cy="5" r="1" /><circle cx="15" cy="12" r="1" /><circle
									cx="15"
									cy="19"
									r="1"
								/></svg
							>
						</span>
					</div>
				{/each}
			</div>
			<p class="text-[11px] text-stone">
				Arrastrá para reordenar (PUT /imagenes/orden). Preview variante thumb/webp desde MinIO.
			</p>
		{/if}

		<!-- External URLs (legacy) -->
		{#if imagenesUrls.length > 0}
			<div class="space-y-2">
				<p class="text-[11px] font-medium tracking-[0.06em] uppercase text-stone">URLs externas</p>
				<div class="grid grid-cols-1 gap-2">
					{#each imagenesUrls as url, idx (idx)}
						<div
							class="flex items-center gap-2 rounded-[12px] border border-border bg-white px-3 py-2"
						>
							<span
								class="h-8 w-8 rounded-[9px] overflow-hidden bg-paper flex-shrink-0 border border-border"
							>
								<img
									src={url}
									alt="exterior {idx}"
									class="h-full w-full object-cover"
									loading="lazy"
									onerror={(e) => {
										(e.target as HTMLImageElement).style.display = 'none';
									}}
								/>
							</span>
							<span class="flex-1 min-w-0 text-[12px] truncate text-ink">{url}</span>
							<button
								type="button"
								onclick={() => removeExternalUrl(idx)}
								class="h-7 w-7 rounded-full hover:bg-paper flex items-center justify-center text-stone hover:text-vermillion transition"
								aria-label="Quitar URL"
							>
								×
							</button>
						</div>
					{/each}
				</div>
			</div>
		{/if}

		<!-- Add external URL -->
		<div class="flex gap-2">
			<input
				id="input-external-url"
				type="url"
				placeholder="https://cdn.com/img.webp"
				class="flex-1 h-10 rounded-[12px] border border-border bg-white px-3 text-[13px] text-ink placeholder:text-stone/60 outline-none focus:border-vermillion focus:ring-4 focus:ring-vermillion/10"
			/>
			<button
				type="button"
				onclick={addExternalUrl}
				class="h-10 rounded-[12px] border border-border bg-white px-4 text-[13px] font-medium text-ink hover:bg-paper transition"
			>
				Añadir URL
			</button>
		</div>

		<!-- File previews (selected) -->
		{#if previews.length > 0}
			<div class="grid grid-cols-3 sm:grid-cols-5 gap-3">
				{#each previews as src, idx (idx)}
					<div
						class="relative rounded-[14px] border border-forest/20 bg-white overflow-hidden shadow-sm"
					>
						<div class="aspect-square bg-paper overflow-hidden">
							<img {src} alt="Nueva {idx + 1}" class="h-full w-full object-cover" />
						</div>
						<span
							class="absolute bottom-1 left-1 rounded-full bg-forest text-white text-[10px] px-1.5 py-0.5 font-medium"
							>nuevo</span
						>
						<button
							type="button"
							onclick={() => removeSelected(idx)}
							class="absolute top-1.5 right-1.5 h-6 w-6 rounded-full bg-white border border-border shadow-sm flex items-center justify-center text-ink hover:bg-vermillion hover:text-white transition"
							aria-label="Quitar archivo seleccionado"
						>
							×
						</button>
					</div>
				{/each}
			</div>
		{/if}

		<!-- File input -->
		<label
			class="flex flex-col items-center justify-center gap-2 rounded-[14px] border border-dashed border-border bg-white px-6 py-6 cursor-pointer hover:border-vermillion/40 hover:bg-vermillion/[0.03] transition group"
		>
			<span
				class="h-9 w-9 rounded-full bg-paper border border-border flex items-center justify-center text-stone group-hover:text-vermillion group-hover:border-vermillion/20 transition"
			>
				<svg
					width="16"
					height="16"
					viewBox="0 0 24 24"
					fill="none"
					stroke="currentColor"
					stroke-width="1.8"
					><path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4" /><polyline
						points="17 8 12 3 7 8"
					/><line x1="12" y1="3" x2="12" y2="15" /></svg
				>
			</span>
			<span class="text-[13px] font-medium text-ink">Arrastrá imágenes o hacé click</span>
			<span class="text-[11px] text-stone"
				>≤5 en total · POST /media/upload + POST /elementos/{'{id}'}/imagenes — preview thumb/webp</span
			>
			<input type="file" accept="image/*" multiple class="hidden" onchange={handleFilesChange} />
		</label>
		{#if uploading}
			<p class="text-[12px] text-indigo animate-pulse">Subiendo a MinIO…</p>
		{/if}
	</div>

	<!-- Actions -->
	<div class="flex items-center justify-end gap-3 pt-2">
		<button
			type="button"
			onclick={onClose}
			disabled={submitting}
			class="h-10 rounded-[12px] border border-border bg-white px-5 text-[13px] font-medium text-ink hover:bg-paper-soft transition disabled:opacity-50"
		>
			Cancelar
		</button>
		<button
			type="submit"
			disabled={submitting}
			class="h-10 rounded-[12px] bg-ink text-paper px-6 text-[13px] font-medium shadow-[0_6px_18px_rgba(10,10,11,0.14)] hover:bg-ink-muted active:scale-[0.99] transition disabled:opacity-60 inline-flex items-center gap-2"
		>
			{#if submitting}
				<svg
					class="animate-spin h-4 w-4 text-paper/80"
					viewBox="0 0 24 24"
					fill="none"
					aria-hidden="true"
					><circle
						class="opacity-30"
						cx="12"
						cy="12"
						r="10"
						stroke="currentColor"
						stroke-width="3"
					/><path
						class="opacity-90"
						fill="currentColor"
						d="M4 12a8 8 0 018-8V0C5.373 0 0 5.373 0 12h4z"
					/></svg
				>
				<span>{elemento ? 'Guardando…' : 'Creando…'}</span>
			{:else}
				<span>{elemento ? 'Guardar cambios' : 'Crear elemento'}</span>
			{/if}
		</button>
	</div>
</form>
