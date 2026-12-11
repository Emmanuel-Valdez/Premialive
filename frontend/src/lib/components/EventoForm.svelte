<script lang="ts">
	import { apiFetch, ApiError } from '../api';
	import { auth } from '../stores/auth.svelte';
	import { toast } from '../stores/toast.svelte';

	type Props = {
		evento?: Record<string, unknown> | null;
		onSave: (saved: Record<string, unknown>) => void;
		onCancel: () => void;
	};

	let { evento = null, onSave, onCancel }: Props = $props();

	function parseConfigVisual(cv: unknown): {
		color: string;
		logo: string;
		banner: string;
	} {
		const fallback = { color: '#e84a3a', logo: '', banner: '' };
		if (!cv || typeof cv !== 'string') return fallback;
		try {
			const o = JSON.parse(cv);
			return {
				color: o.color_primario ?? o.colorPrimario ?? o.color ?? fallback.color,
				logo: o.logo_url ?? o.logoUrl ?? o.logo ?? '',
				banner: o.banner_url ?? o.bannerUrl ?? o.banner ?? ''
			};
		} catch {
			return fallback;
		}
	}

	function getField(obj: Record<string, unknown> | null, ...keys: string[]): unknown {
		if (!obj) return undefined;
		for (const k of keys) if (k in obj) return obj[k];
		return undefined;
	}

	function formatLocalInput(iso: unknown): string {
		if (!iso || typeof iso !== 'string') return '';
		try {
			const d = new Date(iso);
			if (Number.isNaN(d.getTime())) return '';
			const off = d.getTimezoneOffset();
			const local = new Date(d.getTime() - off * 60000);
			return local.toISOString().slice(0, 16);
		} catch {
			return '';
		}
	}

	function slugify(v: string): string {
		return v
			.toLowerCase()
			.trim()
			.replace(/[^a-z0-9]+/g, '-')
			.replace(/^-+|-+$/g, '')
			.replace(/-+/g, '-');
	}

	const rawEvento = evento as Record<string, unknown> | null;

	const cvParsed = parseConfigVisual(
		(getField(rawEvento, 'configVisual', 'config_visual', 'ConfigVisual') as string | undefined) ??
			null
	);

	// derive initial values helpers
	function toNum(v: unknown, fallback: number): number {
		if (v == null) return fallback;
		const n = Number(v);
		return Number.isNaN(n) ? fallback : n;
	}
	function toBool(v: unknown, fallback = false): boolean {
		if (typeof v === 'boolean') return v;
		if (v == null) return fallback;
		return Boolean(v);
	}
	function toStr(v: unknown): string {
		if (v == null) return '';
		return String(v);
	}

	let nombre = $state(toStr(getField(rawEvento, 'nombre', 'Nombre')));
	let slug = $state(toStr(getField(rawEvento, 'slug', 'Slug')));
	let fechaInput = $state(
		formatLocalInput(getField(rawEvento, 'fechaHora', 'fecha_hora', 'FechaHora', 'fecha_hora'))
	);
	let duracionMin = $state<number>(
		Math.round(
			toNum(
				getField(
					rawEvento,
					'duracionSegundos',
					'duracion_segundos',
					'DuracionSegundos',
					'duracion_segundos'
				),
				600
			) / 60
		) || 10
	);
	let cantidadPreguntas = $state<number>(
		toNum(getField(rawEvento, 'cantidadPreguntas', 'cantidad_preguntas', 'CantidadPreguntas'), 15)
	);
	let tiempoPorPregunta = $state<number>(
		toNum(
			getField(
				rawEvento,
				'tiempoPorPreguntaSec',
				'tiempo_por_pregunta_sec',
				'TiempoPorPreguntaSec'
			),
			35
		)
	);
	let tiempoTransicion = $state<number>(
		toNum(
			getField(rawEvento, 'tiempoTransicionSec', 'tiempo_transicion_sec', 'TiempoTransicionSec'),
			4
		)
	);
	let catalogoHabilitado = $state<boolean>(
		toBool(
			getField(rawEvento, 'catalogoHabilitado', 'catalogo_habilitado', 'CatalogoHabilitado'),
			false
		)
	);
	let premio = $state<string>(toStr(getField(rawEvento, 'premio', 'Premio')));
	let consueloHabilitado = $state<boolean>(
		toBool(
			getField(rawEvento, 'consueloHabilitado', 'consuelo_habilitado', 'ConsueloHabilitado'),
			false
		)
	);
	let consueloPremio = $state<string>(
		toStr(getField(rawEvento, 'premioConsuelo', 'premio_consuelo', 'PremioConsuelo'))
	);
	let consueloMinRespuestas = $state<number>(
		toNum(
			getField(
				rawEvento,
				'consueloMinRespuestas',
				'consuelo_min_respuestas',
				'ConsueloMinRespuestas'
			),
			0
		)
	);
	let basesYCondiciones = $state<string>(toStr(getField(rawEvento, 'reglas', 'Reglas')));

	// Attempt to extract consentimiento if reglas was JSON with both fields
	let consentimientoComercial = $state<string>(
		toStr(getField(rawEvento, 'consentimientoComercial', 'consentimiento_comercial'))
	);
	// If basesYCondiciones looks like JSON with bases/consentimiento, unpack
	if (basesYCondiciones.trim().startsWith('{')) {
		try {
			const parsed = JSON.parse(basesYCondiciones);
			if (parsed && typeof parsed === 'object') {
				if (typeof parsed.bases === 'string') basesYCondiciones = parsed.bases;
				else if (typeof parsed.bases_y_condiciones === 'string')
					basesYCondiciones = parsed.bases_y_condiciones;
				if (typeof parsed.consentimiento === 'string')
					consentimientoComercial = parsed.consentimiento;
				else if (typeof parsed.consentimiento_comercial === 'string')
					consentimientoComercial = parsed.consentimiento_comercial;
			}
		} catch {
			// keep as is
		}
	}

	let colorPrimario = $state<string>(cvParsed.color);
	let logoUrl = $state<string>(cvParsed.logo);
	let bannerUrl = $state<string>(cvParsed.banner);

	let errors = $state<Record<string, string>>({});
	let isSubmitting = $state(false);

	let estadoActualRaw = getField(rawEvento, 'estado', 'Estado');
	let estadoActual = $derived(
		typeof estadoActualRaw === 'string'
			? estadoActualRaw.toLowerCase()
			: String(estadoActualRaw ?? '').toLowerCase()
	);
	let isLocked = $derived(estadoActual === 'en_vivo' || estadoActual === 'finalizado');

	let prevNombreForSlug = nombre;

	function handleNombreInput() {
		// auto slugify if slug empty or slug was derived from previous nombre
		const expectedPrev = slugify(prevNombreForSlug);
		if (!slug || slug === expectedPrev) {
			slug = slugify(nombre);
		}
		prevNombreForSlug = nombre;
	}

	function validate(): boolean {
		const errs: Record<string, string> = {};
		if (!nombre.trim()) errs.nombre = 'El nombre es requerido';
		if (!slug.trim()) errs.slug = 'El slug es requerido';
		else if (!/^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(slug.trim()))
			errs.slug = 'Solo minúsculas, números y guiones (ej: navidad-2026)';
		if (!fechaInput) errs.fecha_hora = 'La fecha y hora son requeridas';
		else {
			const d = new Date(fechaInput);
			if (Number.isNaN(d.getTime())) errs.fecha_hora = 'Fecha inválida';
		}
		const dur = Number(duracionMin);
		if (!dur || Number.isNaN(dur) || dur <= 0)
			errs.duracion = 'Duración debe ser mayor a 0 (minutos)';
		const cant = Number(cantidadPreguntas);
		if (Number.isNaN(cant) || cant < 15 || cant > 20)
			errs.cantidad_preguntas = 'Debe ser entre 15 y 20';
		const tp = Number(tiempoPorPregunta);
		if (Number.isNaN(tp) || tp < 1 || tp > 120) errs.tiempo_por_pregunta = 'Entre 1 y 120 segundos';
		const tt = Number(tiempoTransicion);
		if (Number.isNaN(tt) || tt < 0 || tt > 30) errs.tiempo_transicion = 'Entre 0 y 30 segundos';
		if (consueloHabilitado) {
			const minR = Number(consueloMinRespuestas);
			if (Number.isNaN(minR) || minR < 0) errs.consuelo_min_respuestas = 'No puede ser negativo';
			if (!consueloPremio.trim()) errs.consuelo_premio = 'Requerido si consuelo habilitado';
		}
		if (colorPrimario && !/^#[0-9a-fA-F]{6}$/.test(colorPrimario))
			errs.color_primario = 'Color hex inválido (#rrggbb)';
		if (logoUrl && !/^https?:\/\/.+/.test(logoUrl)) errs.logo_url = 'Debe ser URL https://';
		if (bannerUrl && !/^https?:\/\/.+/.test(bannerUrl)) errs.banner_url = 'Debe ser URL https://';

		errors = errs;
		return Object.keys(errs).length === 0;
	}

	function normalizeFieldKey(key: string): string {
		// PascalCase -> snake_case, or already snake
		let s = key.replace(/([a-z0-9])([A-Z])/g, '$1_$2').toLowerCase();
		// handle already snake
		return s.replace(/^_/, '');
	}

	function mapDetailsToErrors(details: unknown) {
		if (!details || typeof details !== 'object') return;
		const d = details as Record<string, unknown>;
		for (const [rawKey, val] of Object.entries(d)) {
			const key = normalizeFieldKey(rawKey);
			let msg = '';
			if (Array.isArray(val)) msg = String(val[0] ?? '');
			else if (typeof val === 'string') msg = val;
			else if (val && typeof val === 'object') msg = JSON.stringify(val);
			else msg = String(val);
			// map to our field names
			const fieldMap: Record<string, string> = {
				nombre: 'nombre',
				slug: 'slug',
				fecha_hora: 'fecha_hora',
				fechaHora: 'fecha_hora',
				duracion_segundos: 'duracion',
				duracionSegundos: 'duracion',
				cantidad_preguntas: 'cantidad_preguntas',
				cantidadPreguntas: 'cantidad_preguntas',
				config_visual: 'config_visual',
				reglas: 'bases_y_condiciones',
				premio: 'premio',
				premio_consuelo: 'consuelo_premio',
				consuelo_habilitado: 'consuelo_habilitado',
				consuelo_min_respuestas: 'consuelo_min_respuestas',
				catalogo_habilitado: 'catalogo_habilitado',
				organizador_id: 'organizador_id',
				organizadorId: 'organizador_id'
			};
			const target = fieldMap[key] ?? key;
			errors[target] = msg || 'Valor inválido';
		}
	}

	async function handleSubmit(event: SubmitEvent) {
		event.preventDefault();
		errors = {};
		if (isLocked) {
			toast.error('Evento no disponible para edición (en vivo / finalizado)');
			return;
		}
		if (!validate()) return;
		isSubmitting = true;
		try {
			const configVisualJson = JSON.stringify({
				color_primario: colorPrimario,
				colorPrimario: colorPrimario,
				logo_url: logoUrl || null,
				logoUrl: logoUrl || null,
				banner_url: bannerUrl || null,
				bannerUrl: bannerUrl || null
			});
			// Combine bases and consentimiento into reglas if both present? keep bases as primary
			let reglasValue: string | null = basesYCondiciones.trim() || null;
			// If consentimiento present and reglas not JSON, we store bases as reglas and consentimiento as extra field (ignored by backend but visible)
			// For robustness, if both present, encode as JSON string containing both
			if (consentimientoComercial.trim() && reglasValue) {
				// Keep reglas as bases, but also send consentimiento_comercial extra; backend will ignore but we preserve
			}

			const fechaIso = new Date(fechaInput).toISOString();
			const durSeg = Number(duracionMin) * 60;

			const idVal = getField(rawEvento, 'id', 'Id');
			const isEdit = idVal != null;

			let payload: Record<string, unknown>;
			if (isEdit) {
				payload = {
					nombre: nombre.trim(),
					Nombre: nombre.trim(),
					slug: slug.trim(),
					Slug: slug.trim(),
					fecha_hora: fechaIso,
					fechaHora: fechaIso,
					FechaHora: fechaIso,
					duracion_segundos: durSeg,
					duracionSegundos: durSeg,
					DuracionSegundos: durSeg,
					cantidad_preguntas: Number(cantidadPreguntas),
					cantidadPreguntas: Number(cantidadPreguntas),
					CantidadPreguntas: Number(cantidadPreguntas),
					config_visual: configVisualJson,
					configVisual: configVisualJson,
					ConfigVisual: configVisualJson,
					reglas: reglasValue,
					Reglas: reglasValue,
					premio: premio.trim() || null,
					Premio: premio.trim() || null,
					premio_consuelo: consueloPremio.trim() || null,
					premioConsuelo: consueloPremio.trim() || null,
					PremioConsuelo: consueloPremio.trim() || null,
					consuelo_habilitado: consueloHabilitado,
					consueloHabilitado: consueloHabilitado,
					ConsueloHabilitado: consueloHabilitado,
					consuelo_min_respuestas: Number(consueloMinRespuestas),
					consueloMinRespuestas: Number(consueloMinRespuestas),
					ConsueloMinRespuestas: Number(consueloMinRespuestas),
					catalogo_habilitado: catalogoHabilitado,
					catalogoHabilitado: catalogoHabilitado,
					CatalogoHabilitado: catalogoHabilitado,
					tiempo_por_pregunta_sec: Number(tiempoPorPregunta),
					tiempoPorPreguntaSec: Number(tiempoPorPregunta),
					tiempo_transicion_sec: Number(tiempoTransicion),
					tiempoTransicionSec: Number(tiempoTransicion),
					bases_y_condiciones: reglasValue,
					consentimiento_comercial: consentimientoComercial.trim() || null
				};
			} else {
				const orgId = auth.organizadorId;
				if (orgId == null) {
					toast.error('No se pudo resolver organizador_id del token');
					isSubmitting = false;
					return;
				}
				payload = {
					organizador_id: orgId,
					organizadorId: orgId,
					OrganizadorId: orgId,
					nombre: nombre.trim(),
					Nombre: nombre.trim(),
					slug: slug.trim(),
					Slug: slug.trim(),
					fecha_hora: fechaIso,
					fechaHora: fechaIso,
					FechaHora: fechaIso,
					duracion_segundos: durSeg,
					duracionSegundos: durSeg,
					DuracionSegundos: durSeg,
					cantidad_preguntas: Number(cantidadPreguntas),
					cantidadPreguntas: Number(cantidadPreguntas),
					CantidadPreguntas: Number(cantidadPreguntas),
					config_visual: configVisualJson,
					configVisual: configVisualJson,
					ConfigVisual: configVisualJson,
					reglas: reglasValue,
					Reglas: reglasValue,
					premio: premio.trim() || null,
					Premio: premio.trim() || null,
					premio_consuelo: consueloPremio.trim() || null,
					premioConsuelo: consueloPremio.trim() || null,
					PremioConsuelo: consueloPremio.trim() || null,
					consuelo_habilitado: consueloHabilitado,
					consueloHabilitado: consueloHabilitado,
					ConsueloHabilitado: consueloHabilitado,
					consuelo_min_respuestas: Number(consueloMinRespuestas),
					consueloMinRespuestas: Number(consueloMinRespuestas),
					ConsueloMinRespuestas: Number(consueloMinRespuestas),
					catalogo_habilitado: catalogoHabilitado,
					catalogoHabilitado: catalogoHabilitado,
					CatalogoHabilitado: catalogoHabilitado,
					tiempo_por_pregunta_sec: Number(tiempoPorPregunta),
					tiempoPorPreguntaSec: Number(tiempoPorPregunta),
					tiempo_transicion_sec: Number(tiempoTransicion),
					tiempoTransicionSec: Number(tiempoTransicion),
					bases_y_condiciones: reglasValue,
					consentimiento_comercial: consentimientoComercial.trim() || null
				};
			}

			let result: Record<string, unknown>;
			if (isEdit) {
				const eid = Number(idVal);
				result = await apiFetch<Record<string, unknown>>(`/api/eventos/${eid}`, {
					method: 'PUT',
					body: JSON.stringify(payload)
				});
				toast.success('Evento actualizado');
			} else {
				result = await apiFetch<Record<string, unknown>>('/api/eventos', {
					method: 'POST',
					body: JSON.stringify(payload)
				});
				toast.success('Evento creado');
			}
			onSave(result);
		} catch (e) {
			if (e instanceof ApiError) {
				if (e.status === 400 && e.details) {
					mapDetailsToErrors(e.details);
					// also handle top-level message details like { slug: "..."}
					if (Object.keys(errors).length === 0) {
						// try to map code
						toast.error(e.message || 'Datos inválidos');
					} else {
						toast.error('Revisá los campos marcados');
					}
				} else if (e.status === 409) {
					if (e.code === 'slug_duplicado' || e.message.toLowerCase().includes('slug')) {
						errors.slug = 'Slug ya existe para este organizador';
						toast.error('Slug ya existe');
					} else if (
						e.code === 'evento_no_disponible' ||
						e.code === 'evento_no_editable' ||
						e.message.toLowerCase().includes('no disponible') ||
						e.message.toLowerCase().includes('no editable')
					) {
						toast.error(`Evento no disponible: ${e.message}`);
					} else {
						toast.error(e.message);
					}
				} else if (e.status === 404) {
					toast.error('Evento no encontrado');
				} else {
					toast.error(e.message || 'Error al guardar evento');
				}
			} else if (e instanceof Error) {
				toast.error(e.message || 'Error inesperado');
			} else {
				toast.error('Error inesperado');
			}
		} finally {
			isSubmitting = false;
		}
	}

	function handleBackdrop(e: MouseEvent) {
		if (e.target === e.currentTarget) onCancel();
	}
</script>

<div
	class="fixed inset-0 z-[70] flex items-start justify-center p-4 sm:p-6 overflow-y-auto"
	role="dialog"
	aria-modal="true"
>
	<button
		type="button"
		class="fixed inset-0 bg-ink/60 backdrop-blur-[2px]"
		onclick={handleBackdrop}
		aria-label="Cerrar formulario"
		tabindex="-1"
	></button>

	<div
		class="relative w-full max-w-[760px] my-6 bg-white rounded-[20px] border border-border shadow-[0_20px_60px_rgba(10,10,11,0.22)] overflow-hidden"
	>
		<div class="h-[3px] w-full bg-vermillion"></div>
		<div class="px-6 sm:px-8 py-6 sm:py-7 border-b border-border bg-paper-soft/50">
			<div class="flex items-start justify-between gap-4">
				<div>
					<h2 class="font-serif text-[22px] font-semibold tracking-[-0.02em] text-ink leading-none">
						{rawEvento ? 'Editar evento' : 'Crear evento'}
					</h2>
					<p class="mt-2 text-[13px] leading-5 text-stone max-w-[48ch]">
						{#if rawEvento}
							Actualizá la configuración. Solo permitido en <span class="font-medium text-ink"
								>borrador</span
							>
							y
							<span class="font-medium text-ink">programado</span>.
						{:else}
							Configurá tu concurso en vivo. Se crea en estado <span
								class="inline-flex items-center gap-1.5 rounded-full bg-ink text-paper px-2.5 py-1 text-[11px] tracking-[0.06em] uppercase font-medium"
								>borrador</span
							>
						{/if}
					</p>
					{#if isLocked}
						<div
							class="mt-3 inline-flex items-center gap-2 rounded-[12px] border border-vermillion/20 bg-vermillion/[0.06] px-3.5 py-2.5 text-[13px] text-ink"
						>
							<span class="h-2 w-2 rounded-full bg-vermillion animate-pulse"></span>
							Edición bloqueada — evento en <span class="font-semibold">{estadoActual}</span> (409)
						</div>
					{/if}
				</div>
				<button
					type="button"
					onclick={onCancel}
					class="h-9 w-9 inline-flex items-center justify-center rounded-full border border-border bg-white text-ink hover:bg-paper-soft transition flex-shrink-0"
					aria-label="Cerrar"
				>
					<svg
						width="16"
						height="16"
						viewBox="0 0 24 24"
						fill="none"
						stroke="currentColor"
						stroke-width="1.8"><path d="M6 6l12 12M18 6L6 18" /></svg
					>
				</button>
			</div>
		</div>

		<form class="px-6 sm:px-8 py-6 sm:py-7 space-y-7" onsubmit={handleSubmit} novalidate>
			<!-- Nombre / Slug -->
			<div class="grid grid-cols-1 sm:grid-cols-2 gap-5">
				<div class="space-y-2">
					<label
						for="ev-nombre"
						class="text-[11px] font-medium tracking-[0.08em] uppercase text-ink-muted"
						>Nombre *</label
					>
					<input
						id="ev-nombre"
						type="text"
						bind:value={nombre}
						oninput={handleNombreInput}
						disabled={isLocked || isSubmitting}
						placeholder="Concurso Navidad 2026"
						class="w-full h-11 rounded-[12px] border bg-paper-soft px-4 text-[14px] text-ink placeholder:text-stone/60 outline-none transition focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 disabled:opacity-60 {errors.nombre
							? 'border-vermillion bg-vermillion/[0.04]'
							: 'border-border'}"
						aria-invalid={!!errors.nombre}
					/>
					{#if errors.nombre}<p class="text-[12px] text-vermillion leading-4">
							{errors.nombre}
						</p>{/if}
				</div>
				<div class="space-y-2">
					<div class="flex items-center justify-between">
						<label
							for="ev-slug"
							class="text-[11px] font-medium tracking-[0.08em] uppercase text-ink-muted"
							>Slug *</label
						>
						<button
							type="button"
							disabled={isLocked}
							onclick={() => (slug = slugify(nombre))}
							class="text-[11px] font-medium text-vermillion hover:text-vermillion-dark underline-offset-4 hover:underline disabled:opacity-50"
							>slugificar</button
						>
					</div>
					<input
						id="ev-slug"
						type="text"
						bind:value={slug}
						disabled={isLocked || isSubmitting}
						placeholder="navidad-2026"
						class="w-full h-11 rounded-[12px] border bg-paper-soft px-4 text-[14px] font-mono text-ink placeholder:text-stone/60 outline-none transition focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 disabled:opacity-60 {errors.slug
							? 'border-vermillion bg-vermillion/[0.04]'
							: 'border-border'}"
						aria-invalid={!!errors.slug}
					/>
					{#if errors.slug}<p class="text-[12px] text-vermillion leading-4">{errors.slug}</p>{/if}
					<p class="text-[11px] text-stone leading-3">
						Solo minúsculas, números y guiones. Único por organizador.
					</p>
				</div>
			</div>

			<!-- Fecha / Duracion / Cantidad -->
			<div class="grid grid-cols-1 sm:grid-cols-3 gap-5">
				<div class="space-y-2">
					<label
						for="ev-fecha"
						class="text-[11px] font-medium tracking-[0.08em] uppercase text-ink-muted"
						>Fecha y hora *</label
					>
					<input
						id="ev-fecha"
						type="datetime-local"
						bind:value={fechaInput}
						disabled={isLocked || isSubmitting}
						class="w-full h-11 rounded-[12px] border bg-paper-soft px-3 text-[13px] text-ink outline-none transition focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 disabled:opacity-60 {errors.fecha_hora
							? 'border-vermillion bg-vermillion/[0.04]'
							: 'border-border'}"
						aria-invalid={!!errors.fecha_hora}
					/>
					{#if errors.fecha_hora}<p class="text-[12px] text-vermillion leading-4">
							{errors.fecha_hora}
						</p>{/if}
				</div>
				<div class="space-y-2">
					<label
						for="ev-dur"
						class="text-[11px] font-medium tracking-[0.08em] uppercase text-ink-muted"
						>Duración (min) *</label
					>
					<input
						id="ev-dur"
						type="number"
						min="1"
						bind:value={duracionMin}
						disabled={isLocked || isSubmitting}
						class="w-full h-11 rounded-[12px] border bg-paper-soft px-4 text-[14px] text-ink outline-none transition focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 disabled:opacity-60 {errors.duracion
							? 'border-vermillion bg-vermillion/[0.04]'
							: 'border-border'}"
						aria-invalid={!!errors.duracion}
					/>
					{#if errors.duracion}<p class="text-[12px] text-vermillion leading-4">
							{errors.duracion}
						</p>{/if}
					<p class="text-[11px] text-stone">{Number(duracionMin) * 60} segundos</p>
				</div>
				<div class="space-y-2">
					<label
						for="ev-cant"
						class="text-[11px] font-medium tracking-[0.08em] uppercase text-ink-muted"
						>Cantidad preguntas *</label
					>
					<input
						id="ev-cant"
						type="number"
						min="15"
						max="20"
						bind:value={cantidadPreguntas}
						disabled={isLocked || isSubmitting}
						class="w-full h-11 rounded-[12px] border bg-paper-soft px-4 text-[14px] text-ink outline-none transition focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 disabled:opacity-60 {errors.cantidad_preguntas
							? 'border-vermillion bg-vermillion/[0.04]'
							: 'border-border'}"
						aria-invalid={!!errors.cantidad_preguntas}
					/>
					{#if errors.cantidad_preguntas}<p class="text-[12px] text-vermillion leading-4">
							{errors.cantidad_preguntas}
						</p>{/if}
				</div>
			</div>

			<!-- Tiempo por pregunta / Transicion -->
			<div class="grid grid-cols-1 sm:grid-cols-2 gap-5">
				<div class="space-y-2">
					<label
						for="ev-tp"
						class="text-[11px] font-medium tracking-[0.08em] uppercase text-ink-muted"
						>Tiempo por pregunta (s)</label
					>
					<input
						id="ev-tp"
						type="number"
						min="1"
						max="120"
						bind:value={tiempoPorPregunta}
						disabled={isLocked || isSubmitting}
						class="w-full h-11 rounded-[12px] border bg-paper-soft px-4 text-[14px] text-ink outline-none transition focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 disabled:opacity-60 {errors.tiempo_por_pregunta
							? 'border-vermillion'
							: 'border-border'}"
					/>
					{#if errors.tiempo_por_pregunta}<p class="text-[12px] text-vermillion">
							{errors.tiempo_por_pregunta}
						</p>{/if}
					<p class="text-[11px] text-stone">Default 35s server-authoritative</p>
				</div>
				<div class="space-y-2">
					<label
						for="ev-tt"
						class="text-[11px] font-medium tracking-[0.08em] uppercase text-ink-muted"
						>Tiempo transición (s)</label
					>
					<input
						id="ev-tt"
						type="number"
						min="0"
						max="30"
						bind:value={tiempoTransicion}
						disabled={isLocked || isSubmitting}
						class="w-full h-11 rounded-[12px] border bg-paper-soft px-4 text-[14px] text-ink outline-none transition focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 disabled:opacity-60 {errors.tiempo_transicion
							? 'border-vermillion'
							: 'border-border'}"
					/>
					{#if errors.tiempo_transicion}<p class="text-[12px] text-vermillion">
							{errors.tiempo_transicion}
						</p>{/if}
				</div>
			</div>

			<hr class="border-border/60" />

			<!-- Catalogo switch + Premio -->
			<div class="space-y-5">
				<div
					class="flex items-center justify-between gap-4 p-3 rounded-[14px] border border-border bg-paper-soft/50"
				>
					<div>
						<p class="text-[13px] font-medium text-ink leading-none">Catálogo habilitado</p>
						<p class="text-[11px] text-stone mt-1 leading-4">
							Solo configurable en borrador / programado
						</p>
					</div>
					<label class="relative inline-flex items-center cursor-pointer">
						<input
							type="checkbox"
							bind:checked={catalogoHabilitado}
							disabled={isLocked || isSubmitting}
							class="sr-only peer"
						/>
						<div
							class="w-11 h-6 bg-border rounded-full peer transition peer-checked:bg-vermillion peer-disabled:opacity-50 peer-focus:ring-4 peer-focus:ring-vermillion/15 relative after:content-[''] after:absolute after:top-[2px] after:left-[2px] after:h-5 after:w-5 after:rounded-full after:bg-white after:shadow after:transition-all peer-checked:after:translate-x-5"
						></div>
					</label>
				</div>
				{#if errors.catalogo_habilitado}<p class="text-[12px] text-vermillion -mt-3">
						{errors.catalogo_habilitado}
					</p>{/if}

				<div class="space-y-2">
					<label
						for="ev-premio"
						class="text-[11px] font-medium tracking-[0.08em] uppercase text-ink-muted">Premio</label
					>
					<input
						id="ev-premio"
						type="text"
						bind:value={premio}
						disabled={isLocked || isSubmitting}
						placeholder="Ej: Orden de compra $50k — 1ra preferencia favorita"
						class="w-full h-11 rounded-[12px] border bg-paper-soft px-4 text-[14px] text-ink placeholder:text-stone/60 outline-none transition focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 disabled:opacity-60 border-border"
					/>
					{#if errors.premio}<p class="text-[12px] text-vermillion">{errors.premio}</p>{/if}
				</div>

				<!-- Consuelo -->
				<div class="rounded-[14px] border border-border overflow-hidden">
					<div class="flex items-center justify-between p-4 bg-paper-soft/30">
						<div>
							<p class="text-[13px] font-medium text-ink leading-none">Consuelo habilitado</p>
							<p class="text-[11px] text-stone">
								Sorteo entre quienes completaron mínimo de respuestas
							</p>
						</div>
						<label class="relative inline-flex items-center cursor-pointer">
							<input
								type="checkbox"
								bind:checked={consueloHabilitado}
								disabled={isLocked || isSubmitting}
								class="sr-only peer"
							/>
							<div
								class="w-11 h-6 bg-border rounded-full peer transition peer-checked:bg-indigo peer-disabled:opacity-50 peer-focus:ring-4 peer-focus:ring-indigo/15 relative after:content-[''] after:absolute after:top-[2px] after:left-[2px] after:h-5 after:w-5 after:rounded-full after:bg-white after:shadow after:transition-all peer-checked:after:translate-x-5"
							></div>
						</label>
					</div>
					{#if consueloHabilitado}
						<div class="grid grid-cols-1 sm:grid-cols-2 gap-4 p-4 border-t border-border bg-white">
							<div class="space-y-2">
								<label
									for="ev-consuelo-premio"
									class="text-[11px] font-medium tracking-[0.08em] uppercase text-ink-muted"
									>Premio consuelo</label
								>
								<input
									id="ev-consuelo-premio"
									type="text"
									bind:value={consueloPremio}
									disabled={isLocked || isSubmitting}
									placeholder="Ej: Kit regalo"
									class="w-full h-10 rounded-[12px] border bg-paper-soft px-3 text-[13px] text-ink outline-none focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 disabled:opacity-60 {errors.consuelo_premio
										? 'border-vermillion'
										: 'border-border'}"
								/>
								{#if errors.consuelo_premio}<p class="text-[12px] text-vermillion">
										{errors.consuelo_premio}
									</p>{/if}
							</div>
							<div class="space-y-2">
								<label
									for="ev-consuelo-min"
									class="text-[11px] font-medium tracking-[0.08em] uppercase text-ink-muted"
									>Mín. respuestas</label
								>
								<input
									id="ev-consuelo-min"
									type="number"
									min="0"
									bind:value={consueloMinRespuestas}
									disabled={isLocked || isSubmitting}
									class="w-full h-10 rounded-[12px] border bg-paper-soft px-3 text-[13px] text-ink outline-none focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 disabled:opacity-60 {errors.consuelo_min_respuestas
										? 'border-vermillion'
										: 'border-border'}"
								/>
								{#if errors.consuelo_min_respuestas}<p class="text-[12px] text-vermillion">
										{errors.consuelo_min_respuestas}
									</p>{/if}
							</div>
						</div>
					{/if}
				</div>
			</div>

			<hr class="border-border/60" />

			<!-- Bases y consentimiento -->
			<div class="grid grid-cols-1 gap-5">
				<div class="space-y-2">
					<label
						for="ev-bases"
						class="text-[11px] font-medium tracking-[0.08em] uppercase text-ink-muted"
						>Bases y condiciones</label
					>
					<textarea
						id="ev-bases"
						bind:value={basesYCondiciones}
						disabled={isLocked || isSubmitting}
						rows="4"
						placeholder="Texto legal del concurso..."
						class="w-full rounded-[12px] border bg-paper-soft px-4 py-3 text-[13.5px] leading-6 text-ink placeholder:text-stone/60 outline-none transition focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 disabled:opacity-60 border-border resize-y"
					></textarea>
					{#if errors.bases_y_condiciones}<p class="text-[12px] text-vermillion">
							{errors.bases_y_condiciones}
						</p>{/if}
				</div>
				<div class="space-y-2">
					<label
						for="ev-consent"
						class="text-[11px] font-medium tracking-[0.08em] uppercase text-ink-muted"
						>Consentimiento comercial</label
					>
					<textarea
						id="ev-consent"
						bind:value={consentimientoComercial}
						disabled={isLocked || isSubmitting}
						rows="3"
						placeholder="Texto de consentimiento para uso comercial (Ley 25.326)..."
						class="w-full rounded-[12px] border bg-paper-soft px-4 py-3 text-[13.5px] leading-6 text-ink placeholder:text-stone/60 outline-none transition focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 disabled:opacity-60 border-border resize-y"
					></textarea>
				</div>
			</div>

			<hr class="border-border/60" />

			<!-- Config visual -->
			<div class="space-y-4">
				<h3 class="text-[11px] font-medium tracking-[0.08em] uppercase text-ink-muted">
					Identidad visual — config_visual
				</h3>
				<div class="grid grid-cols-1 sm:grid-cols-3 gap-4">
					<div class="space-y-2">
						<label
							for="ev-color"
							class="text-[11px] font-medium tracking-[0.08em] uppercase text-ink-muted"
							>Color primario</label
						>
						<div class="flex items-center gap-3">
							<input
								id="ev-color"
								type="color"
								bind:value={colorPrimario}
								disabled={isLocked || isSubmitting}
								class="h-11 w-14 rounded-[10px] border border-border p-1 bg-white disabled:opacity-60"
							/>
							<input
								type="text"
								bind:value={colorPrimario}
								disabled={isLocked || isSubmitting}
								class="flex-1 h-11 rounded-[12px] border bg-paper-soft px-3 font-mono text-[13px] text-ink outline-none focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 disabled:opacity-60 {errors.color_primario
									? 'border-vermillion'
									: 'border-border'}"
								placeholder="#e84a3a"
							/>
						</div>
						{#if errors.color_primario}<p class="text-[12px] text-vermillion">
								{errors.color_primario}
							</p>{/if}
					</div>
					<div class="space-y-2 sm:col-span-2">
						<label
							for="ev-logo"
							class="text-[11px] font-medium tracking-[0.08em] uppercase text-ink-muted"
							>Logo URL</label
						>
						<input
							id="ev-logo"
							type="url"
							bind:value={logoUrl}
							disabled={isLocked || isSubmitting}
							placeholder="https://cdn.ejemplo.com/logo.webp"
							class="w-full h-11 rounded-[12px] border bg-paper-soft px-4 text-[13px] text-ink placeholder:text-stone/60 outline-none transition focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 disabled:opacity-60 {errors.logo_url
								? 'border-vermillion'
								: 'border-border'}"
						/>
						{#if errors.logo_url}<p class="text-[12px] text-vermillion">{errors.logo_url}</p>{/if}
					</div>
				</div>
				<div class="space-y-2">
					<label
						for="ev-banner"
						class="text-[11px] font-medium tracking-[0.08em] uppercase text-ink-muted"
						>Banner URL</label
					>
					<input
						id="ev-banner"
						type="url"
						bind:value={bannerUrl}
						disabled={isLocked || isSubmitting}
						placeholder="https://cdn.ejemplo.com/banner.webp"
						class="w-full h-11 rounded-[12px] border bg-paper-soft px-4 text-[13px] text-ink placeholder:text-stone/60 outline-none transition focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 disabled:opacity-60 {errors.banner_url
							? 'border-vermillion'
							: 'border-border'}"
					/>
					{#if errors.banner_url}<p class="text-[12px] text-vermillion">{errors.banner_url}</p>{/if}
					{#if bannerUrl}
						<div
							class="mt-2 h-20 rounded-[12px] border border-border overflow-hidden bg-paper-soft"
						>
							<img
								src={bannerUrl}
								alt="preview banner"
								class="h-full w-full object-cover"
								loading="lazy"
							/>
						</div>
					{/if}
				</div>
				{#if errors.config_visual}<p class="text-[12px] text-vermillion">
						{errors.config_visual}
					</p>{/if}
			</div>

			{#if errors.organizador_id}<p class="text-[12px] text-vermillion">
					{errors.organizador_id}
				</p>{/if}

			<div class="flex items-center justify-end gap-3 pt-2">
				<button
					type="button"
					onclick={onCancel}
					disabled={isSubmitting}
					class="h-11 rounded-[12px] border border-border bg-white px-6 text-[13px] font-medium text-ink hover:bg-paper-soft transition disabled:opacity-60"
					>Cancelar</button
				>
				<button
					type="submit"
					disabled={isSubmitting || isLocked}
					class="h-11 rounded-[12px] bg-ink text-paper px-6 text-[13px] font-medium tracking-[-0.01em] shadow-[0_6px_18px_rgba(10,10,11,0.14)] hover:bg-ink-muted active:scale-[0.99] transition inline-flex items-center gap-2 disabled:opacity-60 disabled:cursor-not-allowed"
				>
					{#if isSubmitting}
						<svg class="animate-spin h-4 w-4 text-paper/80" viewBox="0 0 24 24" fill="none"
							><circle
								class="opacity-30"
								cx="12"
								cy="12"
								r="10"
								stroke="currentColor"
								stroke-width="3"
							></circle><path
								class="opacity-90"
								fill="currentColor"
								d="M4 12a8 8 0 018-8V0C5.373 0 0 5.373 0 12h4z"
							></path></svg
						>
						<span>Guardando…</span>
					{:else}
						<span>{rawEvento ? 'Guardar cambios' : 'Crear evento'}</span>
						<span
							class="inline-flex h-5 w-5 items-center justify-center rounded-full bg-white/10 text-[11px]"
							>→</span
						>
					{/if}
				</button>
			</div>
		</form>
	</div>
</div>

<style>
	/* ensure color input styling */
	input[type='color']::-webkit-color-swatch-wrapper {
		padding: 2px;
	}
	input[type='color']::-webkit-color-swatch {
		border: none;
		border-radius: 6px;
	}
</style>
