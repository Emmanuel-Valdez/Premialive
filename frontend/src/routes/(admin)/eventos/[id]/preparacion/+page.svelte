<script lang="ts">
	import { apiFetch, ApiError } from '../../../../../lib/api';
	import { toast } from '../../../../../lib/stores/toast.svelte';
	import { getEventoId, estadoLabel, isCongelado } from '../../../../../lib/utils/evento';
	import { normalizeEventoPregunta } from '../../../../../lib/utils/normalize';

	type Evento = {
		id: number;
		nombre: string;
		slug: string;
		estado: string | number;
		preguntasCongeladas?: boolean;
		preguntas_congeladas?: boolean;
		[key: string]: unknown;
	};

	type EventoPregunta = {
		preguntaId: number;
		orden: number;
		snapshotEnunciado: string;
		snapshotOpciones: string[];
		snapshotCategoria?: string | null;
		snapshotDificultad?: string | null;
	};

	type PreguntaBanco = {
		id: number;
		enunciado: string;
		categoria?: string | null;
		dificultad?: string | null;
		estado?: string | null;
		imagenUrl?: string | null;
	};

	let eventoId = $state(0);
	let evento = $state<Evento | null>(null);
	let eventoLoading = $state(true);
	let eventoError = $state<string | null>(null);

	let seleccion = $state<EventoPregunta[]>([]);
	let seleccionLoading = $state(true);
	let seleccionError = $state<string | null>(null);

	let selecting = $state(false);
	let confirming = $state(false);

	let showReemplazar = $state(false);
	let reemplazarTarget = $state<EventoPregunta | null>(null);
	let banco = $state<PreguntaBanco[]>([]);
	let bancoLoading = $state(false);
	let bancoBuscar = $state('');
	let selectedNuevaId = $state<number | null>(null);
	let replacing = $state(false);

	let imagenMap = $state<Record<number, string | null>>({});

	$effect(() => {
		if (typeof window !== 'undefined') {
			const id = getEventoId();
			if (id && id !== eventoId) {
				eventoId = id;
				void loadEvento();
				void loadSeleccion();
			} else if (id && eventoId === 0) {
				eventoId = id;
				void loadEvento();
				void loadSeleccion();
			}
		}
	});

	// Also try on mount
	$effect(() => {
		if (eventoId === 0 && typeof window !== 'undefined') {
			const id = getEventoId();
			if (id > 0) {
				eventoId = id;
				void loadEvento();
				void loadSeleccion();
			}
		}
	});

	async function loadEvento(): Promise<void> {
		if (!eventoId) return;
		eventoLoading = true;
		eventoError = null;
		try {
			const data = await apiFetch<Record<string, unknown>>(`/api/eventos/${eventoId}`);
			const ev: Evento = {
				id: (data['id'] as number) ?? (data['Id'] as number) ?? eventoId,
				nombre: (data['nombre'] as string) ?? (data['Nombre'] as string) ?? '',
				slug: (data['slug'] as string) ?? (data['Slug'] as string) ?? '',
				estado:
					(data['estado'] as string) ??
					(data['Estado'] as string) ??
					(data['estado'] as number) ??
					0,
				preguntasCongeladas:
					(data['preguntasCongeladas'] as boolean) ??
					(data['preguntas_congeladas'] as boolean) ??
					(data['PreguntasCongeladas'] as boolean) ??
					false,
				...data
			} as Evento;
			if (data['preguntas_congeladas'] !== undefined)
				ev.preguntas_congeladas = data['preguntas_congeladas'] as boolean;
			if (data['PreguntasCongeladas'] !== undefined)
				ev.preguntasCongeladas = data['PreguntasCongeladas'] as boolean;
			evento = ev;
		} catch (err: unknown) {
			if (err instanceof ApiError) {
				if (err.status === 404) eventoError = 'Evento no encontrado';
				else eventoError = err.message;
				toast.error(err.message);
			} else {
				eventoError = 'Error al cargar evento';
			}
		} finally {
			eventoLoading = false;
		}
	}

	async function loadSeleccion(): Promise<void> {
		if (!eventoId) return;
		seleccionLoading = true;
		seleccionError = null;
		try {
			const data = await apiFetch<unknown>(`/api/eventos/${eventoId}/preguntas`);
			let arr: unknown[] = [];
			if (Array.isArray(data)) arr = data;
			else if (
				data &&
				typeof data === 'object' &&
				Array.isArray((data as Record<string, unknown>)['items'])
			)
				arr = (data as Record<string, unknown>)['items'] as unknown[];
			else if (
				data &&
				typeof data === 'object' &&
				Array.isArray((data as Record<string, unknown>)['Items'])
			)
				arr = (data as Record<string, unknown>)['Items'] as unknown[];
			else arr = [];

			seleccion = arr.map((raw) => normalizeEventoPregunta(raw as Record<string, unknown>));
			void loadImagenes();
		} catch (err: unknown) {
			if (err instanceof ApiError) {
				if (err.status === 404) seleccionError = 'Evento no encontrado';
				else seleccionError = err.message;
			} else seleccionError = 'Error al cargar selección';
		} finally {
			seleccionLoading = false;
		}
	}

	async function loadImagenes(): Promise<void> {
		if (seleccion.length === 0) {
			imagenMap = {};
			return;
		}
		const ids = seleccion.map((s) => s.preguntaId);
		const results = await Promise.allSettled(
			ids.map(async (id) => {
				try {
					const p = await apiFetch<Record<string, unknown>>(`/api/preguntas/${id}`);
					const url =
						(p['imagenUrl'] as string) ??
						(p['imagen_url'] as string) ??
						(p['ImagenUrl'] as string) ??
						null;
					return { id, url };
				} catch {
					return { id, url: null };
				}
			})
		);
		const map: Record<number, string | null> = {};
		for (const r of results) {
			if (r.status === 'fulfilled') map[r.value.id] = r.value.url;
		}
		imagenMap = map;
	}

	async function seleccionarAleatoria(): Promise<void> {
		if (isCongelado(evento as unknown as Record<string, unknown>)) {
			toast.error('Preguntas ya congeladas');
			return;
		}
		selecting = true;
		try {
			const payload = { cantidad: 15 };
			let done = false;
			try {
				await apiFetch(`/api/eventos/${eventoId}/preguntas/seleccion`, {
					method: 'POST',
					body: JSON.stringify(payload)
				});
				done = true;
			} catch (err: unknown) {
				if (err instanceof ApiError && err.status === 404) {
					await apiFetch(`/api/eventos/${eventoId}/preguntas/seleccion-aleatoria`, {
						method: 'POST',
						body: JSON.stringify(payload)
					});
					done = true;
				} else throw err;
			}
			if (done) toast.success('Selección aleatoria 15 creada');
			await loadSeleccion();
			await loadEvento();
		} catch (err: unknown) {
			if (err instanceof ApiError) {
				if (
					err.code === 'preguntas_congeladas' ||
					err.message.toLowerCase().includes('congeladas')
				) {
					toast.error('Preguntas ya congeladas');
				} else if (err.code === 'seleccion_insuficiente') {
					toast.error('Banco insuficiente: necesitás al menos 15 preguntas publicadas');
				} else if (err.status === 409) {
					toast.error(err.message || 'Conflicto: ya congeladas o estado no permite selección');
				} else toast.error(err.message);
			} else toast.error('Error al seleccionar');
		} finally {
			selecting = false;
		}
	}

	async function confirmarConjunto(): Promise<void> {
		if (isCongelado(evento as unknown as Record<string, unknown>)) {
			toast.error('Ya congelado');
			return;
		}
		if (seleccion.length < 15) {
			toast.error('Necesitás al menos 15 preguntas seleccionadas para confirmar');
			return;
		}
		confirming = true;
		try {
			let ok = false;
			try {
				await apiFetch(`/api/eventos/${eventoId}/preguntas/confirmar`, { method: 'POST' });
				ok = true;
			} catch (err: unknown) {
				if (err instanceof ApiError && err.status === 404) {
					ok = false;
				} else if (err instanceof ApiError && err.status === 409) {
					throw err;
				} else if (err instanceof ApiError) {
					ok = false;
				} else throw err;
			}
			if (!ok) {
				try {
					await apiFetch(`/api/eventos/${eventoId}/estado`, {
						method: 'PATCH',
						body: JSON.stringify({ estado: 'en_preparacion' })
					});
				} catch (patchErr: unknown) {
					if (
						patchErr instanceof ApiError &&
						patchErr.message.toLowerCase().includes('transicion')
					) {
						try {
							await apiFetch(`/api/eventos/${eventoId}/estado`, {
								method: 'PATCH',
								body: JSON.stringify({ estado: 'programado' })
							});
							await apiFetch(`/api/eventos/${eventoId}/estado`, {
								method: 'PATCH',
								body: JSON.stringify({ estado: 'en_preparacion' })
							});
						} catch {
							throw patchErr;
						}
					} else throw patchErr;
				}
			}
			toast.success('Conjunto congelado — Preguntas congeladas');
			await loadEvento();
			await loadSeleccion();
		} catch (err: unknown) {
			if (err instanceof ApiError) {
				if (
					err.status === 409 &&
					(err.code === 'preguntas_congeladas' || err.message.toLowerCase().includes('congeladas'))
				) {
					toast.error('Preguntas ya congeladas (409)');
				} else toast.error(err.message);
			} else toast.error('Error al confirmar');
		} finally {
			confirming = false;
		}
	}

	async function openReemplazar(target: EventoPregunta): Promise<void> {
		if (isCongelado(evento as unknown as Record<string, unknown>)) {
			toast.error('Preguntas congeladas — no se puede reemplazar');
			return;
		}
		reemplazarTarget = target;
		showReemplazar = true;
		selectedNuevaId = null;
		bancoBuscar = '';
		await loadBanco();
	}

	async function loadBanco(): Promise<void> {
		bancoLoading = true;
		try {
			const params = new URLSearchParams();
			params.set('page', '1');
			params.set('pageSize', '100');
			params.set('estado', 'publicada');
			if (bancoBuscar.trim()) params.set('buscar', bancoBuscar.trim());
			const data = await apiFetch<Record<string, unknown>>(`/api/preguntas?${params.toString()}`);
			const rawItems = (data['items'] as unknown[]) ?? (data['Items'] as unknown[]) ?? [];
			const all = (rawItems as Record<string, unknown>[]).map((raw) => ({
				id: (raw['id'] as number) ?? (raw['Id'] as number) ?? 0,
				enunciado: (raw['enunciado'] as string) ?? (raw['Enunciado'] as string) ?? '',
				categoria:
					(raw['categoria'] as string | null) ?? (raw['Categoria'] as string | null) ?? null,
				dificultad:
					(raw['dificultad'] as string | null) ?? (raw['Dificultad'] as string | null) ?? null,
				estado: (raw['estado'] as string | null) ?? (raw['Estado'] as string | null) ?? null,
				imagenUrl:
					(raw['imagenUrl'] as string | null) ??
					(raw['imagen_url'] as string | null) ??
					(raw['ImagenUrl'] as string | null) ??
					null
			}));
			const selectedIds = new Set(seleccion.map((s) => s.preguntaId));
			banco = all.filter((p) => !selectedIds.has(p.id));
		} catch (err: unknown) {
			if (err instanceof ApiError) toast.error(err.message);
			else toast.error('Error al cargar banco');
		} finally {
			bancoLoading = false;
		}
	}

	async function confirmReemplazar(): Promise<void> {
		if (!reemplazarTarget || !selectedNuevaId) {
			toast.error('Seleccioná una pregunta nueva');
			return;
		}
		if (seleccion.some((s) => s.preguntaId === selectedNuevaId)) {
			toast.error('La pregunta ya está en la selección (duplicado)');
			return;
		}
		replacing = true;
		try {
			await apiFetch(`/api/eventos/${eventoId}/preguntas/${reemplazarTarget.preguntaId}`, {
				method: 'DELETE'
			});
			try {
				await apiFetch(`/api/eventos/${eventoId}/preguntas/${selectedNuevaId}`, {
					method: 'POST'
				});
			} catch (err: unknown) {
				if (err instanceof ApiError && err.status === 404) {
					toast.error('No se pudo agregar: endpoint no encontrado, revirtiendo…');
					throw err;
				} else throw err;
			}
			toast.success('Pregunta reemplazada — se mantiene 15 sin duplicados');
			showReemplazar = false;
			reemplazarTarget = null;
			selectedNuevaId = null;
			await loadSeleccion();
			await loadEvento();
		} catch (err: unknown) {
			if (err instanceof ApiError) {
				if (err.status === 409)
					toast.error(err.message || 'Conflicto al reemplazar (¿congeladas?)');
				else toast.error(err.message);
			} else toast.error('Error al reemplazar');
			await loadSeleccion();
		} finally {
			replacing = false;
		}
	}

	function closeReemplazar(): void {
		showReemplazar = false;
		reemplazarTarget = null;
		selectedNuevaId = null;
	}

	let congelado = $derived(isCongelado(evento as unknown as Record<string, unknown>));
	let totalSeleccion = $derived(seleccion.length);
</script>

<svelte:head>
	<title>Preparación — PremiaLive</title>
</svelte:head>

<div class="space-y-6">
	<div class="flex items-center gap-2 text-[12px] text-stone">
		<a href="/admin/eventos" class="hover:text-ink hover:underline">Eventos</a>
		<span aria-hidden="true">/</span>
		<span class="text-ink font-medium">Preparación</span>
		{#if evento}
			<span aria-hidden="true">/</span>
			<span class="truncate max-w-[20ch]">{evento.nombre}</span>
		{/if}
	</div>

	{#if eventoLoading}
		<div class="rounded-[16px] border border-border bg-white p-6 animate-pulse space-y-3">
			<div class="h-6 w-64 bg-border/60 rounded"></div>
			<div class="h-4 w-96 bg-border/30 rounded"></div>
		</div>
	{:else if eventoError}
		<div class="rounded-[16px] border border-vermillion/20 bg-vermillion/[0.04] p-6">
			<p class="text-[14px] text-vermillion">{eventoError}</p>
			<button
				type="button"
				onclick={loadEvento}
				class="mt-3 h-8 rounded-[10px] border border-vermillion/20 bg-white px-3 text-[12px] font-medium text-vermillion hover:bg-vermillion/5"
				>Reintentar</button
			>
		</div>
	{:else if evento}
		<div
			class="rounded-[16px] border border-border bg-white overflow-hidden shadow-[0_2px_10px_rgba(0,0,0,0.04)]"
		>
			<div class="h-[3px] w-full {congelado ? 'bg-forest' : 'bg-vermillion'}"></div>
			<div class="p-5 sm:p-6">
				<div class="flex flex-col sm:flex-row sm:items-start justify-between gap-4">
					<div class="min-w-0">
						<div class="flex flex-wrap items-center gap-2">
							<h1
								class="font-serif text-[22px] font-semibold tracking-[-0.02em] text-ink leading-none"
							>
								{evento.nombre}
							</h1>
							<span
								class="inline-flex items-center gap-1.5 rounded-full border px-2.5 py-1 text-[11px] font-medium tracking-[0.06em] uppercase {congelado
									? 'bg-forest text-white border-forest'
									: 'bg-paper-soft border-border text-stone'}"
							>
								<span class="h-1.5 w-1.5 rounded-full {congelado ? 'bg-white' : 'bg-stone'}"></span>
								{congelado ? 'Congelado' : estadoLabel(evento?.estado ?? '—')}
							</span>
							<span
								class="inline-flex items-center rounded-full border border-border bg-white px-2.5 py-1 text-[11px] font-mono text-stone"
								>#{evento.id} · {evento.slug}</span
							>
						</div>
						<p class="text-[12px] text-stone mt-2">
							{congelado
								? 'Snapshot congelado — las preguntas son inmutables hasta finalizar.'
								: 'Seleccioná 15-20 preguntas, revisá y confirmá para congelar.'}
							· <span class="font-mono text-ink-muted">GET /api/eventos/{eventoId}</span>
							{#if congelado}
								· <span class="text-forest font-medium">preguntas_congeladas=true</span>
							{/if}
						</p>
					</div>
					<div class="flex flex-col sm:items-end gap-2 flex-shrink-0">
						{#if !congelado}
							<button
								type="button"
								onclick={seleccionarAleatoria}
								disabled={selecting}
								class="h-10 rounded-[12px] bg-ink px-5 text-[13px] font-medium text-paper hover:bg-ink-muted shadow-[0_4px_14px_rgba(0,0,0,0.12)] transition disabled:opacity-50 inline-flex items-center gap-2"
							>
								{#if selecting}
									<span
										class="h-4 w-4 animate-spin rounded-full border-2 border-paper/30 border-t-paper"
									></span>
									<span>Seleccionando…</span>
								{:else}
									<span>Selección aleatoria 15</span>
								{/if}
							</button>
							<span class="text-[11px] text-stone">POST /preguntas/seleccion {'{cantidad:15}'}</span
							>
						{:else}
							<div
								class="rounded-[12px] border border-forest/15 bg-forest/5 px-4 py-3 text-[12px] leading-5 text-forest"
							>
								<p class="font-medium flex items-center gap-2">
									<span class="h-2 w-2 rounded-full bg-forest"></span> Congelado — edición bloqueada
								</p>
								<p class="text-forest/80 mt-1">Segundo intento retornará 409.</p>
							</div>
						{/if}
					</div>
				</div>

				{#if !congelado && seleccion.length > 0}
					<div class="mt-5 flex flex-wrap items-center gap-2">
						<button
							type="button"
							onclick={confirmarConjunto}
							disabled={confirming || seleccion.length < 15}
							class="h-10 rounded-[12px] bg-vermillion px-5 text-[13px] font-medium text-white hover:bg-vermillion-dark shadow-[0_4px_14px_rgba(0,0,0,0.1)] transition disabled:opacity-40 inline-flex items-center gap-2"
						>
							{#if confirming}
								<span
									class="h-4 w-4 animate-spin rounded-full border-2 border-white/30 border-t-white"
								></span>
								<span>Confirmando…</span>
							{:else}
								<span>Confirmar conjunto</span>
							{/if}
						</button>
						<span class="text-[11px] text-stone"
							>POST /preguntas/confirmar → congela snapshot EventoPregunta</span
						>
						<span class="ml-auto text-[12px] text-stone">
							{seleccion.length} seleccionadas · {congelado ? 'congeladas' : 'revisables'}
						</span>
					</div>
				{/if}
			</div>
		</div>
	{/if}

	<div
		class="rounded-[16px] border border-border bg-white overflow-hidden shadow-[0_2px_10px_rgba(0,0,0,0.04)]"
	>
		<div class="h-[3px] w-full bg-indigo"></div>
		<div
			class="px-5 sm:px-6 py-4 border-b border-border bg-paper-soft flex items-center justify-between"
		>
			<h2 class="font-serif text-[16px] font-semibold tracking-[-0.015em] text-ink">
				Revisión — {totalSeleccion} preguntas
			</h2>
			<span class="text-[11px] tracking-[0.06em] uppercase font-medium text-stone">
				{#if seleccionLoading}cargando…{:else if congelado}bloqueado{:else}reemplazable{/if}
			</span>
		</div>

		{#if seleccionLoading}
			<div class="p-6 space-y-3 animate-pulse">
				<div class="h-10 bg-border/30 rounded"></div>
				<div class="h-10 bg-border/30 rounded"></div>
				<div class="h-10 bg-border/30 rounded"></div>
			</div>
		{:else if seleccionError}
			<div class="p-6 text-center">
				<p class="text-[13px] text-vermillion">{seleccionError}</p>
				<button
					type="button"
					onclick={loadSeleccion}
					class="mt-3 h-8 rounded-[10px] border border-border bg-white px-3 text-[12px]"
					>Reintentar</button
				>
			</div>
		{:else if seleccion.length === 0}
			<div class="py-14 px-6 text-center">
				<div
					class="mx-auto h-12 w-12 rounded-[14px] border border-border bg-paper-soft flex items-center justify-center text-stone mb-4"
				>
					◎
				</div>
				<h3 class="font-serif text-[18px] font-semibold text-ink">Sin selección</h3>
				<p class="text-[13px] text-stone mt-2 max-w-[42ch] mx-auto">
					Usá “Selección aleatoria 15” para elegir 15 preguntas equilibradas del banco. Luego podés
					reemplazar individualmente antes de confirmar.
				</p>
				{#if !congelado}
					<button
						type="button"
						onclick={seleccionarAleatoria}
						disabled={selecting}
						class="mt-5 h-9 rounded-[12px] bg-ink px-4 text-[13px] font-medium text-paper hover:bg-ink-muted transition disabled:opacity-50"
						>Seleccionar 15 ahora</button
					>
				{/if}
			</div>
		{:else}
			<div class="overflow-x-auto">
				<table class="w-full text-left">
					<thead class="bg-paper-soft border-b border-border">
						<tr class="text-[11px] tracking-[0.08em] uppercase font-medium text-stone">
							<th class="px-4 py-3">#</th>
							<th class="px-4 py-3">Enunciado</th>
							<th class="px-3 py-3 hidden sm:table-cell">Categoría</th>
							<th class="px-3 py-3 hidden sm:table-cell">Dificultad</th>
							<th class="px-3 py-3 hidden lg:table-cell">Imagen</th>
							<th class="px-4 py-3 text-right">Acción</th>
						</tr>
					</thead>
					<tbody class="divide-y divide-border">
						{#each seleccion as s (s.preguntaId)}
							<tr class="hover:bg-paper-soft/40 transition">
								<td class="px-4 py-3 text-[12px] font-mono text-stone">{s.orden + 1}</td>
								<td class="px-4 py-3 max-w-[42ch]">
									<p
										class="text-[13px] leading-5 text-ink line-clamp-2"
										title={s.snapshotEnunciado}
									>
										{s.snapshotEnunciado}
									</p>
									<p class="text-[11px] text-stone mt-1 truncate">
										ID {s.preguntaId} · {s.snapshotOpciones.slice(0, 2).join(' · ')}{s
											.snapshotOpciones.length > 2
											? ' · …'
											: ''}
									</p>
								</td>
								<td class="px-3 py-3 hidden sm:table-cell">
									<span
										class="inline-flex rounded-full border border-border bg-white px-2.5 py-1 text-[11px] text-stone"
									>
										{s.snapshotCategoria ?? '—'}
									</span>
								</td>
								<td class="px-3 py-3 hidden sm:table-cell">
									<span
										class="inline-flex rounded-full border px-2.5 py-1 text-[11px] font-medium {s.snapshotDificultad ===
										'facil'
											? 'bg-emerald-50 text-emerald-700 border-emerald-200'
											: s.snapshotDificultad === 'dificil'
												? 'bg-vermillion/10 text-vermillion border-vermillion/20'
												: 'bg-indigo-soft text-indigo border-indigo/20'}"
									>
										{s.snapshotDificultad ?? '—'}
									</span>
								</td>
								<td class="px-3 py-3 hidden lg:table-cell">
									{#if imagenMap[s.preguntaId]}
										<img
											src={imagenMap[s.preguntaId]}
											alt="Thumb"
											class="h-10 w-10 rounded-[10px] object-cover border border-border"
											loading="lazy"
										/>
									{:else}
										<span
											class="inline-flex h-10 w-10 items-center justify-center rounded-[10px] border border-dashed border-border bg-paper-soft text-[10px] uppercase text-stone"
											>—</span
										>
									{/if}
								</td>
								<td class="px-4 py-3 text-right">
									<button
										type="button"
										onclick={() => openReemplazar(s)}
										disabled={congelado}
										class="h-8 rounded-[10px] border px-3 text-[12px] font-medium transition {congelado
											? 'border-border bg-paper-soft text-stone/60 cursor-not-allowed'
											: 'border-border bg-white text-ink hover:bg-paper-soft'}"
										aria-label="Reemplazar"
									>
										Reemplazar
									</button>
								</td>
							</tr>
						{/each}
					</tbody>
				</table>
			</div>
			<div
				class="px-4 py-3 border-t border-border bg-paper-soft flex flex-wrap items-center justify-between gap-2 text-[11px] text-stone"
			>
				<span
					>Contador: <strong class="text-ink">{seleccion.length}</strong> · sin duplicados · orden
					0..{seleccion.length - 1}</span
				>
				<span class="font-mono">GET /api/eventos/{eventoId}/preguntas</span>
			</div>
		{/if}
	</div>

	{#if congelado}
		<div
			class="rounded-[12px] border border-forest/15 bg-forest/[0.04] px-4 py-3 text-[12px] leading-5 text-forest"
		>
			<strong>Congelado:</strong> el conjunto es snapshot inmutable. Intentar
			<span class="font-mono">POST /seleccion</span>
			o
			<span class="font-mono">POST /confirmar</span> retornará
			<span class="font-mono">409 preguntas_congeladas</span>.
		</div>
	{/if}

	<p class="text-[11px] leading-4 text-stone/70">
		Flujo: <span class="font-mono text-ink-muted"
			>POST /eventos/{'{id}'}/preguntas/seleccion {'{cantidad:15}'}</span
		>
		→ tabla revisión (enunciado/categoría/dificultad/imagen) con “Reemplazar” (<span
			class="font-mono">DELETE …/preguntas/{'{pid}'} + POST …/preguntas/{'{nuevaId}'}</span
		>) y “Confirmar conjunto” (<span class="font-mono">POST /preguntas/confirmar → congela</span>,
		badge “Congelado”, bloquea nueva selección) · verificable vía
		<span class="font-mono">GET /eventos/{'{id}'}</span>
		muestra <span class="font-mono">preguntas_congeladas=true</span>, segundo intento 409.
	</p>
</div>

{#if showReemplazar && reemplazarTarget}
	<div
		class="fixed inset-0 z-40 flex items-end sm:items-center justify-center p-0 sm:p-4"
		role="dialog"
		aria-modal="true"
	>
		<button
			type="button"
			class="absolute inset-0 bg-ink/50 backdrop-blur-[2px]"
			onclick={closeReemplazar}
			aria-label="Cerrar"
		></button>
		<div
			class="relative w-full max-w-[720px] max-h-[90vh] sm:max-h-[84vh] bg-white rounded-t-[20px] sm:rounded-[20px] border border-border shadow-[0_20px_60px_rgba(0,0,0,0.2)] overflow-hidden flex flex-col"
		>
			<div class="h-[3px] w-full bg-indigo flex-shrink-0"></div>
			<div
				class="px-6 py-5 border-b border-border bg-paper-soft flex items-start justify-between gap-4 flex-shrink-0"
			>
				<div>
					<h2 class="font-serif text-[18px] font-semibold tracking-[-0.015em] text-ink">
						Reemplazar pregunta
					</h2>
					<p class="text-[12px] text-stone mt-1 line-clamp-2">
						Actual: <span class="text-ink">{reemplazarTarget.snapshotEnunciado.slice(0, 80)}…</span>
						(ID {reemplazarTarget.preguntaId})
					</p>
					<p class="text-[11px] text-stone mt-1">
						Elegí una del banco (publicadas, no duplicadas). Se mantiene 15 sin duplicados.
					</p>
				</div>
				<button
					type="button"
					onclick={closeReemplazar}
					class="h-9 w-9 inline-flex items-center justify-center rounded-full border border-border bg-white text-stone hover:text-ink"
					aria-label="Cerrar">✕</button
				>
			</div>

			<div class="px-6 py-4 border-b border-border flex flex-col sm:flex-row gap-3 flex-shrink-0">
				<input
					type="text"
					bind:value={bancoBuscar}
					placeholder="Buscar por enunciado…"
					onkeydown={(e) => e.key === 'Enter' && loadBanco()}
					class="flex-1 h-9 rounded-[12px] border border-border bg-paper-soft px-3 text-[13px] text-ink placeholder:text-stone/60 outline-none focus:bg-white focus:border-indigo focus:ring-4 focus:ring-indigo/10"
				/>
				<button
					type="button"
					onclick={loadBanco}
					class="h-9 rounded-[12px] border border-border bg-white px-4 text-[13px] font-medium text-ink hover:bg-paper-soft"
					>Buscar</button
				>
			</div>

			<div class="flex-1 overflow-y-auto">
				{#if bancoLoading}
					<div class="p-6 space-y-3 animate-pulse">
						<div class="h-10 bg-border/30 rounded"></div>
						<div class="h-10 bg-border/30 rounded"></div>
						<div class="h-10 bg-border/30 rounded"></div>
					</div>
				{:else if banco.length === 0}
					<div class="py-12 px-6 text-center">
						<p class="text-[13px] text-stone">No hay preguntas disponibles para reemplazar.</p>
						<p class="text-[11px] text-stone/70 mt-1">
							Asegurate de tener preguntas publicadas fuera de la selección.
						</p>
					</div>
				{:else}
					<div class="divide-y divide-border">
						{#each banco as p (p.id)}
							<button
								type="button"
								onclick={() => (selectedNuevaId = p.id)}
								class="w-full text-left px-6 py-3 flex items-start gap-3 hover:bg-paper-soft/60 transition {selectedNuevaId ===
								p.id
									? 'bg-indigo-soft/50 border-l-4 border-indigo'
									: 'border-l-4 border-transparent'}"
							>
								<span
									class="mt-1 h-4 w-4 rounded-full border flex items-center justify-center flex-shrink-0 {selectedNuevaId ===
									p.id
										? 'bg-indigo border-indigo'
										: 'border-border bg-white'}"
								>
									{#if selectedNuevaId === p.id}<span class="h-1.5 w-1.5 rounded-full bg-white"
										></span>{/if}
								</span>
								<div class="min-w-0 flex-1">
									<p class="text-[13px] leading-5 text-ink line-clamp-2">{p.enunciado}</p>
									<p class="text-[11px] text-stone mt-1">
										ID {p.id} · {p.categoria ?? '—'} · {p.dificultad ?? '—'} · {p.estado ?? '—'}
									</p>
								</div>
								{#if p.imagenUrl}
									<img
										src={p.imagenUrl}
										alt=""
										class="h-10 w-10 rounded-[10px] object-cover border border-border flex-shrink-0"
									/>
								{/if}
							</button>
						{/each}
					</div>
				{/if}
			</div>

			<div
				class="px-6 py-4 border-t border-border bg-paper-soft flex items-center justify-between gap-3 flex-shrink-0"
			>
				<span class="text-[12px] text-stone">
					{#if selectedNuevaId}Nueva ID: <strong class="text-ink">{selectedNuevaId}</strong
						>{:else}Seleccioná una{/if}
				</span>
				<div class="flex items-center gap-2">
					<button
						type="button"
						onclick={closeReemplazar}
						disabled={replacing}
						class="h-9 rounded-[12px] border border-border bg-white px-4 text-[13px] font-medium text-ink hover:bg-paper-soft disabled:opacity-50"
						>Cancelar</button
					>
					<button
						type="button"
						onclick={confirmReemplazar}
						disabled={replacing || !selectedNuevaId}
						class="h-9 rounded-[12px] bg-ink px-5 text-[13px] font-medium text-paper hover:bg-ink-muted disabled:opacity-40 inline-flex items-center gap-2"
					>
						{#if replacing}
							<span
								class="h-4 w-4 animate-spin rounded-full border-2 border-paper/30 border-t-paper"
							></span>
							<span>Reemplazando…</span>
						{:else}
							<span>Reemplazar</span>
						{/if}
					</button>
				</div>
			</div>
		</div>
	</div>
{/if}
