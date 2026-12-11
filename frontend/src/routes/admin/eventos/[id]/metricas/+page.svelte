<script lang="ts">
	import { apiFetch, ApiError } from '../../../../../lib/api';
	import { toast } from '../../../../../lib/stores/toast.svelte';
	import { getEventoId } from '../../../../../lib/utils/evento';
	import {
		getIntField,
		getStrField,
		normalizeMetricaElemento,
		normalizeRankingEntry
	} from '../../../../../lib/utils/normalize';
	import type { MetricaElemento, RankingEntry } from '../../../../../lib/utils/normalize';
	import { getPaginationRange } from '../../../../../lib/utils/pagination';
	import EstadoBadge from '../../../../../lib/components/EstadoBadge.svelte';
	import Pagination from '../../../../../lib/components/Pagination.svelte';
	import ExportButton from '../../../../../lib/components/ExportButton.svelte';

	type Evento = {
		id: number;
		nombre: string;
		slug: string;
		estado: string;
		[key: string]: unknown;
	};

	type MetricaCatalogo = {
		eventoId: number;
		totalParticipantes: number;
		participantesConFavoritos: number;
		tasaCompletitud: number;
		ranking: MetricaElemento[];
	};

	let eventoId = $state(0);
	let evento = $state<Evento | null>(null);
	let eventoLoading = $state(true);
	let eventoError = $state<string | null>(null);

	let metricas = $state<MetricaCatalogo | null>(null);
	let metricasLoading = $state(true);
	let metricasError = $state<string | null>(null);

	let ranking = $state<RankingEntry[]>([]);
	let rankingTotal = $state(0);
	let rankingLoading = $state(true);
	let rankingError = $state<string | null>(null);
	let rankingPage = $state(1);
	const rankingPageSize = 10;
	let rankingTotalPages = $derived(Math.max(1, Math.ceil(rankingTotal / rankingPageSize)));
	let pagedRanking = $derived(
		ranking.slice((rankingPage - 1) * rankingPageSize, rankingPage * rankingPageSize)
	);
	let rankingRange = $derived(getPaginationRange(rankingPage, rankingPageSize, rankingTotal));

	// summary derivados
	let inscriptos = $derived(metricas?.totalParticipantes ?? 0);
	let completaron = $derived(metricas?.participantesConFavoritos ?? 0);
	let tasa = $derived(metricas?.tasaCompletitud ?? 0);
	let activos = $derived(rankingTotal > 0 ? rankingTotal : inscriptos);
	let promedioCorrectas = $derived.by(() => {
		if (ranking.length === 0) return null as number | null;
		const sum = ranking.reduce((acc, r) => acc + r.puntajeTotal, 0);
		return sum / ranking.length;
	});
	let promedioBonus = $derived.by(() => {
		if (ranking.length === 0) return null as number | null;
		const sum = ranking.reduce((acc, r) => acc + r.bonusTotal, 0);
		return sum / ranking.length;
	});

	let sortedCatalogo = $derived.by(() => {
		if (!metricas?.ranking) return [] as MetricaElemento[];
		const copy = [...metricas.ranking];
		copy.sort((a, b) => {
			if (b.popularidad !== a.popularidad) return b.popularidad - a.popularidad;
			return a.elementoId - b.elementoId;
		});
		return copy;
	});

	$effect(() => {
		if (typeof window !== 'undefined') {
			const id = getEventoId();
			if (id && id !== eventoId) {
				eventoId = id;
				void loadEvento();
				void loadMetricas();
				void loadRanking();
			} else if (id && eventoId === 0) {
				eventoId = id;
				void loadEvento();
				void loadMetricas();
				void loadRanking();
			}
		}
	});

	$effect(() => {
		if (eventoId === 0 && typeof window !== 'undefined') {
			const id = getEventoId();
			if (id > 0) {
				eventoId = id;
				void loadEvento();
				void loadMetricas();
				void loadRanking();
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
			} else ev.estado = String(ev.estado).toLowerCase();
			evento = ev;
		} catch (err: unknown) {
			if (err instanceof ApiError && err.status === 404) eventoError = 'Evento no encontrado';
			else if (err instanceof ApiError) eventoError = err.message;
			else eventoError = 'Error al cargar evento';
		} finally {
			eventoLoading = false;
		}
	}

	async function loadMetricas(): Promise<void> {
		if (!eventoId) return;
		metricasLoading = true;
		metricasError = null;
		try {
			const data = await apiFetch<Record<string, unknown>>(
				`/api/eventos/${eventoId}/metricas/catalogo`
			);
			const eventoIdVal =
				getIntField(data, 'eventoId', 'evento_id', 'EventoId', 'id', 'Id') || eventoId;
			const totalParticipantes = getIntField(
				data,
				'totalParticipantes',
				'total_participantes',
				'TotalParticipantes'
			);
			const participantesConFavoritos = getIntField(
				data,
				'participantesConFavoritos',
				'participantes_con_favoritos',
				'ParticipantesConFavoritos'
			);
			const tasaCompletitud = (() => {
				const v =
					(data['tasaCompletitud'] as number) ??
					(data['tasa_completitud'] as number) ??
					(data['TasaCompletitud'] as number) ??
					0;
				return typeof v === 'number' ? v : Number(v) || 0;
			})();
			const rawRanking =
				(data['ranking'] as unknown[]) ??
				(data['Ranking'] as unknown[]) ??
				(data['items'] as unknown[]) ??
				[];
			const rankingNorm = (rawRanking as Record<string, unknown>[]).map(normalizeMetricaElemento);
			// ensure sorted by popularidad desc
			rankingNorm.sort((a, b) => b.popularidad - a.popularidad || a.elementoId - b.elementoId);
			metricas = {
				eventoId: eventoIdVal,
				totalParticipantes,
				participantesConFavoritos,
				tasaCompletitud: tasaCompletitud,
				ranking: rankingNorm
			};
		} catch (err: unknown) {
			if (err instanceof ApiError && err.status === 404) {
				metricasError = 'Evento no encontrado';
			} else if (err instanceof ApiError) {
				metricasError = err.message;
				toast.error(err.message);
			} else if (err instanceof Error) {
				metricasError = err.message;
			} else metricasError = 'Error al cargar métricas';
		} finally {
			metricasLoading = false;
		}
	}

	async function loadRanking(): Promise<void> {
		if (!eventoId) return;
		rankingLoading = true;
		rankingError = null;
		try {
			const data = await apiFetch<Record<string, unknown>>(`/api/eventos/${eventoId}/ranking`);
			// data may be { evento_id, ranking: [], total } or { ranking, total } or array
			let rawList: unknown[] = [];
			let tot = 0;
			if (Array.isArray(data)) {
				rawList = data;
				tot = data.length;
			} else {
				rawList =
					(data['ranking'] as unknown[]) ??
					(data['Ranking'] as unknown[]) ??
					(data['items'] as unknown[]) ??
					(data['Items'] as unknown[]) ??
					[];
				tot =
					(data['total'] as number) ??
					(data['Total'] as number) ??
					(data['totalParticipantes'] as number) ??
					rawList.length;
			}
			const normalized = (rawList as Record<string, unknown>[]).map(normalizeRankingEntry);
			// Backend already sorts by puntaje->bonus->perfectas, but ensure
			normalized.sort((a, b) => {
				if (b.puntajeTotal !== a.puntajeTotal) return b.puntajeTotal - a.puntajeTotal;
				if (b.bonusTotal !== a.bonusTotal) return b.bonusTotal - a.bonusTotal;
				if (b.perfectas !== a.perfectas) return b.perfectas - a.perfectas;
				return a.participanteId - b.participanteId;
			});
			// Re-assign posicion if missing? Keep backend posicion for empate detection.
			// If posicion is 0 for all, recompute via same logic as backend
			const needsPos = normalized.every((r) => !r.posicion);
			if (needsPos && normalized.length > 0) {
				let idx = 0;
				let prevP: number | null = null;
				let prevB: number | null = null;
				let prevPerf: number | null = null;
				let posActual = 0;
				normalized.forEach((r) => {
					idx++;
					if (
						prevP === null ||
						r.puntajeTotal !== prevP ||
						r.bonusTotal !== prevB ||
						r.perfectas !== prevPerf
					) {
						posActual = idx;
						prevP = r.puntajeTotal;
						prevB = r.bonusTotal;
						prevPerf = r.perfectas;
					}
					r.posicion = posActual;
				});
			}
			ranking = normalized;
			rankingTotal = tot || normalized.length;
			rankingPage = 1;
		} catch (err: unknown) {
			if (err instanceof ApiError && err.status === 404) {
				rankingError = 'Evento no encontrado';
			} else if (err instanceof ApiError) {
				rankingError = err.message;
				toast.error(err.message);
			} else if (err instanceof Error) rankingError = err.message;
			else rankingError = 'Error al cargar ranking';
			ranking = [];
			rankingTotal = 0;
		} finally {
			rankingLoading = false;
		}
	}

	function formatTasa(v: number): string {
		return `${(v * 100).toFixed(1)}%`;
	}
</script>

<svelte:head>
	<title>Métricas — PremiaLive</title>
</svelte:head>

<div class="space-y-6">
	<div class="flex items-center gap-2 text-[12px] text-stone">
		<a href="/admin/eventos" class="hover:text-ink hover:underline">Eventos</a>
		<span aria-hidden="true">/</span>
		<a href="/admin/eventos/{eventoId}/participantes" class="hover:text-ink hover:underline"
			>#{eventoId}</a
		>
		<span aria-hidden="true">/</span>
		<span class="text-ink font-medium">Métricas</span>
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
				404 cross-tenant — no se revela existencia si no es propietario.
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
						<EstadoBadge estado={evento.estado} />
						<span
							class="inline-flex items-center rounded-full border border-border bg-white px-2.5 py-1 text-[11px] font-mono text-stone"
							>#{evento.id} · {evento.slug}</span
						>
					</div>
					<p class="text-[12px] text-stone mt-2">
						Métricas de catálogo y ranking · <span class="font-mono text-ink-muted"
							>GET /api/eventos/{eventoId}/metricas/catalogo</span
						>
						y <span class="font-mono text-ink-muted">GET /ranking</span> con desempate puntaje→bonus→perfectas
					</p>
				</div>
				<ExportButton
					url={`/api/eventos/${eventoId}/metricas/catalogo/export?format=csv`}
					filename={`metricas-catalogo-${eventoId}.csv`}
					label="Exportar métricas CSV"
				/>
			</div>
		</div>
	{/if}

	<!-- Resumen tarjetas -->
	{#if metricasLoading}
		<div class="grid grid-cols-2 lg:grid-cols-4 gap-3 animate-pulse">
			{#each Array(4) as _, i (i)}
				<div class="h-28 rounded-[16px] border border-border bg-white"></div>
			{/each}
		</div>
	{:else if metricasError}
		<div class="rounded-[16px] border border-vermillion/20 bg-white p-6 text-center">
			<p class="text-[13px] text-vermillion">{metricasError}</p>
			<button
				type="button"
				onclick={loadMetricas}
				class="mt-3 h-8 rounded-[10px] border border-border bg-white px-3 text-[12px]"
				>Reintentar</button
			>
		</div>
	{:else if metricas}
		<div class="grid grid-cols-2 lg:grid-cols-4 gap-3">
			<div
				class="rounded-[16px] border border-border bg-white p-4 sm:p-5 shadow-[0_2px_10px_rgba(0,0,0,0.04)]"
			>
				<div class="flex items-center gap-2">
					<span
						class="h-7 w-7 rounded-full bg-ink text-paper inline-flex items-center justify-center text-[12px]"
						>◈</span
					>
					<p class="text-[11px] tracking-[0.08em] uppercase font-medium text-stone">Inscriptos</p>
				</div>
				<p
					class="font-serif text-[28px] font-semibold tracking-[-0.02em] text-ink leading-none mt-3"
				>
					{inscriptos}
				</p>
				<p class="text-[11px] text-stone mt-1">total participantes</p>
				<div class="mt-3 h-1.5 w-full bg-border rounded-full overflow-hidden">
					<div class="h-full bg-ink" style="width: 100%"></div>
				</div>
			</div>
			<div
				class="rounded-[16px] border border-border bg-white p-4 sm:p-5 shadow-[0_2px_10px_rgba(0,0,0,0.04)]"
			>
				<div class="flex items-center gap-2">
					<span
						class="h-7 w-7 rounded-full bg-forest text-white inline-flex items-center justify-center text-[12px]"
						>●</span
					>
					<p class="text-[11px] tracking-[0.08em] uppercase font-medium text-stone">Activos</p>
				</div>
				<p
					class="font-serif text-[28px] font-semibold tracking-[-0.02em] text-ink leading-none mt-3"
				>
					{activos}
				</p>
				<p class="text-[11px] text-stone mt-1">con ranking / en vivo</p>
				<p class="text-[11px] font-mono text-stone mt-2">{rankingTotal} en ranking</p>
			</div>
			<div
				class="rounded-[16px] border border-border bg-white p-4 sm:p-5 shadow-[0_2px_10px_rgba(0,0,0,0.04)]"
			>
				<div class="flex items-center gap-2">
					<span
						class="h-7 w-7 rounded-full bg-indigo text-white inline-flex items-center justify-center text-[12px]"
						>♥</span
					>
					<p class="text-[11px] tracking-[0.08em] uppercase font-medium text-stone">
						Completaron favoritos
					</p>
				</div>
				<p
					class="font-serif text-[28px] font-semibold tracking-[-0.02em] text-ink leading-none mt-3"
				>
					{completaron}
				</p>
				<p class="text-[11px] text-stone mt-1">3/3 favoritos</p>
				<div class="mt-3 flex items-center gap-2">
					<div class="flex-1 h-1.5 bg-border rounded-full overflow-hidden">
						<div class="h-full bg-vermillion" style="width: {(tasa * 100).toFixed(1)}%"></div>
					</div>
					<span class="text-[11px] font-mono text-stone">{formatTasa(tasa)}</span>
				</div>
			</div>
			<div
				class="rounded-[16px] border border-border bg-white p-4 sm:p-5 shadow-[0_2px_10px_rgba(0,0,0,0.04)]"
			>
				<div class="flex items-center gap-2">
					<span
						class="h-7 w-7 rounded-full bg-amber-500 text-white inline-flex items-center justify-center text-[12px]"
						>★</span
					>
					<p class="text-[11px] tracking-[0.08em] uppercase font-medium text-stone">
						Promedio correctas
					</p>
				</div>
				{#if promedioCorrectas !== null}
					<p
						class="font-serif text-[28px] font-semibold tracking-[-0.02em] text-ink leading-none mt-3"
					>
						{promedioCorrectas.toFixed(1)}
					</p>
					<p class="text-[11px] text-stone mt-1">pts promedio / participante</p>
					{#if promedioBonus !== null}
						<p class="text-[11px] font-mono text-stone mt-2">
							bonus avg {promedioBonus.toFixed(1)} · tasa {formatTasa(tasa)}
						</p>
					{/if}
				{:else}
					<p
						class="font-serif text-[28px] font-semibold tracking-[-0.02em] text-ink leading-none mt-3"
					>
						—
					</p>
					<p class="text-[11px] text-stone mt-1">sin datos ranking</p>
					<p class="text-[11px] font-mono text-stone mt-2">tasa {formatTasa(tasa)}</p>
				{/if}
			</div>
		</div>

		<div
			class="rounded-[12px] border border-indigo/15 bg-indigo/[0.04] px-4 py-3 flex flex-wrap items-center gap-3 text-[12px] leading-5 text-stone"
		>
			<span class="inline-flex items-center gap-2"
				><span class="h-2 w-2 rounded-full bg-ink"></span> Inscriptos: total inscriptos</span
			>
			<span class="inline-flex items-center gap-2"
				><span class="h-2 w-2 rounded-full bg-forest"></span> Activos: con puntaje ranking</span
			>
			<span class="inline-flex items-center gap-2"
				><span class="h-2 w-2 rounded-full bg-vermillion"></span> Completaron: 3 favoritos · tasa completitud</span
			>
			<span class="ml-auto font-mono text-[11px] text-stone/70"
				>GET /metricas/catalogo → tasa_completitud · GET /ranking → puntaje→bonus→perfectas</span
			>
		</div>
	{/if}

	<!-- Tabla catálogo -->
	<div
		class="rounded-[16px] border border-border bg-white overflow-hidden shadow-[0_2px_10px_rgba(0,0,0,0.04)]"
	>
		<div class="h-[3px] w-full bg-vermillion"></div>
		<div
			class="px-5 sm:px-6 py-4 border-b border-border bg-paper-soft flex items-center justify-between"
		>
			<h2 class="font-serif text-[16px] font-semibold tracking-[-0.015em] text-ink">
				Catálogo — ranking por popularidad
			</h2>
			<span class="text-[11px] tracking-[0.06em] uppercase font-medium text-stone">
				{#if metricasLoading}cargando…{:else}{sortedCatalogo.length} elementos{/if}
			</span>
		</div>

		{#if metricasLoading}
			<div class="p-6 space-y-3 animate-pulse">
				<div class="h-10 bg-border/30 rounded"></div>
				<div class="h-10 bg-border/30 rounded"></div>
				<div class="h-10 bg-border/30 rounded"></div>
			</div>
		{:else if metricasError}
			<div class="p-8 text-center">
				<p class="text-[13px] text-vermillion">{metricasError}</p>
			</div>
		{:else if sortedCatalogo.length === 0}
			<div class="py-14 px-6 text-center">
				<div
					class="mx-auto h-12 w-12 rounded-[14px] border border-border bg-paper-soft flex items-center justify-center text-stone mb-4"
				>
					⬔
				</div>
				<h3 class="font-serif text-[18px] font-semibold text-ink">Sin elementos</h3>
				<p class="text-[13px] text-stone mt-2 max-w-[38ch] mx-auto">
					No hay elementos para este organizador o sin favoritos aún. Popularidad 0 para todos.
				</p>
			</div>
		{:else}
			<div class="overflow-x-auto">
				<table class="w-full text-left">
					<thead class="bg-paper-soft border-b border-border">
						<tr class="text-[11px] tracking-[0.08em] uppercase font-medium text-stone">
							<th class="px-3 py-3 text-center">#</th>
							<th class="px-4 py-3">Elemento</th>
							<th class="px-3 py-3 text-center">1ra</th>
							<th class="px-3 py-3 text-center">2da</th>
							<th class="px-3 py-3 text-center">3ra</th>
							<th class="px-3 py-3 text-center">Popularidad</th>
							<th class="px-3 py-3 text-center hidden sm:table-cell">Impr.</th>
							<th class="px-3 py-3 text-center hidden sm:table-cell">Clics</th>
						</tr>
					</thead>
					<tbody class="divide-y divide-border">
						{#each sortedCatalogo as e, idx (e.elementoId)}
							{@const isTop = idx === 0}
							<tr
								class="transition {isTop
									? 'bg-vermillion/[0.04] border-l-4 border-l-vermillion'
									: 'hover:bg-paper-soft/40'}"
							>
								<td class="px-3 py-3 text-center">
									<span
										class="inline-flex h-7 w-7 items-center justify-center rounded-full border text-[12px] font-mono font-medium {isTop
											? 'bg-vermillion text-white border-vermillion shadow'
											: 'bg-white border-border text-stone'}"
									>
										{idx + 1}
									</span>
								</td>
								<td class="px-4 py-3 min-w-[18ch]">
									<p
										class="text-[13px] font-medium leading-4 text-ink truncate max-w-[24ch]"
										title={e.nombre}
									>
										{e.nombre}
									</p>
									<p class="text-[11px] font-mono text-stone">ID {e.elementoId}</p>
								</td>
								<td class="px-3 py-3 text-center">
									<span
										class="inline-flex min-w-8 justify-center rounded-full border px-2.5 py-1 text-[12px] font-mono font-medium {e.votos1ra >
										0
											? 'bg-indigo text-white border-indigo'
											: 'bg-white text-stone border-border'}">{e.votos1ra}</span
									>
								</td>
								<td class="px-3 py-3 text-center">
									<span
										class="inline-flex min-w-8 justify-center rounded-full border px-2.5 py-1 text-[12px] font-mono font-medium {e.votos2da >
										0
											? 'bg-indigo-soft text-indigo border-indigo/20'
											: 'bg-white text-stone border-border'}">{e.votos2da}</span
									>
								</td>
								<td class="px-3 py-3 text-center">
									<span
										class="inline-flex min-w-8 justify-center rounded-full border px-2.5 py-1 text-[12px] font-mono text-stone border-border bg-white"
										>{e.votos3ra}</span
									>
								</td>
								<td class="px-3 py-3 text-center">
									<span
										class="inline-flex items-center gap-1.5 rounded-full border px-3 py-1 text-[13px] font-mono font-bold {isTop
											? 'bg-vermillion text-white border-vermillion shadow'
											: 'bg-ink text-paper border-ink'}"
									>
										{isTop ? '★' : ''}
										{e.popularidad}
									</span>
									<p class="text-[10px] font-mono text-stone mt-1 hidden sm:block">
										{e.votos1ra}×3 + {e.votos2da}×2 + {e.votos3ra}×1
									</p>
								</td>
								<td class="px-3 py-3 text-center hidden sm:table-cell">
									<span class="text-[12px] font-mono text-ink">{e.impresiones}</span>
								</td>
								<td class="px-3 py-3 text-center hidden sm:table-cell">
									<span class="text-[12px] font-mono text-ink">{e.clicsExternos}</span>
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
					>Ordenado por <strong class="text-ink">popularidad</strong> = 3/2/1 · tasa_completitud {formatTasa(
						tasa
					)} · Top con ★ vermillion</span
				>
				<span class="font-mono">GET /metricas/catalogo · export CSV</span>
			</div>
		{/if}
	</div>

	<!-- Tabla ranking -->
	<div
		class="rounded-[16px] border border-border bg-white overflow-hidden shadow-[0_2px_10px_rgba(0,0,0,0.04)]"
	>
		<div class="h-[3px] w-full bg-indigo"></div>
		<div
			class="px-5 sm:px-6 py-4 border-b border-border bg-paper-soft flex items-center justify-between"
		>
			<h2 class="font-serif text-[16px] font-semibold tracking-[-0.015em] text-ink">
				Ranking — desempate puntaje→bonus→perfectas
			</h2>
			<span class="text-[11px] tracking-[0.06em] uppercase font-medium text-stone">
				{#if rankingLoading}cargando…{:else}{rankingTotal} participantes{/if}
			</span>
		</div>

		{#if rankingLoading}
			<div class="p-6 space-y-3 animate-pulse">
				<div class="h-10 bg-border/30 rounded"></div>
				<div class="h-10 bg-border/30 rounded"></div>
				<div class="h-10 bg-border/30 rounded"></div>
			</div>
		{:else if rankingError}
			<div class="p-8 text-center">
				<p class="text-[13px] text-vermillion">{rankingError}</p>
				<button
					type="button"
					onclick={loadRanking}
					class="mt-3 h-8 rounded-[10px] border border-border bg-white px-3 text-[12px]"
					>Reintentar</button
				>
			</div>
		{:else if ranking.length === 0}
			<div class="py-14 px-6 text-center">
				<div
					class="mx-auto h-12 w-12 rounded-[14px] border border-border bg-paper-soft flex items-center justify-center text-stone mb-4"
				>
					◎
				</div>
				<h3 class="font-serif text-[18px] font-semibold text-ink">Sin ranking</h3>
				<p class="text-[13px] text-stone mt-2 max-w-[42ch] mx-auto">
					Todavía no hay respuestas registradas. El ranking se completa durante el concurso en vivo.
				</p>
			</div>
		{:else}
			<div class="overflow-x-auto">
				<table class="w-full text-left">
					<thead class="bg-paper-soft border-b border-border">
						<tr class="text-[11px] tracking-[0.08em] uppercase font-medium text-stone">
							<th class="px-3 py-3 text-center">Pos</th>
							<th class="px-4 py-3">Participante</th>
							<th class="px-3 py-3 text-right">Puntaje</th>
							<th class="px-3 py-3 text-right hidden sm:table-cell">Bonus</th>
							<th class="px-3 py-3 text-center hidden sm:table-cell">Perfectas</th>
							<th class="px-3 py-3 text-center">Empate</th>
						</tr>
					</thead>
					<tbody class="divide-y divide-border">
						{#each pagedRanking as r (r.participanteId)}
							{@const isTie = ranking.filter((x) => x.posicion === r.posicion).length > 1}
							{@const isTop3 = r.posicion <= 3}
							<tr class="hover:bg-paper-soft/40 transition {isTop3 ? 'bg-amber-50/40' : ''}">
								<td class="px-3 py-3 text-center">
									<span
										class="inline-flex h-7 min-w-7 items-center justify-center rounded-full border px-2 text-[12px] font-mono font-bold {r.posicion ===
										1
											? 'bg-amber-500 text-white border-amber-500'
											: r.posicion === 2
												? 'bg-stone text-white border-stone'
												: r.posicion === 3
													? 'bg-amber-700 text-white border-amber-700'
													: 'bg-white border-border text-ink'}"
									>
										{r.posicion}{isTie ? '*' : ''}
									</span>
								</td>
								<td class="px-4 py-3">
									<p
										class="text-[13px] font-medium leading-4 text-ink truncate max-w-[20ch]"
										title={r.nombre ?? `#${r.participanteId}`}
									>
										{r.nombre ?? `Participante #${r.participanteId}`}
									</p>
									<p class="text-[11px] font-mono text-stone">ID {r.participanteId}</p>
								</td>
								<td class="px-3 py-3 text-right">
									<span class="text-[13px] font-mono font-semibold text-ink">{r.puntajeTotal}</span>
								</td>
								<td class="px-3 py-3 text-right hidden sm:table-cell">
									<span class="text-[12px] font-mono text-stone">{r.bonusTotal}</span>
								</td>
								<td class="px-3 py-3 text-center hidden sm:table-cell">
									<span
										class="inline-flex min-w-7 justify-center rounded-full border px-2 py-1 text-[11px] font-mono {r.perfectas >
										0
											? 'bg-forest text-white border-forest'
											: 'bg-white text-stone border-border'}">{r.perfectas}</span
									>
								</td>
								<td class="px-3 py-3 text-center">
									{#if isTie}
										<span
											class="inline-flex items-center rounded-full bg-vermillion/10 text-vermillion border border-vermillion/20 px-2.5 py-1 text-[10px] font-medium"
											>empate</span
										>
									{:else}
										<span class="text-[11px] text-stone">—</span>
									{/if}
								</td>
							</tr>
						{/each}
					</tbody>
				</table>
			</div>
			<div class="px-4 py-4 border-t border-border bg-paper-soft">
				<Pagination
					page={rankingPage}
					totalPages={rankingTotalPages}
					total={rankingTotal}
					pageSize={rankingPageSize}
					onPageChange={(n) => (rankingPage = n)}
				/>
			</div>
			<div
				class="px-4 py-3 border-t border-border bg-amber-50/60 flex flex-wrap items-center gap-2 text-[11px] text-stone"
			>
				<span
					>Desempate: <strong class="text-ink">puntaje → bonus → perfectas</strong> · * indica empate
					compartido (misma posición)</span
				>
				<span class="ml-auto font-mono hidden sm:inline"
					>GET /ranking paginado · TOP con bonus desempata</span
				>
			</div>
		{/if}
	</div>

	<p class="text-[11px] leading-4 text-stone/70 text-center">
		Catálogo: <span class="font-mono text-ink-muted"
			>popularidad = votos_1ra×3 + votos_2da×2 + votos_3ra×1</span
		>
		ordenado desc · elemento 10/5/2 → 42 primero. Ranking:
		<span class="font-mono text-ink-muted">GET /ranking</span>
		con empate puntaje+bonus ordena por bonus mayor primero · Export CSV
		<span class="font-mono text-ink-muted">…/metricas/catalogo/export?format=csv</span> columnas elemento_id,nombre,votos_1ra,votos_2da,votos_3ra,popularidad,tasa_completitud,impresiones,clics.
	</p>
</div>
