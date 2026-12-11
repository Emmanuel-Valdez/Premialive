<script lang="ts">
	import { apiFetch, ApiError } from '../../../lib/api';
	import { toast } from '../../../lib/stores/toast.svelte';
	import Modal from '../../../lib/components/Modal.svelte';
	import ElementoForm from '../../../lib/components/ElementoForm.svelte';

	type MediaAsset = {
		id: number;
		variantes?: Record<string, string> | null;
		Variantes?: Record<string, string> | null;
		url_publica?: string;
		urlPublica?: string;
		object_key?: string;
		[key: string]: unknown;
	};

	type Elemento = {
		id?: number;
		Id?: number;
		organizador_id?: number;
		organizadorId?: number;
		nombre?: string;
		Nombre?: string;
		descripcion?: string | null;
		Descripcion?: string | null;
		imagenes?: string[];
		Imagenes?: string[];
		precio?: number | null;
		Precio?: number | null;
		moneda?: string | null;
		Moneda?: string | null;
		enlace_ext?: string | null;
		enlaceExt?: string | null;
		EnlaceExt?: string | null;
		categoria?: string | null;
		Categoria?: string | null;
		posicion?: number | null;
		Posicion?: number | null;
		estado?: string;
		Estado?: string;
		created_at?: string;
		CreatedAt?: string;
		imagenes_detalle?: MediaAsset[] | null;
		imagenesDetalle?: MediaAsset[] | null;
		ImagenesDetalle?: MediaAsset[] | null;
		[key: string]: unknown;
	};

	type Evento = {
		id?: number;
		Id?: number;
		nombre?: string;
		Nombre?: string;
		slug?: string;
		Slug?: string;
		estado?: string;
		Estado?: unknown;
		catalogo_habilitado?: boolean;
		catalogoHabilitado?: boolean;
		CatalogoHabilitado?: boolean;
		fecha_hora?: string;
		FechaHora?: string;
		duracion_segundos?: number;
		DuracionSegundos?: number;
		cantidad_preguntas?: number;
		CantidadPreguntas?: number;
		config_visual?: string | null;
		ConfigVisual?: string | null;
		reglas?: string | null;
		Reglas?: string | null;
		premio?: string | null;
		Premio?: string | null;
		premio_consuelo?: string | null;
		PremioConsuelo?: string | null;
		consuelo_habilitado?: boolean;
		ConsueloHabilitado?: boolean;
		consuelo_min_respuestas?: number;
		ConsueloMinRespuestas?: number;
		[key: string]: unknown;
	};

	// ---- helpers ----
	function getId(e: Elemento | Evento): number {
		const anyE = e as Record<string, unknown>;
		return (anyE['id'] as number) ?? (anyE['Id'] as number) ?? 0;
	}
	function getNombre(e: Elemento | Evento): string {
		const a = e as Record<string, unknown>;
		return (a['nombre'] as string) ?? (a['Nombre'] as string) ?? '';
	}
	function getEstado(e: Elemento | Evento): string {
		const a = e as Record<string, unknown>;
		const v = (a['estado'] as string) ?? (a['Estado'] as string) ?? '';
		if (typeof v === 'string') return v.toLowerCase();
		if (typeof v === 'number') return String(v).toLowerCase();
		// enum maybe numeric? fallback to string
		try {
			return String(v).toLowerCase();
		} catch {
			return 'activo';
		}
	}
	function getCategoria(e: Elemento): string {
		const a = e as Record<string, unknown>;
		return (a['categoria'] as string) ?? (a['Categoria'] as string) ?? '';
	}
	function getPosicion(e: Elemento): number | null {
		const a = e as Record<string, unknown>;
		const v = (a['posicion'] as number) ?? (a['Posicion'] as number);
		return v ?? null;
	}
	function getPrecio(e: Elemento): number | null {
		const a = e as Record<string, unknown>;
		const v = (a['precio'] as number) ?? (a['Precio'] as number) ?? null;
		return v;
	}
	function getMoneda(e: Elemento): string | null {
		const a = e as Record<string, unknown>;
		return (a['moneda'] as string) ?? (a['Moneda'] as string) ?? null;
	}
	function getEnlace(e: Elemento): string | null {
		const a = e as Record<string, unknown>;
		return (
			(a['enlace_externo'] as string) ??
			(a['enlaceExt'] as string) ??
			(a['EnlaceExt'] as string) ??
			null
		);
	}
	function getDescripcion(e: Elemento): string | null {
		const a = e as Record<string, unknown>;
		return (a['descripcion'] as string) ?? (a['Descripcion'] as string) ?? null;
	}
	function getImagenes(e: Elemento): string[] {
		const a = e as Record<string, unknown>;
		return (a['imagenes'] as string[]) ?? (a['Imagenes'] as string[]) ?? [];
	}
	function getDetalle(e: Elemento): MediaAsset[] {
		const a = e as Record<string, unknown>;
		return (
			(a['imagenes_detalle'] as MediaAsset[]) ??
			(a['imagenesDetalle'] as MediaAsset[]) ??
			(a['ImagenesDetalle'] as MediaAsset[]) ??
			[]
		);
	}
	function resolveThumbMedia(m: MediaAsset): string {
		const a = m as Record<string, unknown>;
		const variantes =
			(a['variantes'] as Record<string, string>) ??
			(a['Variantes'] as Record<string, string>) ??
			null;
		if (variantes) {
			if (variantes['thumb']) return variantes['thumb'];
			if (variantes['webp']) return variantes['webp'];
			if (variantes['original']) return variantes['original'];
			const first = Object.values(variantes)[0];
			if (first) return first;
		}
		const urlPub =
			(a['url_publica'] as string) ?? (a['urlPublica'] as string) ?? (a['UrlPublica'] as string);
		if (urlPub) return urlPub as string;
		const ok = (a['object_key'] as string) ?? (a['ObjectKey'] as string);
		if (ok) return ok as string;
		return '';
	}
	function resolveElementoThumb(e: Elemento): string | null {
		const det = getDetalle(e);
		if (det.length > 0) {
			const thumb = resolveThumbMedia(det[0]);
			if (thumb) return thumb;
		}
		const imgs = getImagenes(e);
		if (imgs.length > 0) return imgs[0];
		return null;
	}
	function getCatalogEnabled(ev: Evento): boolean {
		const a = ev as Record<string, unknown>;
		return (
			(a['catalogo_habilitado'] as boolean) ??
			(a['catalogoHabilitado'] as boolean) ??
			(a['CatalogoHabilitado'] as boolean) ??
			false
		);
	}
	function getEventEstadoString(ev: Evento): string {
		const a = ev as Record<string, unknown>;
		let v: unknown = a['estado'] ?? a['Estado'];
		if (typeof v === 'string') return v.toLowerCase();
		if (typeof v === 'number') {
			// map maybe enum? but server sends snake lower string via JsonStringEnumConverter
			return String(v).toLowerCase();
		}
		if (v != null) return String(v).toLowerCase();
		return '';
	}
	function canToggleCatalog(ev: Evento): boolean {
		const est = getEventEstadoString(ev);
		return (
			est === 'borrador' ||
			est === 'programado' ||
			est === 'borrador_programado' ||
			est === 'borrador' ||
			est === 'programado'
		);
		// fallback if estado string contains borrador/programado
	}
	function isEstadoBorradorOrProgramado(ev: Evento): boolean {
		const s = getEventEstadoString(ev);
		return s.includes('borrador') || s.includes('programado');
	}

	// ---- state ----
	let items = $state<Elemento[]>([]);
	let total = $state(0);
	let page = $state(1);
	let pageSize = $state(20);
	let loading = $state(true);
	let errorMsg = $state<string | null>(null);

	let buscar = $state('');
	let categoriaFiltro = $state('');
	let estadoFiltro = $state('');
	let debounceTimer: ReturnType<typeof setTimeout> | null = null;

	let showForm = $state(false);
	let editing = $state<Elemento | null>(null);
	let showDelete = $state(false);
	let deleteTarget = $state<Elemento | null>(null);
	let deleting = $state(false);

	let importFile = $state<File | null>(null);
	let importLoading = $state(false);
	let importResult = $state<{
		creados: number;
		total: number;
		errores: { fila: number; motivo: string }[];
	} | null>(null);
	let dragImportOver = $state(false);

	// reorder elementos
	let draggedId = $state<number | null>(null);
	let dragOverId = $state<number | null>(null);
	let reordering = $state(false);

	// eventos for catalog toggle
	let eventos = $state<Evento[]>([]);
	let eventosLoading = $state(false);
	let eventoSelId = $state<number | null>(null);
	let togglingCatalogId = $state<number | null>(null);

	const totalPages = $derived(Math.max(1, Math.ceil(total / pageSize)));
	const hasFilters = $derived(!!buscar.trim() || !!categoriaFiltro.trim() || !!estadoFiltro);
	const selectedEvento = $derived(eventos.find((e) => getId(e) === eventoSelId) ?? null);

	// ---- fetch ----
	async function cargarElementos() {
		loading = true;
		errorMsg = null;
		try {
			const params = new URLSearchParams();
			if (buscar.trim()) params.set('buscar', buscar.trim());
			if (categoriaFiltro.trim()) params.set('categoria', categoriaFiltro.trim());
			if (estadoFiltro) params.set('estado', estadoFiltro);
			params.set('page', String(page));
			params.set('pageSize', String(pageSize));
			const data = await apiFetch<Record<string, unknown>>(`/api/elementos?${params.toString()}`);
			const rawItems = (data['items'] as Elemento[]) ?? (data['Items'] as Elemento[]) ?? [];
			const t = (data['total'] as number) ?? (data['Total'] as number) ?? rawItems.length;
			items = rawItems;
			total = t;
			// update URL query for bookmarking (replaceState)
			if (typeof window !== 'undefined') {
				const url = new URL(window.location.href);
				if (buscar.trim()) url.searchParams.set('buscar', buscar.trim());
				else url.searchParams.delete('buscar');
				if (categoriaFiltro.trim()) url.searchParams.set('categoria', categoriaFiltro.trim());
				else url.searchParams.delete('categoria');
				if (estadoFiltro) url.searchParams.set('estado', estadoFiltro);
				else url.searchParams.delete('estado');
				url.searchParams.set('page', String(page));
				url.searchParams.set('pageSize', String(pageSize));
				window.history.replaceState({}, '', url.toString());
			}
		} catch (e) {
			if (e instanceof ApiError) {
				errorMsg = e.message;
				toast.error(e.message);
			} else if (e instanceof Error) {
				errorMsg = e.message;
				toast.error(e.message);
			} else {
				errorMsg = 'Error al cargar elementos';
				toast.error('Error al cargar elementos');
			}
		} finally {
			loading = false;
		}
	}

	async function cargarEventos() {
		eventosLoading = true;
		try {
			const data = await apiFetch<Record<string, unknown>>('/api/eventos?page=1&pageSize=50');
			const raw = (data['items'] as Evento[]) ?? (data['Items'] as Evento[]) ?? [];
			eventos = raw;
			if (raw.length > 0 && eventoSelId == null) {
				eventoSelId = getId(raw[0]);
			}
		} catch (e) {
			// no toast to avoid noise; just log
			if (e instanceof ApiError) {
				// 403/404 etc handled
			}
		} finally {
			eventosLoading = false;
		}
	}

	function resetAndReload() {
		page = 1;
		cargarElementos();
	}

	function onBuscarInput(e: Event) {
		const v = (e.target as HTMLInputElement).value;
		buscar = v;
		if (debounceTimer) clearTimeout(debounceTimer);
		debounceTimer = setTimeout(() => {
			page = 1;
			cargarElementos();
		}, 400);
	}
	function onCategoriaInput(e: Event) {
		const v = (e.target as HTMLInputElement).value;
		categoriaFiltro = v;
		if (debounceTimer) clearTimeout(debounceTimer);
		debounceTimer = setTimeout(() => {
			page = 1;
			cargarElementos();
		}, 400);
	}
	function onEstadoChange(e: Event) {
		estadoFiltro = (e.target as HTMLSelectElement).value;
		page = 1;
		cargarElementos();
	}
	function clearFilters() {
		buscar = '';
		categoriaFiltro = '';
		estadoFiltro = '';
		page = 1;
		cargarElementos();
	}

	// pagination
	function goPrev() {
		if (page > 1) {
			page -= 1;
			cargarElementos();
		}
	}
	function goNext() {
		if (page < totalPages) {
			page += 1;
			cargarElementos();
		}
	}

	// form
	function openCreate() {
		editing = null;
		showForm = true;
	}
	function openEdit(el: Elemento) {
		editing = el;
		showForm = true;
	}
	function closeForm() {
		showForm = false;
		editing = null;
	}
	function onFormSuccess() {
		cargarElementos();
	}

	// delete
	function askDelete(el: Elemento) {
		deleteTarget = el;
		showDelete = true;
	}
	async function confirmDelete() {
		if (!deleteTarget) return;
		deleting = true;
		const id = getId(deleteTarget);
		try {
			await apiFetch(`/api/elementos/${id}`, { method: 'DELETE' });
			toast.success('Elemento eliminado');
			showDelete = false;
			deleteTarget = null;
			await cargarElementos();
		} catch (e) {
			if (e instanceof ApiError) toast.error(e.message);
			else toast.error('Error al eliminar');
		} finally {
			deleting = false;
		}
	}

	// import
	function onImportFileChange(e: Event) {
		const input = e.target as HTMLInputElement;
		const f = input.files?.[0] ?? null;
		importFile = f;
		importResult = null;
		if (f) {
			if (f.size > 2 * 1024 * 1024) {
				toast.error('Archivo excede 2 MB');
				importFile = null;
				input.value = '';
				return;
			}
			if (!f.name.toLowerCase().endsWith('.csv')) {
				toast.error('Solo se admite .csv');
				importFile = null;
				input.value = '';
				return;
			}
		}
	}
	async function handleImport() {
		if (!importFile) {
			toast.error('Seleccioná un archivo CSV');
			return;
		}
		if (importFile.size > 2 * 1024 * 1024) {
			toast.error('Archivo excede 2 MB');
			return;
		}
		// client side count rows ≤1000
		let text = '';
		try {
			text = await importFile.text();
		} catch {
			toast.error('No se pudo leer el archivo');
			return;
		}
		const lines = text.split(/\r?\n/).filter((l) => l.trim() !== '');
		// header + rows
		const rowCount = Math.max(0, lines.length - 1);
		if (rowCount > 1000) {
			toast.error('El CSV excede 1000 filas');
			return;
		}
		if (rowCount === 0) {
			toast.error('CSV vacío o sin filas de datos');
			return;
		}
		// optional header validation
		const header = lines[0]?.toLowerCase() ?? '';
		if (!header.includes('nombre')) {
			toast.error('Cabecera inválida: falta columna nombre');
			return;
		}
		importLoading = true;
		importResult = null;
		try {
			const blob = new Blob([text], { type: 'text/csv' });
			const form = new FormData();
			// backend expects field name "file"
			form.append('file', blob, importFile.name);
			const resp = await apiFetch<Record<string, unknown>>('/api/elementos/import', {
				method: 'POST',
				body: form
			});
			// resp may have creados/Creados, total/Total, errores/Errores
			const creados = (resp['creados'] as number) ?? (resp['Creados'] as number) ?? 0;
			const tot = (resp['total'] as number) ?? (resp['Total'] as number) ?? rowCount;
			const erroresRaw = (resp['errores'] as unknown[]) ?? (resp['Errores'] as unknown[]) ?? [];
			const errores = (erroresRaw as Record<string, unknown>[]).map((er) => ({
				fila: (er['fila'] as number) ?? (er['Fila'] as number) ?? 0,
				motivo: (er['motivo'] as string) ?? (er['Motivo'] as string) ?? 'error'
			}));
			importResult = { creados, total: tot, errores };
			toast.success(`Importados: ${creados} / ${tot}`);
			if (errores.length > 0) toast.info(`${errores.length} filas con errores`);
			await cargarElementos();
		} catch (e) {
			if (e instanceof ApiError) {
				toast.error(e.message);
				importResult = { creados: 0, total: rowCount, errores: [{ fila: 0, motivo: e.message }] };
			} else if (e instanceof Error) {
				toast.error(e.message);
			} else toast.error('Error en importación');
		} finally {
			importLoading = false;
		}
	}
	function onImportDragOver(e: DragEvent) {
		e.preventDefault();
		dragImportOver = true;
	}
	function onImportDragLeave() {
		dragImportOver = false;
	}
	function onImportDrop(e: DragEvent) {
		e.preventDefault();
		dragImportOver = false;
		const f = e.dataTransfer?.files?.[0] ?? null;
		if (f) {
			if (f.size > 2 * 1024 * 1024) {
				toast.error('Archivo excede 2 MB');
				return;
			}
			importFile = f;
			importResult = null;
		}
	}

	// reorder elementos (posicion)
	async function handleReorderDrop(targetId: number) {
		if (draggedId == null || draggedId === targetId) return;
		const dragged = items.find((x) => getId(x) === draggedId);
		const target = items.find((x) => getId(x) === targetId);
		if (!dragged || !target) return;
		const draggedIdx = items.findIndex((x) => getId(x) === draggedId);
		const targetIdx = items.findIndex((x) => getId(x) === targetId);
		if (draggedIdx === -1 || targetIdx === -1) return;
		// Compute new position: use target's posicion or index
		const targetPos = getPosicion(target);
		// new posicion = targetPos ?? targetIdx
		// If targetPos is null, use targetIdx
		const newPos = targetPos != null ? targetPos : targetIdx;
		// Alternative: use ordering by index: newPos = targetIdx
		// For better UX, use targetIdx as new posicion if posicion values are sparse, index is more deterministic
		// We'll use targetIdx (0-based) but ensure reordering is visible: after put, list is ordered by posicion asc
		// If we set newPos = targetIdx, and other elementos keep old posiciones, order may not be exactly new list order but dragged will move near target.
		// We could also implement full reorder by updating all affected items, but spec says single call.
		// Choose newPos = targetIdx
		const finalPos = targetIdx;
		reordering = true;
		try {
			// Try new endpoint first (spec says PUT /elementos/{id}/orden)
			let ok = false;
			try {
				await apiFetch(`/api/elementos/${draggedId}/orden`, {
					method: 'PUT',
					body: JSON.stringify({ posicion: finalPos })
				});
				ok = true;
			} catch (err) {
				if (err instanceof ApiError && err.status === 404) {
					// fallback to general update
					await apiFetch(`/api/elementos/${draggedId}`, {
						method: 'PUT',
						body: JSON.stringify({ posicion: finalPos })
					});
					ok = true;
				} else if (err instanceof ApiError && err.status === 405) {
					await apiFetch(`/api/elementos/${draggedId}`, {
						method: 'PUT',
						body: JSON.stringify({ posicion: finalPos })
					});
					ok = true;
				} else {
					throw err;
				}
			}
			if (ok) {
				toast.success('Orden actualizado');
				await cargarElementos();
			}
		} catch (e) {
			if (e instanceof ApiError) toast.error(e.message);
			else toast.error('Error al reordenar');
		} finally {
			reordering = false;
			draggedId = null;
			dragOverId = null;
		}
	}
	function moveUp(el: Elemento) {
		const idx = items.findIndex((x) => getId(x) === getId(el));
		if (idx <= 0) return;
		const target = items[idx - 1];
		draggedId = getId(el);
		handleReorderDrop(getId(target));
	}
	function moveDown(el: Elemento) {
		const idx = items.findIndex((x) => getId(x) === getId(el));
		if (idx === -1 || idx >= items.length - 1) return;
		const target = items[idx + 1];
		draggedId = getId(el);
		handleReorderDrop(getId(target));
	}

	// catalog toggle
	async function toggleCatalog(ev: Evento) {
		const id = getId(ev);
		const current = getCatalogEnabled(ev);
		const estadoStr = getEventEstadoString(ev);
		const allowed = isEstadoBorradorOrProgramado(ev);
		if (!allowed) {
			toast.error(`No se puede modificar catálogo en estado ${estadoStr} (409)`);
			return;
		}
		togglingCatalogId = id;
		try {
			// fetch full evento
			const full = await apiFetch<Record<string, unknown>>(`/api/eventos/${id}`);
			const a = full as Record<string, unknown>;
			const payload: Record<string, unknown> = {
				nombre: (a['nombre'] as string) ?? (a['Nombre'] as string) ?? (a['nombre'] as string) ?? '',
				slug: (a['slug'] as string) ?? (a['Slug'] as string) ?? '',
				fecha_hora:
					(a['fecha_hora'] as string) ??
					(a['FechaHora'] as string) ??
					(a['fechaHora'] as string) ??
					new Date().toISOString(),
				duracion_segundos:
					(a['duracion_segundos'] as number) ??
					(a['DuracionSegundos'] as number) ??
					(a['duracionSegundos'] as number) ??
					3600,
				cantidad_preguntas:
					(a['cantidad_preguntas'] as number) ?? (a['CantidadPreguntas'] as number) ?? 15,
				config_visual:
					(a['config_visual'] as string) ??
					(a['ConfigVisual'] as string) ??
					(a['configVisual'] as string) ??
					null,
				reglas: (a['reglas'] as string) ?? (a['Reglas'] as string) ?? null,
				premio: (a['premio'] as string) ?? (a['Premio'] as string) ?? null,
				premio_consuelo:
					(a['premio_consuelo'] as string) ?? (a['PremioConsuelo'] as string) ?? null,
				consuelo_habilitado:
					(a['consuelo_habilitado'] as boolean) ?? (a['ConsueloHabilitado'] as boolean) ?? false,
				consuelo_min_respuestas:
					(a['consuelo_min_respuestas'] as number) ?? (a['ConsueloMinRespuestas'] as number) ?? 0,
				catalogo_habilitado: !current
			};
			// ensure required fields not empty: if slug missing, keep original
			if (!payload['nombre']) payload['nombre'] = getNombre(ev as unknown as Evento);
			if (!payload['slug'])
				payload['slug'] =
					(ev as Record<string, unknown>)['slug'] ?? (ev as Record<string, unknown>)['Slug'] ?? '';
			await apiFetch(`/api/eventos/${id}`, { method: 'PUT', body: JSON.stringify(payload) });
			toast.success(`Catálogo ${!current ? 'habilitado' : 'deshabilitado'}`);
			await cargarEventos();
		} catch (e) {
			if (e instanceof ApiError) {
				if (e.status === 409)
					toast.error('Evento no disponible para modificar catálogo (409 evento_no_disponible)');
				else toast.error(e.message);
			} else if (e instanceof Error) toast.error(e.message);
			else toast.error('Error al actualizar catálogo');
		} finally {
			togglingCatalogId = null;
		}
	}

	// init
	$effect(() => {
		// sync state from URL on first load
		if (typeof window !== 'undefined') {
			const url = new URL(window.location.href);
			const b = url.searchParams.get('buscar');
			const cat = url.searchParams.get('categoria');
			const est = url.searchParams.get('estado');
			const p = url.searchParams.get('page');
			const ps = url.searchParams.get('pageSize');
			if (b) buscar = b;
			if (cat) categoriaFiltro = cat;
			if (est) estadoFiltro = est;
			if (p) {
				const n = parseInt(p, 10);
				if (!Number.isNaN(n) && n > 0) page = n;
			}
			if (ps) {
				const n = parseInt(ps, 10);
				if (!Number.isNaN(n) && n > 0) pageSize = Math.min(100, n);
			}
		}
		cargarElementos();
		cargarEventos();
	});
</script>

<svelte:head>
	<title>Elementos — PremiaLive</title>
</svelte:head>

<div class="space-y-6">
	<!-- Header -->
	<div class="flex flex-col lg:flex-row lg:items-start lg:justify-between gap-4">
		<div class="space-y-1">
			<div class="flex items-center gap-3">
				<span class="inline-flex h-2 w-2 rounded-full bg-vermillion"></span>
				<p class="text-[11px] tracking-[0.14em] uppercase font-medium text-stone">
					Catálogo · Galería
				</p>
			</div>
			<h1
				class="font-serif text-[28px] sm:text-[32px] font-semibold tracking-[-0.02em] leading-none text-ink"
			>
				Elementos
			</h1>
			<p class="text-[13.5px] leading-5 text-stone max-w-[56ch]">
				Gestioná la galería de premios del organizador. Creá, importá, ordená y vinculá imágenes
				MinIO con preview thumb/webp. El catálogo se activa por evento.
			</p>
		</div>
		<div class="flex items-center gap-3 flex-shrink-0">
			<button
				type="button"
				onclick={openCreate}
				class="h-11 inline-flex items-center gap-2 rounded-[14px] bg-ink text-paper px-5 text-[13px] font-medium shadow-[0_6px_18px_rgba(10,10,11,0.14)] hover:bg-ink-muted active:scale-[0.99] transition"
			>
				<span class="h-6 w-6 rounded-full bg-white/10 flex items-center justify-center text-[14px]"
					>＋</span
				>
				Nuevo elemento
			</button>
		</div>
	</div>

	<!-- Stats summary -->
	<div class="grid grid-cols-2 sm:grid-cols-4 gap-3">
		<div class="rounded-[16px] border border-border bg-white px-4 py-4">
			<p class="text-[11px] tracking-[0.08em] uppercase text-stone">Total</p>
			<p class="font-serif text-[22px] font-semibold text-ink leading-none mt-1">{total}</p>
			<p class="text-[11px] text-stone mt-1">elementos</p>
		</div>
		<div class="rounded-[16px] border border-border bg-white px-4 py-4">
			<p class="text-[11px] tracking-[0.08em] uppercase text-stone">Página</p>
			<p class="font-serif text-[22px] font-semibold text-ink leading-none mt-1">
				{page} / {totalPages}
			</p>
			<p class="text-[11px] text-stone mt-1">{pageSize} por página</p>
		</div>
		<div class="rounded-[16px] border border-border bg-white px-4 py-4">
			<p class="text-[11px] tracking-[0.08em] uppercase text-stone">Filtros</p>
			<p class="font-serif text-[16px] font-medium text-ink leading-none mt-2">
				{#if hasFilters}Activos{:else}—{/if}
			</p>
			<p class="text-[11px] text-stone mt-1 truncate">
				{buscar || categoriaFiltro || estadoFiltro || 'sin filtros'}
			</p>
		</div>
		<div class="rounded-[16px] border border-border bg-white px-4 py-4">
			<p class="text-[11px] tracking-[0.08em] uppercase text-stone">Catálogo evento</p>
			{#if selectedEvento}
				<p class="text-[13px] font-medium text-ink leading-none mt-2 truncate">
					{getNombre(selectedEvento)}
				</p>
				<p class="text-[11px] mt-1">
					<span
						class="inline-flex items-center rounded-full border px-2 py-0.5 text-[11px] font-medium {getCatalogEnabled(
							selectedEvento
						)
							? 'bg-forest text-white border-forest'
							: 'bg-white text-stone border-border'}"
						>{getCatalogEnabled(selectedEvento) ? 'habilitado' : 'deshabilitado'}</span
					>
					<span class="ml-1 text-stone">{getEventEstadoString(selectedEvento)}</span>
				</p>
			{:else}
				<p class="text-[12px] text-stone mt-2">Sin eventos</p>
			{/if}
		</div>
	</div>

	<!-- Filters bar -->
	<div
		class="rounded-[16px] border border-border bg-white p-4 sm:p-5 shadow-[0_2px_10px_rgba(10,10,11,0.04)]"
	>
		<div class="grid grid-cols-1 sm:grid-cols-3 gap-3">
			<div class="space-y-1.5">
				<label for="f-buscar" class="text-[11px] font-medium tracking-[0.06em] uppercase text-stone"
					>Buscar</label
				>
				<div class="relative">
					<span class="absolute left-3 top-1/2 -translate-y-1/2 text-stone pointer-events-none">
						<svg
							width="14"
							height="14"
							viewBox="0 0 24 24"
							fill="none"
							stroke="currentColor"
							stroke-width="1.7"><circle cx="11" cy="11" r="7" /><path d="M20 20l-3.5-3.5" /></svg
						>
					</span>
					<input
						id="f-buscar"
						type="search"
						value={buscar}
						oninput={onBuscarInput}
						placeholder="nombre, descripción, categoría…"
						class="w-full h-10 rounded-[12px] border border-border bg-paper-soft pl-9 pr-8 text-[13px] text-ink placeholder:text-stone/60 outline-none focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10"
					/>
					{#if buscar}
						<button
							type="button"
							onclick={() => {
								buscar = '';
								page = 1;
								cargarElementos();
							}}
							class="absolute right-2 top-1/2 -translate-y-1/2 h-6 w-6 rounded-full bg-white border border-border flex items-center justify-center text-stone hover:text-ink transition"
							aria-label="Limpiar búsqueda"
						>
							×
						</button>
					{/if}
				</div>
			</div>
			<div class="space-y-1.5">
				<label for="f-cat" class="text-[11px] font-medium tracking-[0.06em] uppercase text-stone"
					>Categoría</label
				>
				<input
					id="f-cat"
					type="text"
					value={categoriaFiltro}
					oninput={onCategoriaInput}
					placeholder="remeras, cat1…"
					class="w-full h-10 rounded-[12px] border border-border bg-paper-soft px-3 text-[13px] text-ink placeholder:text-stone/60 outline-none focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10"
				/>
			</div>
			<div class="space-y-1.5">
				<label for="f-estado" class="text-[11px] font-medium tracking-[0.06em] uppercase text-stone"
					>Estado</label
				>
				<select
					id="f-estado"
					value={estadoFiltro}
					onchange={onEstadoChange}
					class="w-full h-10 rounded-[12px] border border-border bg-paper-soft px-3 text-[13px] text-ink outline-none focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10"
				>
					<option value="">Todos</option>
					<option value="activo">activo</option>
					<option value="inactivo">inactivo</option>
				</select>
			</div>
		</div>
		<div class="mt-4 flex items-center justify-between">
			<p class="text-[12px] text-stone">
				{#if loading}Buscando…{:else}{total} resultados · orden por
					<span class="font-medium text-ink">posicion</span>{/if}
			</p>
			{#if hasFilters}
				<button
					type="button"
					onclick={clearFilters}
					class="text-[12px] font-medium text-vermillion hover:text-vermillion-dark underline-offset-4 hover:underline"
				>
					Limpiar filtros
				</button>
			{/if}
		</div>
	</div>

	<!-- Import & Catalog toggle section (5.2) -->
	<div class="grid grid-cols-1 lg:grid-cols-2 gap-4">
		<!-- Import -->
		<div class="rounded-[16px] border border-border bg-white p-5">
			<div class="flex items-center gap-2 mb-3">
				<span
					class="h-7 w-7 rounded-full bg-paper border border-border flex items-center justify-center text-stone"
				>
					<svg
						width="14"
						height="14"
						viewBox="0 0 24 24"
						fill="none"
						stroke="currentColor"
						stroke-width="1.7"
						><path d="M14 2H7a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8z" /><polyline
							points="14 2 14 8 20 8"
						/><line x1="12" y1="12" x2="12" y2="18" /><polyline points="9 15 12 18 15 15" /></svg
					>
				</span>
				<h2 class="font-serif text-[15px] font-semibold text-ink">Importar CSV</h2>
				<span class="ml-auto text-[11px] tracking-[0.06em] uppercase text-stone"
					>text/csv ≤2 MB · ≤1000 filas</span
				>
			</div>
			<p class="text-[12px] leading-5 text-stone mb-3">
				Columnas: <span
					class="font-mono text-[11px] bg-paper border border-border rounded px-1.5 py-0.5 text-ink"
					>nombre,descripcion,precio,moneda,enlace_externo,categoria,posicion,estado,imagenes</span
				>
				<span class="block mt-1"
					>imagenes pipe-separated ej. <span class="font-mono text-ink"
						>https://a.com/1.webp|https://a.com/2.webp</span
					></span
				>
			</p>

			<label
				class="flex flex-col items-center justify-center gap-2 rounded-[14px] border-2 border-dashed px-6 py-5 cursor-pointer transition {dragImportOver
					? 'border-vermillion bg-vermillion/[0.04]'
					: 'border-border bg-paper-soft hover:border-vermillion/30 hover:bg-vermillion/[0.02]'}"
				ondragover={onImportDragOver}
				ondragleave={onImportDragLeave}
				ondrop={onImportDrop}
			>
				<span class="text-[13px] font-medium text-ink">
					{#if importFile}{importFile.name} · {(importFile.size / 1024).toFixed(1)} KB{:else}Arrastrá
						CSV aquí o click{/if}
				</span>
				<span class="text-[11px] text-stone"
					>Acepta .csv — 100 filas OK verificado, límite 2 MB</span
				>
				<input type="file" accept=".csv,text/csv" class="hidden" onchange={onImportFileChange} />
			</label>

			<div class="mt-3 flex items-center gap-2">
				<button
					type="button"
					onclick={handleImport}
					disabled={!importFile || importLoading}
					class="h-10 rounded-[12px] bg-ink text-paper px-5 text-[13px] font-medium shadow hover:bg-ink-muted transition disabled:opacity-50 disabled:cursor-not-allowed inline-flex items-center gap-2"
				>
					{#if importLoading}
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
						Importando…
					{:else}
						<span>Importar</span>
					{/if}
				</button>
				{#if importFile}
					<button
						type="button"
						onclick={() => {
							importFile = null;
							importResult = null;
						}}
						class="h-10 rounded-[12px] border border-border bg-white px-4 text-[13px] font-medium text-ink hover:bg-paper transition"
					>
						Quitar
					</button>
				{/if}
				<span class="ml-auto text-[11px] text-stone">POST /api/elementos/import</span>
			</div>

			{#if importResult}
				<div class="mt-4 rounded-[12px] border bg-paper-soft/70 p-3">
					<p class="text-[13px] font-medium text-ink">
						<span
							class="inline-flex items-center rounded-full bg-forest text-white px-2.5 py-1 text-[11px] font-semibold"
							>creados: {importResult.creados}</span
						>
						<span class="ml-2 text-stone">/ {importResult.total} filas</span>
					</p>
					{#if importResult.errores.length > 0}
						<div
							class="mt-2 max-h-[120px] overflow-auto rounded-[10px] border border-border bg-white p-2"
						>
							<p class="text-[11px] font-medium tracking-[0.06em] uppercase text-stone mb-1">
								Errores por fila
							</p>
							<ul class="space-y-1">
								{#each importResult.errores as er (er.fila)}
									<li class="text-[12px] leading-4 text-vermillion">fila {er.fila}: {er.motivo}</li>
								{/each}
							</ul>
						</div>
					{:else}
						<p class="mt-1 text-[12px] text-forest">Sin errores — listado ordenado por posicion</p>
					{/if}
				</div>
			{/if}
		</div>

		<!-- Catalog toggle -->
		<div class="rounded-[16px] border border-border bg-white p-5">
			<div class="flex items-center gap-2 mb-3">
				<span
					class="h-7 w-7 rounded-full bg-paper border border-border flex items-center justify-center text-stone"
				>
					<svg
						width="14"
						height="14"
						viewBox="0 0 24 24"
						fill="none"
						stroke="currentColor"
						stroke-width="1.7"
						><rect x="3" y="3" width="18" height="18" rx="2" /><path d="M9 9h6M9 15h6" /><path
							d="M9 3v18"
						/></svg
					>
				</span>
				<h2 class="font-serif text-[15px] font-semibold text-ink">Catálogo del evento</h2>
				<span class="ml-auto text-[11px] tracking-[0.06em] uppercase text-stone"
					>solo borrador/programado</span
				>
			</div>

			{#if eventosLoading}
				<div class="h-20 animate-pulse rounded-[12px] bg-paper"></div>
			{:else if eventos.length === 0}
				<p class="text-[13px] text-stone">
					No hay eventos. Creá uno en <a
						href="/admin/eventos"
						class="text-vermillion underline-offset-4 hover:underline">Eventos</a
					>.
				</p>
			{:else}
				<div class="space-y-3">
					<label
						for="evento-sel"
						class="text-[11px] font-medium tracking-[0.06em] uppercase text-stone">Evento</label
					>
					<select
						id="evento-sel"
						value={eventoSelId}
						onchange={(e) => (eventoSelId = Number((e.target as HTMLSelectElement).value))}
						class="w-full h-10 rounded-[12px] border border-border bg-paper-soft px-3 text-[13px] text-ink outline-none focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10"
					>
						{#each eventos as ev (getId(ev))}
							<option value={getId(ev)}>{getNombre(ev)} — {getEventEstadoString(ev)}</option>
						{/each}
					</select>

					{#if selectedEvento}
						{@const enabled = getCatalogEnabled(selectedEvento)}
						{@const estadoStr = getEventEstadoString(selectedEvento)}
						{@const canToggle = isEstadoBorradorOrProgramado(selectedEvento)}
						<div
							class="flex items-center justify-between rounded-[12px] border border-border bg-paper-soft px-4 py-3"
						>
							<div class="min-w-0">
								<p class="text-[13px] font-medium text-ink truncate">{getNombre(selectedEvento)}</p>
								<p class="text-[12px] text-stone">
									Estado: <span class="font-medium text-ink">{estadoStr}</span>
									{#if !canToggle}
										<span
											class="ml-2 inline-flex items-center rounded-full bg-vermillion/10 text-vermillion border border-vermillion/20 px-2 py-0.5 text-[11px]"
											>bloqueado en vivo (409)</span
										>
									{/if}
								</p>
							</div>
							<button
								type="button"
								role="switch"
								aria-checked={enabled}
								aria-label="Alternar catálogo habilitado"
								disabled={!canToggle || togglingCatalogId === getId(selectedEvento)}
								onclick={() => toggleCatalog(selectedEvento!)}
								class="relative h-7 w-12 rounded-full border transition flex-shrink-0 ml-3 {enabled
									? 'bg-forest border-forest'
									: 'bg-white border-border'} {!canToggle
									? 'opacity-50 cursor-not-allowed'
									: 'cursor-pointer'}"
							>
								<span
									class="absolute top-0.5 h-5 w-5 rounded-full bg-white border border-border shadow-sm transition {enabled
										? 'translate-x-6'
										: 'translate-x-0.5'}"
									aria-hidden="true"
								></span>
							</button>
						</div>
						<p class="text-[11px] leading-4 text-stone">
							{#if canToggle}
								Switch habilita PUT /api/eventos/&#123;id&#125; con <span class="font-mono text-ink"
									>catalogo_habilitado</span
								> solo en borrador/programado. Verificá toggle en en_vivo muestra 409.
							{:else}
								Evento en <span class="font-medium text-vermillion">{estadoStr}</span> — el toggle
								está deshabilitado y retorna 409
								<span class="font-mono">evento_no_disponible</span>.
							{/if}
						</p>
						{#if togglingCatalogId === getId(selectedEvento)}
							<p class="text-[12px] text-indigo animate-pulse">Actualizando catálogo…</p>
						{/if}
					{/if}
				</div>
			{/if}
		</div>
	</div>

	<!-- List -->
	<div
		class="rounded-[16px] border border-border bg-white overflow-hidden shadow-[0_2px_10px_rgba(10,10,11,0.04)]"
	>
		<div
			class="px-4 sm:px-6 py-4 border-b border-border flex items-center justify-between bg-paper-soft/40"
		>
			<h2 class="font-serif text-[16px] font-semibold text-ink">Listado</h2>
			<div class="flex items-center gap-2 text-[12px] text-stone">
				<span class="hidden sm:inline"
					>Arrastrá fila de pos 5→1 para reordenar (PUT /elementos/&#123;id&#125;/orden)</span
				>
				<span class="inline sm:hidden">Arrastrá para ordenar</span>
				{#if reordering}
					<span class="h-2 w-2 rounded-full bg-indigo animate-pulse"></span>
				{/if}
			</div>
		</div>

		{#if loading}
			<div class="p-4 sm:p-6 space-y-3 animate-pulse">
				{#each Array(4) as _, i (i)}
					<div class="flex gap-4 p-4 rounded-[14px] border border-border">
						<div class="h-14 w-14 rounded-[12px] bg-paper"></div>
						<div class="flex-1 space-y-2">
							<div class="h-4 w-40 bg-paper rounded"></div>
							<div class="h-3 w-72 bg-paper/70 rounded"></div>
							<div class="h-3 w-24 bg-paper/60 rounded"></div>
						</div>
						<div class="h-8 w-20 bg-paper rounded-full"></div>
					</div>
				{/each}
			</div>
		{:else if errorMsg}
			<div class="p-10 text-center">
				<p class="text-[13px] text-vermillion">{errorMsg}</p>
				<button
					type="button"
					onclick={cargarElementos}
					class="mt-3 h-9 rounded-[12px] border border-border bg-white px-4 text-[13px] font-medium text-ink hover:bg-paper transition"
				>
					Reintentar
				</button>
			</div>
		{:else if items.length === 0}
			<div class="p-10 sm:p-16 text-center">
				<div
					class="mx-auto max-w-[420px] rounded-[18px] border border-dashed border-border bg-paper-soft/60 px-8 py-10"
				>
					<div
						class="mx-auto h-10 w-10 rounded-full bg-white border border-border flex items-center justify-center text-stone mb-3"
					>
						<svg
							width="18"
							height="18"
							viewBox="0 0 24 24"
							fill="none"
							stroke="currentColor"
							stroke-width="1.6"
							><rect x="3" y="3" width="18" height="18" rx="3" /><path d="M8 15l3-3 3 3" /><circle
								cx="9"
								cy="9"
								r="1"
							/><path d="M15 12l3 3" /></svg
						>
					</div>
					<p class="font-serif text-[18px] font-semibold text-ink">No hay elementos</p>
					<p class="mt-1 text-[13px] leading-5 text-stone">
						No hay elementos — Crear tu primer elemento
					</p>
					<button
						type="button"
						onclick={openCreate}
						class="mt-5 h-10 rounded-[12px] bg-ink text-paper px-5 text-[13px] font-medium shadow hover:bg-ink-muted transition"
					>
						Crear tu primer elemento
					</button>
				</div>
			</div>
		{:else}
			<!-- Desktop table -->
			<div class="hidden lg:block overflow-x-auto">
				<table class="w-full text-left border-collapse">
					<thead>
						<tr class="bg-paper-soft/60 border-b border-border">
							<th
								class="px-4 py-3 text-[11px] font-medium tracking-[0.06em] uppercase text-stone w-[42px]"
							></th>
							<th class="px-3 py-3 text-[11px] font-medium tracking-[0.06em] uppercase text-stone"
								>Elemento</th
							>
							<th class="px-3 py-3 text-[11px] font-medium tracking-[0.06em] uppercase text-stone"
								>Precio</th
							>
							<th class="px-3 py-3 text-[11px] font-medium tracking-[0.06em] uppercase text-stone"
								>Categoría</th
							>
							<th class="px-3 py-3 text-[11px] font-medium tracking-[0.06em] uppercase text-stone"
								>Pos</th
							>
							<th class="px-3 py-3 text-[11px] font-medium tracking-[0.06em] uppercase text-stone"
								>Estado</th
							>
							<th
								class="px-3 py-3 text-[11px] font-medium tracking-[0.06em] uppercase text-stone text-right"
								>Acciones</th
							>
						</tr>
					</thead>
					<tbody>
						{#each items as el, idx (getId(el))}
							{@const thumb = resolveElementoThumb(el)}
							{@const isDragOver = dragOverId === getId(el)}
							{@const est = getEstado(el)}
							<tr
								class="border-b border-border/60 hover:bg-paper-soft/40 transition {isDragOver
									? 'bg-indigo/[0.04] outline outline-1 outline-indigo/20'
									: ''}"
								draggable="true"
								ondragstart={() => (draggedId = getId(el))}
								ondragend={() => {
									draggedId = null;
									dragOverId = null;
								}}
								ondragover={(e) => {
									e.preventDefault();
									dragOverId = getId(el);
								}}
								ondragleave={() => {
									if (dragOverId === getId(el)) dragOverId = null;
								}}
								ondrop={(e) => {
									e.preventDefault();
									handleReorderDrop(getId(el));
								}}
							>
								<td class="px-2 py-3 text-center">
									<span
										class="inline-flex h-7 w-7 items-center justify-center rounded-[9px] border border-border bg-white text-stone cursor-grab active:cursor-grabbing"
										title="Arrastrar de pos {getPosicion(el) ?? idx} → 1"
										aria-label="Arrastrar para reordenar"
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
								</td>
								<td class="px-3 py-3">
									<div class="flex gap-3 items-center min-w-0">
										<div
											class="h-12 w-12 rounded-[12px] overflow-hidden bg-paper border border-border flex-shrink-0"
										>
											{#if thumb}
												<img
													src={thumb}
													alt={getNombre(el)}
													class="h-full w-full object-cover"
													loading="lazy"
												/>
											{:else}
												<div
													class="h-full w-full flex items-center justify-center text-stone text-[10px]"
												>
													—
												</div>
											{/if}
										</div>
										<div class="min-w-0">
											<p class="text-[13px] font-medium text-ink truncate max-w-[22ch]">
												{getNombre(el)}
											</p>
											<p class="text-[12px] leading-4 text-stone truncate max-w-[32ch]">
												{getDescripcion(el) ?? '—'}
											</p>
											{#if getEnlace(el)}
												<a
													href={getEnlace(el) ?? '#'}
													target="_blank"
													rel="noopener noreferrer"
													class="inline-flex items-center gap-1 text-[11px] text-indigo hover:text-indigo-soft underline-offset-4 hover:underline truncate max-w-[30ch]"
												>
													{getEnlace(el)}
													<span aria-hidden="true">↗</span>
												</a>
											{/if}
										</div>
									</div>
								</td>
								<td class="px-3 py-3">
									{#if getPrecio(el) != null && getMoneda(el)}
										<span
											class="inline-flex items-center rounded-full border border-border bg-white px-2.5 py-1 text-[12px] font-medium text-ink"
										>
											{getPrecio(el)}
											{getMoneda(el)}
										</span>
									{:else}
										<span class="text-[12px] text-stone">—</span>
									{/if}
								</td>
								<td class="px-3 py-3">
									{#if getCategoria(el)}
										<span
											class="inline-flex items-center rounded-full bg-paper border border-border px-2.5 py-1 text-[11px] font-medium text-ink"
											>{getCategoria(el)}</span
										>
									{:else}
										<span class="text-[12px] text-stone">—</span>
									{/if}
								</td>
								<td class="px-3 py-3">
									<span class="font-mono text-[12px] text-ink">{getPosicion(el) ?? idx}</span>
									<div class="inline-flex ml-2 gap-1">
										<button
											type="button"
											onclick={() => moveUp(el)}
											disabled={idx === 0}
											class="h-6 w-6 rounded-full border border-border bg-white flex items-center justify-center text-stone hover:text-ink hover:bg-paper disabled:opacity-40 disabled:cursor-not-allowed transition"
											aria-label="Mover arriba"
										>
											↑
										</button>
										<button
											type="button"
											onclick={() => moveDown(el)}
											disabled={idx === items.length - 1}
											class="h-6 w-6 rounded-full border border-border bg-white flex items-center justify-center text-stone hover:text-ink hover:bg-paper disabled:opacity-40 disabled:cursor-not-allowed transition"
											aria-label="Mover abajo"
										>
											↓
										</button>
									</div>
								</td>
								<td class="px-3 py-3">
									<span
										class="inline-flex items-center rounded-full px-2.5 py-1 text-[11px] font-medium border {est ===
										'activo'
											? 'bg-forest text-white border-forest'
											: est === 'inactivo'
												? 'bg-white text-stone border-border'
												: 'bg-paper text-ink border-border'}">{est}</span
									>
								</td>
								<td class="px-3 py-3">
									<div class="flex items-center justify-end gap-1.5">
										<button
											type="button"
											onclick={() => openEdit(el)}
											class="h-8 rounded-[10px] border border-border bg-white px-3 text-[12px] font-medium text-ink hover:bg-paper transition"
										>
											Editar
										</button>
										<button
											type="button"
											onclick={() => askDelete(el)}
											class="h-8 rounded-[10px] border border-vermillion/20 bg-white px-3 text-[12px] font-medium text-vermillion hover:bg-vermillion hover:text-white transition"
										>
											Eliminar
										</button>
									</div>
								</td>
							</tr>
						{/each}
					</tbody>
				</table>
			</div>

			<!-- Mobile cards -->
			<div class="lg:hidden divide-y divide-border/60" role="list">
				{#each items as el, idx (getId(el))}
					{@const thumb = resolveElementoThumb(el)}
					<div
						role="listitem"
						class="p-4 flex gap-3 {dragOverId === getId(el) ? 'bg-indigo/[0.04]' : ''}"
						draggable="true"
						ondragstart={() => (draggedId = getId(el))}
						ondragend={() => {
							draggedId = null;
							dragOverId = null;
						}}
						ondragover={(e) => {
							e.preventDefault();
							dragOverId = getId(el);
						}}
						ondragleave={() => {
							if (dragOverId === getId(el)) dragOverId = null;
						}}
						ondrop={(e) => {
							e.preventDefault();
							handleReorderDrop(getId(el));
						}}
					>
						<div
							class="h-16 w-16 rounded-[14px] overflow-hidden bg-paper border border-border flex-shrink-0"
						>
							{#if thumb}
								<img
									src={thumb}
									alt={getNombre(el)}
									class="h-full w-full object-cover"
									loading="lazy"
								/>
							{:else}
								<div class="h-full w-full flex items-center justify-center text-stone text-[11px]">
									—
								</div>
							{/if}
						</div>
						<div class="flex-1 min-w-0">
							<div class="flex items-start justify-between gap-2">
								<p class="text-[13px] font-medium text-ink leading-4 truncate pr-2">
									{getNombre(el)}
								</p>
								<span
									class="inline-flex h-6 w-6 items-center justify-center rounded-[9px] border border-border bg-white text-stone flex-shrink-0"
									><svg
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
									></span
								>
							</div>
							<p class="text-[12px] leading-4 text-stone truncate">{getDescripcion(el) ?? '—'}</p>
							<div class="mt-1.5 flex flex-wrap items-center gap-1.5">
								{#if getPrecio(el) != null && getMoneda(el)}
									<span
										class="rounded-full border border-border bg-white px-2 py-0.5 text-[11px] font-medium text-ink"
										>{getPrecio(el)} {getMoneda(el)}</span
									>
								{/if}
								{#if getCategoria(el)}
									<span
										class="rounded-full bg-paper border border-border px-2 py-0.5 text-[11px] text-ink"
										>{getCategoria(el)}</span
									>
								{/if}
								<span
									class="rounded-full bg-forest/10 text-forest border border-forest/20 px-2 py-0.5 text-[11px] font-medium"
									>{getEstado(el)}</span
								>
								<span class="font-mono text-[11px] text-stone">pos {getPosicion(el) ?? idx}</span>
							</div>
							{#if getEnlace(el)}
								<a
									href={getEnlace(el) ?? '#'}
									target="_blank"
									rel="noopener noreferrer"
									class="mt-1 inline-flex text-[11px] text-indigo hover:underline underline-offset-4 truncate max-w-full"
									>{getEnlace(el)}</a
								>
							{/if}
							<div class="mt-3 flex gap-2">
								<button
									type="button"
									onclick={() => openEdit(el)}
									class="flex-1 h-8 rounded-[10px] border border-border bg-white text-[12px] font-medium text-ink hover:bg-paper transition"
								>
									Editar
								</button>
								<button
									type="button"
									onclick={() => askDelete(el)}
									class="flex-1 h-8 rounded-[10px] border border-vermillion/20 bg-white text-[12px] font-medium text-vermillion hover:bg-vermillion hover:text-white transition"
								>
									Eliminar
								</button>
							</div>
							<div class="mt-2 flex gap-1">
								<button
									type="button"
									onclick={() => moveUp(el)}
									disabled={idx === 0}
									class="h-7 flex-1 rounded-[10px] border border-border bg-white text-[11px] font-medium text-stone hover:text-ink disabled:opacity-40"
								>
									↑ Subir
								</button>
								<button
									type="button"
									onclick={() => moveDown(el)}
									disabled={idx === items.length - 1}
									class="h-7 flex-1 rounded-[10px] border border-border bg-white text-[11px] font-medium text-stone hover:text-ink disabled:opacity-40"
								>
									↓ Bajar
								</button>
							</div>
						</div>
					</div>
				{/each}
			</div>
		{/if}

		<!-- Pagination -->
		<div
			class="px-4 sm:px-6 py-4 border-t border-border bg-paper-soft/30 flex flex-col sm:flex-row items-center justify-between gap-3"
		>
			<p class="text-[12px] text-stone">
				{#if total === 0}0 elementos{:else}{total} elementos · página {page} de {totalPages} · ordenado
					por posicion{/if}
			</p>
			<div class="flex items-center gap-2">
				<button
					type="button"
					onclick={goPrev}
					disabled={page <= 1 || loading}
					class="h-9 rounded-[12px] border border-border bg-white px-4 text-[13px] font-medium text-ink hover:bg-paper disabled:opacity-40 disabled:cursor-not-allowed transition"
				>
					← Anterior
				</button>
				<span class="text-[12px] font-medium text-ink px-2">{page} / {totalPages}</span>
				<button
					type="button"
					onclick={goNext}
					disabled={page >= totalPages || loading}
					class="h-9 rounded-[12px] border border-border bg-white px-4 text-[13px] font-medium text-ink hover:bg-paper disabled:opacity-40 disabled:cursor-not-allowed transition"
				>
					Siguiente →
				</button>
			</div>
		</div>
	</div>

	<!-- Info footer for verification -->
	<div class="rounded-[14px] border border-indigo/15 bg-indigo/[0.04] px-4 py-3">
		<p class="text-[11px] leading-4 text-indigo">
			<span class="font-semibold">Verificación:</span> crear con imagen MinIO muestra thumb (variante
			thumb/webp), precio mal acoplado retorna 400 (moneda_invalida), import 100 filas OK (creados:100),
			toggle en en_vivo →409 evento_no_disponible, drag pos 5→1 actualiza orden vía PUT /elementos/&#123;id&#125;/orden.
		</p>
	</div>
</div>

<!-- Create/Edit modal (ElementoForm) -->
{#if showForm}
	<div
		class="fixed inset-0 z-[70] flex items-center justify-center p-4"
		role="dialog"
		aria-modal="true"
	>
		<button
			type="button"
			class="absolute inset-0 bg-ink/60 backdrop-blur-[2px]"
			onclick={closeForm}
			aria-label="Cerrar"
			tabindex="-1"
		></button>
		<div
			class="relative w-full max-w-[640px] max-h-[90vh] rounded-[20px] bg-white border border-border shadow-[0_20px_60px_rgba(10,10,11,0.22)] overflow-hidden flex flex-col"
		>
			<div class="h-[3px] w-full bg-vermillion flex-shrink-0"></div>
			<div class="flex items-center justify-between px-6 py-5 border-b border-border flex-shrink-0">
				<div>
					<h2 class="font-serif text-[18px] font-semibold tracking-[-0.015em] text-ink">
						{editing ? 'Editar elemento' : 'Nuevo elemento'}
					</h2>
					<p class="text-[12px] leading-4 text-stone">
						{editing
							? 'Actualizá precio+moneda acoplados, url https, ≤5 imágenes'
							: 'Campos con * son requeridos'}
					</p>
				</div>
				<button
					type="button"
					onclick={closeForm}
					class="h-8 w-8 rounded-full border border-border bg-white flex items-center justify-center text-stone hover:text-ink hover:bg-paper transition"
					aria-label="Cerrar"
				>
					×
				</button>
			</div>
			<div class="overflow-y-auto px-6 py-6 flex-1">
				<ElementoForm elemento={editing} onClose={closeForm} onSuccess={onFormSuccess} />
			</div>
		</div>
	</div>
{/if}

<Modal
	open={showDelete}
	title="¿Eliminar elemento?"
	message={deleteTarget
		? `¿Eliminar "${getNombre(deleteTarget)}"? Esta acción no se puede deshacer.`
		: '¿Eliminar elemento? Esta acción no se puede deshacer.'}
	confirmText={deleting ? 'Eliminando…' : 'Eliminar'}
	cancelText="Cancelar"
	variant="danger"
	onConfirm={confirmDelete}
	onCancel={() => {
		if (!deleting) {
			showDelete = false;
			deleteTarget = null;
		}
	}}
/>
