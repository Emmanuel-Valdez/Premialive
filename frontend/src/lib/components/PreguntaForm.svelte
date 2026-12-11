<script lang="ts">
	import { apiFetch, ApiError } from '../api';
	import { toast } from '../stores/toast.svelte';

	type Pregunta = {
		id: number;
		organizadorId: number;
		enunciado: string;
		opciones: string[];
		correctaIdx: number;
		correcta_idx?: number;
		categoria?: string | null;
		dificultad?: string | null;
		estado?: string | null;
		explicacion?: string | null;
		imagenUrl?: string | null;
		imagen_url?: string | null;
	};

	type Props = {
		pregunta?: Pregunta | null;
		onSaved: () => void;
		onCancel: () => void;
	};

	let { pregunta = null, onSaved, onCancel }: Props = $props();

	const isEditing = $derived(!!pregunta);

	let enunciado = $state(pregunta?.enunciado ?? '');
	let opciones = $state<string[]>(pregunta?.opciones?.length ? [...pregunta.opciones] : ['', '']);
	// normalize correcta idx from different naming
	let correctaIdx = $state<number>(
		(pregunta?.correctaIdx as number) ?? (pregunta?.correcta_idx as number) ?? 0
	);
	let categoria = $state(pregunta?.categoria ?? '');
	let dificultad = $state((pregunta?.dificultad as string) ?? 'medio');
	let estado = $state((pregunta?.estado as string) ?? 'borrador');
	let explicacion = $state(pregunta?.explicacion ?? '');
	let imagenUrl = $state(pregunta?.imagenUrl ?? pregunta?.imagen_url ?? null);

	let file = $state<File | null>(null);
	let previewUrl = $state<string | null>(null);
	let fieldErrors = $state<Record<string, string>>({});
	let saving = $state(false);
	let fileInputRef: HTMLInputElement | null = $state(null);

	$effect(() => {
		if (pregunta) {
			enunciado = pregunta.enunciado ?? '';
			opciones = pregunta.opciones?.length ? [...pregunta.opciones] : ['', ''];
			correctaIdx = (pregunta.correctaIdx as number) ?? (pregunta.correcta_idx as number) ?? 0;
			categoria = pregunta.categoria ?? '';
			dificultad = (pregunta.dificultad as string) ?? 'medio';
			estado = (pregunta.estado as string) ?? 'borrador';
			explicacion = pregunta.explicacion ?? '';
			imagenUrl = pregunta.imagenUrl ?? pregunta.imagen_url ?? null;
		}
	});

	function addOpcion() {
		if (opciones.length >= 5) return;
		opciones = [...opciones, ''];
	}

	function removeOpcion(idx: number) {
		if (opciones.length <= 2) return;
		const next = opciones.filter((_, i) => i !== idx);
		opciones = next;
		if (correctaIdx >= next.length) correctaIdx = next.length - 1;
		if (correctaIdx < 0) correctaIdx = 0;
	}

	function handleFileChange(e: Event) {
		const input = e.target as HTMLInputElement;
		const f = input.files?.[0] ?? null;
		if (f) {
			if (f.size > 10 * 1024 * 1024) {
				fieldErrors = { ...fieldErrors, imagen: 'Máximo 10 MB' };
				return;
			}
			if (
				!['image/jpeg', 'image/png', 'image/webp'].includes(f.type) &&
				!f.type.startsWith('image/')
			) {
				fieldErrors = { ...fieldErrors, imagen: 'Formato no soportado (jpg/png/webp)' };
				return;
			}
			file = f;
			previewUrl = URL.createObjectURL(f);
			fieldErrors = { ...fieldErrors, imagen: '' };
			if (fieldErrors.imagen === '') {
				const { imagen: _, ...rest } = fieldErrors;
				fieldErrors = rest;
			}
		} else {
			file = null;
			if (previewUrl) {
				URL.revokeObjectURL(previewUrl);
				previewUrl = null;
			}
		}
	}

	function clearFile() {
		file = null;
		if (previewUrl) {
			URL.revokeObjectURL(previewUrl);
			previewUrl = null;
		}
		if (fileInputRef) fileInputRef.value = '';
	}

	function validateClient(): boolean {
		const errs: Record<string, string> = {};
		if (!enunciado.trim() || enunciado.trim().length > 2000)
			errs.enunciado = 'Enunciado 1-2000 caracteres requerido';
		if (opciones.length < 2 || opciones.length > 5)
			errs.opciones = 'Debe haber entre 2 y 5 opciones';
		opciones.forEach((o, i) => {
			if (!o.trim() || o.trim().length > 500)
				errs[`opcion_${i}`] = `Opción ${i + 1} 1-500 caracteres`;
		});
		if (correctaIdx < 0 || correctaIdx >= opciones.length)
			errs.correcta_idx = 'Índice fuera de rango';
		if (categoria && categoria.trim().length > 100) errs.categoria = 'Máx 100 caracteres';
		if (dificultad && !['facil', 'medio', 'dificil'].includes(dificultad.trim().toLowerCase()))
			errs.dificultad = 'facil/medio/dificil';
		if (estado && !['borrador', 'publicada', 'archivada'].includes(estado.trim().toLowerCase()))
			errs.estado = 'borrador/publicada/archivada';
		if (explicacion && explicacion.length > 2000) errs.explicacion = 'Máx 2000 caracteres';
		fieldErrors = errs;
		return Object.keys(errs).length === 0;
	}

	async function handleSubmit(e: SubmitEvent) {
		e.preventDefault();
		if (!validateClient()) {
			const first = Object.keys(fieldErrors)[0];
			if (first) toast.error(fieldErrors[first]);
			return;
		}
		saving = true;
		fieldErrors = {};
		try {
			const payload: Record<string, unknown> = {
				enunciado: enunciado.trim(),
				opciones: opciones.map((o) => o.trim()),
				correcta_idx: correctaIdx,
				correctaIdx: correctaIdx,
				categoria: categoria.trim() || null,
				dificultad: dificultad.trim().toLowerCase() || 'medio',
				estado: estado.trim().toLowerCase() || 'borrador',
				explicacion: explicacion.trim() || null
			};
			// Remove duplicate keys for compatibility: backend accepts both snake and camel but we send snake
			const body = {
				enunciado: payload.enunciado,
				opciones: payload.opciones,
				correcta_idx: payload.correcta_idx,
				categoria: payload.categoria,
				dificultad: payload.dificultad,
				estado: payload.estado,
				explicacion: payload.explicacion
			};

			let id = pregunta?.id;
			let result: Pregunta | null = null;

			if (isEditing && id) {
				result = await apiFetch<Pregunta>(`/api/preguntas/${id}`, {
					method: 'PUT',
					body: JSON.stringify(body)
				});
				// result may contain updated pregunta; ensure id stays
				id = result?.id ?? id;
			} else {
				result = await apiFetch<Pregunta>(`/api/preguntas`, {
					method: 'POST',
					body: JSON.stringify(body)
				});
				id = result?.id;
			}

			if (file && id) {
				try {
					const fd = new FormData();
					fd.append('file', file);
					// Try dedicated endpoint first
					await apiFetch(`/api/preguntas/${id}/imagen`, {
						method: 'POST',
						body: fd
					});
				} catch (err) {
					// fallback to generic media upload with tipo pregunta
					if (err instanceof ApiError && err.status === 404) {
						try {
							const fd2 = new FormData();
							fd2.append('file', file);
							fd2.append('tipo', 'pregunta');
							fd2.append('entidad_id', String(id));
							await apiFetch('/api/media/upload', {
								method: 'POST',
								body: fd2
							});
						} catch (e2) {
							if (e2 instanceof ApiError) toast.error(`Imagen: ${e2.message}`);
							else toast.error('Error al subir imagen (fallback)');
						}
					} else if (err instanceof ApiError) {
						toast.error(`Imagen: ${err.message}`);
					}
				}
			}

			toast.success(isEditing ? 'Pregunta actualizada' : 'Pregunta creada');
			onSaved();
		} catch (err) {
			if (err instanceof ApiError) {
				if (err.status === 400) {
					// map details
					if (err.details && typeof err.details === 'object') {
						const d = err.details as Record<string, unknown>;
						const mapped: Record<string, string> = {};
						for (const [k, v] of Object.entries(d)) {
							const key = k.toLowerCase();
							const msg = Array.isArray(v) ? String(v[0]) : String(v);
							if (key.includes('enunciado')) mapped.enunciado = msg;
							else if (key.includes('opcion')) mapped.opciones = msg;
							else if (key.includes('correcta')) mapped.correcta_idx = msg;
							else if (key.includes('categoria')) mapped.categoria = msg;
							else if (key.includes('dificultad')) mapped.dificultad = msg;
							else if (key.includes('estado')) mapped.estado = msg;
							else if (key.includes('explicacion')) mapped.explicacion = msg;
							else mapped[key] = msg;
						}
						if (Object.keys(mapped).length) {
							fieldErrors = mapped;
							toast.error(err.message || 'Error de validación');
						} else {
							fieldErrors = { _global: err.message };
							toast.error(err.message);
						}
					} else {
						// try to infer field from message
						const msg = err.message.toLowerCase();
						if (msg.includes('correcta_idx') || msg.includes('fuera de rango')) {
							fieldErrors = { correcta_idx: err.message };
						} else if (msg.includes('opcion')) {
							fieldErrors = { opciones: err.message };
						} else {
							fieldErrors = { _global: err.message };
						}
						toast.error(err.message);
					}
				} else {
					toast.error(err.message || 'Error al guardar');
					fieldErrors = { _global: err.message };
				}
			} else {
				toast.error('Error inesperado al guardar');
			}
		} finally {
			saving = false;
		}
	}

	function thumbSrc(): string | null {
		if (previewUrl) return previewUrl;
		if (imagenUrl) return imagenUrl;
		return null;
	}
</script>

<form class="space-y-5" onsubmit={handleSubmit} novalidate>
	{#if fieldErrors._global}
		<div
			class="rounded-[12px] border border-vermillion/20 bg-vermillion/[0.06] px-4 py-3 text-[13px] text-ink"
		>
			{fieldErrors._global}
		</div>
	{/if}

	<!-- Enunciado -->
	<div class="space-y-2">
		<label
			for="enunciado"
			class="text-[11px] font-medium tracking-[0.08em] uppercase text-ink-muted">Enunciado *</label
		>
		<!-- svelte-ignore a11y_autofocus -->
		<textarea
			id="enunciado"
			bind:value={enunciado}
			rows="3"
			placeholder="¿Cuál es la capital de...?"
			class="w-full rounded-[12px] border bg-paper-soft px-4 py-3 text-[14px] leading-6 text-ink placeholder:text-stone/60 outline-none transition focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 {fieldErrors.enunciado
				? 'border-vermillion bg-vermillion/[0.03]'
				: 'border-border'}"
			aria-invalid={!!fieldErrors.enunciado}></textarea>
		{#if fieldErrors.enunciado}
			<p class="text-[12px] text-vermillion">{fieldErrors.enunciado}</p>
		{/if}
	</div>

	<!-- Opciones dinámicas -->
	<div class="space-y-3">
		<div class="flex items-center justify-between">
			<span class="text-[11px] font-medium tracking-[0.08em] uppercase text-ink-muted"
				>Opciones (2-5) *</span
			>
			<button
				type="button"
				onclick={addOpcion}
				disabled={opciones.length >= 5}
				class="h-7 rounded-full border border-border bg-white px-3 text-[12px] font-medium text-ink hover:bg-paper-soft transition disabled:opacity-40"
			>
				+ Agregar
			</button>
		</div>
		{#each opciones as opt, idx (idx)}
			<div class="flex items-center gap-2">
				<span
					class="h-8 w-8 flex-shrink-0 inline-flex items-center justify-center rounded-[10px] bg-ink text-paper text-[12px] font-semibold"
					>{idx}</span
				>
				<input
					type="text"
					bind:value={opciones[idx]}
					placeholder={`Opción ${idx + 1}`}
					class="flex-1 h-10 rounded-[12px] border bg-paper-soft px-3 text-[14px] text-ink placeholder:text-stone/60 outline-none focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 {fieldErrors[
						`opcion_${idx}`
					] || fieldErrors.opciones
						? 'border-vermillion'
						: 'border-border'}"
				/>
				<button
					type="button"
					onclick={() => removeOpcion(idx)}
					disabled={opciones.length <= 2}
					class="h-8 w-8 inline-flex items-center justify-center rounded-[10px] border border-border bg-white text-stone hover:text-vermillion hover:border-vermillion/30 transition disabled:opacity-30"
					aria-label="Eliminar opción"
				>
					<svg
						width="14"
						height="14"
						viewBox="0 0 24 24"
						fill="none"
						stroke="currentColor"
						stroke-width="1.8"><path d="M6 6l12 12M18 6L6 18" /></svg
					>
				</button>
			</div>
		{/each}
		{#if fieldErrors.opciones}
			<p class="text-[12px] text-vermillion">{fieldErrors.opciones}</p>
		{/if}
	</div>

	<!-- Correcta idx select -->
	<div class="grid grid-cols-1 sm:grid-cols-2 gap-4">
		<div class="space-y-2">
			<label
				for="correcta"
				class="text-[11px] font-medium tracking-[0.08em] uppercase text-ink-muted">Correcta *</label
			>
			<select
				id="correcta"
				bind:value={correctaIdx}
				class="w-full h-10 rounded-[12px] border bg-paper-soft px-3 text-[14px] text-ink outline-none focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 {fieldErrors.correcta_idx
					? 'border-vermillion'
					: 'border-border'}"
			>
				{#each opciones as o, i (i)}
					<option value={i}
						>{i} — {o ? o.slice(0, 32) : `Opción ${i + 1}`}{o.length > 32 ? '…' : ''}</option
					>
				{/each}
			</select>
			{#if fieldErrors.correcta_idx}
				<p class="text-[12px] text-vermillion">{fieldErrors.correcta_idx}</p>
			{/if}
		</div>

		<div class="space-y-2">
			<label
				for="categoria"
				class="text-[11px] font-medium tracking-[0.08em] uppercase text-ink-muted">Categoría</label
			>
			<input
				id="categoria"
				type="text"
				bind:value={categoria}
				placeholder="general, historia, ciencia…"
				maxlength="100"
				class="w-full h-10 rounded-[12px] border bg-paper-soft px-3 text-[14px] text-ink placeholder:text-stone/60 outline-none focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 {fieldErrors.categoria
					? 'border-vermillion'
					: 'border-border'}"
			/>
			{#if fieldErrors.categoria}
				<p class="text-[12px] text-vermillion">{fieldErrors.categoria}</p>
			{/if}
		</div>
	</div>

	<div class="grid grid-cols-1 sm:grid-cols-2 gap-4">
		<div class="space-y-2">
			<label
				for="dificultad"
				class="text-[11px] font-medium tracking-[0.08em] uppercase text-ink-muted">Dificultad</label
			>
			<select
				id="dificultad"
				bind:value={dificultad}
				class="w-full h-10 rounded-[12px] border bg-paper-soft px-3 text-[14px] text-ink outline-none focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 {fieldErrors.dificultad
					? 'border-vermillion'
					: 'border-border'}"
			>
				<option value="facil">Fácil</option>
				<option value="medio">Medio</option>
				<option value="dificil">Difícil</option>
			</select>
			{#if fieldErrors.dificultad}
				<p class="text-[12px] text-vermillion">{fieldErrors.dificultad}</p>
			{/if}
		</div>

		<div class="space-y-2">
			<label for="estado" class="text-[11px] font-medium tracking-[0.08em] uppercase text-ink-muted"
				>Estado</label
			>
			<select
				id="estado"
				bind:value={estado}
				class="w-full h-10 rounded-[12px] border bg-paper-soft px-3 text-[14px] text-ink outline-none focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 {fieldErrors.estado
					? 'border-vermillion'
					: 'border-border'}"
			>
				<option value="borrador">Borrador</option>
				<option value="publicada">Publicada</option>
				<option value="archivada">Archivada</option>
			</select>
			{#if fieldErrors.estado}
				<p class="text-[12px] text-vermillion">{fieldErrors.estado}</p>
			{/if}
		</div>
	</div>

	<!-- Explicación -->
	<div class="space-y-2">
		<label
			for="explicacion"
			class="text-[11px] font-medium tracking-[0.08em] uppercase text-ink-muted"
			>Explicación (opcional)</label
		>
		<textarea
			id="explicacion"
			bind:value={explicacion}
			rows="2"
			placeholder="¿Por qué esta respuesta es correcta?"
			maxlength="2000"
			class="w-full rounded-[12px] border bg-paper-soft px-4 py-3 text-[14px] leading-6 text-ink placeholder:text-stone/60 outline-none focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 {fieldErrors.explicacion
				? 'border-vermillion'
				: 'border-border'}"></textarea>
		{#if fieldErrors.explicacion}
			<p class="text-[12px] text-vermillion">{fieldErrors.explicacion}</p>
		{/if}
	</div>

	<!-- Imagen -->
	<div class="space-y-3">
		<span class="text-[11px] font-medium tracking-[0.08em] uppercase text-ink-muted"
			>Imagen (opcional, ≤10 MB)</span
		>
		<div class="flex items-start gap-4">
			<div
				class="h-20 w-20 rounded-[12px] border border-border bg-paper-soft overflow-hidden flex items-center justify-center flex-shrink-0"
			>
				{#if thumbSrc()}
					<img src={thumbSrc()} alt="Preview" class="h-full w-full object-cover" />
				{:else}
					<span class="text-stone text-[10px] tracking-[0.06em] uppercase">Sin imagen</span>
				{/if}
			</div>
			<div class="flex-1 space-y-2">
				<input
					bind:this={fileInputRef}
					type="file"
					accept="image/jpeg,image/png,image/webp,image/*"
					onchange={handleFileChange}
					class="block w-full text-[13px] text-stone file:mr-3 file:rounded-full file:border-0 file:bg-ink file:px-4 file:py-2 file:text-[12px] file:font-medium file:text-paper hover:file:bg-ink-muted file:transition"
				/>
				{#if file}
					<div class="flex items-center gap-2 text-[12px] text-stone">
						<span class="truncate">{file.name} · {(file.size / 1024).toFixed(0)} KB</span>
						<button type="button" onclick={clearFile} class="text-vermillion hover:underline"
							>Quitar</button
						>
					</div>
				{:else if imagenUrl}
					<p class="text-[12px] text-stone">
						Imagen actual guardada. Seleccioná un archivo para reemplazar.
					</p>
				{/if}
				{#if fieldErrors.imagen}
					<p class="text-[12px] text-vermillion">{fieldErrors.imagen}</p>
				{/if}
			</div>
		</div>
	</div>

	<div class="flex items-center justify-end gap-3 pt-2">
		<button
			type="button"
			onclick={onCancel}
			disabled={saving}
			class="h-10 rounded-[12px] border border-border bg-white px-5 text-[13px] font-medium text-ink hover:bg-paper-soft transition disabled:opacity-50"
		>
			Cancelar
		</button>
		<button
			type="submit"
			disabled={saving}
			class="h-10 rounded-[12px] bg-ink px-6 text-[13px] font-medium text-paper hover:bg-ink-muted shadow-[0_4px_14px_rgba(0,0,0,0.12)] transition disabled:opacity-60 inline-flex items-center gap-2"
		>
			{#if saving}
				<span class="h-4 w-4 animate-spin rounded-full border-2 border-paper/30 border-t-paper"
				></span>
				<span>Guardando…</span>
			{:else}
				<span>{isEditing ? 'Guardar cambios' : 'Crear pregunta'}</span>
			{/if}
		</button>
	</div>
</form>
