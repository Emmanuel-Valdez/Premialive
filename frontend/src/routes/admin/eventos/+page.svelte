<script lang="ts">
	import { goto } from '$app/navigation';
	import { page } from '$app/state';
	import { apiFetch, ApiError } from '../../../lib/api';
	import { auth } from '../../../lib/stores/auth.svelte';
	import { toast } from '../../../lib/stores/toast.svelte';
	import EventoForm from '../../../lib/components/EventoForm.svelte';
	import Modal from '../../../lib/components/Modal.svelte';

	type Evento = Record<string, unknown> & {
		id: number;
		organizadorId?: number;
		organizador_id?: number;
		nombre: string;
		slug: string;
		estado: string;
		fechaHora?: string;
		fecha_hora?: string;
		FechaHora?: string;
		duracionSegundos?: number;
		duracion_segundos?: number;
		cantidadPreguntas?: number;
		cantidad_preguntas?: number;
		catalogo_habilitado?: boolean;
		catalogoHabilitado?: boolean;
		createdAt?: string;
		created_at?: string;
	};

	type ListResponse = {
		items: Evento[];
		total: number;
		page: number;
		pageSize: number;
	};

	const ESTADOS = [
		{ value: 'todos', label: 'Todos' },
		{ value: 'borrador', label: 'Borrador' },
		{ value: 'programado', label: 'Programado' },
		{ value: 'en_preparacion', label: 'En preparación' },
		{ value: 'en_vivo', label: 'En vivo' },
		{ value: 'finalizado', label: 'Finalizado' },
		{ value: 'cancelado', label: 'Cancelado' },
		{ value: 'archivado', label: 'Archivado' }
	];

	const ESTADOS_PATCH = [
		'borrador',
		'programado',
		'en_preparacion',
		'cancelado',
		'archivado',
		'en_vivo',
		'finalizado'
	];

	let estadoFilter = $state('todos');
	let buscarInput = $state('');
	let buscarDebounced = $state('');
	let pageNum = $state(1);
	const pageSize = 20;

	let items = $state<Evento[]>([]);
	let total = $state(0);
	let loading = $state(true);
	let errorMsg = $state<string | null>(null);

	// modals
	let showForm = $state(false);
	let editingEvento = $state<Evento | null>(null);

	let showEstadoModal = $state(false);
	let estadoTarget = $state<Evento | null>(null);
	let selectedEstado = $state('programado');
	let estadoSubmitting = $state(false);

	let showDuplicarModal = $state(false);
	let duplicarTarget = $state<Evento | null>(null);
	let nuevoSlug = $state('');
	let duplicarSubmitting = $state(false);
	let duplicarError = $state<string | null>(null);

	let showDeleteModal = $state(false);
	let deleteTarget = $state<Evento | null>(null);
	let deleteSubmitting = $state(false);

	let actionMenuOpenId = $state<number | null>(null);

	let totalPages = $derived(Math.max(1, Math.ceil(total / pageSize)));

	function formatFecha(iso: unknown): string {
		if (!iso || typeof iso !== 'string') return '—';
		try {
			const d = new Date(iso);
			if (Number.isNaN(d.getTime())) return String(iso);
			return new Intl.DateTimeFormat('es-AR', {
				dateStyle: 'medium',
				timeStyle: 'short'
			}).format(d);
		} catch {
			return String(iso);
		}
	}

	function getEventoFecha(e: Evento): string {
		return (e.fechaHora ??
			e.fecha_hora ??
			(e as Record<string, unknown>)['FechaHora'] ??
			(e as Record<string, unknown>)['fechaHora'] ??
			'') as string;
	}
	function getEventoNombre(e: Evento): string {
		return String((e.nombre ?? (e as Record<string, unknown>)['Nombre'] ?? '') as string);
	}
	function getEventoSlug(e: Evento): string {
		return String((e.slug ?? (e as Record<string, unknown>)['Slug'] ?? '') as string);
	}
	function getEventoEstado(e: Evento): string {
		const raw = (e.estado ?? (e as Record<string, unknown>)['Estado'] ?? '') as string;
		return String(raw).toLowerCase();
	}

	function estadoBadge(estado: string): { dot: string; bg: string; border: string; text: string } {
		switch (estado) {
			case 'borrador':
				return {
					dot: 'bg-stone',
					bg: 'bg-stone/10',
					border: 'border-stone/20',
					text: 'text-stone'
				};
			case 'programado':
				return {
					dot: 'bg-indigo',
					bg: 'bg-indigo-soft',
					border: 'border-indigo/20',
					text: 'text-indigo'
				};
			case 'en_preparacion':
				return {
					dot: 'bg-amber-500',
					bg: 'bg-amber-50',
					border: 'border-amber-200',
					text: 'text-amber-700'
				};
			case 'en_vivo':
				return {
					dot: 'bg-vermillion',
					bg: 'bg-vermillion/[0.08]',
					border: 'border-vermillion/20',
					text: 'text-vermillion'
				};
			case 'finalizado':
				return {
					dot: 'bg-forest',
					bg: 'bg-forest/10',
					border: 'border-forest/20',
					text: 'text-forest'
				};
			case 'cancelado':
				return {
					dot: 'bg-red-500',
					bg: 'bg-red-50',
					border: 'border-red-200',
					text: 'text-red-700'
				};
			case 'archivado':
				return {
					dot: 'bg-slate-400',
					bg: 'bg-slate-100',
					border: 'border-slate-200',
					text: 'text-slate-600'
				};
			default:
				return { dot: 'bg-stone', bg: 'bg-white', border: 'border-border', text: 'text-ink' };
		}
	}

	function humanEstado(estado: string): string {
		const m: Record<string, string> = {
			borrador: 'Borrador',
			programado: 'Programado',
			en_preparacion: 'En preparación',
			en_vivo: 'En vivo',
			finalizado: 'Finalizado',
			cancelado: 'Cancelado',
			archivado: 'Archivado'
		};
		return m[estado] ?? estado;
	}

	function paginationNumbers(): number[] {
		const totalP = totalPages;
		const cur = pageNum;
		const delta = 2;
		const range: number[] = [];
		for (let i = Math.max(1, cur - delta); i <= Math.min(totalP, cur + delta); i++) range.push(i);
		if (range[0] > 1) {
			if (range[0] > 2) range.unshift(-1);
			range.unshift(1);
		}
		if (range[range.length - 1] < totalP) {
			if (range[range.length - 1] < totalP - 1) range.push(-1);
			range.push(totalP);
		}
		return range;
	}

	// Sync from URL
	$effect(() => {
		const sp = page.url.searchParams;
		const e = sp.get('estado') ?? 'todos';
		const b = sp.get('buscar') ?? '';
		const pRaw = sp.get('page');
		const p = pRaw ? Number(pRaw) : 1;
		const pNorm = Number.isNaN(p) || p < 1 ? 1 : p;
		if (e !== estadoFilter) estadoFilter = e;
		if (b !== buscarInput) {
			buscarInput = b;
		}
		if (b !== buscarDebounced) {
			buscarDebounced = b;
		}
		if (pNorm !== pageNum) pageNum = pNorm;
	});

	// Debounce buscarInput -> buscarDebounced
	let debounceTimer: ReturnType<typeof setTimeout> | null = null;
	$effect(() => {
		// track input
		const val = buscarInput;
		if (debounceTimer) clearTimeout(debounceTimer);
		debounceTimer = setTimeout(() => {
			if (val !== buscarDebounced) {
				buscarDebounced = val;
				pageNum = 1;
			}
		}, 350);
		return () => {
			if (debounceTimer) clearTimeout(debounceTimer);
		};
	});

	// Push to URL when filters/pagination change
	$effect(() => {
		const ef = estadoFilter;
		const bd = buscarDebounced;
		const pg = pageNum;
		// reading page.url inside effect makes it reactive but we compare to avoid loop
		const cur = page.url.searchParams.toString();
		const next = new URLSearchParams();
		if (ef && ef !== 'todos') next.set('estado', ef);
		if (bd) next.set('buscar', bd);
		if (pg !== 1) next.set('page', String(pg));
		const nextStr = next.toString();
		if (nextStr !== cur) {
			// eslint-disable-next-line svelte/no-navigation-without-resolve
			goto(`?${nextStr}`, { replaceState: true }).catch(() => {
				// fallback
				if (typeof window !== 'undefined') {
					const url = new URL(window.location.href);
					url.search = nextStr ? `?${nextStr}` : '';
					window.history.replaceState({}, '', url);
				}
			});
		}
	});

	// Fetch
	$effect(() => {
		const ef = estadoFilter;
		const bd = buscarDebounced;
		const pg = pageNum;
		// trigger fetch
		let cancelled = false;
		loading = true;
		errorMsg = null;
		const params = new URLSearchParams();
		if (ef && ef !== 'todos') params.set('estado', ef);
		if (bd) params.set('buscar', bd);
		params.set('page', String(pg));
		params.set('pageSize', String(pageSize));
		apiFetch<ListResponse>(`/api/eventos?${params.toString()}`)
			.then((res) => {
				if (cancelled) return;
				items = res.items ?? [];
				total = res.total ?? 0;
				// backend may correct page number; sync without pushing loops
				if (res.page && res.page !== pageNum) {
					// avoid extra goto loop by directly setting? but pageNum change will trigger URL effect
					pageNum = res.page;
				}
				loading = false;
			})
			.catch((e) => {
				if (cancelled) return;
				loading = false;
				if (e instanceof ApiError) {
					if (e.status === 401) return; // handled by apiFetch
					errorMsg = e.message;
					toast.error(e.message);
				} else if (e instanceof Error) {
					errorMsg = e.message;
					toast.error(e.message);
				} else {
					errorMsg = 'Error al cargar eventos';
				}
			});
		return () => {
			cancelled = true;
		};
	});

	function openCreate() {
		editingEvento = null;
		showForm = true;
	}
	function openEdit(ev: Evento) {
		const est = getEventoEstado(ev);
		if (est === 'en_vivo' || est === 'finalizado') {
			toast.error('No se puede editar un evento en vivo o finalizado (409 evento_no_disponible)');
			// still open but form will show locked state
		}
		editingEvento = ev;
		showForm = true;
	}
	function handleFormSave(saved: Record<string, unknown>) {
		showForm = false;
		editingEvento = null;
		// reload current page – trigger fetch by toggling pageNum? Just refetch via pageNum unchanged but effect needs trigger
		// Force reload by re-setting pageNum to itself via temporary
		const currentPage = pageNum;
		// Trigger fetch by resetting items and reloading
		loading = true;
		const params = new URLSearchParams();
		if (estadoFilter !== 'todos') params.set('estado', estadoFilter);
		if (buscarDebounced) params.set('buscar', buscarDebounced);
		params.set('page', String(currentPage));
		params.set('pageSize', String(pageSize));
		apiFetch<ListResponse>(`/api/eventos?${params.toString()}`)
			.then((res) => {
				items = res.items ?? [];
				total = res.total ?? 0;
				loading = false;
			})
			.catch((e) => {
				loading = false;
				if (e instanceof ApiError) toast.error(e.message);
			});
		// also toast already shown from form
		void saved;
	}
	function handleFormCancel() {
		showForm = false;
		editingEvento = null;
	}

	function openEstadoModal(ev: Evento) {
		estadoTarget = ev;
		const cur = getEventoEstado(ev);
		// pick next logical transition as default
		const nextMap: Record<string, string> = {
			borrador: 'programado',
			programado: 'en_preparacion',
			en_preparacion: 'en_vivo',
			en_vivo: 'finalizado',
			finalizado: 'archivado'
		};
		selectedEstado = nextMap[cur] ?? 'programado';
		showEstadoModal = true;
	}
	async function handleCambiarEstado() {
		if (!estadoTarget) return;
		const id = Number((estadoTarget as Record<string, unknown>)['id'] ?? estadoTarget.id);
		if (!id) return;
		estadoSubmitting = true;
		try {
			const payload = { estado: selectedEstado, Estado: selectedEstado };
			const updated = await apiFetch<Evento>(`/api/eventos/${id}/estado`, {
				method: 'PATCH',
				body: JSON.stringify(payload)
			});
			toast.success(`Estado cambiado a ${humanEstado(selectedEstado)}`);
			showEstadoModal = false;
			estadoTarget = null;
			// update item in list
			items = items.map((it) => {
				const itId = Number((it as Record<string, unknown>)['id'] ?? it.id);
				return itId === id ? { ...it, ...updated } : it;
			});
		} catch (e) {
			if (e instanceof ApiError) {
				if (e.code === 'transicion_invalida' || e.message.toLowerCase().includes('transicion')) {
					toast.error(`Transición inválida: ${e.message}`);
				} else if (e.status === 400) {
					toast.error(e.message || 'Transición no permitida');
				} else if (e.status === 404) {
					toast.error('Evento no encontrado (404 cross-tenant)');
				} else {
					toast.error(e.message);
				}
			} else if (e instanceof Error) toast.error(e.message);
		} finally {
			estadoSubmitting = false;
		}
	}

	function openDuplicarModal(ev: Evento) {
		duplicarTarget = ev;
		const base = getEventoSlug(ev);
		nuevoSlug = `${base}-copia`;
		duplicarError = null;
		showDuplicarModal = true;
	}
	async function handleDuplicar() {
		if (!duplicarTarget) return;
		const slugVal = nuevoSlug.trim();
		if (!slugVal) {
			duplicarError = 'El slug es requerido';
			return;
		}
		if (!/^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(slugVal)) {
			duplicarError = 'Formato slug inválido';
			return;
		}
		duplicarSubmitting = true;
		duplicarError = null;
		try {
			const id = Number((duplicarTarget as Record<string, unknown>)['id'] ?? duplicarTarget.id);
			// GET original (ensures cross-tenant 404 correctly)
			const original = await apiFetch<Record<string, unknown>>(`/api/eventos/${id}`);
			// Build payload for POST with new slug and nombre copia
			const orgId = auth.organizadorId;
			if (orgId == null) {
				duplicarError = 'No se pudo resolver organizador_id';
				duplicarSubmitting = false;
				return;
			}
			const origNombre = String(
				original['nombre'] ?? original['Nombre'] ?? getEventoNombre(duplicarTarget)
			);
			const origFecha = String(
				original['fechaHora'] ?? original['fecha_hora'] ?? original['FechaHora'] ?? ''
			);
			let fechaIso: string;
			try {
				const d = origFecha ? new Date(origFecha) : new Date();
				// ensure future (+2h) to avoid validation "fecha en pasado"
				const future = new Date(Date.now() + 2 * 60 * 60 * 1000);
				const chosen = d.getTime() < future.getTime() ? future : d;
				fechaIso = chosen.toISOString();
			} catch {
				fechaIso = new Date(Date.now() + 2 * 60 * 60 * 1000).toISOString();
			}
			const durSeg = Number(
				original['duracionSegundos'] ??
					original['duracion_segundos'] ??
					original['DuracionSegundos'] ??
					600
			);
			const cant = Number(
				original['cantidadPreguntas'] ??
					original['cantidad_preguntas'] ??
					original['CantidadPreguntas'] ??
					15
			);
			const configVisual = (original['configVisual'] ??
				original['config_visual'] ??
				original['ConfigVisual'] ??
				null) as string | null;
			const reglas = (original['reglas'] ?? original['Reglas'] ?? null) as string | null;
			const premio = (original['premio'] ?? original['Premio'] ?? null) as string | null;
			const premioConsuelo = (original['premioConsuelo'] ??
				original['premio_consuelo'] ??
				original['PremioConsuelo'] ??
				null) as string | null;
			const consHab = Boolean(
				original['consueloHabilitado'] ??
				original['consuelo_habilitado'] ??
				original['ConsueloHabilitado'] ??
				false
			);
			const consMin = Number(
				original['consueloMinRespuestas'] ??
					original['consuelo_min_respuestas'] ??
					original['ConsueloMinRespuestas'] ??
					0
			);
			const catHab = Boolean(
				original['catalogoHabilitado'] ??
				original['catalogo_habilitado'] ??
				original['CatalogoHabilitado'] ??
				false
			);

			const payload: Record<string, unknown> = {
				organizador_id: orgId,
				organizadorId: orgId,
				OrganizadorId: orgId,
				nombre: `${origNombre} (copia)`,
				Nombre: `${origNombre} (copia)`,
				slug: slugVal,
				Slug: slugVal,
				fecha_hora: fechaIso,
				fechaHora: fechaIso,
				FechaHora: fechaIso,
				duracion_segundos: durSeg,
				duracionSegundos: durSeg,
				DuracionSegundos: durSeg,
				cantidad_preguntas: cant,
				cantidadPreguntas: cant,
				CantidadPreguntas: cant,
				config_visual: configVisual,
				configVisual: configVisual,
				ConfigVisual: configVisual,
				reglas: reglas,
				Reglas: reglas,
				premio: premio,
				Premio: premio,
				premio_consuelo: premioConsuelo,
				premioConsuelo: premioConsuelo,
				PremioConsuelo: premioConsuelo,
				consuelo_habilitado: consHab,
				consueloHabilitado: consHab,
				ConsueloHabilitado: consHab,
				consuelo_min_respuestas: consMin,
				consueloMinRespuestas: consMin,
				ConsueloMinRespuestas: consMin,
				catalogo_habilitado: catHab,
				catalogoHabilitado: catHab,
				CatalogoHabilitado: catHab
			};

			const created = await apiFetch<Record<string, unknown>>('/api/eventos', {
				method: 'POST',
				body: JSON.stringify(payload)
			});
			toast.success(`Evento duplicado como "${slugVal}"`);
			showDuplicarModal = false;
			duplicarTarget = null;
			// navigate logic: refresh list and highlight new
			// Go to page 1 with no filters to see new? or stay and reload
			// For now reload current view
			loading = true;
			const params = new URLSearchParams();
			if (estadoFilter !== 'todos') params.set('estado', estadoFilter);
			if (buscarDebounced) params.set('buscar', buscarDebounced);
			params.set('page', String(pageNum));
			params.set('pageSize', String(pageSize));
			try {
				const res = await apiFetch<ListResponse>(`/api/eventos?${params.toString()}`);
				items = res.items ?? [];
				total = res.total ?? 0;
			} catch {}
			loading = false;
			void created;
		} catch (e) {
			if (e instanceof ApiError) {
				if (e.status === 404) {
					duplicarError = 'Evento no encontrado (cross-tenant 404)';
					toast.error('Evento no encontrado');
				} else if (e.status === 409) {
					duplicarError = 'Slug ya existe, probá con otro';
					toast.error('Slug duplicado');
				} else if (e.status === 400 && e.details) {
					duplicarError = e.message;
					toast.error(e.message);
				} else {
					duplicarError = e.message;
					toast.error(e.message);
				}
			} else if (e instanceof Error) {
				duplicarError = e.message;
				toast.error(e.message);
			}
		} finally {
			duplicarSubmitting = false;
		}
	}

	function canDelete(ev: Evento): boolean {
		const est = getEventoEstado(ev);
		return est === 'borrador' || est === 'cancelado';
	}
	function openDeleteModal(ev: Evento) {
		if (!canDelete(ev)) {
			toast.error('Solo se puede eliminar en borrador o cancelado');
			return;
		}
		deleteTarget = ev;
		showDeleteModal = true;
	}
	async function handleDeleteConfirm() {
		if (!deleteTarget) return;
		const id = Number((deleteTarget as Record<string, unknown>)['id'] ?? deleteTarget.id);
		deleteSubmitting = true;
		try {
			await apiFetch<null>(`/api/eventos/${id}`, { method: 'DELETE' });
			toast.success('Evento eliminado');
			showDeleteModal = false;
			deleteTarget = null;
			// reload list
			loading = true;
			const params = new URLSearchParams();
			if (estadoFilter !== 'todos') params.set('estado', estadoFilter);
			if (buscarDebounced) params.set('buscar', buscarDebounced);
			// if last item on page deleted and now page empty, go prev page
			let targetPage = pageNum;
			if (items.length === 1 && pageNum > 1) targetPage = pageNum - 1;
			params.set('page', String(targetPage));
			params.set('pageSize', String(pageSize));
			const res = await apiFetch<ListResponse>(`/api/eventos?${params.toString()}`);
			items = res.items ?? [];
			total = res.total ?? 0;
			pageNum = res.page ?? targetPage;
			loading = false;
		} catch (e) {
			if (e instanceof ApiError) {
				if (e.status === 409) toast.error(`No se puede eliminar: ${e.message}`);
				else if (e.status === 404) toast.error('Evento no encontrado');
				else toast.error(e.message);
			} else if (e instanceof Error) toast.error(e.message);
			deleteSubmitting = false;
			showDeleteModal = false;
			return;
		} finally {
			deleteSubmitting = false;
		}
	}

	function toggleActionMenu(id: number) {
		actionMenuOpenId = actionMenuOpenId === id ? null : id;
	}
	function closeMenus() {
		actionMenuOpenId = null;
	}

	function goToPage(p: number) {
		if (p < 1 || p > totalPages) return;
		pageNum = p;
		window.scrollTo({ top: 0, behavior: 'smooth' });
	}

	// close menus on outside click
	function handleWindowClick(e: MouseEvent) {
		const target = e.target as HTMLElement;
		if (!target.closest('[data-action-menu]') && !target.closest('[data-action-trigger]')) {
			actionMenuOpenId = null;
		}
	}
</script>

<svelte:window onclick={handleWindowClick} />

<div class="space-y-6">
	<!-- Header editorial -->
	<div class="flex flex-col gap-4 sm:flex-row sm:items-end sm:justify-between">
		<div class="space-y-3">
			<div class="inline-flex items-center gap-2">
				<span class="h-[3px] w-8 bg-vermillion rounded-full"></span>
				<span class="text-[11px] tracking-[0.12em] uppercase font-medium text-stone"
					>Gestión · Eventos</span
				>
			</div>
			<h1
				class="font-serif text-[28px] sm:text-[32px] font-semibold tracking-[-0.02em] leading-none text-ink"
			>
				Eventos
			</h1>
			<p class="text-[13.5px] leading-6 text-stone max-w-[56ch]">
				Creá, filtrá y operá concursos en vivo. Estados <span class="text-ink font-medium"
					>borrador → programado → en preparación → en vivo → finalizado → archivado</span
				>
				y <span class="text-ink font-medium">cancelado</span>. Multi-tenant por JWT.
			</p>
		</div>
		<div class="flex items-center gap-3">
			<button
				type="button"
				onclick={openCreate}
				class="h-11 inline-flex items-center gap-2 rounded-[12px] bg-ink text-paper px-5 text-[13.5px] font-medium tracking-[-0.01em] shadow-[0_6px_18px_rgba(10,10,11,0.14)] hover:bg-ink-muted active:scale-[0.99] transition flex-shrink-0"
			>
				<span
					class="inline-flex h-6 w-6 items-center justify-center rounded-full bg-white/10 text-[14px] leading-none"
					>＋</span
				>
				Crear evento
			</button>
		</div>
	</div>

	<!-- Filters pill + search -->
	<div
		class="bg-white rounded-[16px] border border-border shadow-[0_1px_3px_rgba(10,10,11,0.06)] p-4 sm:p-5 space-y-4"
	>
		<div class="flex flex-col gap-4 lg:flex-row lg:items-center lg:justify-between">
			<!-- Estado pills -->
			<div class="flex items-center gap-2 overflow-x-auto pb-1 lg:pb-0 -mx-1 px-1 scrollbar-none">
				<span
					class="text-[11px] tracking-[0.08em] uppercase font-medium text-stone mr-1 flex-shrink-0"
					>Estado</span
				>
				{#each ESTADOS as opt (opt.value)}
					<button
						type="button"
						onclick={() => {
							estadoFilter = opt.value;
							pageNum = 1;
						}}
						class="h-8 inline-flex items-center rounded-full border px-3.5 text-[13px] font-medium whitespace-nowrap transition
							{estadoFilter === opt.value
							? 'bg-ink text-paper border-ink shadow-[0_2px_8px_rgba(10,10,11,0.12)]'
							: 'bg-paper-soft text-stone border-border hover:border-stone-light hover:text-ink'}"
					>
						{opt.label}
					</button>
				{/each}
			</div>

			<!-- Buscar + select fallback for mobile -->
			<div class="flex items-center gap-3 w-full lg:w-auto lg:min-w-[320px]">
				<div class="relative flex-1">
					<span class="absolute left-3 top-1/2 -translate-y-1/2 text-stone/60" aria-hidden="true">
						<svg
							width="16"
							height="16"
							viewBox="0 0 24 24"
							fill="none"
							stroke="currentColor"
							stroke-width="1.6"><circle cx="11" cy="11" r="7" /><path d="M20 20l-3.5-3.5" /></svg
						>
					</span>
					<input
						type="search"
						bind:value={buscarInput}
						placeholder="Buscar por nombre…"
						class="w-full h-10 rounded-[12px] border border-border bg-paper-soft pl-9 pr-9 text-[14px] text-ink placeholder:text-stone/60 outline-none transition focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10"
						aria-label="Buscar eventos"
					/>
					{#if buscarInput}
						<button
							type="button"
							onclick={() => {
								buscarInput = '';
								buscarDebounced = '';
								pageNum = 1;
							}}
							class="absolute right-2 top-1/2 -translate-y-1/2 h-7 w-7 inline-flex items-center justify-center rounded-full text-stone hover:bg-ink/5 hover:text-ink transition"
							aria-label="Limpiar búsqueda"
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
					{/if}
				</div>
				<!-- native select for estado also (accessibility) -->
				<select
					bind:value={estadoFilter}
					onchange={() => (pageNum = 1)}
					class="hidden sm:block h-10 rounded-[12px] border border-border bg-white px-3 text-[13px] text-ink outline-none focus:border-vermillion focus:ring-4 focus:ring-vermillion/10"
					aria-label="Filtrar por estado"
				>
					{#each ESTADOS as opt (opt.value)}<option value={opt.value}>{opt.label}</option>{/each}
				</select>
			</div>
		</div>

		<div
			class="flex items-center justify-between text-[12px] text-stone border-t border-border/60 pt-3"
		>
			<span>
				{#if loading}Buscando…{:else}{total} evento{total !== 1 ? 's' : ''} · página {pageNum} / {totalPages}{/if}
			</span>
			<span class="hidden sm:inline-flex items-center gap-2">
				<span class="h-1.5 w-1.5 rounded-full bg-forest animate-pulse"></span>
				URL-synced — ?estado={estadoFilter}&buscar={buscarDebounced || '—'}&page={pageNum}
			</span>
		</div>
	</div>

	<!-- Content -->
	{#if loading}
		<!-- Skeleton -->
		<div class="bg-white rounded-[16px] border border-border overflow-hidden">
			<div class="h-12 bg-paper-soft border-b border-border animate-pulse"></div>
			<div class="divide-y divide-border/60">
				{#each Array(5) as _, i (i)}
					<div class="flex items-center gap-4 px-5 py-4 animate-pulse">
						<div class="h-10 w-10 rounded-[10px] bg-border/60"></div>
						<div class="flex-1 space-y-2">
							<div class="h-4 w-48 bg-border/60 rounded"></div>
							<div class="h-3 w-32 bg-border/40 rounded"></div>
						</div>
						<div class="hidden sm:block h-6 w-20 bg-border/40 rounded-full"></div>
						<div class="h-8 w-24 bg-border/40 rounded-[10px]"></div>
					</div>
				{/each}
			</div>
		</div>
	{:else if errorMsg && items.length === 0}
		<div class="bg-white rounded-[16px] border border-vermillion/20 p-8 text-center">
			<p class="text-[14px] text-vermillion font-medium">{errorMsg}</p>
			<button
				type="button"
				onclick={() => {
					loading = true;
					errorMsg = null;
					pageNum = 1;
				}}
				class="mt-4 h-10 rounded-[12px] border border-border bg-white px-5 text-[13px] font-medium text-ink hover:bg-paper-soft transition"
				>Reintentar</button
			>
		</div>
	{:else if items.length === 0}
		<!-- Empty state -->
		<div
			class="bg-white rounded-[20px] border border-border shadow-[0_1px_3px_rgba(10,10,11,0.06)] overflow-hidden text-center"
		>
			<div class="h-[3px] w-full bg-vermillion"></div>
			<div class="px-6 sm:px-10 py-12 sm:py-14">
				<div
					class="mx-auto inline-flex h-16 w-16 items-center justify-center rounded-[16px] bg-paper-soft border border-border text-ink"
					aria-hidden="true"
				>
					<span class="font-serif text-[28px] leading-none">◈</span>
				</div>
				<h3
					class="mt-5 font-serif text-[22px] font-semibold tracking-[-0.015em] text-ink leading-none"
				>
					No hay eventos
				</h3>
				<p class="mt-3 text-[13.5px] leading-6 text-stone max-w-[46ch] mx-auto">
					{#if buscarDebounced || estadoFilter !== 'todos'}
						No se encontraron eventos con los filtros actuales. Probá limpiar búsqueda o cambiar el
						estado.
					{:else}
						Todavía no creaste ningún concurso. Creá tu primer evento para comenzar a preparar
						preguntas y catálogo.
					{/if}
				</p>
				<div class="mt-7 flex flex-col sm:flex-row items-center justify-center gap-3">
					<button
						type="button"
						onclick={openCreate}
						class="h-11 inline-flex items-center gap-2 rounded-[12px] bg-ink text-paper px-6 text-[13.5px] font-medium shadow-[0_6px_18px_rgba(10,10,11,0.14)] hover:bg-ink-muted transition"
					>
						<span
							class="h-6 w-6 inline-flex items-center justify-center rounded-full bg-white/10 text-[14px]"
							>＋</span
						>
						Crear tu primer evento
					</button>
					{#if buscarDebounced || estadoFilter !== 'todos'}
						<button
							type="button"
							onclick={() => {
								estadoFilter = 'todos';
								buscarInput = '';
								buscarDebounced = '';
								pageNum = 1;
							}}
							class="h-11 rounded-[12px] border border-border bg-white px-6 text-[13px] font-medium text-ink hover:bg-paper-soft transition"
							>Limpiar filtros</button
						>
					{/if}
				</div>
				<div
					class="mt-8 mx-auto max-w-[520px] grid grid-cols-1 sm:grid-cols-3 gap-3 text-left"
					aria-hidden="true"
				>
					{#each ['Nombre y slug únicos', 'Fecha futura y duración', '15–20 preguntas'] as tip (tip)}
						<div class="rounded-[12px] border border-border bg-paper-soft/50 px-3.5 py-3">
							<p class="text-[12px] font-medium text-ink leading-4">{tip}</p>
							<p class="text-[11px] text-stone mt-1">Requerido para programar</p>
						</div>
					{/each}
				</div>
			</div>
		</div>
	{:else}
		<!-- Table / Card hybrid -->
		<div
			class="bg-white rounded-[16px] border border-border shadow-[0_1px_3px_rgba(10,10,11,0.06)] overflow-hidden"
		>
			<!-- Desktop table -->
			<div class="hidden md:block overflow-x-auto">
				<table class="w-full text-left border-collapse">
					<thead>
						<tr class="bg-paper-soft/60 border-b border-border">
							<th class="px-5 py-3 text-[11px] tracking-[0.08em] uppercase font-medium text-stone"
								>Evento</th
							>
							<th class="px-4 py-3 text-[11px] tracking-[0.08em] uppercase font-medium text-stone"
								>Fecha</th
							>
							<th class="px-4 py-3 text-[11px] tracking-[0.08em] uppercase font-medium text-stone"
								>Estado</th
							>
							<th class="px-4 py-3 text-[11px] tracking-[0.08em] uppercase font-medium text-stone"
								>Catálogo</th
							>
							<th
								class="px-5 py-3 text-[11px] tracking-[0.08em] uppercase font-medium text-stone text-right"
								>Acciones</th
							>
						</tr>
					</thead>
					<tbody class="divide-y divide-border/60">
						{#each items as ev (Number((ev as Record<string, unknown>)['id'] ?? ev.id))}
							{@const est = getEventoEstado(ev)}
							{@const badge = estadoBadge(est)}
							<tr class="hover:bg-paper-soft/40 transition">
								<td class="px-5 py-4">
									<div class="flex items-center gap-3">
										<span
											class="h-9 w-9 rounded-[10px] bg-ink text-paper inline-flex items-center justify-center font-serif text-[13px] font-bold flex-shrink-0"
											aria-hidden="true">◈</span
										>
										<div class="min-w-0">
											<p class="text-[13.5px] font-medium leading-4 text-ink truncate max-w-[22ch]">
												{getEventoNombre(ev)}
											</p>
											<p class="text-[11px] font-mono text-stone truncate max-w-[28ch] mt-1">
												{getEventoSlug(ev)} · #{Number(
													(ev as Record<string, unknown>)['id'] ?? ev.id
												)}
											</p>
										</div>
									</div>
								</td>
								<td class="px-4 py-4 whitespace-nowrap">
									<p class="text-[12.5px] text-ink leading-4">{formatFecha(getEventoFecha(ev))}</p>
									<p class="text-[11px] text-stone">
										{(() => {
											const seg = Number(
												(ev as Record<string, unknown>)['duracionSegundos'] ??
													(ev as Record<string, unknown>)['duracion_segundos'] ??
													(ev as Record<string, unknown>)['DuracionSegundos'] ??
													0
											);
											return seg ? `${Math.round(seg / 60)} min` : '—';
										})()} · {String(
											(ev as Record<string, unknown>)['cantidadPreguntas'] ??
												(ev as Record<string, unknown>)['cantidad_preguntas'] ??
												(ev as Record<string, unknown>)['CantidadPreguntas'] ??
												'—'
										)} preg
									</p>
								</td>
								<td class="px-4 py-4 whitespace-nowrap">
									<span
										class="inline-flex items-center gap-1.5 rounded-full border px-2.5 py-1 text-[11px] font-medium tracking-[0.04em] uppercase {badge.bg} {badge.border} {badge.text}"
									>
										<span
											class="h-1.5 w-1.5 rounded-full {badge.dot} {est === 'en_vivo'
												? 'animate-pulse'
												: ''}"
										></span>
										{humanEstado(est)}
									</span>
								</td>
								<td class="px-4 py-4 whitespace-nowrap">
									{#if (ev as Record<string, unknown>)['catalogo_habilitado'] ?? (ev as Record<string, unknown>)['catalogoHabilitado'] ?? (ev as Record<string, unknown>)['CatalogoHabilitado']}
										<span
											class="inline-flex items-center rounded-full bg-forest/10 border border-forest/20 px-2.5 py-1 text-[11px] font-medium text-forest"
											>ON</span
										>
									{:else}
										<span
											class="inline-flex items-center rounded-full bg-white border border-border px-2.5 py-1 text-[11px] font-medium text-stone"
											>OFF</span
										>
									{/if}
								</td>
								<td class="px-5 py-4">
									<div class="flex items-center justify-end gap-1.5">
										<button
											type="button"
											onclick={() => openEdit(ev)}
											class="h-8 rounded-[10px] border border-border bg-white px-3 text-[12px] font-medium text-ink hover:bg-paper-soft transition"
											>Editar</button
										>
										<div class="relative" data-action-menu>
											<button
												type="button"
												data-action-trigger
												onclick={() =>
													toggleActionMenu(Number((ev as Record<string, unknown>)['id'] ?? ev.id))}
												class="h-8 w-8 inline-flex items-center justify-center rounded-[10px] border border-border bg-white text-ink hover:bg-paper-soft transition"
												aria-label="Más acciones"
												aria-expanded={actionMenuOpenId ===
													Number((ev as Record<string, unknown>)['id'] ?? ev.id)}
											>
												<svg
													width="14"
													height="14"
													viewBox="0 0 24 24"
													fill="none"
													stroke="currentColor"
													stroke-width="1.8"
													><circle cx="12" cy="12" r="1" /><circle cx="19" cy="12" r="1" /><circle
														cx="5"
														cy="12"
														r="1"
													/></svg
												>
											</button>
											{#if actionMenuOpenId === Number((ev as Record<string, unknown>)['id'] ?? ev.id)}
												<div
													class="absolute right-0 top-10 z-20 w-[220px] rounded-[14px] border border-border bg-white shadow-[0_12px_32px_rgba(10,10,11,0.12)] overflow-hidden py-1"
													role="menu"
												>
													<button
														type="button"
														role="menuitem"
														onclick={() => {
															closeMenus();
															openEstadoModal(ev);
														}}
														class="w-full text-left px-4 py-2.5 text-[13px] text-ink hover:bg-paper-soft transition flex items-center gap-2"
													>
														<span
															class="h-6 w-6 rounded-full bg-indigo-soft text-indigo inline-flex items-center justify-center text-[11px]"
															>↻</span
														>
														Cambiar estado
													</button>
													<button
														type="button"
														role="menuitem"
														onclick={() => {
															closeMenus();
															openDuplicarModal(ev);
														}}
														class="w-full text-left px-4 py-2.5 text-[13px] text-ink hover:bg-paper-soft transition flex items-center gap-2"
													>
														<span
															class="h-6 w-6 rounded-full bg-paper-soft border border-border inline-flex items-center justify-center text-[11px]"
															>⧉</span
														>
														Duplicar
													</button>
													<button
														type="button"
														role="menuitem"
														onclick={() => {
															closeMenus();
															openDeleteModal(ev);
														}}
														disabled={!canDelete(ev)}
														class="w-full text-left px-4 py-2.5 text-[13px] hover:bg-paper-soft transition flex items-center gap-2 {canDelete(
															ev
														)
															? 'text-vermillion'
															: 'text-stone/50 cursor-not-allowed'}"
														title={canDelete(ev) ? '' : 'Solo borrador / cancelado'}
													>
														<span
															class="h-6 w-6 rounded-full inline-flex items-center justify-center text-[11px] {canDelete(
																ev
															)
																? 'bg-vermillion/10 text-vermillion'
																: 'bg-border/30 text-stone/40'}">✕</span
														>
														Eliminar
													</button>
													<div class="my-1 h-px bg-border/60"></div>
													<a
														href={`/admin/eventos/${Number((ev as Record<string, unknown>)['id'] ?? ev.id)}/preparacion`}
														class="block px-4 py-2.5 text-[13px] text-stone hover:bg-paper-soft hover:text-ink transition"
														>Preparación</a
													>
													<a
														href={`/admin/eventos/${Number((ev as Record<string, unknown>)['id'] ?? ev.id)}/operacion`}
														class="block px-4 py-2.5 text-[13px] text-stone hover:bg-paper-soft hover:text-ink transition"
														>Operación</a
													>
													<a
														href={`/admin/eventos/${Number((ev as Record<string, unknown>)['id'] ?? ev.id)}/resultado`}
														class="block px-4 py-2.5 text-[13px] text-stone hover:bg-paper-soft hover:text-ink transition"
														>Resultado</a
													>
												</div>
											{/if}
										</div>
									</div>
								</td>
							</tr>
						{/each}
					</tbody>
				</table>
			</div>

			<!-- Mobile cards -->
			<div class="md:hidden divide-y divide-border/60">
				{#each items as ev (Number((ev as Record<string, unknown>)['id'] ?? ev.id))}
					{@const est = getEventoEstado(ev)}
					{@const badge = estadoBadge(est)}
					<div class="p-4 space-y-3">
						<div class="flex items-start justify-between gap-3">
							<div class="flex gap-3 min-w-0">
								<span
									class="h-9 w-9 rounded-[10px] bg-ink text-paper inline-flex items-center justify-center font-serif text-[13px] font-bold flex-shrink-0"
									>◈</span
								>
								<div class="min-w-0">
									<p class="text-[14px] font-medium leading-4 text-ink truncate">
										{getEventoNombre(ev)}
									</p>
									<p class="text-[11px] font-mono text-stone truncate mt-1">{getEventoSlug(ev)}</p>
									<p class="text-[11px] text-stone mt-1">{formatFecha(getEventoFecha(ev))}</p>
								</div>
							</div>
							<span
								class="inline-flex items-center gap-1.5 rounded-full border px-2.5 py-1 text-[10px] font-medium tracking-[0.06em] uppercase flex-shrink-0 {badge.bg} {badge.border} {badge.text}"
							>
								<span
									class="h-1.5 w-1.5 rounded-full {badge.dot} {est === 'en_vivo'
										? 'animate-pulse'
										: ''}"
								></span>
								{humanEstado(est)}
							</span>
						</div>
						<div class="flex flex-wrap gap-2">
							<button
								type="button"
								onclick={() => openEdit(ev)}
								class="h-9 flex-1 rounded-[12px] border border-border bg-white px-3 text-[13px] font-medium text-ink hover:bg-paper-soft transition"
								>Editar</button
							>
							<button
								type="button"
								onclick={() => openEstadoModal(ev)}
								class="h-9 flex-1 rounded-[12px] border border-border bg-white px-3 text-[13px] font-medium text-ink hover:bg-paper-soft transition"
								>Estado</button
							>
							<button
								type="button"
								onclick={() => openDuplicarModal(ev)}
								class="h-9 rounded-[12px] border border-border bg-white px-3 text-[13px] font-medium text-ink hover:bg-paper-soft transition"
								>Duplicar</button
							>
							<button
								type="button"
								onclick={() => openDeleteModal(ev)}
								disabled={!canDelete(ev)}
								class="h-9 rounded-[12px] border px-3 text-[13px] font-medium transition {canDelete(
									ev
								)
									? 'border-vermillion/20 bg-vermillion/[0.06] text-vermillion hover:bg-vermillion/10'
									: 'border-border bg-white text-stone/40 cursor-not-allowed'}">Eliminar</button
							>
						</div>
						<div class="flex gap-2 text-[11px]">
							<a
								href={`/admin/eventos/${Number((ev as Record<string, unknown>)['id'] ?? ev.id)}/preparacion`}
								class="flex-1 text-center rounded-full border border-border bg-paper-soft py-2 font-medium text-stone hover:text-ink transition"
								>Preparación</a
							>
							<a
								href={`/admin/eventos/${Number((ev as Record<string, unknown>)['id'] ?? ev.id)}/operacion`}
								class="flex-1 text-center rounded-full border border-border bg-paper-soft py-2 font-medium text-stone hover:text-ink transition"
								>Operación</a
							>
							<a
								href={`/admin/eventos/${Number((ev as Record<string, unknown>)['id'] ?? ev.id)}/resultado`}
								class="flex-1 text-center rounded-full border border-border bg-paper-soft py-2 font-medium text-stone hover:text-ink transition"
								>Resultado</a
							>
						</div>
					</div>
				{/each}
			</div>

			<!-- Pagination -->
			<div
				class="flex flex-col sm:flex-row items-center justify-between gap-4 px-4 sm:px-5 py-4 bg-paper-soft/40 border-t border-border"
			>
				<p class="text-[12px] text-stone">
					Mostrando {(pageNum - 1) * pageSize + 1}–{Math.min(pageNum * pageSize, total)} de {total}
				</p>
				<div class="flex items-center gap-2">
					<button
						type="button"
						onclick={() => goToPage(pageNum - 1)}
						disabled={pageNum <= 1}
						class="h-9 rounded-[12px] border border-border bg-white px-3.5 text-[13px] font-medium text-ink hover:bg-paper-soft transition disabled:opacity-40 disabled:cursor-not-allowed"
						>Anterior</button
					>
					<div class="hidden sm:flex items-center gap-1.5">
						{#each paginationNumbers() as n (String(n) + Math.random())}
							{#if n === -1}
								<span class="px-2 text-stone">…</span>
							{:else}
								<button
									type="button"
									onclick={() => goToPage(n)}
									class="h-9 min-w-9 rounded-[10px] border text-[13px] font-medium transition {n ===
									pageNum
										? 'bg-ink text-paper border-ink shadow'
										: 'bg-white border-border text-ink hover:bg-paper-soft'}"
									aria-current={n === pageNum ? 'page' : undefined}
								>
									{n}
								</button>
							{/if}
						{/each}
					</div>
					<span class="sm:hidden text-[12px] text-stone font-medium">{pageNum} / {totalPages}</span>
					<button
						type="button"
						onclick={() => goToPage(pageNum + 1)}
						disabled={pageNum >= totalPages}
						class="h-9 rounded-[12px] border border-border bg-white px-3.5 text-[13px] font-medium text-ink hover:bg-paper-soft transition disabled:opacity-40 disabled:cursor-not-allowed"
						>Siguiente</button
					>
				</div>
			</div>
		</div>
	{/if}

	<!-- Helper note -->
	<p class="text-[11px] leading-4 text-stone/70 text-center">
		Transiciones válidas <span class="font-mono text-ink-muted"
			>borrador → programado → en_preparacion → en_vivo → finalizado → archivado</span
		> y cancelado desde programado / en_preparacion / en_vivo. Duplicar no copia participantes. Eliminar
		solo borrador / cancelado.
	</p>
</div>

<!-- EventoForm overlay -->
{#if showForm}
	<EventoForm
		evento={editingEvento as unknown as Record<string, unknown>}
		onSave={handleFormSave}
		onCancel={handleFormCancel}
	/>
{/if}

<!-- Cambiar estado modal -->
{#if showEstadoModal && estadoTarget}
	<div
		class="fixed inset-0 z-[72] flex items-center justify-center p-4"
		role="dialog"
		aria-modal="true"
	>
		<button
			type="button"
			class="absolute inset-0 bg-ink/60 backdrop-blur-[2px]"
			onclick={() => (showEstadoModal = false)}
			aria-label="Cerrar"
			tabindex="-1"
		></button>
		<div
			class="relative w-full max-w-[440px] rounded-[18px] bg-white border border-border shadow-[0_20px_60px_rgba(10,10,11,0.22)] overflow-hidden"
		>
			<div class="h-[3px] w-full bg-indigo"></div>
			<div class="px-7 py-7">
				<h2 class="font-serif text-[18px] font-semibold tracking-[-0.015em] text-ink">
					Cambiar estado
				</h2>
				<p class="mt-1 text-[13px] leading-5 text-stone">
					Evento <span class="font-medium text-ink">{getEventoNombre(estadoTarget)}</span> — actual
					<span class="font-medium text-ink">{humanEstado(getEventoEstado(estadoTarget))}</span>
				</p>
				<div class="mt-5 space-y-2">
					<label
						for="estado-select"
						class="text-[11px] font-medium tracking-[0.08em] uppercase text-ink-muted"
						>Nuevo estado</label
					>
					<select
						id="estado-select"
						bind:value={selectedEstado}
						class="w-full h-11 rounded-[12px] border border-border bg-paper-soft px-3 text-[14px] text-ink outline-none focus:bg-white focus:border-indigo focus:ring-4 focus:ring-indigo/10"
					>
						{#each ESTADOS_PATCH as st (st)}
							<option value={st} disabled={st === getEventoEstado(estadoTarget)}
								>{humanEstado(st)}</option
							>
						{/each}
					</select>
					<p class="text-[11px] text-stone leading-4">
						Validación server-side: transiciones admin.md. Ej: <span class="font-mono"
							>borrador→programado OK</span
						>, <span class="font-mono">borrador→en_vivo 400</span>.
					</p>
				</div>
				<div class="mt-7 flex items-center justify-end gap-3">
					<button
						type="button"
						onclick={() => (showEstadoModal = false)}
						disabled={estadoSubmitting}
						class="h-10 rounded-[12px] border border-border bg-white px-5 text-[13px] font-medium text-ink hover:bg-paper-soft transition disabled:opacity-60"
						>Cancelar</button
					>
					<button
						type="button"
						onclick={handleCambiarEstado}
						disabled={estadoSubmitting}
						class="h-10 rounded-[12px] bg-indigo text-white px-5 text-[13px] font-medium shadow-[0_4px_14px_rgba(45,58,78,0.18)] hover:bg-indigo/90 transition inline-flex items-center gap-2 disabled:opacity-60"
					>
						{#if estadoSubmitting}
							<svg class="animate-spin h-4 w-4" viewBox="0 0 24 24" fill="none"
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
						{/if}
						Cambiar estado
					</button>
				</div>
			</div>
		</div>
	</div>
{/if}

<!-- Duplicar modal -->
{#if showDuplicarModal && duplicarTarget}
	<div
		class="fixed inset-0 z-[72] flex items-center justify-center p-4"
		role="dialog"
		aria-modal="true"
	>
		<button
			type="button"
			class="absolute inset-0 bg-ink/60 backdrop-blur-[2px]"
			onclick={() => (showDuplicarModal = false)}
			aria-label="Cerrar"
			tabindex="-1"
		></button>
		<div
			class="relative w-full max-w-[440px] rounded-[18px] bg-white border border-border shadow-[0_20px_60px_rgba(10,10,11,0.22)] overflow-hidden"
		>
			<div class="h-[3px] w-full bg-ink"></div>
			<div class="px-7 py-7">
				<h2 class="font-serif text-[18px] font-semibold tracking-[-0.015em] text-ink">
					Duplicar evento
				</h2>
				<p class="mt-1 text-[13px] leading-5 text-stone">
					Se copiará <span class="font-medium text-ink">{getEventoNombre(duplicarTarget)}</span> con nuevo
					slug, sin participantes ni respuestas, en estado borrador.
				</p>
				<div class="mt-5 space-y-2">
					<label
						for="dup-slug"
						class="text-[11px] font-medium tracking-[0.08em] uppercase text-ink-muted"
						>Nuevo slug *</label
					>
					<input
						id="dup-slug"
						type="text"
						bind:value={nuevoSlug}
						placeholder="navidad-2026-copia"
						class="w-full h-11 rounded-[12px] border bg-paper-soft px-4 font-mono text-[14px] text-ink placeholder:text-stone/60 outline-none transition focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 {duplicarError
							? 'border-vermillion bg-vermillion/[0.04]'
							: 'border-border'}"
					/>
					{#if duplicarError}<p class="text-[12px] text-vermillion leading-4">
							{duplicarError}
						</p>{/if}
					<p class="text-[11px] text-stone">
						Se hará GET /eventos/{Number(
							(duplicarTarget as Record<string, unknown>)['id'] ?? duplicarTarget.id
						)} → POST /eventos con slug nuevo.
					</p>
				</div>
				<div class="mt-7 flex items-center justify-end gap-3">
					<button
						type="button"
						onclick={() => (showDuplicarModal = false)}
						disabled={duplicarSubmitting}
						class="h-10 rounded-[12px] border border-border bg-white px-5 text-[13px] font-medium text-ink hover:bg-paper-soft transition disabled:opacity-60"
						>Cancelar</button
					>
					<button
						type="button"
						onclick={handleDuplicar}
						disabled={duplicarSubmitting}
						class="h-10 rounded-[12px] bg-ink text-white px-5 text-[13px] font-medium shadow-[0_4px_14px_rgba(10,10,11,0.18)] hover:bg-ink-muted transition inline-flex items-center gap-2 disabled:opacity-60"
					>
						{#if duplicarSubmitting}
							<svg class="animate-spin h-4 w-4" viewBox="0 0 24 24" fill="none"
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
						{/if}
						Duplicar
					</button>
				</div>
			</div>
		</div>
	</div>
{/if}

<!-- Eliminar confirm -->
<Modal
	open={showDeleteModal}
	title="¿Eliminar evento?"
	message={deleteTarget
		? `Se eliminará "${getEventoNombre(deleteTarget)}" (${getEventoSlug(deleteTarget)}). Solo permitido en borrador / cancelado. Esta acción no se puede deshacer.`
		: 'Confirmar eliminación'}
	confirmText={deleteSubmitting ? 'Eliminando…' : 'Eliminar'}
	cancelText="Cancelar"
	variant="danger"
	onConfirm={handleDeleteConfirm}
	onCancel={() => {
		showDeleteModal = false;
		deleteTarget = null;
	}}
/>

<style>
	.scrollbar-none::-webkit-scrollbar {
		display: none;
	}
	.scrollbar-none {
		-ms-overflow-style: none;
		scrollbar-width: none;
	}
</style>
