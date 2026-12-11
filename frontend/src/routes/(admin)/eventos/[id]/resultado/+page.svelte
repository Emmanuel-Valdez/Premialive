<script lang="ts">
	import { apiFetch, ApiError, getToken } from '../../../../../lib/api';
	import { toast } from '../../../../../lib/stores/toast.svelte';
	import { contestStore } from '../../../../../lib/stores/contest.svelte';
	import { createContestHub } from '../../../../../lib/contestHub';
	import { PUBLIC_API_URL } from '$app/env/public';
	import {
		getEventoId,
		formatPrecio,
		formatNumber,
		formatFecha
	} from '../../../../../lib/utils/evento';
	import {
		normalizeFavorito,
		normalizeRankingEntry,
		normalizeGanador
	} from '../../../../../lib/utils/normalize';
	import { exportCsvViaFetch, generateRankingCsv } from '../../../../../lib/utils/csv';
	import Pagination from '../../../../../lib/components/Pagination.svelte';
	import EstadoBadge from '../../../../../lib/components/EstadoBadge.svelte';
	import Modal from '../../../../../lib/components/Modal.svelte';

	type Evento = {
		id: number;
		nombre: string;
		slug: string;
		estado: string;
		[key: string]: unknown;
	};

	type Ganador = {
		participanteId: number;
		nombre: string;
		puntajeTotal: number;
		bonusTotal: number;
		perfectas: number;
		posicion: number;
		tiempoPromedio?: number | null;
		empateCompartido?: boolean;
	};

	type FavoritoSnapshot = {
		nombre: string;
		descripcion: string | null;
		imagenPrincipal: string | null;
		precio: number | null;
		moneda: string | null;
		categoria: string | null;
	};

	type FavoritoItem = {
		posicion: number;
		elementoId: number | null;
		elementoSnapshot: FavoritoSnapshot | null;
		rawSnapshotObj?: Record<string, unknown> | null;
	};

	type RankingEntry = {
		participanteId: number;
		nombre: string | null;
		puntajeTotal: number;
		bonusTotal: number;
		perfectas: number;
		posicion: number;
		tiempoPromedio?: number | null;
		empateCompartido?: boolean;
	};

	let eventoId = $state(0);
	let evento = $state<Evento | null>(null);
	let eventoLoading = $state(true);
	let eventoError = $state<string | null>(null);

	let ganador = $state<Ganador | null>(null);
	let ganadoresTie = $state<Ganador[]>([]);
	let favoritos = $state<FavoritoItem[]>([]);
	let ranking = $state<RankingEntry[]>([]);
	let rankingTotal = $state(0);
	let resultadoLoading = $state(true);
	let resultadoError = $state<string | null>(null);
	let rankingLoading = $state(true);
	let rankingError = $state<string | null>(null);
	let isNotFinalizado = $state(false);
	let estadoActual = $state<string | null>(null);

	let rankingPage = $state(1);
	const rankingPageSize = 10;
	let rankingTotalPages = $derived(Math.max(1, Math.ceil(rankingTotal / rankingPageSize)));
	let pagedRanking = $derived(
		ranking.slice((rankingPage - 1) * rankingPageSize, rankingPage * rankingPageSize)
	);

	let exportingRanking = $state(false);
	let exportingResultado = $state(false);
	let exportingPremios = $state(false);

	// Winner / premios state (Stage 7)
	let ganadorConfirmado = $state(false);
	let ganadorConfirmadoAt = $state<string | null>(null);
	let ganadorConfirmadoPor = $state<string | null>(null);
	let consueloHabilitado = $state(false);
	let consueloPremioTxt = $state<string | null>(null);
	let consueloMinRespuestas = $state<number | null>(null);
	let consueloGanadorId = $state<number | null>(null);
	let consueloGanadorNombre = $state<string | null>(null);
	let consueloSorteadoAt = $state<string | null>(null);
	let consueloSorteoSeed = $state<string | null>(null);
	// eslint-disable-next-line @typescript-eslint/no-unused-vars
	let consueloSnapshotJson = $state<string | null>(null);
	let consueloDescartadoAt = $state<string | null>(null);
	let consueloSorteado = $state(false);
	// eslint-disable-next-line @typescript-eslint/no-unused-vars
	let consueloDescartado = $state(false);
	let elegiblesCount = $state<number | null>(null);
	let sorteosPrevios = $state(0);
	let premios = $state<Array<Record<string, unknown>>>([]);
	let premiosLoading = $state(false);
	let premiosError = $state<string | null>(null);
	// eslint-disable-next-line @typescript-eslint/no-unused-vars
	let eventoPremioDesc = $state<string | null>(null);

	let confirmingGanador = $state(false);
	let showConfirmGanadorModal = $state(false);
	let sortingConsuelo = $state(false);
	let showSortearConfirm = $state(false);
	let showResortearConfirm = $state(false);
	let showDescartarConfirm = $state(false);
	let descartandoConsuelo = $state(false);
	let updatingPremioId = $state<number | null>(null);

	let liveBanner = $state<string | null>(null);
	let liveBannerType = $state<'success' | 'info'>('success');
	let hubInstance: ReturnType<typeof createContestHub> | null = null;
	let hubUnsub: Array<() => void> = [];
	let liveBannerTimeout: ReturnType<typeof setTimeout> | null = null;

	// Derived empate
	let isEmpate = $derived.by(() => {
		if (ganadoresTie.length > 1) return true;
		// also check ranking posicion 1 duplicates
		const winners = ranking.filter((r) => r.posicion === 1);
		return winners.length > 1;
	});
	let empateCount = $derived.by(() => {
		if (ganadoresTie.length > 1) return ganadoresTie.length;
		const winners = ranking.filter((r) => r.posicion === 1);
		return winners.length;
	});
	let ganadoresDisplay = $derived.by(() => {
		if (ganadoresTie.length > 0) return ganadoresTie;
		const winners = ranking.filter((r) => r.posicion === 1);
		if (winners.length > 1) {
			return winners.map((w) => ({
				participanteId: w.participanteId,
				nombre: w.nombre ?? `Participante #${w.participanteId}`,
				puntajeTotal: w.puntajeTotal,
				bonusTotal: w.bonusTotal,
				perfectas: w.perfectas,
				posicion: w.posicion,
				tiempoPromedio: w.tiempoPromedio,
				empateCompartido: true
			}));
		}
		if (ganador) return [ganador];
		return [];
	});

	let isArchivado = $derived(evento?.estado === 'archivado');

	$effect(() => {
		if (typeof window !== 'undefined') {
			const id = getEventoId();
			if (id && id !== eventoId) {
				eventoId = id;
				void loadEvento();
			} else if (id && eventoId === 0) {
				eventoId = id;
				void loadEvento();
			}
		}
	});

	$effect(() => {
		if (eventoId === 0 && typeof window !== 'undefined') {
			const id = getEventoId();
			if (id > 0) {
				eventoId = id;
				void loadEvento();
			}
		}
	});

	// Live banner helper
	function showLiveBanner(msg: string, type: 'success' | 'info' = 'success') {
		liveBanner = msg;
		liveBannerType = type;
		if (liveBannerTimeout) clearTimeout(liveBannerTimeout);
		liveBannerTimeout = setTimeout(() => {
			liveBanner = null;
		}, 5000);
	}

	// Helpers to extract flags from any payload (snake/camel/Pascal)
	function getBoolFlag(payload: Record<string, unknown>, ...keys: string[]): boolean | undefined {
		for (const k of keys) {
			const v = payload[k];
			if (typeof v === 'boolean') return v;
		}
		return undefined;
	}
	function getStringFlag(payload: Record<string, unknown>, ...keys: string[]): string | null {
		for (const k of keys) {
			const v = payload[k];
			if (typeof v === 'string' && v.trim() !== '') return v;
		}
		return null;
	}
	function getNumberFlag(payload: Record<string, unknown>, ...keys: string[]): number | null {
		for (const k of keys) {
			const v = payload[k];
			if (typeof v === 'number' && !Number.isNaN(v)) return v;
			if (typeof v === 'string' && v.trim() !== '' && !Number.isNaN(Number(v))) return Number(v);
		}
		return null;
	}

	function applyEventoFlags(data: Record<string, unknown>) {
		const gc = getBoolFlag(data, 'ganador_confirmado', 'ganadorConfirmado', 'GanadorConfirmado');
		if (typeof gc === 'boolean') ganadorConfirmado = gc;
		else if (
			getNumberFlag(
				data,
				'ganador_participante_id',
				'ganadorParticipanteId',
				'GanadorParticipanteId'
			) != null
		) {
			ganadorConfirmado = true;
		}
		const gAt = getStringFlag(
			data,
			'ganador_confirmado_at',
			'ganadorConfirmadoAt',
			'GanadorConfirmadoAt'
		);
		if (gAt) ganadorConfirmadoAt = gAt;
		const gPor = getStringFlag(
			data,
			'ganador_confirmado_por',
			'ganadorConfirmadoPor',
			'GanadorConfirmadoPor'
		);
		if (gPor) ganadorConfirmadoPor = gPor;
		const ch = getBoolFlag(data, 'consuelo_habilitado', 'consueloHabilitado', 'ConsueloHabilitado');
		if (typeof ch === 'boolean') consueloHabilitado = ch;
		const premioCons = getStringFlag(data, 'premio_consuelo', 'premioConsuelo', 'PremioConsuelo');
		if (premioCons) consueloPremioTxt = premioCons;
		else if (data['premio_consuelo'] === null) {
			// keep null
		}
		const minR = getNumberFlag(
			data,
			'consuelo_min_respuestas',
			'consueloMinRespuestas',
			'ConsueloMinRespuestas'
		);
		if (minR != null) consueloMinRespuestas = minR;
		const cgid = getNumberFlag(
			data,
			'consuelo_ganador_id',
			'consueloGanadorId',
			'ConsueloGanadorId'
		);
		if (cgid != null) consueloGanadorId = cgid;
		const cSorteadoAt = getStringFlag(
			data,
			'consuelo_sorteado_at',
			'consueloSorteadoAt',
			'ConsueloSorteadoAt'
		);
		if (cSorteadoAt) consueloSorteadoAt = cSorteadoAt;
		const cSeed = getStringFlag(
			data,
			'consuelo_sorteo_seed',
			'consueloSorteoSeed',
			'ConsueloSorteoSeed'
		);
		if (cSeed) consueloSorteoSeed = cSeed;
		const cSnap = getStringFlag(
			data,
			'consuelo_snapshot_json',
			'consueloSnapshotJson',
			'ConsueloSnapshotJson'
		);
		if (cSnap) consueloSnapshotJson = cSnap;
		const cDesc = getStringFlag(
			data,
			'consuelo_descartado_at',
			'consueloDescartadoAt',
			'ConsueloDescartadoAt'
		);
		if (cDesc) consueloDescartadoAt = cDesc;
		const cs = getBoolFlag(data, 'consuelo_sorteado', 'consueloSorteado', 'ConsueloSorteado');
		if (typeof cs === 'boolean') consueloSorteado = cs;
		else if (cgid != null && cSorteadoAt) consueloSorteado = true;
		const cd = getBoolFlag(data, 'consuelo_descartado', 'consueloDescartado', 'ConsueloDescartado');
		if (typeof cd === 'boolean') consueloDescartado = cd;
		else if (cDesc) consueloDescartado = true;
		const eleg = getNumberFlag(data, 'elegibles_count', 'elegiblesCount', 'ElegiblesCount');
		if (eleg != null) elegiblesCount = eleg;
		else if (cSnap) {
			try {
				const arr = JSON.parse(cSnap) as unknown[];
				if (Array.isArray(arr)) elegiblesCount = arr.length;
			} catch {
				// ignore
			}
		}
		const sp = getNumberFlag(data, 'sorteos_previos', 'sorteosPrevios', 'SorteosPrevios');
		if (sp != null) sorteosPrevios = sp;
	}

	function applyPremiosPayload(data: Record<string, unknown>) {
		applyEventoFlags(data);
		const gc2 = getBoolFlag(data, 'ganador_confirmado');
		if (typeof gc2 === 'boolean') ganadorConfirmado = gc2;
		const premiosRaw =
			(data['premios'] as unknown[]) ??
			(data['Premios'] as unknown[]) ??
			(data['items'] as unknown[]) ??
			[];
		if (Array.isArray(premiosRaw)) {
			premios = (premiosRaw as Record<string, unknown>[]).map((p) => {
				// normalize estado to snake lowercase
				const rawEstado = (p['estado'] as string) ?? (p['Estado'] as string) ?? 'pendiente';
				const estadoNorm = String(rawEstado).toLowerCase();
				return { ...p, estado: estadoNorm };
			});
			// Try to extract consuelo ganador nombre from premio consuelo
			const premioConsuelo = premios.find(
				(p) =>
					String((p['tipo'] as string) ?? (p['Tipo'] as string) ?? '').toLowerCase() === 'consuelo'
			);
			if (premioConsuelo) {
				const part = premioConsuelo['participante'] as Record<string, unknown> | undefined;
				if (part) {
					const n = (part['nombre'] as string) ?? (part['Nombre'] as string) ?? null;
					if (n) consueloGanadorNombre = n;
				}
				const notas = (premioConsuelo['notas'] as string) ?? '';
				if (notas.includes('Re-sorteo')) {
					const cnt = (notas.match(/Re-sorteo/gi) ?? []).length;
					sorteosPrevios = cnt;
				}
			}
			// For principal premio, maybe actualizar elegibles? no
		} else {
			premios = [];
		}
	}

	// Hub lifecycle for resultado: banners en vivo + Rejoin propagation
	$effect(() => {
		if (typeof window === 'undefined') return;
		if (eventoId === 0) return;
		if (hubInstance) return;
		let cancelled = false;
		(async () => {
			try {
				const hub = createContestHub(() => getToken());
				if (cancelled) return;
				hubInstance = hub;
				const offGanador = hub.onGanadorConfirmado((payload: unknown) => {
					const p = payload as Record<string, unknown>;
					contestStore.handleGanadorConfirmado(p);
					applyEventoFlags(p);
					ganadorConfirmado = true;
					// Try extract participante_id from payload
					const gid =
						(p['ganador_participante_id'] as number) ??
						(p['ganadorParticipanteId'] as number) ??
						((p['ganador'] as Record<string, unknown>)?.['participante_id'] as number) ??
						null;
					if (typeof gid === 'number') {
						// leave ganadorConfirmadoId implicit
					}
					showLiveBanner('Ganador confirmado — broadcast en vivo', 'success');
					toast.success('Ganador confirmado (en vivo)');
					void loadResultadoAndRanking();
				});
				const offConsuelo = hub.onConsueloSorteado((payload: unknown) => {
					const p = payload as Record<string, unknown>;
					contestStore.handleConsueloSorteado(p);
					applyEventoFlags(p);
					consueloSorteado = true;
					const eleg = (p['elegibles_count'] as number) ?? (p['elegiblesCount'] as number) ?? null;
					if (typeof eleg === 'number') elegiblesCount = eleg;
					showLiveBanner('Consuelo sorteado — broadcast en vivo', 'success');
					toast.success('Consuelo sorteado (en vivo)');
					void loadResultadoAndRanking();
				});
				const offState = hub.onContestState((payload: unknown) => {
					const p = payload as Record<string, unknown>;
					contestStore.handleContestState(p);
					applyEventoFlags(p);
				});
				hubUnsub.push(offGanador, offConsuelo, offState);
				hub.onReconnected(async () => {
					try {
						const lastIdx = contestStore.preguntaActual?.indice ?? -1;
						const idx = lastIdx >= 0 ? lastIdx : 0;
						const state = (await hub.rejoin(eventoId, idx)) as Record<string, unknown>;
						if (state) {
							contestStore.handleContestState(state);
							applyEventoFlags(state);
							toast.info('Re-sincronizado: contest_state con premios');
						}
					} catch (e) {
						if (e instanceof Error) toast.error(`Rejoin falló: ${e.message}`);
					}
				});
				try {
					const st = (await hub.connect(eventoId)) as Record<string, unknown>;
					if (st) {
						contestStore.handleContestState(st);
						applyEventoFlags(st);
					}
				} catch {
					// hub connect may fail if no live contest; not critical for resultado
				}
			} catch {
				// ignore hub init errors
			}
		})();
		return () => {
			cancelled = true;
			for (const off of hubUnsub) {
				try {
					off();
				} catch {
					// ignore
				}
			}
			hubUnsub = [];
			if (hubInstance) {
				try {
					hubInstance.disconnect();
				} catch {
					// ignore
				}
				hubInstance = null;
			}
			if (liveBannerTimeout) clearTimeout(liveBannerTimeout);
		};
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
			estadoActual = ev.estado;
			// propagate flags to local state + store
			applyEventoFlags(data as Record<string, unknown>);
			try {
				contestStore.handleContestState(data as Record<string, unknown>);
			} catch {
				// ignore
			}
			const premioDesc = (data['premio'] as string) ?? (data['Premio'] as string) ?? null;
			if (premioDesc) eventoPremioDesc = premioDesc;
			// finalizado y archivado permiten ver resultado/premios; otros estados muestran banner no finalizado
			if (ev.estado !== 'finalizado' && ev.estado !== 'archivado') {
				isNotFinalizado = true;
				resultadoLoading = false;
				rankingLoading = false;
				premiosLoading = false;
				resultadoError = null;
				rankingError = null;
				premiosError = null;
			} else {
				isNotFinalizado = false;
				void loadResultadoAndRanking();
			}
		} catch (err: unknown) {
			if (err instanceof ApiError && err.status === 404) eventoError = 'Evento no encontrado';
			else if (err instanceof ApiError) eventoError = err.message;
			else eventoError = 'Error al cargar evento';
			eventoLoading = false;
			resultadoLoading = false;
			rankingLoading = false;
			premiosLoading = false;
			return;
		} finally {
			eventoLoading = false;
		}
	}

	async function loadResultadoAndRanking(): Promise<void> {
		if (!eventoId) return;
		resultadoLoading = true;
		rankingLoading = true;
		premiosLoading = true;
		resultadoError = null;
		rankingError = null;
		premiosError = null;
		isNotFinalizado = false;

		const resultadoPromise = apiFetch<Record<string, unknown>>(
			`/api/eventos/${eventoId}/resultado`
		);
		const rankingPromise = apiFetch<Record<string, unknown>>(`/api/eventos/${eventoId}/ranking`);
		const premiosPromise = apiFetch<Record<string, unknown>>(`/api/eventos/${eventoId}/premios`);
		const eventoPromise = apiFetch<Record<string, unknown>>(`/api/eventos/${eventoId}`);

		const [resResultado, resRanking, resPremios, resEventoDetalle] = await Promise.allSettled([
			resultadoPromise,
			rankingPromise,
			premiosPromise,
			eventoPromise
		]);

		// Refresh evento + flags from detalle (tenant-aware, with Bearer)
		if (resEventoDetalle.status === 'fulfilled') {
			try {
				const data = resEventoDetalle.value as Record<string, unknown>;
				const ev: Evento = {
					id: (data['id'] as number) ?? (data['Id'] as number) ?? eventoId,
					nombre: (data['nombre'] as string) ?? (data['Nombre'] as string) ?? evento?.nombre ?? '',
					slug: (data['slug'] as string) ?? (data['Slug'] as string) ?? evento?.slug ?? '',
					estado: String(
						(data['estado'] as string) ?? (data['Estado'] as string) ?? evento?.estado ?? 'borrador'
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
				estadoActual = ev.estado;
				applyEventoFlags(data);
				try {
					contestStore.handleContestState(data);
				} catch {
					// ignore
				}
				const premioDesc2 = (data['premio'] as string) ?? (data['Premio'] as string) ?? null;
				if (premioDesc2) eventoPremioDesc = premioDesc2;
			} catch {
				// ignore
			}
		}

		// Handle resultado
		if (resResultado.status === 'fulfilled') {
			try {
				const data = resResultado.value as Record<string, unknown>;
				// Check if estado field indicates not finalizado? Already checked evento, but also handle 409 case via catch below
				// Parse ganador
				const ganadorRaw =
					(data['ganador'] as Record<string, unknown>) ??
					(data['Ganador'] as Record<string, unknown>) ??
					null;
				if (ganadorRaw) {
					ganador = normalizeGanador(ganadorRaw) as Ganador | null;
				} else {
					ganador = null;
				}
				// ganadores array for tie
				const ganadoresRaw =
					(data['ganadores'] as unknown[]) ?? (data['Ganadores'] as unknown[]) ?? null;
				if (Array.isArray(ganadoresRaw) && ganadoresRaw.length > 0) {
					const normalized = (ganadoresRaw as Record<string, unknown>[])
						.map((r) => normalizeGanador(r))
						.filter(Boolean) as Ganador[];
					ganadoresTie = normalized;
					// also set ganador to first if not set
					if (!ganador && normalized.length > 0) ganador = normalized[0];
				} else {
					ganadoresTie = [];
				}

				// favoritos
				const favRaw =
					(data['favoritos'] as unknown[]) ??
					(data['Favoritos'] as unknown[]) ??
					(data['favoritosPayload'] as unknown[]) ??
					[];
				if (Array.isArray(favRaw)) {
					favoritos = (favRaw as Record<string, unknown>[]).map((r) =>
						normalizeFavorito(r)
					) as FavoritoItem[];
					// sort by posicion
					favoritos.sort((a, b) => a.posicion - b.posicion);
				} else favoritos = [];

				// ranking inside resultado as fallback
				const rankingInsideRaw =
					(data['ranking'] as unknown[]) ??
					(data['Ranking'] as unknown[]) ??
					(data['items'] as unknown[]) ??
					null;
				if (Array.isArray(rankingInsideRaw) && rankingInsideRaw.length > 0) {
					// If rankingPromise failed, use this as ranking; otherwise we will prefer rankingPromise data but keep as fallback
					if (resRanking.status === 'rejected') {
						const norm = (rankingInsideRaw as Record<string, unknown>[]).map(
							(r) => normalizeRankingEntry(r) as RankingEntry
						);
						// ensure sorted
						norm.sort((a, b) => {
							if (b.puntajeTotal !== a.puntajeTotal) return b.puntajeTotal - a.puntajeTotal;
							if (b.bonusTotal !== a.bonusTotal) return b.bonusTotal - a.bonusTotal;
							if (b.perfectas !== a.perfectas) return b.perfectas - a.perfectas;
							return a.participanteId - b.participanteId;
						});
						// recompute posicion if missing
						const needsPos = norm.every((r) => !r.posicion);
						if (needsPos && norm.length > 0) {
							let idx = 0;
							let prevP: number | null = null;
							let prevB: number | null = null;
							let prevPerf: number | null = null;
							let posActual = 0;
							norm.forEach((r) => {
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
						ranking = norm;
						rankingTotal = (data['total'] as number) ?? (data['Total'] as number) ?? norm.length;
					}
				}

				// If ganador still null but ranking has entries, set ganador as first ranking entry
				if (!ganador && ranking.length > 0) {
					const first = ranking[0];
					ganador = {
						participanteId: first.participanteId,
						nombre: first.nombre ?? `Participante #${first.participanteId}`,
						puntajeTotal: first.puntajeTotal,
						bonusTotal: first.bonusTotal,
						perfectas: first.perfectas,
						posicion: first.posicion
					};
				}

				// Merge ganador_confirmado / consuelo flags from /resultado (snake_case)
				try {
					applyEventoFlags(data);
					contestStore.handleContestState(data as Record<string, unknown>);
				} catch {
					// ignore
				}

				resultadoError = null;
			} catch (e) {
				resultadoError = e instanceof Error ? e.message : 'Error al procesar resultado';
			} finally {
				resultadoLoading = false;
			}
		} else {
			const reason = resResultado.reason;
			if (reason instanceof ApiError) {
				if (reason.status === 404) {
					resultadoError = 'Evento no encontrado';
					toast.error('Evento no encontrado');
				} else if (reason.status === 409) {
					// concurso_no_finalizado
					const det = reason.code ?? '';
					if (
						det.includes('concurso_no_finalizado') ||
						reason.message.toLowerCase().includes('no finalizo')
					) {
						isNotFinalizado = true;
						estadoActual =
							((reason.details as Record<string, unknown>)?.['estado'] as string) ??
							evento?.estado ??
							'—';
						resultadoError = null;
					} else {
						resultadoError = reason.message;
						toast.error(reason.message);
					}
				} else if (reason.status === 401) {
					resultadoError = reason.message;
				} else {
					resultadoError = reason.message;
					toast.error(reason.message);
				}
			} else if (reason instanceof Error) {
				resultadoError = reason.message;
				toast.error(reason.message);
			} else resultadoError = 'Error al cargar resultado';
			resultadoLoading = false;
		}

		// Handle ranking separate
		if (resRanking.status === 'fulfilled') {
			try {
				const data = resRanking.value as Record<string, unknown>;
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
						(data['data'] as unknown[]) ??
						[];
					tot =
						(data['total'] as number) ??
						(data['Total'] as number) ??
						(data['totalParticipantes'] as number) ??
						rawList.length;
				}
				const normalized = (rawList as Record<string, unknown>[]).map(
					(r) => normalizeRankingEntry(r) as RankingEntry
				);
				normalized.sort((a, b) => {
					if (b.puntajeTotal !== a.puntajeTotal) return b.puntajeTotal - a.puntajeTotal;
					if (b.bonusTotal !== a.bonusTotal) return b.bonusTotal - a.bonusTotal;
					if (b.perfectas !== a.perfectas) return b.perfectas - a.perfectas;
					return a.participanteId - b.participanteId;
				});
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
				// detect empateCompartido for UI
				const posCounts: Record<number, number> = {};
				for (const r of normalized) posCounts[r.posicion] = (posCounts[r.posicion] ?? 0) + 1;
				for (const r of normalized) {
					r.empateCompartido = (posCounts[r.posicion] ?? 0) > 1;
				}
				ranking = normalized;
				rankingTotal = tot || normalized.length;
				rankingPage = 1;
				rankingError = null;
			} catch (e) {
				rankingError = e instanceof Error ? e.message : 'Error al procesar ranking';
			} finally {
				rankingLoading = false;
			}
		} else {
			const reason = resRanking.reason;
			if (reason instanceof ApiError) {
				if (reason.status === 404) {
					rankingError = 'Evento no encontrado';
					// don't duplicate toast if resultado already showed
					if (!resultadoError) toast.error('Evento no encontrado');
				} else {
					rankingError = reason.message;
					if (!resultadoError) toast.error(reason.message);
				}
			} else if (reason instanceof Error) {
				rankingError = reason.message;
				if (!resultadoError) toast.error(reason.message);
			} else rankingError = 'Error al cargar ranking';
			rankingLoading = false;
		}

		// Handle premios (独立: no bloquea resultado/ranking, tenant-aware 404)
		if (resPremios.status === 'fulfilled') {
			try {
				const data = resPremios.value as Record<string, unknown>;
				applyPremiosPayload(data);
				premiosError = null;
			} catch (e) {
				premiosError = e instanceof Error ? e.message : 'Error al procesar premios';
			} finally {
				premiosLoading = false;
			}
		} else {
			const reason = resPremios.reason;
			if (reason instanceof ApiError) {
				if (reason.status === 404) {
					premiosError = 'Evento no encontrado';
					if (!resultadoError && !rankingError) toast.error('Evento no encontrado');
					premios = [];
				} else if (reason.status === 401) {
					premiosError = reason.message;
					premios = [];
				} else {
					premiosError = reason.message;
					if (!resultadoError && !rankingError) toast.error(reason.message);
					premios = [];
				}
			} else if (reason instanceof Error) {
				premiosError = reason.message;
				premios = [];
			} else {
				premiosError = 'Error al cargar premios';
				premios = [];
			}
			premiosLoading = false;
		}

		// If both failed due to not finalizado, ensure flag
		if (isNotFinalizado) {
			resultadoLoading = false;
			rankingLoading = false;
			premiosLoading = false;
		}

		// If ganador still null and ranking has data, derive ganador
		if (!ganador && ranking.length > 0) {
			const first = ranking[0];
			ganador = {
				participanteId: first.participanteId,
				nombre: first.nombre ?? `Participante #${first.participanteId}`,
				puntajeTotal: first.puntajeTotal,
				bonusTotal: first.bonusTotal,
				perfectas: first.perfectas,
				posicion: first.posicion,
				tiempoPromedio: first.tiempoPromedio
			};
		}

		// If ganadoresTie empty but ranking shows tie at pos 1, populate ganadoresTie from ranking
		if (ganadoresTie.length === 0 && ranking.filter((r) => r.posicion === 1).length > 1) {
			ganadoresTie = ranking
				.filter((r) => r.posicion === 1)
				.map((r) => ({
					participanteId: r.participanteId,
					nombre: r.nombre ?? `Participante #${r.participanteId}`,
					puntajeTotal: r.puntajeTotal,
					bonusTotal: r.bonusTotal,
					perfectas: r.perfectas,
					posicion: r.posicion,
					tiempoPromedio: r.tiempoPromedio,
					empateCompartido: true
				}));
		}
	}

	// --- Ganador confirmación ---
	async function confirmarGanador(): Promise<void> {
		if (!eventoId) return;
		if (isArchivado) {
			toast.error('Evento archivado — no se puede confirmar ganador');
			return;
		}
		confirmingGanador = true;
		try {
			const res = await apiFetch<Record<string, unknown>>(
				`/api/eventos/${eventoId}/premios/ganador/confirmar`,
				{ method: 'POST' }
			);
			ganadorConfirmado = true;
			const at =
				(res['ganador_confirmado_at'] as string) ?? (res['GanadorConfirmadoAt'] as string) ?? null;
			if (at) ganadorConfirmadoAt = at;
			const por = (res['ganador_confirmado_por'] as string) ?? null;
			if (por) ganadorConfirmadoPor = por;
			try {
				contestStore.handleGanadorConfirmado(res as Record<string, unknown>);
			} catch {
				// ignore
			}
			showLiveBanner('Ganador confirmado', 'success');
			toast.success('Ganador confirmado');
			await loadResultadoAndRanking();
		} catch (err: unknown) {
			if (err instanceof ApiError) {
				if (
					err.status === 409 &&
					(err.code.includes('ya_confirmado') ||
						err.code.includes('ya_sorteado') ||
						err.message.toLowerCase().includes('ya confirm'))
				) {
					ganadorConfirmado = true;
					toast.success('Ganador ya confirmado (idempotente)');
					await loadResultadoAndRanking();
				} else if (err.status === 404) {
					toast.error('Evento no encontrado (404 cross-tenant)');
				} else if (err.status === 401) {
					toast.error('No autenticado (401)');
				} else if (err.status === 409 && err.code.includes('concurso_no_finalizado')) {
					toast.error('Concurso no finalizado');
				} else if (err.status === 409 && err.code.includes('evento_archivado')) {
					toast.error('Evento archivado');
				} else toast.error(err.message);
			} else if (err instanceof Error) toast.error(err.message);
			else toast.error('Error al confirmar ganador');
		} finally {
			confirmingGanador = false;
			showConfirmGanadorModal = false;
		}
	}

	// --- Consuelo ---
	async function sortearConsuelo(forzar = false): Promise<void> {
		if (!eventoId) return;
		if (!ganadorConfirmado) {
			toast.error('Primero confirmar ganador');
			return;
		}
		if (isArchivado) {
			toast.error('Evento archivado — no se puede sortear');
			return;
		}
		sortingConsuelo = true;
		try {
			const url = forzar
				? `/api/eventos/${eventoId}/premios/consuelo/sortear?forzar=true`
				: `/api/eventos/${eventoId}/premios/consuelo/sortear`;
			const res = await apiFetch<Record<string, unknown>>(url, { method: 'POST' });
			const gid =
				(res['consuelo_ganador_id'] as number) ?? (res['consuelo_ganadorId'] as number) ?? null;
			if (typeof gid === 'number') consueloGanadorId = gid;
			const gnombre = (res['consuelo_ganador_nombre'] as string) ?? null;
			if (gnombre) consueloGanadorNombre = gnombre;
			const at = (res['consuelo_sorteado_at'] as string) ?? null;
			if (at) consueloSorteadoAt = at;
			const seed = (res['consuelo_sorteo_seed'] as string) ?? null;
			if (seed) consueloSorteoSeed = seed;
			const eleg = (res['elegibles_count'] as number) ?? null;
			if (typeof eleg === 'number') elegiblesCount = eleg;
			consueloSorteado = true;
			consueloDescartado = false;
			consueloDescartadoAt = null;
			try {
				contestStore.handleConsueloSorteado(res as Record<string, unknown>);
			} catch {
				// ignore
			}
			showLiveBanner(
				forzar ? 'Re-sorteo consuelo realizado — auditado' : 'Consuelo sorteado',
				'success'
			);
			toast.success(forzar ? 'Re-sorteo realizado (auditado)' : 'Consuelo sorteado');
			await loadResultadoAndRanking();
		} catch (err: unknown) {
			if (err instanceof ApiError) {
				if (err.status === 409 && err.code.includes('ya_sorteado') && !forzar) {
					toast.error('Ya sorteado — use Re-sortear con forzar');
				} else if (err.status === 409 && err.code.includes('consuelo_no_habilitado')) {
					toast.error('Consuelo no habilitado');
				} else if (err.status === 409 && err.code.includes('ganador_no_confirmado')) {
					toast.error('Ganador no confirmado aún');
				} else if (err.status === 409 && err.code.includes('sin_elegibles')) {
					toast.error('Sin elegibles para consuelo');
				} else if (err.status === 404) toast.error('Evento no encontrado (404 cross-tenant)');
				else if (err.status === 401) toast.error('No autenticado');
				else toast.error(err.message);
			} else if (err instanceof Error) toast.error(err.message);
			else toast.error('Error al sortear consuelo');
		} finally {
			sortingConsuelo = false;
			showSortearConfirm = false;
			showResortearConfirm = false;
		}
	}

	async function descartarConsuelo(): Promise<void> {
		if (!eventoId) return;
		if (isArchivado) {
			toast.error('Evento archivado');
			return;
		}
		descartandoConsuelo = true;
		try {
			const res = await apiFetch<Record<string, unknown>>(
				`/api/eventos/${eventoId}/premios/consuelo/descartar`,
				{
					method: 'POST'
				}
			);
			const at = (res['consuelo_descartado_at'] as string) ?? null;
			if (at) consueloDescartadoAt = at;
			consueloDescartado = true;
			consueloSorteado = false;
			toast.success('Consuelo descartado — permite archivar');
			showLiveBanner('Consuelo descartado', 'info');
			await loadResultadoAndRanking();
		} catch (err: unknown) {
			if (err instanceof ApiError) {
				if (err.status === 409 && err.code.includes('ya_sorteado'))
					toast.error('Ya sorteado — no se puede descartar');
				else if (err.status === 404) toast.error('Evento no encontrado');
				else if (err.status === 401) toast.error('No autenticado');
				else toast.error(err.message);
			} else if (err instanceof Error) toast.error(err.message);
			else toast.error('Error al descartar');
		} finally {
			descartandoConsuelo = false;
			showDescartarConfirm = false;
		}
	}

	// --- Premios estado ---
	function estadoToIdx(s: string): number {
		const order = ['pendiente', 'contactado', 'reservado', 'en_preparacion', 'entregado'];
		return order.indexOf(s.toLowerCase());
	}

	async function avanzarEstado(
		premioId: number,
		oldEstado: string,
		nuevoEstado: string
	): Promise<void> {
		if (isArchivado) {
			toast.error('Evento archivado — no se puede modificar premios (409 evento_archivado)');
			await loadResultadoAndRanking();
			return;
		}
		const oldIdx = estadoToIdx(oldEstado);
		const newIdx = estadoToIdx(nuevoEstado);
		if (newIdx !== oldIdx + 1) {
			toast.error(
				`Transición inválida: ${oldEstado} → ${nuevoEstado} (solo avance secuencial pendiente→…→entregado)`
			);
			// revert UI by forcing reload
			await loadResultadoAndRanking();
			return;
		}
		updatingPremioId = premioId;
		try {
			await apiFetch(`/api/eventos/${eventoId}/premios/${premioId}/estado`, {
				method: 'PATCH',
				body: JSON.stringify({ estado: nuevoEstado })
			});
			toast.success(`Premio #${premioId} → ${nuevoEstado}`);
			await loadResultadoAndRanking();
		} catch (err: unknown) {
			if (err instanceof ApiError) {
				if (err.status === 409 && err.code.includes('transicion_invalida'))
					toast.error('Transición inválida');
				else if (err.status === 409 && err.code.includes('evento_archivado'))
					toast.error('Evento archivado');
				else if (err.status === 404) toast.error('Premio no encontrado (404)');
				else if (err.status === 401) toast.error('No autenticado');
				else toast.error(err.message);
				await loadResultadoAndRanking();
			} else if (err instanceof Error) toast.error(err.message);
			else toast.error('Error al actualizar estado');
		} finally {
			updatingPremioId = null;
		}
	}

	function handleEstadoChange(premioId: number, oldEstado: string, nuevo: string) {
		void avanzarEstado(premioId, oldEstado, nuevo);
	}

	async function exportResultadoCsv(): Promise<void> {
		if (!eventoId) return;
		exportingResultado = true;
		const fallback = `evento_${eventoId}_resultado.csv`;
		const url = `${PUBLIC_API_URL}/api/eventos/${eventoId}/resultado/export?format=csv`;
		try {
			await exportCsvViaFetch(url, getToken(), fallback);
			toast.success('Resultado exportado');
		} catch (err: unknown) {
			const status = (err as { status?: number })?.status;
			if (status === 404) toast.error('Evento no encontrado (404 cross-tenant)');
			else if (status === 409) toast.error('Concurso no finalizado');
			else if (status === 401) toast.error('No autenticado');
			else if (err instanceof Error && err.message) toast.error(err.message);
			else toast.error('Error al exportar resultado');
		} finally {
			exportingResultado = false;
		}
	}

	async function exportPremiosCsv(): Promise<void> {
		if (!eventoId) return;
		exportingPremios = true;
		const fallback = `evento_${eventoId}_premios.csv`;
		const url = `${PUBLIC_API_URL}/api/eventos/${eventoId}/premios/export?format=csv`;
		try {
			await exportCsvViaFetch(url, getToken(), fallback);
			toast.success('Premios exportados');
		} catch (err: unknown) {
			const status = (err as { status?: number })?.status;
			if (status === 404) toast.error('Evento no encontrado (404 cross-tenant)');
			else if (status === 401) toast.error('No autenticado');
			else if (err instanceof Error && err.message) toast.error(err.message);
			else toast.error('Error al exportar premios');
		} finally {
			exportingPremios = false;
		}
	}

	async function exportRankingCsv(): Promise<void> {
		if (!eventoId) return;
		if (ranking.length === 0) {
			toast.error('Sin datos de ranking para exportar');
			return;
		}
		exportingRanking = true;
		const fallbackFilename = `ranking-${eventoId}.csv`;
		const candidates = [
			`${PUBLIC_API_URL}/api/eventos/${eventoId}/ranking/export?format=csv`,
			`${PUBLIC_API_URL}/api/eventos/${eventoId}/resultado/export?format=csv`,
			`${PUBLIC_API_URL}/api/eventos/${eventoId}/ranking/export`
		];

		let exported = false;
		for (let i = 0; i < candidates.length; i++) {
			const url = candidates[i];
			try {
				await exportCsvViaFetch(url, getToken(), fallbackFilename);
				toast.success('Ranking exportado');
				exported = true;
				break;
			} catch (err: unknown) {
				const status = (err as { status?: number })?.status;
				if (status === 404) {
					if (i < candidates.length - 1) continue;
					break;
				}
				if (status === 204) {
					if (i < candidates.length - 1) continue;
					break;
				}
				// network/fetch error without status -> try next candidate
				if (status === undefined && err instanceof Error) {
					if (i < candidates.length - 1) continue;
					break;
				}
				// otro error con status: mostrar y salir al fallback local
				if (err instanceof Error && err.message) toast.error(err.message);
				else toast.error('Error al exportar ranking');
				break;
			}
		}

		if (!exported) {
			try {
				generateRankingCsv(
					ranking as unknown as Parameters<typeof generateRankingCsv>[0],
					eventoId
				);
				toast.success('Ranking exportado (local)');
			} catch (e) {
				const msg = e instanceof Error ? e.message : 'Error al generar CSV local';
				toast.error(msg);
			}
		}
		exportingRanking = false;
	}
</script>

<svelte:head>
	<title>Resultado — PremiaLive</title>
</svelte:head>

<div class="space-y-6">
	<div class="flex items-center gap-2 text-[12px] text-stone">
		<a
			href="/admin/eventos"
			class="hover:text-ink hover:underline focus-visible:outline-2 focus-visible:outline-vermillion rounded"
			>Eventos</a
		>
		<span aria-hidden="true">/</span>
		<a
			href="/admin/eventos/{eventoId}/operacion"
			class="hover:text-ink hover:underline focus-visible:outline-2 focus-visible:outline-vermillion rounded"
			>#{eventoId}</a
		>
		<span aria-hidden="true">/</span>
		<span class="text-ink font-medium">Resultado</span>
	</div>

	{#if liveBanner}
		<div
			class="rounded-[12px] border px-4 py-3 flex items-center justify-between gap-3 text-[13px] {liveBannerType ===
			'success'
				? 'bg-forest/10 border-forest/20 text-forest'
				: 'bg-indigo/10 border-indigo/20 text-indigo'}"
		>
			<span class="font-medium">{liveBanner}</span>
			<button
				type="button"
				onclick={() => (liveBanner = null)}
				class="h-7 rounded-full border border-current px-3 text-[11px] opacity-70 hover:opacity-100"
				>Cerrar</button
			>
		</div>
	{/if}

	{#if eventoLoading}
		<div class="rounded-[16px] border border-border bg-white p-6 animate-pulse space-y-3">
			<div class="h-6 w-64 bg-border/60 rounded"></div>
			<div class="h-4 w-96 bg-border/30 rounded"></div>
			<div class="h-24 w-full bg-border/20 rounded-[12px]"></div>
		</div>
	{:else if eventoError}
		<div class="rounded-[16px] border border-vermillion/20 bg-vermillion/[0.04] p-8 text-center">
			<p class="font-serif text-[18px] font-semibold text-vermillion">{eventoError}</p>
			<p class="text-[13px] text-stone mt-1">
				404 cross-tenant — no se revela existencia si no es propietario.
			</p>
			<a
				href="/admin/eventos"
				class="mt-4 inline-flex h-9 rounded-[12px] border border-border bg-white px-4 text-[13px] font-medium text-ink hover:bg-paper-soft focus-visible:outline-2 focus-visible:outline-vermillion"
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
						Post-concurso · <span class="font-mono text-ink-muted"
							>GET /api/eventos/{eventoId}/resultado</span
						>
						y <span class="font-mono text-ink-muted">GET /ranking</span> con desempate puntaje→bonus→perfectas
						· snapshot inmutable
					</p>
				</div>
				{#if evento.estado === 'finalizado' && ranking.length > 0}
					<button
						type="button"
						onclick={exportRankingCsv}
						disabled={exportingRanking}
						class="h-10 inline-flex items-center gap-2 rounded-[12px] bg-ink px-5 text-[13px] font-medium text-paper hover:bg-ink-muted shadow-[0_4px_14px_rgba(0,0,0,0.12)] transition disabled:opacity-50 flex-shrink-0 focus-visible:outline-2 focus-visible:outline-vermillion"
					>
						{#if exportingRanking}
							<span
								class="h-4 w-4 animate-spin rounded-full border-2 border-paper/30 border-t-paper"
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
							Exportar ranking CSV
						{/if}
					</button>
				{/if}
			</div>
		</div>
	{/if}

	<!-- Not finalizado state -->
	{#if !eventoLoading && !eventoError && isNotFinalizado}
		<div
			class="rounded-[16px] border border-amber-200 bg-amber-50/60 overflow-hidden shadow-[0_2px_10px_rgba(0,0,0,0.04)]"
		>
			<div class="h-[3px] w-full bg-amber-500"></div>
			<div class="p-8 text-center">
				<div
					class="mx-auto h-12 w-12 rounded-[14px] border border-amber-200 bg-white flex items-center justify-center text-amber-600 mb-4"
				>
					◷
				</div>
				<h2 class="font-serif text-[20px] font-semibold tracking-[-0.015em] text-ink">
					Evento aún no finalizado
				</h2>
				<p class="text-[13px] leading-5 text-stone mt-2 max-w-[48ch] mx-auto">
					El estado actual es <span class="font-medium text-ink font-mono"
						>{estadoActual ?? evento?.estado ?? '—'}</span
					>. El resultado solo está disponible cuando el concurso pasa a
					<span class="font-medium text-forest">finalizado</span>. Usá el panel de operación para
					avanzar el concurso.
				</p>
				<div class="mt-6 flex flex-col sm:flex-row items-center justify-center gap-3">
					<a
						href="/admin/eventos/{eventoId}/operacion"
						class="h-10 inline-flex items-center justify-center rounded-[12px] bg-ink px-6 text-[13px] font-medium text-paper hover:bg-ink-muted shadow-[0_4px_14px_rgba(0,0,0,0.12)] transition focus-visible:outline-2 focus-visible:outline-vermillion"
					>
						Ir a Operación en vivo
					</a>
					<a
						href="/admin/eventos/{eventoId}/metricas"
						class="h-10 inline-flex items-center justify-center rounded-[12px] border border-border bg-white px-6 text-[13px] font-medium text-ink hover:bg-paper-soft transition focus-visible:outline-2 focus-visible:outline-vermillion"
					>
						Ver métricas
					</a>
				</div>
				<p class="text-[11px] font-mono text-stone/60 mt-4">
					GET /resultado → 409 concurso_no_finalizado hasta estado finalizado
				</p>
			</div>
		</div>
	{:else if !eventoLoading && !eventoError && !isNotFinalizado}
		<!-- Winner Section -->
		{#if resultadoLoading}
			<div class="rounded-[16px] border border-border bg-white p-6 animate-pulse space-y-4">
				<div class="h-8 w-80 bg-border/60 rounded"></div>
				<div class="h-4 w-full bg-border/30 rounded"></div>
				<div class="grid grid-cols-1 sm:grid-cols-3 gap-4 pt-2">
					{#each Array(3) as _, i (i)}
						<div class="h-64 bg-border/20 rounded-[14px]"></div>
					{/each}
				</div>
			</div>
		{:else if resultadoError}
			<div class="rounded-[16px] border border-vermillion/20 bg-white p-8 text-center">
				<p class="text-[13px] text-vermillion">{resultadoError}</p>
				<button
					type="button"
					onclick={loadResultadoAndRanking}
					class="mt-3 h-9 rounded-[12px] border border-border bg-white px-4 text-[13px] font-medium text-ink hover:bg-paper-soft focus-visible:outline-2 focus-visible:outline-vermillion"
					>Reintentar</button
				>
			</div>
		{:else if !ganador && ranking.length === 0}
			<div
				class="rounded-[16px] border border-border bg-white p-8 text-center shadow-[0_2px_10px_rgba(0,0,0,0.04)]"
			>
				<div class="h-[3px] w-full bg-forest -mx-8 -mt-8 mb-8"></div>
				<div
					class="mx-auto h-12 w-12 rounded-[14px] border border-border bg-paper-soft flex items-center justify-center text-stone mb-4"
				>
					◎
				</div>
				<h3 class="font-serif text-[18px] font-semibold text-ink">Sin ranking</h3>
				<p class="text-[13px] text-stone mt-2 max-w-[42ch] mx-auto">
					El evento está finalizado pero aún no hay respuestas registradas. El ranking se completa
					durante el concurso en vivo.
				</p>
			</div>
		{:else}
			<!-- Ganador card -->
			<div
				class="rounded-[20px] border border-border bg-white overflow-hidden shadow-[0_4px_24px_rgba(0,0,0,0.06)]"
			>
				<div
					class="h-[4px] w-full bg-gradient-to-r from-amber-400 via-vermillion to-amber-500"
				></div>
				<div class="p-6 sm:p-8">
					<!-- badge ganador_confirmado -->
					<div class="flex flex-wrap items-center gap-2 mb-4">
						{#if ganadorConfirmado}
							<span
								class="inline-flex items-center gap-1.5 rounded-full bg-forest text-white border border-forest px-3 py-1.5 text-[12px] font-bold"
								>✓ Ganador confirmado</span
							>
							{#if ganadorConfirmadoAt}<span class="text-[11px] font-mono text-stone"
									>{formatFecha(ganadorConfirmadoAt)}</span
								>{/if}
							{#if ganadorConfirmadoPor}<span class="text-[11px] text-stone"
									>por {ganadorConfirmadoPor}</span
								>{/if}
						{:else}
							<span
								class="inline-flex items-center gap-1.5 rounded-full bg-amber-50 border border-amber-200 px-3 py-1.5 text-[12px] font-medium text-amber-800"
								>Pendiente confirmar</span
							>
							{#if evento?.estado === 'archivado'}<span class="text-[11px] text-vermillion"
									>Evento archivado — no se puede confirmar</span
								>{/if}
						{/if}
						<span class="ml-auto text-[11px] font-mono text-stone/60"
							>snapshot inmutable · thumb/webp fallback</span
						>
					</div>
					{#if isEmpate}
						<div
							class="inline-flex items-center gap-2 rounded-full bg-amber-50 border border-amber-200 px-3 py-1.5 text-[12px] font-medium text-amber-800 mb-4"
						>
							<span class="h-2 w-2 rounded-full bg-amber-500 animate-pulse"></span>
							Empate — {empateCount} ganadores
							<span class="font-mono text-[11px] text-amber-700/70">misma posicion=1</span>
						</div>
						<div class="space-y-4">
							{#each ganadoresDisplay as g, idx (g.participanteId)}
								<div
									class="rounded-[16px] border {idx === 0
										? 'border-amber-200 bg-amber-50/40'
										: 'border-border bg-paper-soft/40'} p-5 flex flex-col sm:flex-row sm:items-center gap-4"
								>
									<div
										class="h-14 w-14 rounded-[14px] bg-gradient-to-br from-amber-400 to-amber-600 text-white inline-flex items-center justify-center font-serif text-[20px] font-bold shadow flex-shrink-0"
									>
										{idx + 1 === 1 ? '♔' : `#${g.posicion}`}
									</div>
									<div class="min-w-0 flex-1">
										<p
											class="font-serif text-[20px] font-semibold tracking-[-0.015em] text-ink leading-none truncate"
										>
											Ganador: {g.nombre} — {formatNumber(g.puntajeTotal)} pts
										</p>
										<p class="text-[12px] text-stone mt-1">
											bonus {formatNumber(g.bonusTotal)} · {g.perfectas} perfectas
											{#if g.tiempoPromedio != null}
												· tiempo promedio {g.tiempoPromedio}s{/if}
											· posicion {g.posicion}{g.empateCompartido ? '*' : ''}
										</p>
										<p class="text-[11px] font-mono text-stone/60 mt-1">
											ID {g.participanteId} · desempate puntaje→bonus→perfectas
										</p>
									</div>
									<span
										class="inline-flex items-center gap-2 rounded-full bg-ink text-paper px-3 py-1.5 text-[12px] font-medium"
									>
										<span class="h-2 w-2 rounded-full bg-amber-400"></span>
										#{g.posicion}
										{g.empateCompartido ? 'empate*' : ''}
									</span>
								</div>
							{/each}
						</div>
						<p class="text-[11px] text-stone mt-4 text-center">
							Dos participantes con idéntico puntaje, bonus y perfectas comparten posicion=1 —
							verificado en ranking
						</p>
					{:else if ganador}
						<div class="flex flex-col sm:flex-row sm:items-start gap-6">
							<div
								class="h-16 w-16 rounded-[16px] bg-gradient-to-br from-amber-400 to-amber-600 text-white inline-flex items-center justify-center font-serif text-[28px] font-bold shadow-[0_6px_18px_rgba(245,158,11,0.35)] flex-shrink-0"
							>
								♔
							</div>
							<div class="min-w-0 flex-1">
								<p class="text-[11px] tracking-[0.12em] uppercase font-medium text-amber-700">
									Ganador — posicion 1
								</p>
								<h2
									class="font-serif text-[26px] sm:text-[28px] font-semibold tracking-[-0.02em] text-ink leading-none mt-1"
								>
									Ganador: {ganador.nombre} — {formatNumber(ganador.puntajeTotal)} pts
								</h2>
								<p class="text-[13px] leading-5 text-stone mt-2">
									<span
										class="inline-flex items-center gap-2 rounded-full bg-ink text-paper px-3 py-1 text-[12px] font-medium"
										>bonus {formatNumber(ganador.bonusTotal)}</span
									>
									<span
										class="ml-2 inline-flex items-center gap-2 rounded-full border border-forest/20 bg-forest/10 px-3 py-1 text-[12px] font-medium text-forest"
										>{ganador.perfectas} perfectas</span
									>
									{#if ganador.tiempoPromedio != null}
										<span
											class="ml-2 inline-flex items-center rounded-full border border-border bg-white px-3 py-1 text-[12px] font-mono text-stone"
											>{ganador.tiempoPromedio}s promedio</span
										>
									{/if}
								</p>
								<p class="text-[11px] font-mono text-stone/60 mt-2">
									ID {ganador.participanteId} · posicion {ganador.posicion} · desempate puntaje→bonus→perfectas
									· snapshot inmutable
								</p>
							</div>
							<div class="hidden sm:flex flex-col items-end gap-2 flex-shrink-0">
								<span
									class="inline-flex items-center gap-2 rounded-full bg-amber-500 text-white border border-amber-500 px-4 py-2 text-[13px] font-bold shadow"
								>
									★ 1º
								</span>
								<span class="text-[11px] font-mono text-stone">1250 pts ejemplo · bonus 180</span>
							</div>
						</div>
					{/if}

					{#if !ganadorConfirmado && evento?.estado === 'finalizado'}
						<div class="mt-6 flex flex-wrap items-center gap-3">
							<button
								type="button"
								onclick={() => (showConfirmGanadorModal = true)}
								disabled={confirmingGanador}
								class="h-10 inline-flex items-center gap-2 rounded-[12px] bg-ink px-5 text-[13px] font-medium text-paper hover:bg-ink-muted shadow-[0_4px_14px_rgba(0,0,0,0.12)] transition disabled:opacity-50 focus-visible:outline-2 focus-visible:outline-vermillion"
							>
								{#if confirmingGanador}
									<span
										class="h-4 w-4 animate-spin rounded-full border-2 border-paper/30 border-t-paper"
									></span>
									Confirmando…
								{:else}
									Confirmar ganador
								{/if}
							</button>
							<span class="text-[11px] text-stone font-mono"
								>POST /api/eventos/{eventoId}/premios/ganador/confirmar — idempotente (409
								ya_confirmado)</span
							>
						</div>
					{:else if ganadorConfirmado}
						<div class="mt-4 inline-flex items-center gap-2 text-[12px] text-forest">
							<span class="h-2 w-2 rounded-full bg-forest"></span>
							Ganador confirmado — broadcasteado ganador_confirmado
						</div>
					{/if}

					<!-- Favoritos 3 tarjetas -->
					<div class="mt-8">
						<div class="flex items-center justify-between mb-3">
							<h3 class="font-serif text-[16px] font-semibold tracking-[-0.015em] text-ink">
								3 favoritos — ElementoSnapshot inmutable
							</h3>
							<span class="text-[11px] tracking-[0.06em] uppercase font-medium text-stone"
								>{favoritos.length} / 3</span
							>
						</div>
						{#if favoritos.length === 0}
							<div
								class="rounded-[14px] border border-dashed border-border bg-paper-soft/50 p-6 text-center"
							>
								<p class="text-[13px] text-stone">
									Sin favoritos — el ganador no seleccionó elementos o fueron borrados pero el
									snapshot permanece vacío.
								</p>
								<p class="text-[11px] font-mono text-stone/60 mt-1">
									SET NULL friendly: snapshot JSON permanece aunque Elemento original fue borrado
								</p>
							</div>
						{:else}
							<div class="grid grid-cols-1 sm:grid-cols-3 gap-4">
								{#each favoritos as fav, idx (fav.posicion + '-' + idx)}
									{@const snap = fav.elementoSnapshot}
									<div
										class="rounded-[16px] border border-border bg-paper-soft/30 overflow-hidden shadow-[0_2px_10px_rgba(0,0,0,0.04)] flex flex-col"
									>
										<div
											class="h-[3px] w-full {idx === 0
												? 'bg-amber-500'
												: idx === 1
													? 'bg-stone'
													: 'bg-amber-700'}"
										></div>
										<div
											class="aspect-[4/3] bg-white border-b border-border overflow-hidden relative"
										>
											{#if snap?.imagenPrincipal}
												<img
													src={snap.imagenPrincipal}
													alt={snap.nombre}
													class="h-full w-full object-cover"
													loading="lazy"
												/>
												<span
													class="absolute top-2 left-2 inline-flex items-center rounded-full bg-white/90 backdrop-blur border border-border px-2 py-1 text-[11px] font-medium text-ink shadow"
												>
													{idx + 1}ra
												</span>
												<span
													class="absolute bottom-2 right-2 inline-flex items-center rounded-full bg-ink text-paper px-2 py-1 text-[10px] font-mono"
													>thumb</span
												>
											{:else}
												<div
													class="h-full w-full flex flex-col items-center justify-center gap-2 p-6 bg-gradient-to-br from-paper-soft to-white"
												>
													<div
														class="h-10 w-10 rounded-[12px] border border-dashed border-border bg-white flex items-center justify-center text-stone"
													>
														⬔
													</div>
													<span class="text-[11px] text-stone">sin imagen</span>
												</div>
												<span
													class="absolute top-2 left-2 inline-flex items-center rounded-full bg-white border border-border px-2 py-1 text-[11px] font-medium text-ink"
												>
													{idx + 1}ra
												</span>
											{/if}
										</div>
										<div class="p-4 flex-1 flex flex-col gap-2">
											<div class="flex items-start justify-between gap-2">
												<h4
													class="font-serif text-[15px] font-semibold leading-4 text-ink line-clamp-2 flex-1"
													title={snap?.nombre ?? '—'}
												>
													{snap?.nombre ?? '—'}
												</h4>
												<span
													class="inline-flex h-6 w-6 items-center justify-center rounded-full bg-white border border-border text-[11px] font-mono text-stone flex-shrink-0"
													>{fav.posicion}</span
												>
											</div>
											{#if snap?.descripcion}
												<p
													class="text-[12px] leading-4 text-stone line-clamp-2"
													title={snap.descripcion}
												>
													{snap.descripcion}
												</p>
											{/if}
											<div class="mt-auto flex flex-wrap items-center gap-2 pt-2">
												{#if snap?.precio != null}
													<span
														class="inline-flex items-center rounded-full bg-white border border-border px-2.5 py-1 text-[12px] font-medium text-ink"
													>
														{formatPrecio(snap.precio, snap.moneda)}
													</span>
												{:else}
													<span class="text-[12px] text-stone/60">precio —</span>
												{/if}
												{#if snap?.categoria}
													<span
														class="inline-flex items-center rounded-full bg-paper border border-border px-2.5 py-1 text-[11px] font-medium text-ink"
														>{snap.categoria}</span
													>
												{:else}
													<span
														class="inline-flex items-center rounded-full bg-white border border-dashed border-border px-2.5 py-1 text-[11px] text-stone/60"
														>sin categoría</span
													>
												{/if}
											</div>
											<p class="text-[11px] font-mono text-stone/60 truncate">
												pos {fav.posicion} · snapshot inmutable
											</p>
										</div>
									</div>
								{/each}
							</div>
							<p class="text-[11px] leading-4 text-stone/60 mt-3 text-center">
								Snapshot JSON inmutable — aunque el <span class="font-mono text-ink-muted"
									>Elemento</span
								>
								original fue eliminado (<span class="font-mono">ElementoId SET NULL</span>), la
								tarjeta muestra <span class="font-mono">imagen_principal</span> thumb, nombre, precio
								y categoría desde el snapshot.
							</p>
						{/if}
					</div>
				</div>
			</div>
		{/if}

		<!-- ConsueloCard -->
		<div
			class="rounded-[16px] border border-border bg-white overflow-hidden shadow-[0_2px_10px_rgba(0,0,0,0.04)]"
		>
			<div class="h-[3px] w-full bg-indigo"></div>
			<div class="p-5 sm:p-6">
				<div class="flex flex-wrap items-center justify-between gap-3">
					<h2 class="font-serif text-[16px] font-semibold tracking-[-0.015em] text-ink">
						Premio consuelo — sorteo auditable
					</h2>
					<div class="flex flex-wrap items-center gap-2">
						{#if consueloHabilitado}
							<span
								class="inline-flex items-center gap-1.5 rounded-full bg-indigo text-white border border-indigo px-3 py-1 text-[11px] font-bold"
								>Habilitado</span
							>
						{:else}
							<span
								class="inline-flex items-center gap-1.5 rounded-full bg-stone text-white border border-stone px-3 py-1 text-[11px] font-medium"
								>Deshabilitado</span
							>
						{/if}
						{#if elegiblesCount != null}
							<span
								class="inline-flex items-center rounded-full border border-border bg-white px-2.5 py-1 text-[11px] font-mono text-stone"
								>elegibles: {elegiblesCount}</span
							>
						{/if}
						{#if sorteosPrevios > 0}
							<span
								class="inline-flex items-center rounded-full bg-amber-50 border border-amber-200 px-2.5 py-1 text-[11px] font-mono text-amber-700"
								>sorteos_previos: {sorteosPrevios}</span
							>
						{/if}
					</div>
				</div>
				<p class="text-[12px] text-stone mt-2">
					{#if consueloPremioTxt}
						Premio: <span class="font-medium text-ink">{consueloPremioTxt}</span>
						·
						<span class="font-mono text-[11px]"
							>consuelo_min_respuestas={consueloMinRespuestas ?? '—'}</span
						>
					{:else}
						Premio consuelo: <span class="text-stone/60">—</span>
					{/if}
					{#if !consueloHabilitado}<span class="ml-2 text-[11px] text-stone"
							>· habilitá consuelo en edición de evento</span
						>{/if}
				</p>
				<div class="mt-4 rounded-[12px] border border-border bg-paper-soft/40 px-4 py-3">
					{#if consueloSorteado && consueloGanadorId}
						<p class="text-[13px] font-medium text-ink">
							Sorteado: <span class="font-mono">ID {consueloGanadorId}</span>
							{#if consueloGanadorNombre}· {consueloGanadorNombre}{/if}
						</p>
						<p class="text-[11px] font-mono text-stone mt-1">
							{#if consueloSorteadoAt}· {formatFecha(consueloSorteadoAt)}{/if}
							{#if consueloSorteoSeed}· seed {consueloSorteoSeed.slice(0, 16)}…{/if}
							{#if elegiblesCount != null}· elegibles {elegiblesCount}{/if}
						</p>
						<p class="text-[11px] text-stone mt-1">
							Audit trail: snapshot JSON + seed Base64 (32 bytes) · crypto RandomNumberGenerator
						</p>
					{:else if consueloDescartadoAt}
						<p class="text-[13px] font-medium text-amber-700">Descartado</p>
						<p class="text-[11px] font-mono text-stone mt-1">
							{formatFecha(consueloDescartadoAt)} — permite archivar sin sorteo
						</p>
					{:else if consueloHabilitado}
						<p class="text-[13px] text-stone">
							Pendiente sorteo — elegibles: count(Respuestas) &gt;= {consueloMinRespuestas ??
								'cantidad_preguntas'} excluyendo ganador principal
						</p>
						<p class="text-[11px] text-stone/60 mt-1">Excluye ganador principal automáticamente</p>
					{:else}
						<p class="text-[13px] text-stone/60">Consuelo deshabilitado para este evento</p>
					{/if}
				</div>
				<div class="mt-4 flex flex-wrap items-center gap-2">
					{#if consueloHabilitado && !consueloSorteado && !consueloDescartadoAt}
						<button
							type="button"
							onclick={() => (showSortearConfirm = true)}
							disabled={sortingConsuelo || !ganadorConfirmado || isArchivado}
							class="h-10 inline-flex items-center gap-2 rounded-[12px] bg-indigo px-5 text-[13px] font-medium text-white hover:bg-indigo/90 transition disabled:opacity-40 disabled:cursor-not-allowed focus-visible:outline-2 focus-visible:outline-vermillion"
							title={!ganadorConfirmado
								? 'Requiere ganador confirmado'
								: isArchivado
									? 'Evento archivado'
									: ''}
						>
							{#if sortingConsuelo}
								<span
									class="h-4 w-4 animate-spin rounded-full border-2 border-white/30 border-t-white"
								></span>
								Sorteando…
							{:else}
								Sortear consuelo
							{/if}
						</button>
						<button
							type="button"
							onclick={() => (showDescartarConfirm = true)}
							disabled={descartandoConsuelo || !ganadorConfirmado || isArchivado}
							class="h-10 inline-flex items-center gap-2 rounded-[12px] border border-border bg-white px-5 text-[13px] font-medium text-ink hover:bg-paper-soft transition disabled:opacity-40 focus-visible:outline-2 focus-visible:outline-vermillion"
						>
							{#if descartandoConsuelo}
								<span class="h-4 w-4 animate-spin rounded-full border-2 border-ink/20 border-t-ink"
								></span>
								Descartando…
							{:else}
								Descartar consuelo
							{/if}
						</button>
					{/if}
					{#if consueloSorteado}
						<button
							type="button"
							onclick={() => (showResortearConfirm = true)}
							disabled={sortingConsuelo || isArchivado}
							class="h-10 inline-flex items-center gap-2 rounded-[12px] border border-amber-200 bg-amber-50 px-5 text-[13px] font-medium text-amber-800 hover:bg-amber-100 transition disabled:opacity-40 focus-visible:outline-2 focus-visible:outline-vermillion"
						>
							{#if sortingConsuelo}
								<span
									class="h-4 w-4 animate-spin rounded-full border-2 border-amber-200 border-t-amber-600"
								></span>
								Re-sorteando…
							{:else}
								Re-sortear?forzar
							{/if}
						</button>
					{/if}
					{#if !ganadorConfirmado && consueloHabilitado}
						<span class="text-[11px] text-amber-600 ml-2">Requiere ganador confirmado</span>
					{/if}
					{#if isArchivado}
						<span class="text-[11px] text-vermillion ml-2"
							>Evento archivado — bloqueado (409 evento_archivado)</span
						>
					{/if}
				</div>
				<p class="text-[11px] font-mono text-stone/60 mt-2">
					POST /premios/consuelo/sortear · ?forzar=true auditable (seed + snapshot) · POST
					/consuelo/descartar
				</p>
			</div>
		</div>

		<!-- Tabla Premios -->
		<div
			class="rounded-[16px] border border-border bg-white overflow-hidden shadow-[0_2px_10px_rgba(0,0,0,0.04)]"
		>
			<div class="h-[3px] w-full bg-ink"></div>
			<div
				class="px-5 sm:px-6 py-4 border-b border-border bg-paper-soft flex flex-col sm:flex-row sm:items-center justify-between gap-3"
			>
				<div>
					<h2 class="font-serif text-[16px] font-semibold tracking-[-0.015em] text-ink">
						Premios — ciclo de entrega
					</h2>
					<p class="text-[11px] text-stone mt-1 font-mono">
						GET /premios · PATCH /premios/{'{id}'}/estado ·
						pendiente→contactado→reservado→en_preparacion→entregado
					</p>
				</div>
				<span class="text-[11px] tracking-[0.06em] uppercase font-medium text-stone"
					>{premios.length} premios · {premiosLoading ? 'cargando…' : ''}</span
				>
			</div>
			{#if premiosLoading}
				<div class="p-6 space-y-3 animate-pulse">
					<div class="h-10 bg-border/30 rounded"></div>
					<div class="h-10 bg-border/30 rounded"></div>
				</div>
			{:else if premiosError}
				<div class="p-8 text-center">
					<p class="text-[13px] text-vermillion">{premiosError}</p>
					<button
						type="button"
						onclick={loadResultadoAndRanking}
						class="mt-3 h-8 rounded-[10px] border border-border bg-white px-3 text-[12px]"
						>Reintentar</button
					>
				</div>
			{:else if premios.length === 0}
				<div class="py-10 px-6 text-center">
					<p class="text-[13px] text-stone">
						Sin premios aún — confirmá ganador para crear premio principal.
					</p>
					<p class="text-[11px] font-mono text-stone/60 mt-1">
						PremioEntrega pendiente se crea al confirmar ganador / sortear consuelo
					</p>
				</div>
			{:else}
				<div class="overflow-x-auto">
					<table class="w-full text-left">
						<thead class="bg-paper-soft border-b border-border">
							<tr class="text-[11px] tracking-[0.08em] uppercase font-medium text-stone">
								<th class="px-4 py-3">Tipo</th>
								<th class="px-4 py-3">Participante</th>
								<th class="px-3 py-3">Premio</th>
								<th class="px-3 py-3 text-center">Estado</th>
								<th class="px-3 py-3 hidden sm:table-cell">Actualizado</th>
							</tr>
						</thead>
						<tbody class="divide-y divide-border">
							{#each premios as p (p['id'])}
								{@const id = p['id'] as number}
								{@const tipo = String(
									(p['tipo'] as string) ?? (p['Tipo'] as string) ?? ''
								).toLowerCase()}
								{@const estadoStr = String(
									(p['estado'] as string) ?? (p['Estado'] as string) ?? 'pendiente'
								).toLowerCase()}
								{@const desc =
									(p['descripcion_premio'] as string) ?? (p['DescripcionPremio'] as string) ?? '—'}
								{@const participante = p['participante'] as Record<string, unknown> | null}
								{@const nombre =
									(participante?.['nombre'] as string) ??
									(participante?.['Nombre'] as string) ??
									`ID ${p['participante_id'] ?? p['ParticipanteId'] ?? '—'}`}
								{@const updated =
									(p['updated_at'] as string) ??
									(p['UpdatedAt'] as string) ??
									(p['updatedAt'] as string) ??
									''}
								<tr class="hover:bg-paper-soft/40 transition">
									<td class="px-4 py-3">
										<span
											class="inline-flex items-center rounded-full border px-2.5 py-1 text-[11px] font-medium {tipo ===
											'principal'
												? 'bg-amber-50 border-amber-200 text-amber-800'
												: 'bg-indigo/10 border-indigo/20 text-indigo'}">{tipo}</span
										>
									</td>
									<td class="px-4 py-3">
										<p
											class="text-[13px] font-medium text-ink truncate max-w-[16ch]"
											title={nombre}
										>
											{nombre}
										</p>
										<p class="text-[11px] font-mono text-stone">
											ID {p['participante_id'] ?? p['ParticipanteId']}
										</p>
									</td>
									<td class="px-3 py-3 text-[12px] text-stone max-w-[24ch] truncate" title={desc}
										>{desc}</td
									>
									<td class="px-3 py-3 text-center">
										<select
											value={estadoStr}
											disabled={isArchivado || updatingPremioId === id}
											onchange={(e) =>
												handleEstadoChange(id, estadoStr, (e.target as HTMLSelectElement).value)}
											class="h-9 rounded-[10px] border border-border bg-white px-2 text-[12px] font-medium text-ink focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 disabled:opacity-50"
										>
											<option value="pendiente">pendiente</option>
											<option value="contactado">contactado</option>
											<option value="reservado">reservado</option>
											<option value="en_preparacion">en_preparacion</option>
											<option value="entregado">entregado</option>
										</select>
										{#if updatingPremioId === id}<span
												class="ml-2 h-4 w-4 inline-block animate-spin rounded-full border-2 border-ink/20 border-t-ink align-middle"
											></span>{/if}
									</td>
									<td class="px-3 py-3 hidden sm:table-cell text-[11px] font-mono text-stone"
										>{updated ? formatFecha(updated) : '—'}</td
									>
								</tr>
							{/each}
						</tbody>
					</table>
				</div>
				<div class="px-4 py-3 border-t border-border bg-paper-soft text-[11px] text-stone">
					Transición secuencial: <span class="font-mono text-ink"
						>pendiente→contactado→reservado→en_preparacion→entregado</span
					> · PATCH secuencial (409 transicion_invalida) · archivado bloquea (409 evento_archivado)
				</div>
			{/if}
		</div>

		<!-- Exportar CSV 3 botones -->
		<div
			class="rounded-[16px] border border-border bg-white overflow-hidden shadow-[0_2px_10px_rgba(0,0,0,0.04)]"
		>
			<div class="h-[3px] w-full bg-vermillion"></div>
			<div class="p-5 sm:p-6 flex flex-col gap-4">
				<div>
					<h2 class="font-serif text-[16px] font-semibold tracking-[-0.015em] text-ink">
						Exportar CSV
					</h2>
					<p class="text-[11px] font-mono text-stone mt-1">
						Ranking · Resultado · Premios · Content-Disposition + BOM \uFEFF · isolated tenant 404
					</p>
				</div>
				<div class="flex flex-wrap gap-3">
					<button
						type="button"
						onclick={exportRankingCsv}
						disabled={exportingRanking}
						class="h-10 inline-flex items-center gap-2 rounded-[12px] border border-border bg-white px-5 text-[13px] font-medium text-ink hover:bg-paper-soft transition disabled:opacity-50 focus-visible:outline-2 focus-visible:outline-vermillion"
					>
						{#if exportingRanking}
							<span class="h-4 w-4 animate-spin rounded-full border-2 border-ink/20 border-t-ink"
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
							Exportar Ranking CSV
						{/if}
					</button>
					<button
						type="button"
						onclick={exportResultadoCsv}
						disabled={exportingResultado}
						class="h-10 inline-flex items-center gap-2 rounded-[12px] border border-border bg-white px-5 text-[13px] font-medium text-ink hover:bg-paper-soft transition disabled:opacity-50 focus-visible:outline-2 focus-visible:outline-vermillion"
					>
						{#if exportingResultado}
							<span class="h-4 w-4 animate-spin rounded-full border-2 border-ink/20 border-t-ink"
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
							Exportar Resultado CSV
						{/if}
					</button>
					<button
						type="button"
						onclick={exportPremiosCsv}
						disabled={exportingPremios}
						class="h-10 inline-flex items-center gap-2 rounded-[12px] border border-border bg-white px-5 text-[13px] font-medium text-ink hover:bg-paper-soft transition disabled:opacity-50 focus-visible:outline-2 focus-visible:outline-vermillion"
					>
						{#if exportingPremios}
							<span class="h-4 w-4 animate-spin rounded-full border-2 border-ink/20 border-t-ink"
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
							Exportar Premios CSV
						{/if}
					</button>
				</div>
				<p class="text-[11px] leading-4 text-stone/60">
					Endpoints dedicados: <span class="font-mono">/ranking/export?format=csv</span> ·
					<span class="font-mono">/resultado/export?format=csv</span>
					· <span class="font-mono">/premios/export?format=csv</span> · BOM \uFEFF para Excel · 404 cross-tenant
					sin revelar existencia
				</p>
			</div>
		</div>

		<!-- Ranking tabla -->
		<div
			class="rounded-[16px] border border-border bg-white overflow-hidden shadow-[0_2px_10px_rgba(0,0,0,0.04)]"
		>
			<div class="h-[3px] w-full bg-ink"></div>
			<div
				class="px-5 sm:px-6 py-4 border-b border-border bg-paper-soft flex flex-col sm:flex-row sm:items-center justify-between gap-3"
			>
				<div>
					<h2 class="font-serif text-[16px] font-semibold tracking-[-0.015em] text-ink">
						Ranking completo — desempate puntaje→bonus→perfectas
					</h2>
					<p class="text-[11px] text-stone mt-1 font-mono">
						GET /api/eventos/{eventoId}/ranking · posicion y empate_compartido*
					</p>
				</div>
				<div class="flex items-center gap-3">
					<span class="text-[11px] tracking-[0.06em] uppercase font-medium text-stone">
						{#if rankingLoading}cargando…{:else}{rankingTotal} participantes{/if}
					</span>
					{#if !rankingLoading && ranking.length > 0}
						<button
							type="button"
							onclick={exportRankingCsv}
							disabled={exportingRanking}
							class="h-9 inline-flex items-center gap-2 rounded-[12px] border border-border bg-white px-4 text-[12px] font-medium text-ink hover:bg-paper-soft transition disabled:opacity-50 focus-visible:outline-2 focus-visible:outline-vermillion"
						>
							{#if exportingRanking}
								<span class="h-4 w-4 animate-spin rounded-full border-2 border-ink/20 border-t-ink"
								></span>
								Exportando…
							{:else}
								<svg
									width="14"
									height="14"
									viewBox="0 0 24 24"
									fill="none"
									stroke="currentColor"
									stroke-width="1.7"
									aria-hidden="true"
									><path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4" /><polyline
										points="7 10 12 15 17 10"
									/><line x1="12" y1="15" x2="12" y2="3" /></svg
								>
								Exportar ranking CSV
							{/if}
						</button>
					{/if}
				</div>
			</div>

			{#if rankingLoading}
				<div class="p-6 space-y-3 animate-pulse">
					<div class="h-10 bg-border/30 rounded"></div>
					<div class="h-10 bg-border/30 rounded"></div>
					<div class="h-10 bg-border/30 rounded"></div>
					<div class="h-10 bg-border/30 rounded"></div>
				</div>
			{:else if rankingError}
				<div class="p-8 text-center">
					<p class="text-[13px] text-vermillion">{rankingError}</p>
					<button
						type="button"
						onclick={loadResultadoAndRanking}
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
						Todavía no hay respuestas registradas. El ranking se genera al finalizar el concurso.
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
								<th class="px-3 py-3 text-center hidden lg:table-cell">Tiempo prom.</th>
								<th class="px-3 py-3 text-center">Empate</th>
							</tr>
						</thead>
						<tbody class="divide-y divide-border">
							{#each pagedRanking as r (r.participanteId)}
								{@const isTie = ranking.filter((x) => x.posicion === r.posicion).length > 1}
								{@const isGanadorRow = ganador
									? r.participanteId === ganador.participanteId
									: false}
								{@const isWinnerPos = r.posicion === 1}
								<tr
									class="hover:bg-paper-soft/40 transition {isGanadorRow
										? 'bg-amber-50/60 border-l-4 border-l-amber-500'
										: ''} {isTie && isWinnerPos ? 'bg-vermillion/[0.02]' : ''}"
								>
									<td class="px-3 py-3 text-center">
										<span
											class="inline-flex h-7 min-w-7 items-center justify-center rounded-full border px-2 text-[12px] font-mono font-bold {r.posicion ===
											1
												? 'bg-amber-500 text-white border-amber-500 shadow'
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
										<span class="text-[13px] font-mono font-semibold text-ink"
											>{formatNumber(r.puntajeTotal)}</span
										>
									</td>
									<td class="px-3 py-3 text-right hidden sm:table-cell">
										<span class="text-[12px] font-mono text-stone"
											>{formatNumber(r.bonusTotal)}</span
										>
									</td>
									<td class="px-3 py-3 text-center hidden sm:table-cell">
										<span
											class="inline-flex min-w-7 justify-center rounded-full border px-2 py-1 text-[11px] font-mono {r.perfectas >
											0
												? 'bg-forest text-white border-forest'
												: 'bg-white text-stone border-border'}">{r.perfectas}</span
										>
									</td>
									<td class="px-3 py-3 text-center hidden lg:table-cell">
										<span class="text-[12px] font-mono text-stone"
											>{r.tiempoPromedio != null ? `${r.tiempoPromedio}s` : '—'}</span
										>
									</td>
									<td class="px-3 py-3 text-center">
										{#if isTie}
											<span
												class="inline-flex items-center rounded-full bg-vermillion/10 text-vermillion border border-vermillion/20 px-2.5 py-1 text-[10px] font-medium"
												>empate*</span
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
						onPageChange={(n: number) => (rankingPage = n)}
					/>
				</div>
				<div
					class="px-4 py-3 border-t border-border bg-amber-50/40 flex flex-wrap items-center gap-2 text-[11px] text-stone"
				>
					<span
						>Desempate: <strong class="text-ink">puntaje → bonus → perfectas</strong> · * indica empate
						compartido (misma posición)</span
					>
					<span class="ml-auto font-mono hidden sm:inline"
						>posicion con * = empate compartido · ganador resaltado</span
					>
				</div>
			{/if}
		</div>

		<p class="text-[11px] leading-4 text-stone/70 text-center">
			Ganador por desempate <span class="font-mono text-ink-muted"
				>puntaje_total → bonus_total → perfectas</span
			>
			· Export CSV
			<span class="font-mono text-ink-muted"
				>posicion,participante,puntaje_total,bonus_total,perfectas,tiempo_promedio</span
			>
			· Snapshot inmutable: <span class="font-mono">Favorito.ElementoSnapshot</span> persiste aunque
			<span class="font-mono">DELETE /elementos/{'{id}'}</span>
			haga <span class="font-mono">SET NULL</span>.
		</p>
	{/if}
</div>

<Modal
	open={showConfirmGanadorModal}
	title="¿Confirmar ganador?"
	message="Se confirmará al ganador sugerido (desempate puntaje→bonus→perfectas), se creará PremioEntrega principal en pendiente y se broadcasteará ganador_confirmado a todos los clientes conectados. Esta acción es idempotente."
	confirmText={confirmingGanador ? 'Confirmando…' : 'Confirmar ganador'}
	cancelText="Cancelar"
	variant="primary"
	onConfirm={confirmarGanador}
	onCancel={() => (showConfirmGanadorModal = false)}
/>

<Modal
	open={showSortearConfirm}
	title="¿Sortear consuelo?"
	message="Se sorteará 1 ganador entre elegibles (count Respuestas >= consuelo_min_respuestas, excluyendo ganador principal) usando RandomNumberGenerator con seed auditado. Se creará PremioEntrega consuelo en pendiente."
	confirmText={sortingConsuelo ? 'Sorteando…' : 'Sortear'}
	cancelText="Cancelar"
	variant="primary"
	onConfirm={() => sortearConsuelo(false)}
	onCancel={() => (showSortearConfirm = false)}
/>

<Modal
	open={showResortearConfirm}
	title="¿Re-sortear? Esta acción queda registrada"
	message="Se ejecutará nuevo sorteo con ?forzar=true, se sobrescribe consuelo_ganador_id con nuevo seed y se guarda audit trail del previo en PremioEntrega.notas. Esta acción queda registrada."
	confirmText={sortingConsuelo ? 'Re-sorteando…' : 'Re-sortear con forzar'}
	cancelText="Cancelar"
	variant="primary"
	onConfirm={() => sortearConsuelo(true)}
	onCancel={() => (showResortearConfirm = false)}
/>

<Modal
	open={showDescartarConfirm}
	title="¿Descartar consuelo?"
	message="Se marcará consuelo_descartado_at=now y permitirá archivar el evento sin sorteo. No se podrá sortear después de descartar."
	confirmText={descartandoConsuelo ? 'Descartando…' : 'Descartar'}
	cancelText="Cancelar"
	variant="danger"
	onConfirm={descartarConsuelo}
	onCancel={() => (showDescartarConfirm = false)}
/>

<style>
	@media (prefers-reduced-motion: reduce) {
		:global(*) {
			animation-duration: 0.01ms !important;
			animation-iteration-count: 1 !important;
			transition-duration: 0.01ms !important;
		}
	}
</style>
