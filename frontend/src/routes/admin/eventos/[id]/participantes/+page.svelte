<script lang="ts">
	import { apiFetch, ApiError, getToken } from '../../../../../lib/api';
	import { toast } from '../../../../../lib/stores/toast.svelte';
	import { PUBLIC_API_URL } from '$app/env/public';
	import {
		getEventoId,
		estadoBadge,
		truncarCodigo,
		formatFecha
	} from '../../../../../lib/utils/evento';
	import { getStrField, getBoolField } from '../../../../../lib/utils/normalize';
	import { exportCsvViaFetch, generateParticipantesCsv } from '../../../../../lib/utils/csv';
	import {
		paginationNumbers as paginationNumbersUtil,
		getPaginationRange
	} from '../../../../../lib/utils/pagination';

	type Evento = {
		id: number;
		nombre: string;
		slug: string;
		estado: string;
		[key: string]: unknown;
	};

	type ParticipanteItem = {
		id: number;
		eventoId?: number;
		evento_id?: number;
		nombre: string;
		email: string;
		telefono?: string | null;
		consentimientoComercial?: boolean;
		consentimiento_comercial?: boolean;
		ConsentimientoComercial?: boolean;
		codigoAcceso?: string;
		codigo_acceso?: string;
		CodigoAcceso?: string;
		createdAt?: string;
		created_at?: string;
		CreatedAt?: string;
		[key: string]: unknown;
	};

	type ListResponse = {
		items: ParticipanteItem[];
		total: number;
		page: number;
		pageSize: number;
	};

	function getCodigo(p: ParticipanteItem): string | null {
		const raw = p as Record<string, unknown>;
		const c = getStrField(raw, 'codigoAcceso', 'codigo_acceso', 'CodigoAcceso', 'Codigo_acceso');
		return c ? c : null;
	}

	function getNombre(p: ParticipanteItem): string {
		return getStrField(p as Record<string, unknown>, 'nombre', 'Nombre');
	}
	function getEmail(p: ParticipanteItem): string {
		return getStrField(p as Record<string, unknown>, 'email', 'Email');
	}
	function getTelefono(p: ParticipanteItem): string | null {
		const v = getStrField(p as Record<string, unknown>, 'telefono', 'Telefono');
		return v ? v : null;
	}
	function getConsentimiento(p: ParticipanteItem): boolean {
		return (
			getBoolField(
				p as Record<string, unknown>,
				'consentimientoComercial',
				'consentimiento_comercial',
				'ConsentimientoComercial'
			) ?? false
		);
	}
	function getCreatedAt(p: ParticipanteItem): string {
		return getStrField(p as Record<string, unknown>, 'createdAt', 'created_at', 'CreatedAt');
	}

	let eventoId = $state(0);
	let evento = $state<Evento | null>(null);
	let eventoLoading = $state(true);
	let eventoError = $state<string | null>(null);

	let items = $state<ParticipanteItem[]>([]);
	let total = $state(0);
	let page = $state(1);
	const pageSize = 10;
	let loading = $state(false);
	let errorMsg = $state<string | null>(null);

	let buscarInput = $state('');
	let buscarDebounced = $state('');
	let consentimientoFiltro = $state(''); // '', 'true', 'false'
	let exporting = $state(false);

	let totalPages = $derived(Math.max(1, Math.ceil(total / pageSize)));

	// debounce buscar
	let debounceTimer: ReturnType<typeof setTimeout> | null = null;
	$effect(() => {
		const val = buscarInput;
		if (debounceTimer) clearTimeout(debounceTimer);
		debounceTimer = setTimeout(() => {
			if (val !== buscarDebounced) {
				buscarDebounced = val.trim();
				page = 1;
				void loadParticipantes();
			}
		}, 350);
		return () => {
			if (debounceTimer) clearTimeout(debounceTimer);
		};
	});

	$effect(() => {
		if (typeof window !== 'undefined') {
			const id = getEventoId();
			if (id && id !== eventoId) {
				eventoId = id;
				void loadEvento();
				void loadParticipantes();
			} else if (id && eventoId === 0) {
				eventoId = id;
				void loadEvento();
				void loadParticipantes();
			}
		}
	});

	$effect(() => {
		if (eventoId === 0 && typeof window !== 'undefined') {
			const id = getEventoId();
			if (id > 0) {
				eventoId = id;
				void loadEvento();
				void loadParticipantes();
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
				estado: String(
					(data['estado'] as string) ?? (data['Estado'] as string) ?? 'borrador'
				).toLowerCase(),
				...data
			} as Evento;
			// normalize estado if numeric
			if (typeof ev.estado === 'number') {
				const map: Record<number, string> = {
					0: 'borrador',
					1: 'programado',
					2: 'en_preparacion',
					3: 'en_vivo',
					4: 'finalizado',
					5: 'archivado',
					6: 'cancelado'
				};
				ev.estado = map[ev.estado as unknown as number] ?? String(ev.estado);
			} else {
				ev.estado = String(ev.estado).toLowerCase();
			}
			evento = ev;
		} catch (err: unknown) {
			if (err instanceof ApiError) {
				if (err.status === 404) eventoError = 'Evento no encontrado';
				else eventoError = err.message;
			} else {
				eventoError = 'Error al cargar evento';
			}
		} finally {
			eventoLoading = false;
		}
	}

	async function loadParticipantes(): Promise<void> {
		if (!eventoId) return;
		loading = true;
		errorMsg = null;
		try {
			const params = new URLSearchParams();
			if (buscarDebounced) params.set('buscar', buscarDebounced);
			if (consentimientoFiltro) params.set('consentimiento_comercial', consentimientoFiltro);
			params.set('page', String(page));
			params.set('pageSize', String(pageSize));
			const data = await apiFetch<Record<string, unknown>>(
				`/api/eventos/${eventoId}/participantes?${params.toString()}`
			);
			// normalize response: may be camelCase or Pascal or snake
			const rawItems =
				(data['items'] as unknown[]) ??
				(data['Items'] as unknown[]) ??
				(data['participantes'] as unknown[]) ??
				[];
			const t = (data['total'] as number) ?? (data['Total'] as number) ?? rawItems.length;
			const p = (data['page'] as number) ?? (data['Page'] as number) ?? page;
			const ps =
				(data['pageSize'] as number) ??
				(data['page_size'] as number) ??
				(data['PageSize'] as number) ??
				pageSize;
			items = (rawItems as ParticipanteItem[]).map((raw) => {
				const r = raw as Record<string, unknown>;
				// ensure fields are normalized but keep original for helper
				return {
					id: (r['id'] as number) ?? (r['Id'] as number) ?? 0,
					nombre: (r['nombre'] as string) ?? (r['Nombre'] as string) ?? '',
					email: (r['email'] as string) ?? (r['Email'] as string) ?? '',
					telefono: (r['telefono'] as string) ?? (r['Telefono'] as string) ?? null,
					consentimiento_comercial:
						(r['consentimientoComercial'] as boolean) ??
						(r['consentimiento_comercial'] as boolean) ??
						(r['ConsentimientoComercial'] as boolean) ??
						false,
					codigo_acceso:
						(r['codigoAcceso'] as string) ??
						(r['codigo_acceso'] as string) ??
						(r['CodigoAcceso'] as string) ??
						null,
					created_at:
						(r['createdAt'] as string) ??
						(r['created_at'] as string) ??
						(r['CreatedAt'] as string) ??
						'',
					...r
				} as unknown as ParticipanteItem;
			});
			total = t;
			// sync page if backend corrected
			if (p && p !== page) page = p;
			void ps;
		} catch (err: unknown) {
			if (err instanceof ApiError) {
				if (err.status === 404) {
					errorMsg = 'Evento no encontrado';
					items = [];
					total = 0;
				} else {
					errorMsg = err.message;
					toast.error(err.message);
				}
			} else if (err instanceof Error) {
				errorMsg = err.message;
				toast.error(err.message);
			} else {
				errorMsg = 'Error al cargar participantes';
			}
		} finally {
			loading = false;
		}
	}

	function onConsentimientoChange(e: Event) {
		consentimientoFiltro = (e.target as HTMLSelectElement).value;
		page = 1;
		void loadParticipantes();
	}

	function clearFilters() {
		buscarInput = '';
		buscarDebounced = '';
		consentimientoFiltro = '';
		page = 1;
		void loadParticipantes();
	}

	function goPrev() {
		if (page > 1) {
			page -= 1;
			void loadParticipantes();
		}
	}
	function goNext() {
		if (page < totalPages) {
			page += 1;
			void loadParticipantes();
		}
	}
	function goPage(n: number) {
		if (n < 1 || n > totalPages) return;
		page = n;
		void loadParticipantes();
	}

	let paginationRange = $derived(getPaginationRange(page, pageSize, total));

	function paginationNumbers(): number[] {
		return paginationNumbersUtil(page, totalPages);
	}

	async function handleLocalFallback(): Promise<void> {
		let allItems = [...items];
		if (total > items.length) {
			try {
				const paramsAll = new URLSearchParams();
				if (buscarDebounced) paramsAll.set('buscar', buscarDebounced);
				if (consentimientoFiltro) paramsAll.set('consentimiento_comercial', consentimientoFiltro);
				paramsAll.set('page', '1');
				paramsAll.set('pageSize', String(Math.min(total, 100)));
				const dataAll = await apiFetch<Record<string, unknown>>(
					`/api/eventos/${eventoId}/participantes?${paramsAll.toString()}`
				);
				const rawAll = (dataAll['items'] as unknown[]) ?? (dataAll['Items'] as unknown[]) ?? [];
				allItems = rawAll as ParticipanteItem[];
			} catch {}
		}
		generateParticipantesCsv(
			allItems as unknown as Record<string, unknown>[] as Parameters<
				typeof generateParticipantesCsv
			>[0],
			eventoId
		);
		toast.success('Exportado (local)');
	}

	async function handleExport(): Promise<void> {
		if (!eventoId) return;
		exporting = true;
		try {
			const url = `${PUBLIC_API_URL}/api/eventos/${eventoId}/participantes/export?format=csv`;
			await exportCsvViaFetch(url, getToken(), `participantes-${eventoId}.csv`);
			toast.success('Exportado');
		} catch (err: unknown) {
			const status = (err as { status?: number })?.status;
			if (status === 404) {
				if (items.length > 0 && !eventoError) {
					toast.info('Endpoint export no disponible, generando CSV local');
					await handleLocalFallback();
					return;
				}
				toast.error('Evento no encontrado');
				errorMsg = 'Evento no encontrado';
				return;
			}
			if (status === 204) {
				await handleLocalFallback();
				return;
			}
			if (err instanceof ApiError) {
				if (err.status === 404) {
					toast.error('Evento no encontrado');
					errorMsg = 'Evento no encontrado';
				} else {
					toast.error(err.message);
				}
			} else if (err instanceof Error) {
				toast.error(err.message);
			} else {
				toast.error('Error al exportar');
			}
		} finally {
			exporting = false;
		}
	}
</script>

<svelte:head>
	<title>Participantes — PremiaLive</title>
</svelte:head>

<div class="space-y-6">
	<div class="flex items-center gap-2 text-[12px] text-stone">
		<a href="/admin/eventos" class="hover:text-ink hover:underline">Eventos</a>
		<span aria-hidden="true">/</span>
		<a href="/admin/eventos/{eventoId}/preparacion" class="hover:text-ink hover:underline"
			>#{eventoId}</a
		>
		<span aria-hidden="true">/</span>
		<span class="text-ink font-medium">Participantes</span>
	</div>

	{#if eventoLoading}
		<div class="rounded-[16px] border border-border bg-white p-6 animate-pulse space-y-3">
			<div class="h-6 w-64 bg-border/60 rounded"></div>
			<div class="h-4 w-96 bg-border/30 rounded"></div>
		</div>
	{:else if eventoError}
		<div class="rounded-[16px] border border-vermillion/20 bg-vermillion/[0.04] p-8 text-center">
			<p class="font-serif text-[18px] font-semibold text-vermillion">{eventoError}</p>
			<p class="text-[13px] text-stone mt-1">
				No se pudo cargar el evento. Verificá que pertenezca a tu organizador (404 cross-tenant).
			</p>
			<a
				href="/admin/eventos"
				class="mt-4 inline-flex h-9 rounded-[12px] border border-border bg-white px-4 text-[13px] font-medium text-ink hover:bg-paper-soft"
				>Volver a eventos</a
			>
		</div>
	{:else if evento}
		<div
			class="rounded-[16px] border border-border bg-white overflow-hidden shadow-[0_2px_10px_rgba(0,0,0,0.04)]"
		>
			<div class="h-[3px] w-full bg-vermillion"></div>
			<div class="p-5 sm:p-6 flex flex-col sm:flex-row sm:items-center justify-between gap-4">
				<div class="min-w-0">
					<div class="flex flex-wrap items-center gap-2">
						<h1
							class="font-serif text-[22px] font-semibold tracking-[-0.02em] text-ink leading-none truncate"
						>
							{evento.nombre}
						</h1>
						<span
							class="inline-flex items-center gap-1.5 rounded-full border px-2.5 py-1 text-[11px] font-medium tracking-[0.06em] uppercase {estadoBadge(
								evento.estado
							)}"
						>
							{evento.estado}
						</span>
						<span
							class="inline-flex items-center rounded-full border border-border bg-white px-2.5 py-1 text-[11px] font-mono text-stone"
							>#{evento.id} · {evento.slug}</span
						>
					</div>
					<p class="text-[12px] text-stone mt-2">
						Consulta de participantes por evento · <span class="font-mono text-ink-muted"
							>GET /api/eventos/{eventoId}/participantes</span
						> · aislamiento 404 cross-tenant
					</p>
				</div>
				<button
					type="button"
					onclick={handleExport}
					disabled={exporting}
					class="h-10 inline-flex items-center gap-2 rounded-[12px] bg-ink px-5 text-[13px] font-medium text-paper hover:bg-ink-muted shadow-[0_4px_14px_rgba(0,0,0,0.12)] transition disabled:opacity-50 flex-shrink-0"
				>
					{#if exporting}
						<span class="h-4 w-4 animate-spin rounded-full border-2 border-paper/30 border-t-paper"
						></span>
						Exportando…
					{:else}
						<svg
							width="16"
							height="16"
							viewBox="0 0 24 24"
							fill="none"
							stroke="currentColor"
							stroke-width="1.7"
							aria-hidden="true"
							><path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4" /><polyline
								points="7 10 12 15 17 10"
							/><line x1="12" y1="15" x2="12" y2="3" /></svg
						>
						Exportar CSV
					{/if}
				</button>
			</div>
		</div>
	{/if}

	<!-- Filters -->
	<div
		class="rounded-[16px] border border-border bg-white p-4 sm:p-5 shadow-[0_2px_10px_rgba(0,0,0,0.04)]"
	>
		<div class="grid grid-cols-1 sm:grid-cols-3 gap-3">
			<div class="sm:col-span-2 space-y-1.5">
				<label for="buscar" class="text-[11px] tracking-[0.08em] uppercase font-medium text-stone"
					>Buscar nombre/email</label
				>
				<div class="relative">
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
						id="buscar"
						type="search"
						bind:value={buscarInput}
						placeholder="maria@test.com, Juan…"
						class="w-full h-10 rounded-[12px] border border-border bg-paper-soft pl-9 pr-8 text-[13px] text-ink placeholder:text-stone/60 outline-none focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10"
						aria-label="Buscar participantes"
					/>
					{#if buscarInput}
						<button
							type="button"
							onclick={() => {
								buscarInput = '';
								buscarDebounced = '';
								page = 1;
								void loadParticipantes();
							}}
							class="absolute right-2 top-1/2 -translate-y-1/2 h-7 w-7 inline-flex items-center justify-center rounded-full text-stone hover:bg-ink/5 hover:text-ink"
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
				<p class="text-[11px] text-stone">
					Filtra por <span class="font-mono text-ink-muted">buscar=maria@test.com</span> o nombre contiene
				</p>
			</div>
			<div class="space-y-1.5">
				<label for="consent" class="text-[11px] tracking-[0.08em] uppercase font-medium text-stone"
					>Consentimiento comercial</label
				>
				<select
					id="consent"
					value={consentimientoFiltro}
					onchange={onConsentimientoChange}
					class="w-full h-10 rounded-[12px] border border-border bg-paper-soft px-3 text-[13px] text-ink outline-none focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10"
				>
					<option value="">Todos</option>
					<option value="true">Sí (true)</option>
					<option value="false">No (false)</option>
				</select>
				<p class="text-[11px] text-stone">
					<span class="font-mono">?consentimiento_comercial=true</span>
				</p>
			</div>
		</div>
		<div
			class="mt-4 flex flex-wrap items-center justify-between gap-3 border-t border-border/60 pt-4"
		>
			<p class="text-[12px] text-stone">
				{#if loading}Buscando…{:else}{total} participante{total !== 1 ? 's' : ''} · página {page} / {totalPages}
					· {pageSize} por página{/if}
			</p>
			<div class="flex items-center gap-2">
				{#if buscarDebounced || consentimientoFiltro}
					<button
						type="button"
						onclick={clearFilters}
						class="h-8 rounded-full border border-border bg-white px-3.5 text-[12px] font-medium text-ink hover:bg-paper-soft"
					>
						Limpiar filtros
					</button>
				{/if}
				<span
					class="hidden sm:inline-flex items-center gap-2 text-[11px] tracking-[0.06em] uppercase text-stone"
				>
					<span class="h-1.5 w-1.5 rounded-full bg-forest animate-pulse"></span>
					URL: ?buscar=&consentimiento_comercial=&page=
				</span>
			</div>
		</div>
	</div>

	<!-- Table -->
	<div
		class="rounded-[16px] border border-border bg-white overflow-hidden shadow-[0_2px_10px_rgba(0,0,0,0.04)]"
	>
		<div class="h-[3px] w-full bg-indigo"></div>
		<div
			class="px-5 sm:px-6 py-4 border-b border-border bg-paper-soft flex items-center justify-between"
		>
			<h2 class="font-serif text-[16px] font-semibold tracking-[-0.015em] text-ink">
				Participantes
			</h2>
			<span class="text-[11px] tracking-[0.06em] uppercase font-medium text-stone">
				{#if loading}cargando…{:else}{items.length} en página{/if}
			</span>
		</div>

		{#if loading}
			<div class="p-6 space-y-3 animate-pulse">
				<div class="h-10 bg-border/30 rounded"></div>
				<div class="h-10 bg-border/30 rounded"></div>
				<div class="h-10 bg-border/30 rounded"></div>
				<div class="h-10 bg-border/30 rounded"></div>
			</div>
		{:else if errorMsg}
			<div class="p-10 text-center">
				<p
					class="text-[14px] font-medium {errorMsg.includes('no encontrado')
						? 'text-vermillion'
						: 'text-stone'}"
				>
					{errorMsg}
				</p>
				{#if errorMsg.includes('no encontrado')}
					<p class="text-[12px] text-stone mt-1">Cross-tenant → 404 para no revelar existencia.</p>
				{/if}
				<button
					type="button"
					onclick={loadParticipantes}
					class="mt-4 h-9 rounded-[12px] border border-border bg-white px-4 text-[13px] font-medium text-ink hover:bg-paper-soft"
					>Reintentar</button
				>
			</div>
		{:else if items.length === 0}
			<div class="py-14 px-6 text-center">
				<div
					class="mx-auto h-12 w-12 rounded-[14px] border border-border bg-paper-soft flex items-center justify-center text-stone mb-4"
				>
					◎
				</div>
				<h3 class="font-serif text-[18px] font-semibold text-ink">No hay participantes</h3>
				<p class="text-[13px] text-stone mt-2 max-w-[42ch] mx-auto">
					{#if buscarDebounced || consentimientoFiltro}
						No se encontraron participantes con los filtros actuales. Probá limpiar búsqueda.
					{:else}
						Todavía no hay inscripciones para este evento. Compartí el link de registro.
					{/if}
				</p>
				{#if buscarDebounced || consentimientoFiltro}
					<button
						type="button"
						onclick={clearFilters}
						class="mt-5 h-9 rounded-[12px] border border-border bg-white px-4 text-[13px] font-medium text-ink hover:bg-paper-soft"
						>Limpiar filtros</button
					>
				{/if}
			</div>
		{:else}
			<div class="overflow-x-auto">
				<table class="w-full text-left">
					<thead class="bg-paper-soft border-b border-border">
						<tr class="text-[11px] tracking-[0.08em] uppercase font-medium text-stone">
							<th class="px-4 py-3">Nombre</th>
							<th class="px-4 py-3">Email</th>
							<th class="px-4 py-3 hidden sm:table-cell">Teléfono</th>
							<th class="px-3 py-3 hidden lg:table-cell font-mono normal-case tracking-normal"
								>Código</th
							>
							<th class="px-3 py-3">Consent.</th>
							<th class="px-4 py-3 hidden sm:table-cell">Fecha</th>
						</tr>
					</thead>
					<tbody class="divide-y divide-border">
						{#each items as p (p.id)}
							{@const codigo = getCodigo(p)}
							{@const trunc = truncarCodigo(codigo)}
							<tr class="hover:bg-paper-soft/40 transition">
								<td class="px-4 py-3">
									<p
										class="text-[13px] font-medium leading-4 text-ink truncate max-w-[18ch]"
										title={getNombre(p)}
									>
										{getNombre(p)}
									</p>
									<p class="text-[11px] text-stone sm:hidden truncate max-w-[20ch]">
										{getEmail(p)}
									</p>
								</td>
								<td class="px-4 py-3 hidden sm:table-cell">
									<p class="text-[13px] text-ink truncate max-w-[24ch]" title={getEmail(p)}>
										{getEmail(p)}
									</p>
									<p class="text-[11px] text-stone truncate max-w-[20ch] sm:hidden">
										{getTelefono(p) ?? '—'}
									</p>
								</td>
								<td class="px-4 py-3 hidden sm:table-cell">
									<span class="text-[13px] text-ink font-mono">{getTelefono(p) ?? '—'}</span>
								</td>
								<td class="px-3 py-3 hidden lg:table-cell">
									{#if codigo}
										<span
											class="inline-flex items-center rounded-full border border-border bg-white px-2.5 py-1 text-[11px] font-mono text-stone"
											title={codigo}
										>
											{trunc}
											<span class="ml-1.5 h-1.5 w-1.5 rounded-full bg-stone/40" aria-hidden="true"
											></span>
										</span>
									{:else}
										<span
											class="inline-flex items-center rounded-full border border-dashed border-border bg-paper-soft px-2.5 py-1 text-[11px] font-mono text-stone/60"
											title="No disponible en listado (solo en registro / export)">—</span
										>
									{/if}
								</td>
								<td class="px-3 py-3">
									<span
										class="inline-flex items-center rounded-full border px-2.5 py-1 text-[11px] font-medium {getConsentimiento(
											p
										)
											? 'bg-forest text-white border-forest'
											: 'bg-white text-stone border-border'}"
									>
										{getConsentimiento(p) ? 'Sí' : 'No'}
									</span>
								</td>
								<td class="px-4 py-3 hidden sm:table-cell">
									<span class="text-[12px] text-stone font-mono"
										>{formatFecha(getCreatedAt(p))}</span
									>
								</td>
							</tr>
						{/each}
					</tbody>
				</table>
			</div>

			<!-- Mobile cards fallback for codigo -->
			<div class="lg:hidden border-t border-border bg-paper-soft/30 px-4 py-3">
				<p class="text-[11px] text-stone">
					<span class="font-mono">codigo_acceso</span> truncado: se muestra 6 primeros + *** (ej. AB12***)
					· hover para ver completo si disponible.
				</p>
			</div>

			<div
				class="px-4 py-4 border-t border-border bg-paper-soft flex flex-col sm:flex-row items-center justify-between gap-4"
			>
				<p class="text-[12px] text-stone">
					Mostrando {paginationRange.start}–{paginationRange.end} de {total}
				</p>
				<div class="flex items-center gap-2">
					<button
						type="button"
						onclick={goPrev}
						disabled={page <= 1}
						class="h-9 rounded-[12px] border border-border bg-white px-3.5 text-[13px] font-medium text-ink hover:bg-paper-soft transition disabled:opacity-40"
						>Anterior</button
					>
					<div class="hidden sm:flex items-center gap-1.5">
						{#each paginationNumbers() as n (String(n) + Math.random())}
							{#if n === -1}
								<span class="px-2 text-stone">…</span>
							{:else}
								<button
									type="button"
									onclick={() => goPage(n)}
									class="h-9 min-w-9 rounded-[10px] border text-[13px] font-medium transition {n ===
									page
										? 'bg-ink text-paper border-ink shadow'
										: 'bg-white border-border text-ink hover:bg-paper-soft'}"
									aria-current={n === page ? 'page' : undefined}>{n}</button
								>
							{/if}
						{/each}
					</div>
					<span class="sm:hidden text-[12px] text-stone font-medium">{page} / {totalPages}</span>
					<button
						type="button"
						onclick={goNext}
						disabled={page >= totalPages}
						class="h-9 rounded-[12px] border border-border bg-white px-3.5 text-[13px] font-medium text-ink hover:bg-paper-soft transition disabled:opacity-40"
						>Siguiente</button
					>
				</div>
			</div>
		{/if}
	</div>

	<p class="text-[11px] leading-4 text-stone/70 text-center">
		Truncado <span class="font-mono text-ink-muted">codigo_acceso</span> en UI por privacidad —
		completo solo en CSV export autenticado. Endpoint:
		<span class="font-mono text-ink-muted"
			>GET /api/eventos/{eventoId}/participantes?buscar=&consentimiento_comercial=&page=&pageSize=10</span
		>
		· Export: <span class="font-mono text-ink-muted">GET …/participantes/export?format=csv</span>
		con <span class="font-mono">Content-Disposition: attachment</span> y headers
		<span class="font-mono">nombre,email,telefono,consentimiento_comercial</span> · 404 cross-tenant.
	</p>
</div>
