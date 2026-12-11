<script lang="ts">
	import { apiFetch, ApiError } from '../../../lib/api';
	import { toast } from '../../../lib/stores/toast.svelte';
	import PreguntaForm from '../../../lib/components/PreguntaForm.svelte';
	import Modal from '../../../lib/components/Modal.svelte';
	import { goto } from '$app/navigation';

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
		createdAt?: string;
		updatedAt?: string;
	};

	type ListResponse = {
		items: Pregunta[];
		total: number;
		page: number;
		pageSize: number;
	};

	// Filters
	let buscar = $state('');
	let categoria = $state('');
	let dificultad = $state('');
	let estado = $state('');
	let pageNum = $state(1);
	const pageSize = 20;

	let items = $state<Pregunta[]>([]);
	let total = $state(0);
	let loading = $state(false);
	let hasLoaded = $state(false);

	let showForm = $state(false);
	let editing = $state<Pregunta | null>(null);

	let showDelete = $state(false);
	let toDelete = $state<Pregunta | null>(null);
	let deleting = $state(false);

	// Import CSV state
	let showImport = $state(false);
	let importFile = $state<File | null>(null);
	let importPreview = $state<{ header: string[]; rows: string[][] } | null>(null);
	let importProgress = $state(0);
	let importResult = $state<{
		total: number;
		creadas: number;
		errores: { fila: number; motivo: string }[];
	} | null>(null);
	let importing = $state(false);
	let importErrors = $state<{ fila: number; motivo: string }[]>([]);
	let useSerie = $state(false);

	// Init from URL
	$effect(() => {
		if (typeof window !== 'undefined' && !hasLoaded) {
			const params = new URLSearchParams(window.location.search);
			buscar = params.get('buscar') ?? '';
			categoria = params.get('categoria') ?? '';
			dificultad = params.get('dificultad') ?? '';
			estado = params.get('estado') ?? '';
			pageNum = Number(params.get('page') ?? 1) || 1;
			void load();
		}
	});

	function syncUrl() {
		if (typeof window === 'undefined') return;
		const p = new URLSearchParams();
		if (buscar.trim()) p.set('buscar', buscar.trim());
		if (categoria.trim()) p.set('categoria', categoria.trim());
		if (dificultad) p.set('dificultad', dificultad);
		if (estado) p.set('estado', estado);
		if (pageNum !== 1) p.set('page', String(pageNum));
		const qs = p.toString();
		const url = qs ? `/admin/preguntas?${qs}` : '/admin/preguntas';
		goto(url, { replaceState: true }).catch(() => {
			window.history.replaceState({}, '', url);
		});
	}

	async function load() {
		loading = true;
		try {
			const params = new URLSearchParams();
			if (buscar.trim()) params.set('buscar', buscar.trim());
			if (categoria.trim()) params.set('categoria', categoria.trim());
			if (dificultad) params.set('dificultad', dificultad);
			if (estado) params.set('estado', estado);
			params.set('page', String(pageNum));
			params.set('pageSize', String(pageSize));

			const data = await apiFetch<ListResponse>(`/api/preguntas?${params.toString()}`);
			// Normalize items: backend may return different casing? PreguntaResponse uses Pascal but JSON may be camel/snake?
			// Our mapping in service returns Pascal but serialized as camel? Actually DTO is record with Pascal, but System.Text.Json default is camel?
			// However our api returns JSON with camelCase? Test helper expects "preguntaId" etc. Let's normalize.
			const rawItems = data as unknown as { items?: unknown; Items?: unknown } as {
				items?: Pregunta[];
				Items?: Pregunta[];
			};
			const list = (data.items ??
				(data as unknown as { Items: Pregunta[] }).Items ??
				[]) as Pregunta[];
			// Normalize each item to have our fields
			items = list.map((p: unknown) => normalizePregunta(p as Record<string, unknown>));
			total =
				(data as unknown as { total?: number; Total?: number }).total ??
				(data as unknown as { Total: number }).Total ??
				0;
			hasLoaded = true;
			syncUrl();
		} catch (e: unknown) {
			if (e instanceof ApiError) toast.error(e.message);
			else toast.error('Error al cargar preguntas');
		} finally {
			loading = false;
		}
	}

	function normalizePregunta(raw: Record<string, unknown>): Pregunta {
		// support both camelCase and snake_case and Pascal
		const id = (raw['id'] as number) ?? (raw['Id'] as number) ?? 0;
		const enunciado = (raw['enunciado'] as string) ?? (raw['Enunciado'] as string) ?? '';
		const opcionesRaw = (raw['opciones'] as string[]) ?? (raw['Opciones'] as string[]) ?? [];
		const correctaIdx =
			(raw['correctaIdx'] as number) ??
			(raw['correcta_idx'] as number) ??
			(raw['CorrectaIdx'] as number) ??
			0;
		const categoriaVal =
			(raw['categoria'] as string | null) ?? (raw['Categoria'] as string | null) ?? null;
		const dificultadVal =
			(raw['dificultad'] as string | null) ?? (raw['Dificultad'] as string | null) ?? null;
		const estadoVal = (raw['estado'] as string | null) ?? (raw['Estado'] as string | null) ?? null;
		const explicacionVal =
			(raw['explicacion'] as string | null) ?? (raw['Explicacion'] as string | null) ?? null;
		const imagen =
			(raw['imagenUrl'] as string | null) ??
			(raw['imagen_url'] as string | null) ??
			(raw['ImagenUrl'] as string | null) ??
			null;
		const organizadorId =
			(raw['organizadorId'] as number) ??
			(raw['organizador_id'] as number) ??
			(raw['OrganizadorId'] as number) ??
			0;
		return {
			id,
			organizadorId,
			enunciado,
			opciones: opcionesRaw ?? [],
			correctaIdx,
			correcta_idx: correctaIdx,
			categoria: categoriaVal,
			dificultad: dificultadVal,
			estado: estadoVal,
			explicacion: explicacionVal,
			imagenUrl: imagen,
			imagen_url: imagen
		};
	}

	function onSearch() {
		pageNum = 1;
		void load();
	}

	function clearFilters() {
		buscar = '';
		categoria = '';
		dificultad = '';
		estado = '';
		pageNum = 1;
		void load();
	}

	function openCreate() {
		editing = null;
		showForm = true;
	}

	function openEdit(p: Pregunta) {
		editing = p;
		showForm = true;
	}

	function closeForm() {
		showForm = false;
		editing = null;
	}

	function onSaved() {
		closeForm();
		void load();
	}

	function askDelete(p: Pregunta) {
		toDelete = p;
		showDelete = true;
	}

	async function confirmDelete() {
		if (!toDelete) return;
		deleting = true;
		try {
			await apiFetch(`/api/preguntas/${toDelete.id}`, { method: 'DELETE' });
			toast.success('Pregunta eliminada');
			showDelete = false;
			toDelete = null;
			void load();
		} catch (e: unknown) {
			if (e instanceof ApiError) toast.error(e.message);
			else toast.error('Error al eliminar');
		} finally {
			deleting = false;
		}
	}

	function totalPages(): number {
		return Math.max(1, Math.ceil(total / pageSize));
	}

	function goPage(n: number) {
		const max = totalPages();
		if (n < 1 || n > max) return;
		pageNum = n;
		void load();
	}

	function badgeEstado(est?: string | null): { label: string; cls: string } {
		const e = (est ?? 'borrador').toLowerCase();
		if (e === 'publicada')
			return { label: 'Publicada', cls: 'bg-forest/10 text-forest border-forest/20' };
		if (e === 'archivada')
			return { label: 'Archivada', cls: 'bg-stone/10 text-stone border-stone/20' };
		return { label: 'Borrador', cls: 'bg-amber-50 text-amber-700 border-amber-200' };
	}

	function badgeDificultad(d?: string | null): { label: string; cls: string } {
		const v = (d ?? 'medio').toLowerCase();
		if (v === 'facil')
			return { label: 'Fácil', cls: 'bg-emerald-50 text-emerald-700 border-emerald-200' };
		if (v === 'dificil')
			return { label: 'Difícil', cls: 'bg-vermillion/10 text-vermillion border-vermillion/20' };
		return { label: 'Medio', cls: 'bg-indigo-soft text-indigo border-indigo/20' };
	}

	// CSV import helpers
	function parseCsvLine(line: string): string[] {
		const fields: string[] = [];
		let cur = '';
		let inQuotes = false;
		for (let i = 0; i < line.length; i++) {
			const c = line[i];
			if (c === '"') {
				if (inQuotes && i + 1 < line.length && line[i + 1] === '"') {
					cur += '"';
					i++;
				} else {
					inQuotes = !inQuotes;
				}
			} else if (c === ',' && !inQuotes) {
				fields.push(cur);
				cur = '';
			} else {
				cur += c;
			}
		}
		fields.push(cur);
		return fields.map((f) => {
			let t = f.trim();
			if (t.length >= 2 && t.startsWith('"') && t.endsWith('"'))
				t = t.slice(1, -1).replace(/""/g, '"');
			return t;
		});
	}

	async function handleImportFile(e: Event) {
		const input = e.target as HTMLInputElement;
		const f = input.files?.[0] ?? null;
		importFile = f;
		importPreview = null;
		importResult = null;
		importErrors = [];
		importProgress = 0;
		if (!f) return;
		if (f.size > 2 * 1024 * 1024) {
			toast.error('CSV máximo 2 MB');
			return;
		}
		try {
			const text = await f.text();
			const rawLines = text.split(/\r?\n/).filter((l) => l.trim() !== '');
			if (rawLines.length < 2) {
				toast.error('CSV vacío o sin datos');
				return;
			}
			const header = parseCsvLine(rawLines[0]).map((h) => h.trim().toLowerCase());
			const rows = rawLines.slice(1, 6).map((l) => parseCsvLine(l));
			importPreview = { header, rows };
		} catch {
			toast.error('Error leyendo CSV');
		}
	}

	async function doImport() {
		if (!importFile) {
			toast.error('Seleccioná un CSV');
			return;
		}
		importing = true;
		importProgress = 5;
		importResult = null;
		importErrors = [];
		try {
			if (!useSerie) {
				// Try backend import endpoint first
				const fd = new FormData();
				fd.append('file', importFile);
				importProgress = 30;
				try {
					const res = await apiFetch<{
						total: number;
						creadas: number;
						errores: { fila: number; motivo: string }[];
					}>(`/api/preguntas/import`, { method: 'POST', body: fd });
					importProgress = 100;
					const normalized = {
						total:
							(res as unknown as { total?: number; Total?: number }).total ??
							(res as unknown as { Total: number }).Total ??
							0,
						creadas:
							(res as unknown as { creadas?: number; Creadas?: number }).creadas ??
							(res as unknown as { Creadas: number }).Creadas ??
							0,
						errores:
							(
								res as unknown as {
									errores?: { fila: number; motivo: string }[];
									Errores?: { fila: number; motivo: string }[];
								}
							).errores ??
							(res as unknown as { Errores: { fila: number; motivo: string }[] }).Errores ??
							[]
					};
					importResult = normalized;
					importErrors = normalized.errores ?? [];
					if (normalized.creadas > 0) {
						toast.success(`Importadas ${normalized.creadas} de ${normalized.total}`);
						void load();
					}
					if (normalized.errores?.length)
						toast.error(`${normalized.errores.length} filas con error`);
					else if (normalized.creadas === 0) toast.error('Ninguna fila importada');
				} catch (err: unknown) {
					if (err instanceof ApiError && err.status === 404) {
						// fallback to serie
						toast.info('Import endpoint no disponible, usando serie');
						await doImportSerie();
					} else if (err instanceof ApiError) {
						toast.error((err as ApiError).message);
						importProgress = 0;
					} else {
						throw err;
					}
				}
			} else {
				await doImportSerie();
			}
		} catch (e: unknown) {
			if (e instanceof ApiError) toast.error(e.message);
			else toast.error('Error en importación');
		} finally {
			importing = false;
		}
	}

	async function doImportSerie() {
		if (!importFile) return;
		const text = await importFile.text();
		const rawLines = text.split(/\r?\n/);
		const lines = rawLines.filter((l) => l.trim() !== '' || l === rawLines[0]);
		if (lines.length === 0) return;
		// remove trailing empty
		if (lines.length > 0 && !lines[lines.length - 1].trim()) lines.pop();
		const header = parseCsvLine(lines[0]).map((h) => h.trim().toLowerCase());
		const required = ['enunciado', 'opciones', 'correcta_idx'];
		for (const r of required) {
			if (!header.includes(r)) {
				toast.error(`Falta columna requerida: ${r}`);
				importing = false;
				return;
			}
		}
		const idxEn = header.indexOf('enunciado');
		const idxOp = header.indexOf('opciones');
		const idxCorr = header.indexOf('correcta_idx');
		const idxCat = header.indexOf('categoria');
		const idxDif = header.indexOf('dificultad');
		const idxEst = header.indexOf('estado');
		const idxExp = header.indexOf('explicacion');
		const idxImg = header.indexOf('imagen_url');

		const totalRows = lines.length - 1;
		let creadas = 0;
		const errores: { fila: number; motivo: string }[] = [];
		const chunkSize = 10;
		for (let start = 1; start < lines.length; start += chunkSize) {
			const chunk = lines.slice(start, Math.min(start + chunkSize, lines.length));
			const promises = chunk.map(async (line, offset) => {
				const fila = start + offset + 1; // 1-indexed with header =1
				if (!line.trim()) return;
				const fields = parseCsvLine(line);
				if (fields.length !== header.length) {
					errores.push({ fila, motivo: 'columnas_no_coinciden' });
					return;
				}
				const enunciado = idxEn >= 0 ? fields[idxEn].trim() : '';
				const opcionesRaw = idxOp >= 0 ? fields[idxOp].trim() : '';
				const correctaRaw = idxCorr >= 0 ? fields[idxCorr].trim() : '';
				const categoriaRaw = idxCat >= 0 ? fields[idxCat].trim() : '';
				const dificultadRaw = idxDif >= 0 ? fields[idxDif].trim() : '';
				const estadoRaw = idxEst >= 0 ? fields[idxEst].trim() : '';
				const explicacionRaw = idxExp >= 0 ? fields[idxExp].trim() : '';
				const imagenRaw = idxImg >= 0 ? fields[idxImg].trim() : '';

				if (!enunciado || enunciado.length > 2000) {
					errores.push({ fila, motivo: 'enunciado_invalido' });
					return;
				}
				if (!opcionesRaw) {
					errores.push({ fila, motivo: 'opciones_invalidas' });
					return;
				}
				const opciones = opcionesRaw
					.split('|')
					.map((o) => o.trim())
					.filter((o) => o);
				if (opciones.length < 2 || opciones.length > 5) {
					errores.push({ fila, motivo: 'opciones_invalidas' });
					return;
				}
				const correta = Number(correctaRaw);
				if (Number.isNaN(correta) || correta < 0 || correta >= opciones.length) {
					errores.push({ fila, motivo: 'correcta_idx_fuera_de_rango' });
					return;
				}
				const payload = {
					enunciado,
					opciones,
					correcta_idx: correta,
					categoria: categoriaRaw || null,
					dificultad: dificultadRaw?.toLowerCase() || 'medio',
					estado: estadoRaw?.toLowerCase() || 'publicada',
					explicacion: explicacionRaw || null,
					imagenUrl: imagenRaw || null
				};
				try {
					await apiFetch('/api/preguntas', { method: 'POST', body: JSON.stringify(payload) });
					creadas++;
				} catch (err: unknown) {
					if (err instanceof ApiError) errores.push({ fila, motivo: err.code || err.message });
					else errores.push({ fila, motivo: 'error_desconocido' });
				}
			});
			await Promise.allSettled(promises);
			importProgress = Math.round(((start + chunk.length - 1) / totalRows) * 100);
		}
		importResult = { total: totalRows, creadas, errores };
		importErrors = errores;
		if (creadas > 0) {
			toast.success(`Importadas ${creadas} de ${totalRows} (serie)`);
			void load();
		}
		if (errores.length) toast.error(`${errores.length} filas con error`);
	}

	function downloadCsvExample() {
		const csv = `enunciado,opciones,correcta_idx,categoria,dificultad,estado,explicacion,imagen_url
"¿Cuál es la capital de Francia?","París|Londres|Berlín|Roma",0,geografia,facil,publicada,"Capital francesa",""
"¿2+2?","3|4|5",1,ciencia,facil,publicada,"Suma básica",""
`;
		const blob = new Blob([csv], { type: 'text/csv;charset=utf-8;' });
		const url = URL.createObjectURL(blob);
		const a = document.createElement('a');
		a.href = url;
		a.download = 'preguntas_ejemplo.csv';
		a.click();
		URL.revokeObjectURL(url);
	}
</script>

<svelte:head>
	<title>Preguntas — PremiaLive</title>
</svelte:head>

<div class="space-y-6">
	<!-- Header -->
	<div class="flex flex-col sm:flex-row sm:items-end justify-between gap-4">
		<div>
			<p class="text-[11px] tracking-[0.14em] uppercase font-medium text-stone">Banco</p>
			<h1
				class="font-serif text-[28px] font-semibold tracking-[-0.02em] leading-none text-ink mt-1"
			>
				Preguntas
			</h1>
			<p class="text-[13px] leading-5 text-stone mt-2 max-w-[60ch]">
				Gestioná el banco por organizador. Filtros combinables, paginación y subida de imagen
				opcional.
			</p>
		</div>
		<div class="flex items-center gap-2">
			<button
				type="button"
				onclick={() => (showImport = !showImport)}
				class="h-10 rounded-[12px] border border-border bg-white px-4 text-[13px] font-medium text-ink hover:bg-paper-soft transition"
			>
				{showImport ? 'Cerrar import' : 'Importar CSV'}
			</button>
			<button
				type="button"
				onclick={openCreate}
				class="h-10 rounded-[12px] bg-ink px-5 text-[13px] font-medium text-paper hover:bg-ink-muted shadow-[0_4px_14px_rgba(0,0,0,0.12)] transition inline-flex items-center gap-2"
			>
				<span class="hidden sm:inline">Nueva pregunta</span>
				<span class="sm:hidden">Nueva</span>
				<span
					class="inline-flex h-6 w-6 items-center justify-center rounded-full bg-white/10 text-[14px]"
					>＋</span
				>
			</button>
		</div>
	</div>

	<!-- Filters -->
	<div
		class="rounded-[16px] border border-border bg-white p-4 sm:p-5 shadow-[0_2px_10px_rgba(0,0,0,0.04)]"
	>
		<div class="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-5 gap-3">
			<div class="lg:col-span-2 space-y-1.5">
				<label for="buscar" class="text-[11px] tracking-[0.08em] uppercase font-medium text-stone"
					>Buscar</label
				>
				<input
					id="buscar"
					type="text"
					bind:value={buscar}
					placeholder="Enunciado o categoría…"
					onkeydown={(e) => e.key === 'Enter' && onSearch()}
					class="w-full h-10 rounded-[12px] border border-border bg-paper-soft px-3 text-[13px] text-ink placeholder:text-stone/60 outline-none focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10"
				/>
			</div>
			<div class="space-y-1.5">
				<label for="cat" class="text-[11px] tracking-[0.08em] uppercase font-medium text-stone"
					>Categoría</label
				>
				<input
					id="cat"
					type="text"
					bind:value={categoria}
					placeholder="general, historia…"
					onkeydown={(e) => e.key === 'Enter' && onSearch()}
					class="w-full h-10 rounded-[12px] border border-border bg-paper-soft px-3 text-[13px] text-ink placeholder:text-stone/60 outline-none focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10"
				/>
			</div>
			<div class="space-y-1.5">
				<label for="dif" class="text-[11px] tracking-[0.08em] uppercase font-medium text-stone"
					>Dificultad</label
				>
				<select
					id="dif"
					bind:value={dificultad}
					class="w-full h-10 rounded-[12px] border border-border bg-paper-soft px-3 text-[13px] text-ink outline-none focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10"
				>
					<option value="">Todas</option>
					<option value="facil">Fácil</option>
					<option value="medio">Medio</option>
					<option value="dificil">Difícil</option>
				</select>
			</div>
			<div class="space-y-1.5">
				<label for="est" class="text-[11px] tracking-[0.08em] uppercase font-medium text-stone"
					>Estado</label
				>
				<select
					id="est"
					bind:value={estado}
					class="w-full h-10 rounded-[12px] border border-border bg-paper-soft px-3 text-[13px] text-ink outline-none focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10"
				>
					<option value="">Todos</option>
					<option value="borrador">Borrador</option>
					<option value="publicada">Publicada</option>
					<option value="archivada">Archivada</option>
				</select>
			</div>
		</div>
		<div class="mt-4 flex flex-wrap items-center gap-2">
			<button
				type="button"
				onclick={onSearch}
				class="h-9 rounded-[12px] bg-ink px-4 text-[13px] font-medium text-paper hover:bg-ink-muted transition"
			>
				Buscar
			</button>
			<button
				type="button"
				onclick={clearFilters}
				class="h-9 rounded-[12px] border border-border bg-white px-4 text-[13px] font-medium text-ink hover:bg-paper-soft transition"
			>
				Limpiar
			</button>
			<span class="ml-auto text-[12px] text-stone">
				{#if loading}Buscando…{:else if total}{total} resultados{:else}—{/if}
			</span>
		</div>
	</div>

	<!-- Import CSV -->
	{#if showImport}
		<div
			class="rounded-[16px] border border-border bg-white overflow-hidden shadow-[0_2px_10px_rgba(0,0,0,0.04)]"
		>
			<div class="h-[3px] w-full bg-indigo"></div>
			<div class="p-5 sm:p-6 space-y-5">
				<div class="flex flex-col sm:flex-row sm:items-center justify-between gap-3">
					<div>
						<h2 class="font-serif text-[18px] font-semibold tracking-[-0.015em] text-ink">
							Importar preguntas CSV
						</h2>
						<p class="text-[12px] leading-5 text-stone mt-1">
							Formato: <span class="font-mono text-ink-muted"
								>enunciado,opciones,correcta_idx,categoria,dificultad,estado,explicacion,imagen_url</span
							>
							— opciones pipe-separated <span class="font-mono">A|B|C</span>. Máx 2 MB / 1000 filas.
						</p>
					</div>
					<button
						type="button"
						onclick={downloadCsvExample}
						class="h-8 rounded-full border border-border bg-paper-soft px-3 text-[11px] font-medium tracking-[0.06em] uppercase text-ink hover:bg-white transition flex-shrink-0"
					>
						Descargar ejemplo
					</button>
				</div>

				<div class="flex flex-col sm:flex-row gap-3">
					<label class="flex-1">
						<span class="sr-only">CSV</span>
						<input
							type="file"
							accept=".csv,text/csv"
							onchange={handleImportFile}
							class="block w-full text-[13px] text-stone file:mr-3 file:rounded-full file:border-0 file:bg-ink file:px-4 file:py-2 file:text-[12px] file:font-medium file:text-paper hover:file:bg-ink-muted file:transition"
						/>
					</label>
					<label class="inline-flex items-center gap-2 text-[12px] text-stone">
						<input type="checkbox" bind:checked={useSerie} class="rounded border-border" />
						Forzar serie (sin /import)
					</label>
					<button
						type="button"
						onclick={doImport}
						disabled={importing || !importFile}
						class="h-10 rounded-[12px] bg-indigo px-5 text-[13px] font-medium text-white hover:bg-indigo/90 transition disabled:opacity-40 inline-flex items-center gap-2 flex-shrink-0"
					>
						{#if importing}
							<span
								class="h-4 w-4 animate-spin rounded-full border-2 border-white/30 border-t-white"
							></span>
							<span>Importando…</span>
						{:else}
							<span>Importar</span>
						{/if}
					</button>
				</div>

				{#if importFile}
					<p class="text-[12px] text-stone">
						Archivo: <span class="font-medium text-ink">{importFile.name}</span> · {(
							importFile.size / 1024
						).toFixed(0)} KB
					</p>
				{/if}

				{#if importPreview}
					<div class="rounded-[12px] border border-border bg-paper-soft p-3 overflow-x-auto">
						<p class="text-[11px] tracking-[0.06em] uppercase font-medium text-stone mb-2">
							Preview (primeras 5 filas)
						</p>
						<table class="w-full text-[12px] text-ink">
							<thead>
								<tr class="text-left border-b border-border">
									{#each importPreview.header as h (h)}
										<th class="py-1 pr-3 font-medium text-stone whitespace-nowrap">{h}</th>
									{/each}
								</tr>
							</thead>
							<tbody>
								{#each importPreview.rows as row, i (i)}
									<tr class="border-b border-border/60">
										{#each row as c (c)}
											<td class="py-1.5 pr-3 max-w-[18ch] truncate">{c || '—'}</td>
										{/each}
									</tr>
								{/each}
							</tbody>
						</table>
					</div>
				{/if}

				{#if importing}
					<div class="space-y-2">
						<div class="h-2 rounded-full bg-border overflow-hidden">
							<div class="h-full bg-indigo transition-all" style="width: {importProgress}%"></div>
						</div>
						<p class="text-[12px] text-stone">{importProgress}% — procesando…</p>
					</div>
				{/if}

				{#if importResult}
					<div class="rounded-[12px] border border-border bg-paper-soft p-4 space-y-3">
						<div class="flex flex-wrap gap-3 text-[13px]">
							<span
								class="inline-flex items-center gap-2 rounded-full border border-border bg-white px-3 py-1"
								>Total: <strong class="text-ink">{importResult.total}</strong></span
							>
							<span
								class="inline-flex items-center gap-2 rounded-full bg-forest text-white px-3 py-1"
								>Creadas: <strong>{importResult.creadas}</strong></span
							>
							<span
								class="inline-flex items-center gap-2 rounded-full border border-vermillion/20 bg-vermillion/10 text-vermillion px-3 py-1"
								>Errores: <strong>{importResult.errores.length}</strong></span
							>
						</div>
						{#if importResult.errores.length}
							<div
								class="overflow-auto rounded-[10px] border border-vermillion/15 bg-white max-h-[220px]"
							>
								<table class="w-full text-[12px] text-left">
									<thead class="sticky top-0 bg-vermillion/10 text-vermillion">
										<tr>
											<th class="px-3 py-2 font-medium">Fila</th>
											<th class="px-3 py-2 font-medium">Motivo</th>
										</tr>
									</thead>
									<tbody>
										{#each importResult.errores as e (e.fila)}
											<tr class="border-t border-border">
												<td class="px-3 py-1.5 font-mono">{e.fila}</td>
												<td class="px-3 py-1.5">{e.motivo}</td>
											</tr>
										{/each}
									</tbody>
								</table>
							</div>
							<p class="text-[11px] text-stone">
								Las filas con error no abortan el resto — revisá y reimportá solo las corregidas.
							</p>
						{:else}
							<p class="text-[12px] text-forest">Importación sin errores.</p>
						{/if}
					</div>
				{/if}
			</div>
		</div>
	{/if}

	<!-- Table -->
	<div
		class="rounded-[16px] border border-border bg-white overflow-hidden shadow-[0_2px_10px_rgba(0,0,0,0.04)]"
	>
		<div class="h-[3px] w-full bg-vermillion"></div>
		{#if loading}
			<div class="p-6 space-y-3 animate-pulse">
				<div class="h-6 w-48 bg-border/60 rounded"></div>
				<div class="h-10 bg-border/30 rounded"></div>
				<div class="h-10 bg-border/30 rounded"></div>
				<div class="h-10 bg-border/30 rounded"></div>
			</div>
		{:else if items.length === 0}
			<div class="py-16 px-6 text-center">
				<div
					class="mx-auto h-12 w-12 rounded-[14px] border border-border bg-paper-soft flex items-center justify-center text-stone mb-4"
				>
					◎
				</div>
				<h3 class="font-serif text-[18px] font-semibold text-ink">No hay preguntas</h3>
				<p class="text-[13px] text-stone mt-2 max-w-[38ch] mx-auto">
					Probá ajustando filtros o creá tu primera pregunta para alimentar el banco.
				</p>
				<button
					type="button"
					onclick={openCreate}
					class="mt-5 h-9 rounded-[12px] bg-ink px-4 text-[13px] font-medium text-paper hover:bg-ink-muted transition"
					>Crear pregunta</button
				>
			</div>
		{:else}
			<div class="overflow-x-auto">
				<table class="w-full text-left">
					<thead class="bg-paper-soft border-b border-border">
						<tr class="text-[11px] tracking-[0.08em] uppercase font-medium text-stone">
							<th class="px-4 py-3 font-medium">Enunciado</th>
							<th class="px-3 py-3 font-medium hidden sm:table-cell">Categoría</th>
							<th class="px-3 py-3 font-medium">Dif.</th>
							<th class="px-3 py-3 font-medium">Estado</th>
							<th class="px-3 py-3 font-medium hidden lg:table-cell">Imagen</th>
							<th class="px-4 py-3 font-medium text-right">Acciones</th>
						</tr>
					</thead>
					<tbody class="divide-y divide-border">
						{#each items as p (p.id)}
							{@const bd = badgeDificultad(p.dificultad)}
							{@const be = badgeEstado(p.estado)}
							<tr class="hover:bg-paper-soft/60 transition">
								<td class="px-4 py-3 max-w-[36ch]">
									<p class="text-[13px] leading-5 text-ink line-clamp-2" title={p.enunciado}>
										{p.enunciado}
									</p>
									<p class="text-[11px] text-stone mt-1 truncate">
										{p.opciones.slice(0, 3).join(' · ')}{p.opciones.length > 3 ? ' · …' : ''} · correcta:
										{p.correctaIdx}
									</p>
								</td>
								<td class="px-3 py-3 hidden sm:table-cell">
									<span
										class="inline-flex items-center rounded-full border border-border bg-white px-2.5 py-1 text-[11px] font-medium text-stone"
									>
										{p.categoria ?? '—'}
									</span>
								</td>
								<td class="px-3 py-3">
									<span
										class="inline-flex items-center rounded-full border px-2.5 py-1 text-[11px] font-medium {bd.cls}"
									>
										<span class="h-1.5 w-1.5 rounded-full bg-current mr-1.5 opacity-70"
										></span>{bd.label}
									</span>
								</td>
								<td class="px-3 py-3">
									<span
										class="inline-flex items-center rounded-full border px-2.5 py-1 text-[11px] font-medium {be.cls}"
									>
										<span class="h-1.5 w-1.5 rounded-full bg-current mr-1.5"></span>{be.label}
									</span>
								</td>
								<td class="px-3 py-3 hidden lg:table-cell">
									{#if p.imagenUrl}
										<img
											src={p.imagenUrl}
											alt="Thumb"
											class="h-10 w-10 rounded-[10px] object-cover border border-border"
											loading="lazy"
										/>
									{:else}
										<span
											class="inline-flex h-10 w-10 items-center justify-center rounded-[10px] border border-dashed border-border bg-paper-soft text-[10px] tracking-[0.06em] uppercase text-stone"
											>—</span
										>
									{/if}
								</td>
								<td class="px-4 py-3">
									<div class="flex items-center justify-end gap-1.5">
										<button
											type="button"
											onclick={() => openEdit(p)}
											class="h-8 rounded-[10px] border border-border bg-white px-3 text-[12px] font-medium text-ink hover:bg-paper-soft transition"
											aria-label="Editar"
										>
											Editar
										</button>
										<button
											type="button"
											onclick={() => askDelete(p)}
											class="h-8 rounded-[10px] border border-vermillion/20 bg-white px-3 text-[12px] font-medium text-vermillion hover:bg-vermillion/10 transition"
											aria-label="Eliminar"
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

			<!-- Pagination -->
			<div
				class="flex flex-col sm:flex-row items-center justify-between gap-3 px-4 py-4 border-t border-border bg-paper-soft"
			>
				<p class="text-[12px] text-stone">
					Mostrando <span class="font-medium text-ink">{items.length}</span> de
					<span class="font-medium text-ink">{total}</span> · página {pageNum} de {totalPages()}
				</p>
				<div class="flex items-center gap-1.5">
					<button
						type="button"
						onclick={() => goPage(pageNum - 1)}
						disabled={pageNum <= 1}
						class="h-8 rounded-[10px] border border-border bg-white px-3 text-[12px] font-medium text-ink hover:bg-paper-soft transition disabled:opacity-40"
					>
						Anterior
					</button>
					{#each Array.from({ length: Math.min(totalPages(), 5) }, (_, i) => {
						const totalP = totalPages();
						let start = Math.max(1, pageNum - 2);
						let end = Math.min(totalP, start + 4);
						if (end - start < 4) start = Math.max(1, end - 4);
						return start + i;
					}) as p (p)}
						{#if p <= totalPages()}
							<button
								type="button"
								onclick={() => goPage(p)}
								class="h-8 w-8 rounded-[10px] border text-[12px] font-medium transition {p ===
								pageNum
									? 'bg-ink text-paper border-ink'
									: 'bg-white border-border text-ink hover:bg-paper-soft'}"
							>
								{p}
							</button>
						{/if}
					{/each}
					<button
						type="button"
						onclick={() => goPage(pageNum + 1)}
						disabled={pageNum >= totalPages()}
						class="h-8 rounded-[10px] border border-border bg-white px-3 text-[12px] font-medium text-ink hover:bg-paper-soft transition disabled:opacity-40"
					>
						Siguiente
					</button>
				</div>
			</div>
		{/if}
	</div>

	<p class="text-[11px] leading-4 text-stone/70">
		Endpoint: <span class="font-mono text-ink-muted"
			>GET /api/preguntas?categoria=&dificultad=&estado=&buscar=&page=&pageSize=</span
		>
		· Estado con badge color · Imagen thumb si existe.
	</p>
</div>

<!-- Create/Edit Drawer/Modal -->
{#if showForm}
	<div
		class="fixed inset-0 z-40 flex items-end sm:items-center justify-center p-0 sm:p-4"
		role="dialog"
		aria-modal="true"
	>
		<button
			type="button"
			class="absolute inset-0 bg-ink/50 backdrop-blur-[2px]"
			onclick={closeForm}
			aria-label="Cerrar"
		></button>
		<div
			class="relative w-full max-w-[680px] max-h-[90vh] sm:max-h-[88vh] bg-white rounded-t-[20px] sm:rounded-[20px] border border-border shadow-[0_20px_60px_rgba(0,0,0,0.2)] overflow-hidden flex flex-col"
		>
			<div class="h-[3px] w-full bg-vermillion flex-shrink-0"></div>
			<div
				class="px-6 sm:px-7 py-5 border-b border-border bg-paper-soft flex items-center justify-between flex-shrink-0"
			>
				<div>
					<h2 class="font-serif text-[20px] font-semibold tracking-[-0.015em] text-ink">
						{editing ? 'Editar pregunta' : 'Nueva pregunta'}
					</h2>
					<p class="text-[12px] text-stone mt-1">
						{editing
							? `ID ${editing.id} · ${editing.estado ?? '—'}`
							: 'Se valida 2-5 opciones y correcta_idx en rango'}
					</p>
				</div>
				<button
					type="button"
					onclick={closeForm}
					class="h-9 w-9 inline-flex items-center justify-center rounded-full border border-border bg-white text-stone hover:text-ink hover:bg-paper-soft transition"
					aria-label="Cerrar"
				>
					<svg
						width="16"
						height="16"
						viewBox="0 0 24 24"
						fill="none"
						stroke="currentColor"
						stroke-width="1.7"><path d="M6 6l12 12M18 6L6 18" /></svg
					>
				</button>
			</div>
			<div class="flex-1 overflow-y-auto px-6 sm:px-7 py-6">
				<PreguntaForm pregunta={editing} {onSaved} onCancel={closeForm} />
			</div>
		</div>
	</div>
{/if}

<Modal
	open={showDelete}
	title="Eliminar pregunta"
	message={toDelete
		? `¿Eliminar "${toDelete.enunciado.slice(0, 60)}${toDelete.enunciado.length > 60 ? '…' : ''}"? Esta acción no se puede deshacer.`
		: ''}
	confirmText={deleting ? 'Eliminando…' : 'Eliminar'}
	cancelText="Cancelar"
	variant="danger"
	onConfirm={confirmDelete}
	onCancel={() => {
		showDelete = false;
		toDelete = null;
	}}
/>
