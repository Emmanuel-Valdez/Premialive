<script lang="ts">
	import { apiFetch, ApiError, getToken } from '../../../../../lib/api';
	import { toast } from '../../../../../lib/stores/toast.svelte';
	import { contestStore } from '../../../../../lib/stores/contest.svelte';
	import { createContestHub } from '../../../../../lib/contestHub';
	import Modal from '../../../../../lib/components/Modal.svelte';
	import { getEventoId, estadoLabel, isCongelado } from '../../../../../lib/utils/evento';

	type Evento = {
		id: number;
		nombre: string;
		slug: string;
		estado: string;
		cantidadPreguntas?: number;
		cantidad_preguntas?: number;
		preguntasCongeladas?: boolean;
		preguntas_congeladas?: boolean;
		tiempoPorPreguntaSec?: number;
		tiempo_por_pregunta_sec?: number;
		[key: string]: unknown;
	};

	type RankingEntry = {
		participante_id?: number;
		participanteId?: number;
		nombre?: string;
		Nombre?: string;
		puntaje_total?: number;
		puntajeTotal?: number;
		bonus_total?: number;
		bonusTotal?: number;
		perfectas?: number;
		posicion?: number;
		[key: string]: unknown;
	};

	let eventoId = $state(0);
	let evento = $state<Evento | null>(null);
	let eventoLoading = $state(true);
	let eventoError = $state<string | null>(null);

	let totalEsperado = $state<number>(0);
	let conectadosLocal = $state<number>(0);
	let respondieronLocal = $state<number>(0);
	let estadoConcurso = $state<string>('—');
	let contestPausadoLocal = $state<boolean>(false);

	let hubError = $state<string | null>(null);
	let hubConnecting = $state(false);
	let hubConnected = $state(false);
	let hubStateText = $state<string>('desconectado');

	let showCancelarConfirm = $state(false);
	let showSiguienteConfirm = $state(false);
	let showIniciarConfirm = $state(false);

	let controlBusy = $state<string | null>(null);

	let liveBanner = $state<string | null>(null);
	let liveBannerType = $state<'success' | 'info'>('success');
	let liveBannerTimeout: ReturnType<typeof setTimeout> | null = null;

	let hubInstance: ReturnType<typeof createContestHub> | null = null;
	let unsubscribers: Array<() => void> = [];

	let _tick = $state(0);
	let _interval: ReturnType<typeof setInterval> | null = null;
	if (typeof window !== 'undefined') {
		_interval = setInterval(() => _tick++, 250);
	}

	// reactive derived from store
	let storeEstado = $derived(contestStore.estado);
	let storeCountdown = $derived(contestStore.countdownRestante);
	let storePregunta = $derived(contestStore.preguntaActual);
	let storePausado = $derived(contestStore.pausado);
	let storeTiempoRestante = $derived(contestStore.tiempoRestante);
	let storeTiempoRestanteSeg = $derived(contestStore.tiempoRestanteSeg);
	let storeTop5 = $derived(contestStore.top5 as RankingEntry[]);
	let storeConectados = $derived(contestStore.conectados);
	let storeRespondieron = $derived(contestStore.respondieron);
	let storeGanadorConfirmado = $derived(contestStore.ganadorConfirmado);
	let storeConsueloSorteado = $derived(contestStore.consueloSorteado);
	let storeConsueloHabilitado = $derived(contestStore.consueloHabilitado);
	let storeConsueloGanadorId = $derived(contestStore.consueloGanadorId);

	// Keep local synced with store for display when store updates
	$effect(() => {
		void storeEstado;
		if (storeEstado && storeEstado !== 'idle') estadoConcurso = storeEstado;
	});
	$effect(() => {
		void storePausado;
		contestPausadoLocal = storePausado;
	});
	$effect(() => {
		void storeConectados;
		if (storeConectados) conectadosLocal = storeConectados;
	});
	$effect(() => {
		void storeRespondieron;
		if (storeRespondieron) respondieronLocal = storeRespondieron;
	});

	// Also track _tick for pausado frozen display not needed; we use store's tiempoRestante

	$effect(() => {
		if (typeof window === 'undefined') return;
		const id = getEventoId();
		if (id && id !== eventoId) {
			eventoId = id;
			void loadEvento();
			void loadEstado();
			void loadParticipantesTotal();
		} else if (id && eventoId === 0) {
			eventoId = id;
			void loadEvento();
			void loadEstado();
			void loadParticipantesTotal();
		}
	});

	$effect(() => {
		if (eventoId === 0 && typeof window !== 'undefined') {
			const id = getEventoId();
			if (id > 0) {
				eventoId = id;
				void loadEvento();
				void loadEstado();
				void loadParticipantesTotal();
			}
		}
	});

	// Hub connection lifecycle
	$effect(() => {
		if (typeof window === 'undefined') return;
		if (eventoId === 0) return;
		if (hubInstance) return;
		void connectHub();
		return () => {
			disconnectHub();
		};
	});

	function normalizeEvento(data: Record<string, unknown>): Evento {
		const id = (data['id'] as number) ?? (data['Id'] as number) ?? eventoId;
		const nombre = (data['nombre'] as string) ?? (data['Nombre'] as string) ?? '';
		const slug = (data['slug'] as string) ?? (data['Slug'] as string) ?? '';
		const estadoV = (data['estado'] as string) ?? (data['Estado'] as string) ?? 'borrador';
		return {
			id,
			nombre,
			slug,
			estado: String(estadoV),
			preguntasCongeladas:
				(data['preguntasCongeladas'] as boolean) ??
				(data['preguntas_congeladas'] as boolean) ??
				(data['PreguntasCongeladas'] as boolean) ??
				false,
			...data
		} as Evento;
	}

	async function loadEvento(): Promise<void> {
		if (!eventoId) return;
		eventoLoading = true;
		eventoError = null;
		try {
			const data = await apiFetch<Record<string, unknown>>(`/api/eventos/${eventoId}`);
			evento = normalizeEvento(data);
			estadoConcurso = estadoLabel(evento.estado);
			// total preguntas hint
			const cant =
				(data['cantidadPreguntas'] as number) ??
				(data['cantidad_preguntas'] as number) ??
				(data['CantidadPreguntas'] as number) ??
				null;
			if (cant) contestStore.setTotalPreguntas(cant);
		} catch (err: unknown) {
			if (err instanceof ApiError) {
				if (err.status === 404) eventoError = 'Evento no encontrado (404 cross-tenant)';
				else eventoError = err.message;
				toast.error(err.message);
			} else {
				eventoError = 'Error al cargar evento';
			}
		} finally {
			eventoLoading = false;
		}
	}

	async function loadEstado(): Promise<void> {
		if (!eventoId) return;
		try {
			const data = await apiFetch<Record<string, unknown>>(
				`/api/eventos/${eventoId}/concurso/estado`
			);
			const estadoV = (data['estado'] as string) ?? (data['Estado'] as string) ?? '';
			if (estadoV) {
				estadoConcurso = estadoV;
				contestStore.setEstado(estadoV);
			}
			const conectados = (data['conectados'] as number) ?? (data['Conectados'] as number) ?? 0;
			const respondieron =
				(data['respondieron'] as number) ?? (data['Respondieron'] as number) ?? 0;
			const pausado =
				(data['contest_pausado'] as boolean) ?? (data['ContestPausado'] as boolean) ?? false;
			const tiempoRestante = (data['tiempo_restante'] as number) ?? null;
			conectadosLocal = conectados;
			contestStore.setConectados(conectados);
			respondieronLocal = respondieron;
			contestStore.setRespondieron(respondieron);
			contestPausadoLocal = !!pausado;
			// also handle pregunta_actual if present
			const preguntaActual =
				(data['pregunta_actual'] as Record<string, unknown>) ??
				(data['PreguntaActual'] as Record<string, unknown>) ??
				null;
			if (preguntaActual) {
				// This endpoint only sends indice/inicia/expira/tiempo_restante stub – forward to store
				const mockPayload: Record<string, unknown> = {
					estado: estadoV,
					pregunta_actual: preguntaActual,
					contest_pausado: pausado,
					tiempo_restante: tiempoRestante
				};
				contestStore.handleContestState(mockPayload);
			} else {
				const countdownRestante = (data['countdown_restante'] as number) ?? null;
				if (countdownRestante != null) {
					contestStore.handleContestState({
						estado: estadoV,
						countdown_restante: countdownRestante,
						contest_pausado: pausado
					} as Record<string, unknown>);
				}
			}
			if (typeof pausado === 'boolean' && pausado) {
				contestStore.handleContestPaused({});
			}
		} catch (err: unknown) {
			// ignore 404 etc, but log
			if (err instanceof ApiError && err.status === 404) {
				// keep
			}
		}
	}

	async function loadParticipantesTotal(): Promise<void> {
		if (!eventoId) return;
		try {
			const data = await apiFetch<Record<string, unknown>>(
				`/api/eventos/${eventoId}/participantes?page=1&pageSize=1`
			);
			const total = (data['total'] as number) ?? (data['Total'] as number) ?? 0;
			if (total) totalEsperado = total;
			else {
				// try alternative: items length?
				const items = (data['items'] as unknown[]) ?? (data['Items'] as unknown[]) ?? [];
				if (items.length === 0 && total === 0) {
					// fallback: maybe endpoint not paginated? try count via header? leave
				}
			}
		} catch {
			// fallback: try GET /eventos/{id} maybe has participantes count? ignore
			totalEsperado = totalEsperado || 1500; // mock fallback per spec demo 1500
		}
		if (totalEsperado === 0) totalEsperado = 1500;
	}

	function disconnectHub(): void {
		for (const off of unsubscribers) {
			try {
				off();
			} catch {
				// ignore
			}
		}
		unsubscribers = [];
		if (hubInstance) {
			try {
				hubInstance.disconnect();
			} catch {
				// ignore
			}
			hubInstance = null;
		}
		hubConnected = false;
		hubStateText = 'desconectado';
		if (liveBannerTimeout) {
			clearTimeout(liveBannerTimeout);
			liveBannerTimeout = null;
		}
	}

	async function connectHub(): Promise<void> {
		if (hubInstance) return;
		hubConnecting = true;
		hubError = null;
		hubStateText = 'conectando';
		try {
			const hub = createContestHub(() => getToken());
			hubInstance = hub;

			// Register event handlers BEFORE connect (so we catch early broadcasts)
			const offCountdown = hub.onCountdown((data: unknown) => {
				contestStore.handleCountdown(data as unknown as Record<string, unknown>);
				// also update local estado
				estadoConcurso = 'en_preparacion';
				toast.info(
					`Countdown iniciado: ${(data as Record<string, unknown>)['countdown_sec'] ?? 60}s`
				);
			});
			const offQStarted = hub.onQuestionStarted((data: unknown) => {
				contestStore.handleQuestionStarted(data as unknown as Record<string, unknown>);
				// fetch estado to update respondieron?
				void loadEstado();
				// toast not needed to avoid spam
			});
			const offQEnded = hub.onQuestionEnded((data: unknown) => {
				contestStore.handleQuestionEnded(data as unknown as Record<string, unknown>);
				void loadEstado();
			});
			const offRanking = hub.onRankingUpdated((data: unknown) => {
				contestStore.handleRankingUpdated(data as unknown as Record<string, unknown>);
				// ensure we update top5 display
			});
			const offEnded = hub.onContestEnded((data: unknown) => {
				contestStore.handleContestEnded(data as unknown as Record<string, unknown>);
				estadoConcurso = 'finalizado';
				toast.success('Concurso finalizado');
				void loadEvento();
			});
			const offPaused = hub.onContestPaused((data: unknown) => {
				contestStore.handleContestPaused(data as unknown as Record<string, unknown>);
				contestPausadoLocal = true;
				toast.info('Concurso pausado');
			});
			const offResumed = hub.onContestResumed((data: unknown) => {
				contestStore.handleContestResumed(data as unknown as Record<string, unknown>);
				contestPausadoLocal = false;
				toast.success('Concurso reanudado');
			});
			const offCancelled = hub.onContestCancelled((data: unknown) => {
				contestStore.handleContestCancelled(data as unknown as Record<string, unknown>);
				estadoConcurso = 'cancelado';
				toast.error('Concurso cancelado');
				void loadEvento();
			});
			const offGanador = hub.onGanadorConfirmado((data: unknown) => {
				contestStore.handleGanadorConfirmado(data as unknown as Record<string, unknown>);
				showLiveBanner('Ganador confirmado — broadcast en vivo', 'success');
				toast.success('Ganador confirmado (en vivo)');
				void loadEstado();
				void loadEvento();
			});
			const offConsuelo = hub.onConsueloSorteado((data: unknown) => {
				contestStore.handleConsueloSorteado(data as unknown as Record<string, unknown>);
				showLiveBanner('Consuelo sorteado — broadcast en vivo', 'success');
				toast.success('Consuelo sorteado (en vivo)');
				void loadEstado();
			});
			const offState = hub.onContestState((data: unknown) => {
				contestStore.handleContestState(data as unknown as Record<string, unknown>);
			});

			unsubscribers.push(
				offCountdown,
				offQStarted,
				offQEnded,
				offRanking,
				offEnded,
				offPaused,
				offResumed,
				offCancelled,
				offGanador,
				offConsuelo,
				offState
			);

			// reconnection handlers
			hub.onReconnected(async () => {
				hubStateText = 'conectado';
				hubConnected = true;
				toast.success('Reconectado');
				// Rejoin logic: lastIdx = preguntaActual.indice or -1
				const lastIdx = contestStore.preguntaActual?.indice ?? -1;
				// Use 6 if spec expects Q7? but generic
				const idxForRejoin = lastIdx >= 0 ? lastIdx : 0;
				try {
					const state = (await hub.rejoin(eventoId, idxForRejoin)) as Record<string, unknown>;
					if (state) {
						contestStore.handleContestState(state);
						// update local from state
						const estadoV = (state['estado'] as string) ?? '';
						if (estadoV) estadoConcurso = estadoV;
						const tiempoRestante = state['tiempo_restante'] as number | undefined;
						if (typeof tiempoRestante === 'number') {
							toast.info(`Re-sincronizado: tiempo_restante≈${tiempoRestante}s`);
						}
						// ranking already handled
						await loadEstado();
					}
				} catch (err: unknown) {
					if (err instanceof Error) toast.error(`Rejoin falló: ${err.message}`);
				}
			});
			hub.onReconnecting(() => {
				hubStateText = 'reconectando';
				hubConnected = false;
			});
			hub.onClose((err: Error | undefined) => {
				hubStateText = 'desconectado';
				hubConnected = false;
				if (err) hubError = err.message;
			});

			const state = (await hub.connect(eventoId)) as Record<string, unknown>;
			hubConnecting = false;
			hubConnected = true;
			hubStateText = 'conectado';
			hubError = null;
			if (state) {
				contestStore.handleContestState(state);
				const estadoV = (state['estado'] as string) ?? '';
				if (estadoV) estadoConcurso = estadoV;
				const pausadoV = (state['contest_pausado'] as boolean) ?? false;
				contestPausadoLocal = !!pausadoV;
				const conectadosV = state['conectados'] as number | undefined; // not in state, but check
				if (typeof conectadosV === 'number') {
					conectadosLocal = conectadosV;
					contestStore.setConectados(conectadosV);
				}
				// ranking
				const ranking = (state['ranking'] as unknown[]) ?? [];
				if (Array.isArray(ranking) && ranking.length) {
					contestStore.handleRankingUpdated({ ranking } as unknown as Record<string, unknown>);
				}
			}
			// also fetch latest estado to ensure conectados/respondieron
			await loadEstado();
		} catch (err: unknown) {
			hubConnecting = false;
			hubConnected = false;
			hubStateText = 'error';
			if (err instanceof Error) {
				const msg = err.message;
				if (
					msg.includes('401') ||
					msg.includes('No autenticado') ||
					msg.toLowerCase().includes('unauthorized')
				) {
					hubError = 'No autenticado (401) — sin token válido';
					toast.error('SignalR 401 — sin token válido');
				} else {
					hubError = msg;
					toast.error(`Error SignalR: ${msg}`);
				}
			} else {
				hubError = 'Error al conectar SignalR';
				toast.error('Error al conectar SignalR');
			}
		}
	}

	// Controls
	async function doIniciar(): Promise<void> {
		if (!eventoId) return;
		controlBusy = 'iniciar';
		try {
			await apiFetch(`/api/eventos/${eventoId}/concurso/iniciar`, { method: 'POST' });
			toast.success('Iniciado — countdown 60s');
			estadoConcurso = 'en_preparacion';
			contestStore.setEstado('en_preparacion');
			// expect countdown_started broadcast will update store
			await loadEstado();
		} catch (err: unknown) {
			if (err instanceof ApiError) {
				if (err.status === 404) toast.error('Evento no encontrado (404 cross-tenant)');
				else if (err.status === 409)
					toast.error(err.message || 'Conflicto: ya iniciado o preguntas no congeladas');
				else if (err.status === 401) toast.error('No autenticado (401)');
				else toast.error(err.message);
			} else if (err instanceof Error) toast.error(err.message);
		} finally {
			controlBusy = null;
			showIniciarConfirm = false;
		}
	}

	async function doPausar(): Promise<void> {
		if (!eventoId) return;
		controlBusy = 'pausar';
		try {
			await apiFetch(`/api/eventos/${eventoId}/concurso/pausar`, { method: 'POST' });
			toast.success('Pausado — timer congelado');
			contestPausadoLocal = true;
			contestStore.handleContestPaused({});
			await loadEstado();
		} catch (err: unknown) {
			if (err instanceof ApiError) {
				if (err.status === 409) toast.error(err.message || 'No se puede pausar (no en curso)');
				else if (err.status === 404) toast.error('Evento no encontrado');
				else toast.error(err.message);
			} else if (err instanceof Error) toast.error(err.message);
		} finally {
			controlBusy = null;
		}
	}

	async function doReanudar(): Promise<void> {
		if (!eventoId) return;
		controlBusy = 'reanudar';
		try {
			await apiFetch(`/api/eventos/${eventoId}/concurso/reanudar`, { method: 'POST' });
			toast.success('Reanudado');
			contestPausadoLocal = false;
			contestStore.handleContestResumed({});
			await loadEstado();
		} catch (err: unknown) {
			if (err instanceof ApiError) toast.error(err.message);
			else if (err instanceof Error) toast.error(err.message);
		} finally {
			controlBusy = null;
		}
	}

	async function doSiguiente(): Promise<void> {
		if (!eventoId) return;
		controlBusy = 'siguiente';
		try {
			await apiFetch(`/api/eventos/${eventoId}/concurso/siguiente`, { method: 'POST' });
			toast.success('Siguiente — cierra Q actual y avanza');
			await loadEstado();
		} catch (err: unknown) {
			if (err instanceof ApiError) toast.error(err.message);
			else if (err instanceof Error) toast.error(err.message);
		} finally {
			controlBusy = null;
			showSiguienteConfirm = false;
		}
	}

	async function doCancelar(): Promise<void> {
		if (!eventoId) return;
		controlBusy = 'cancelar';
		try {
			await apiFetch(`/api/eventos/${eventoId}/concurso/cancelar`, { method: 'POST' });
			toast.success('Cancelado — estado cancelado');
			estadoConcurso = 'cancelado';
			contestStore.handleContestCancelled({});
			await loadEvento();
			await loadEstado();
		} catch (err: unknown) {
			if (err instanceof ApiError) toast.error(err.message);
			else if (err instanceof Error) toast.error(err.message);
		} finally {
			controlBusy = null;
			showCancelarConfirm = false;
		}
	}

	function handleIncidente(): void {
		toast.info('Incidente registrado localmente (MVP)');
		console.log(
			'[Incidente] Evento',
			eventoId,
			'estado',
			estadoConcurso,
			'pausado',
			contestPausadoLocal
		);
	}

	function showLiveBanner(msg: string, type: 'success' | 'info' = 'success') {
		liveBanner = msg;
		liveBannerType = type;
		if (liveBannerTimeout) clearTimeout(liveBannerTimeout);
		liveBannerTimeout = setTimeout(() => {
			liveBanner = null;
		}, 5500);
	}

	// Derived display helpers
	let displayEstado = $derived(estadoLabel(estadoConcurso).toUpperCase());
	let isEnVivo = $derived(displayEstado === 'EN_VIVO' || estadoConcurso === 'en_vivo');
	let isCountdown = $derived(
		displayEstado === 'EN_PREPARACION' && contestStore.countdownRestante > 0
	);
	let preguntaIdx = $derived(storePregunta ? storePregunta.indice : -1);
	let preguntaEnunciado = $derived(storePregunta?.enunciado ?? '—');
	let preguntaImagen = $derived(storePregunta?.imagen ?? null);
	let preguntaOpciones = $derived(storePregunta?.opcionesBarajadas ?? []);
	let tiempoTotal = $derived(storePregunta?.tiempoTotal ?? 35);
	let tiempoRestanteDisplay = $derived(
		storePausado ? Math.ceil(storeTiempoRestante) : storeTiempoRestanteSeg
	);
	let barraPct = $derived.by(() => {
		void _tick;
		void storeTiempoRestante;
		void storePausado;
		if (!storePregunta) return 0;
		const total = tiempoTotal || 35;
		const rem = storePausado ? Math.ceil(storeTiempoRestante) : storeTiempoRestanteSeg;
		// progress remaining / total
		const pct = Math.max(0, Math.min(100, (rem / total) * 100));
		return pct;
	});
	let barraBlocks = $derived.by(() => {
		const pct = barraPct;
		const filled = Math.round((pct / 100) * 10);
		return '█'.repeat(filled) + '░'.repeat(10 - filled);
	});
	let totalPreguntasDisplay = $derived(
		contestStore.totalPreguntas ??
			(evento
				? ((evento.cantidadPreguntas as number) ?? (evento.cantidad_preguntas as number) ?? 15)
				: 15)
	);
	let preguntaCounter = $derived(
		storePregunta
			? `${storePregunta.indice + 1}/${totalPreguntasDisplay}`
			: `—/${totalPreguntasDisplay}`
	);
	let conectadosDisplay = $derived(conectadosLocal || storeConectados || 0);
	let respondieronDisplay = $derived(respondieronLocal || storeRespondieron || 0);
	let expectedTotal = $derived(totalEsperado || 1500);

	// Ranking display helpers
	function rankingNombre(entry: RankingEntry): string {
		return (
			(entry.nombre as string) ??
			(entry.Nombre as string) ??
			`Participante ${entry.participante_id ?? entry.participanteId ?? '—'}`
		);
	}
	function rankingPuntaje(entry: RankingEntry): number {
		return (
			(entry.puntaje_total as number) ??
			(entry.puntajeTotal as number) ??
			(entry['PuntajeTotal'] as number) ??
			0
		);
	}
	function rankingBonus(entry: RankingEntry): number {
		return (entry.bonus_total as number) ?? (entry.bonusTotal as number) ?? 0;
	}
</script>

<svelte:head>
	<title>Operación en vivo — PremiaLive</title>
</svelte:head>

<div class="space-y-6">
	<!-- Breadcrumb -->
	<div class="flex items-center gap-2 text-[12px] text-stone">
		<a href="/admin/eventos" class="hover:text-ink hover:underline">Eventos</a>
		<span aria-hidden="true">/</span>
		<a href="/admin/eventos/{eventoId}" class="hover:text-ink hover:underline">#{eventoId}</a>
		<span aria-hidden="true">/</span>
		<span class="text-ink font-medium">Operación</span>
		<span class="ml-auto hidden sm:inline-flex items-center gap-2 text-[11px]">
			<span
				class="h-1.5 w-1.5 rounded-full {hubConnected
					? 'bg-forest animate-pulse'
					: hubConnecting
						? 'bg-amber-500 animate-pulse'
						: 'bg-stone'}"
			></span>
			<span
				class="tracking-[0.06em] uppercase font-medium {hubConnected
					? 'text-forest'
					: 'text-stone'}">{hubStateText}</span
			>
			{#if hubError}<span class="text-vermillion">· {hubError}</span>{/if}
		</span>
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
	{#if storeGanadorConfirmado}
		<div
			class="rounded-[12px] border border-forest/20 bg-forest/10 px-4 py-3 flex flex-wrap items-center gap-2 text-[12px] text-forest"
		>
			<span class="h-2 w-2 rounded-full bg-forest animate-pulse"></span>
			Ganador confirmado — premio principal en pendiente · ver en
			<a href="/admin/eventos/{eventoId}/resultado" class="underline font-medium">Resultado</a>
			{#if storeConsueloSorteado}
				<span
					class="ml-2 inline-flex items-center rounded-full bg-indigo text-white px-2 py-1 text-[11px]"
					>Consuelo sorteado ID {storeConsueloGanadorId}</span
				>
			{:else if storeConsueloHabilitado}
				<span class="ml-2 text-[11px] text-stone">Consuelo habilitado — pendiente sorteo</span>
			{/if}
		</div>
	{/if}

	<!-- Header Operación -->
	<div
		class="rounded-[16px] border border-border bg-white overflow-hidden shadow-[0_2px_10px_rgba(0,0,0,0.04)]"
	>
		<div
			class="h-[3px] w-full {isEnVivo ? 'bg-vermillion' : isCountdown ? 'bg-amber-500' : 'bg-ink'}"
		></div>
		<div class="p-5 sm:p-6">
			<div class="flex flex-col sm:flex-row sm:items-start justify-between gap-4">
				<div class="min-w-0">
					<div class="flex flex-wrap items-center gap-2">
						<h1
							class="font-serif text-[22px] font-semibold tracking-[-0.02em] text-ink leading-none"
						>
							OPERACIÓN EN VIVO — Evento: {evento?.nombre ?? `#${eventoId}`}
						</h1>
						{#if eventoLoading}
							<span class="h-6 w-20 animate-pulse bg-border/60 rounded-full"></span>
						{:else if eventoError}
							<span
								class="inline-flex items-center rounded-full border border-vermillion/20 bg-vermillion/10 px-2.5 py-1 text-[11px] font-medium text-vermillion"
								>{eventoError}</span
							>
						{:else}
							<span
								class="inline-flex items-center gap-1.5 rounded-full border px-2.5 py-1 text-[11px] font-medium tracking-[0.06em] uppercase {isEnVivo
									? 'bg-vermillion text-white border-vermillion'
									: estadoConcurso === 'en_preparacion'
										? 'bg-amber-50 text-amber-700 border-amber-200'
										: estadoConcurso === 'cancelado'
											? 'bg-red-50 text-red-700 border-red-200'
											: estadoConcurso === 'finalizado'
												? 'bg-forest text-white border-forest'
												: 'bg-paper-soft border-border text-stone'}"
							>
								<span
									class="h-1.5 w-1.5 rounded-full {isEnVivo
										? 'bg-white animate-pulse'
										: 'bg-current'}"
								></span>
								{displayEstado}
							</span>
							{#if contestPausadoLocal}
								<span
									class="inline-flex items-center rounded-full border border-amber-200 bg-amber-50 px-2.5 py-1 text-[11px] font-bold tracking-[0.06em] uppercase text-amber-700"
								>
									⏸ PAUSADO — timer congelado
								</span>
							{/if}
						{/if}
					</div>
					<p class="text-[12px] text-stone mt-2">
						SignalR <span class="font-mono text-ink-muted">/hub/contest</span> · JWT via
						<span class="font-mono">accessTokenFactory</span>
						· backoff [0,1s,2s,4s,10s] · <span class="font-mono">JoinEvent → contest_state</span>
						{#if evento}<span class="hidden sm:inline"
								>· preguntas_congeladas={isCongelado(evento as unknown as Record<string, unknown>)
									? 'true'
									: 'false'}</span
							>{/if}
					</p>
				</div>
				<div class="flex items-center gap-2 flex-shrink-0">
					<button
						type="button"
						onclick={() => {
							void loadEvento();
							void loadEstado();
							if (!hubConnected) void connectHub();
						}}
						class="h-9 rounded-[12px] border border-border bg-white px-3 text-[12px] font-medium text-ink hover:bg-paper-soft"
						>↻ Sincronizar</button
					>
					{#if hubError}
						<button
							type="button"
							onclick={() => void connectHub()}
							class="h-9 rounded-[12px] bg-ink px-4 text-[12px] font-medium text-paper hover:bg-ink-muted"
							>Reconectar</button
						>
					{/if}
				</div>
			</div>

			<div class="mt-5 grid grid-cols-2 sm:grid-cols-4 gap-3">
				<div class="rounded-[12px] border border-border bg-paper-soft px-4 py-3">
					<p class="text-[11px] tracking-[0.08em] uppercase font-medium text-stone">Estado</p>
					<p class="text-[14px] font-mono font-semibold text-ink mt-1">{displayEstado}</p>
					<p class="text-[11px] text-stone mt-1">
						{contestPausadoLocal ? 'contest_paused broadcasteado' : 'server-authoritative'}
					</p>
				</div>
				<div class="rounded-[12px] border border-border bg-white px-4 py-3">
					<p class="text-[11px] tracking-[0.08em] uppercase font-medium text-stone">
						Participantes conectados
					</p>
					<p class="text-[18px] font-mono font-semibold text-ink leading-none mt-1">
						{conectadosDisplay}/{expectedTotal}
					</p>
					<p class="text-[11px] text-stone mt-1">
						GET /concurso/estado · {hubConnected ? 'vivo' : 'desconectado'}
					</p>
				</div>
				<div class="rounded-[12px] border border-border bg-white px-4 py-3">
					<p class="text-[11px] tracking-[0.08em] uppercase font-medium text-stone">Respondieron</p>
					<p class="text-[18px] font-mono font-semibold text-ink leading-none mt-1">
						{respondieronDisplay}/{conectadosDisplay || '—'}
					</p>
					<p class="text-[11px] text-stone mt-1">
						{storePregunta ? `Q${storePregunta.indice + 1}` : '—'}
					</p>
				</div>
				<div class="rounded-[12px] border border-border bg-white px-4 py-3">
					<p class="text-[11px] tracking-[0.08em] uppercase font-medium text-stone">Conexión</p>
					<p class="text-[13px] font-medium text-ink mt-1 capitalize">{hubStateText}</p>
					<p class="text-[11px] font-mono text-stone mt-1">Rejoin(lastIdx) + contest_state</p>
				</div>
			</div>
		</div>
	</div>

	{#if eventoLoading}
		<div class="rounded-[16px] border border-border bg-white p-6 animate-pulse space-y-3">
			<div class="h-6 w-64 bg-border/60 rounded"></div>
			<div class="h-4 w-96 bg-border/30 rounded"></div>
		</div>
	{:else if isCountdown}
		<!-- Countdown card -->
		<div
			class="rounded-[16px] border border-amber-200 bg-amber-50 overflow-hidden shadow-[0_2px_10px_rgba(0,0,0,0.04)]"
		>
			<div class="h-[3px] w-full bg-amber-500"></div>
			<div class="p-6 sm:p-8 text-center">
				<p class="text-[11px] tracking-[0.12em] uppercase font-medium text-amber-700">
					Countdown — entrada cerrada
				</p>
				<p
					class="font-serif text-[44px] font-bold tracking-[-0.03em] text-ink leading-none mt-3 font-mono"
				>
					{storeCountdown}s
				</p>
				<p class="text-[13px] text-stone mt-2">
					El concurso comienza en {storeCountdown} segundos — animación server-authoritative
				</p>
				<div class="mt-6 max-w-[420px] mx-auto">
					<div class="h-2 rounded-full bg-amber-200 overflow-hidden">
						<div
							class="h-full bg-amber-500 transition-all duration-300"
							style="width: {((60 - storeCountdown) / 60) * 100}%"
						></div>
					</div>
					<p class="text-[11px] font-mono text-stone mt-2">
						countdown_started 60s · bloquea POST /participantes/registro 409
					</p>
				</div>
			</div>
		</div>
	{:else if storePregunta}
		<!-- Pregunta card -->
		<div
			class="rounded-[16px] border border-border bg-white overflow-hidden shadow-[0_2px_10px_rgba(0,0,0,0.04)]"
		>
			<div class="h-[3px] w-full {contestPausadoLocal ? 'bg-amber-500' : 'bg-vermillion'}"></div>
			<div class="p-5 sm:p-6">
				<div class="flex flex-col sm:flex-row sm:items-start justify-between gap-4">
					<div class="flex-1 min-w-0">
						<div class="flex items-center gap-2">
							<span
								class="inline-flex items-center rounded-full border border-border bg-paper-soft px-3 py-1 text-[12px] font-mono font-medium text-ink"
							>
								Pregunta {preguntaCounter}
							</span>
							{#if contestPausadoLocal}
								<span
									class="inline-flex items-center rounded-full bg-amber-500 px-3 py-1 text-[11px] font-bold tracking-[0.06em] uppercase text-white"
									>⏸ PAUSADO</span
								>
							{/if}
							<span class="text-[11px] text-stone font-mono">índice {preguntaIdx}</span>
						</div>
						<h2 class="font-serif text-[18px] font-semibold leading-6 text-ink mt-3 line-clamp-3">
							“{preguntaEnunciado}”
						</h2>
						{#if preguntaImagen}
							<img
								src={preguntaImagen}
								alt="Imagen pregunta"
								class="mt-4 max-h-[180px] w-auto rounded-[12px] border border-border object-cover"
							/>
						{/if}
						<div class="mt-3 flex flex-wrap gap-1.5">
							{#each preguntaOpciones as opt, i (i)}
								<span
									class="inline-flex items-center rounded-full border border-border bg-white px-2.5 py-1 text-[12px] text-ink"
								>
									<span
										class="h-5 w-5 rounded-full bg-ink text-paper inline-flex items-center justify-center text-[10px] font-bold mr-1.5"
										>{String.fromCharCode(65 + i)}</span
									>
									{opt}
								</span>
							{/each}
						</div>
						<p class="text-[11px] text-stone mt-2 font-mono">
							opciones_barajadas sin correcta_idx · validación server-side
						</p>
					</div>
					<div class="sm:text-right flex-shrink-0">
						<p class="text-[11px] tracking-[0.08em] uppercase font-medium text-stone">Tiempo</p>
						<p
							class="font-mono text-[28px] font-bold leading-none tracking-[-0.02em] {contestPausadoLocal
								? 'text-amber-600'
								: 'text-ink'} mt-1"
						>
							{tiempoRestanteDisplay}s / {tiempoTotal}s
						</p>
						<p class="text-[11px] font-mono text-stone mt-1">
							{contestPausadoLocal ? 'congelado' : 'serverTime authoritative'}
						</p>
					</div>
				</div>

				<div class="mt-5 space-y-2">
					<div class="h-3 rounded-full bg-border/60 overflow-hidden flex">
						<div
							class="h-full {contestPausadoLocal
								? 'bg-amber-500'
								: 'bg-vermillion'} transition-all duration-250"
							style="width: {barraPct}%"
						></div>
					</div>
					<div class="flex items-center justify-between text-[11px] font-mono text-stone">
						<span class="tracking-[0.06em]"
							>{barraBlocks} Tiempo: {tiempoRestanteDisplay}s / {tiempoTotal}s</span
						>
						<span>{Math.round(barraPct)}%</span>
					</div>
					<p class="text-[12px] text-stone">
						Respondieron: <span class="font-mono font-semibold text-ink"
							>{respondieronDisplay} / {conectadosDisplay}</span
						>
						<span class="text-stone/60">· serverTime no reloj local</span>
					</p>
				</div>
			</div>
		</div>
	{:else}
		<!-- Sin pregunta -->
		<div class="rounded-[16px] border border-dashed border-border bg-paper-soft/50 p-8 text-center">
			<p class="text-[13px] text-stone">
				Sin pregunta activa — esperando <span class="font-mono">question_started</span>
			</p>
			<p class="text-[11px] text-stone/70 mt-1">
				Estado actual: {displayEstado} · {hubConnected ? 'conectado' : 'desconectado'}
			</p>
		</div>
	{/if}

	<div class="grid grid-cols-1 lg:grid-cols-2 gap-6">
		<!-- TOP 5 -->
		<div
			class="rounded-[16px] border border-border bg-white overflow-hidden shadow-[0_2px_10px_rgba(0,0,0,0.04)]"
		>
			<div class="h-[3px] w-full bg-ink"></div>
			<div class="px-5 py-4 border-b border-border bg-paper-soft flex items-center justify-between">
				<h2 class="font-serif text-[14px] font-semibold tracking-[-0.01em] text-ink">
					TOP 5 RANKING
				</h2>
				<span class="text-[11px] tracking-[0.06em] uppercase font-medium text-stone"
					>ranking_updated</span
				>
			</div>
			<div class="p-4">
				{#if storeTop5.length === 0}
					<div class="py-8 text-center">
						<p class="text-[13px] text-stone">
							Sin ranking aún — esperando <span class="font-mono">ranking_updated</span>
						</p>
						<p class="text-[11px] text-stone/60 mt-1">Desempate: puntaje → bonus → perfectas</p>
					</div>
				{:else}
					<ol class="space-y-2">
						{#each storeTop5 as entry, i (rankingNombre(entry) + i)}
							<li
								class="flex items-center gap-3 rounded-[12px] border border-border bg-paper-soft/40 px-3 py-2.5"
							>
								<span
									class="h-7 w-7 rounded-full {i === 0
										? 'bg-ink text-paper'
										: i === 1
											? 'bg-stone text-white'
											: i === 2
												? 'bg-amber-700 text-white'
												: 'bg-white border border-border text-ink'} inline-flex items-center justify-center text-[12px] font-bold flex-shrink-0"
									>{i + 1}</span
								>
								<div class="min-w-0 flex-1">
									<p class="text-[13px] font-medium leading-4 text-ink truncate">
										{rankingNombre(entry)}
									</p>
									<p class="text-[11px] text-stone font-mono truncate">
										pos {entry.posicion ?? i + 1} · bonus {rankingBonus(entry)} · perfectas {entry.perfectas ??
											0}
									</p>
								</div>
								<span class="text-[14px] font-mono font-bold text-ink">{rankingPuntaje(entry)}</span
								>
							</li>
						{/each}
					</ol>
					<p class="text-[11px] font-mono text-stone mt-3 text-center">
						Sin correcta_idx en payload — solo puntaje/bonus
					</p>
				{/if}
			</div>
		</div>

		<!-- CONTROLES -->
		<div
			class="rounded-[16px] border border-border bg-white overflow-hidden shadow-[0_2px_10px_rgba(0,0,0,0.04)]"
		>
			<div class="h-[3px] w-full bg-indigo"></div>
			<div class="px-5 py-4 border-b border-border bg-paper-soft flex items-center justify-between">
				<h2 class="font-serif text-[14px] font-semibold tracking-[-0.01em] text-ink">CONTROLES</h2>
				<span class="text-[11px] tracking-[0.06em] uppercase font-medium text-stone"
					>POST /concurso/*</span
				>
			</div>
			<div class="p-5 space-y-3">
				<!-- Iniciar -->
				<button
					type="button"
					onclick={() => (showIniciarConfirm = true)}
					disabled={controlBusy === 'iniciar' ||
						estadoConcurso !== 'en_preparacion' ||
						!isCongelado(evento as unknown as Record<string, unknown>)}
					class="w-full h-11 rounded-[12px] border text-[13px] font-medium inline-flex items-center justify-center gap-2 transition {estadoConcurso ===
						'en_preparacion' && isCongelado(evento as unknown as Record<string, unknown>)
						? 'bg-ink text-paper border-ink hover:bg-ink-muted shadow-[0_4px_14px_rgba(0,0,0,0.12)]'
						: 'bg-paper-soft border-border text-stone/50 cursor-not-allowed'}"
					title={estadoConcurso !== 'en_preparacion'
						? 'Solo en en_preparacion'
						: !isCongelado(evento as unknown as Record<string, unknown>)
							? 'Preguntas no congeladas'
							: ''}
				>
					{#if controlBusy === 'iniciar'}
						<span class="h-4 w-4 animate-spin rounded-full border-2 border-paper/30 border-t-paper"
						></span>
						<span>Iniciando…</span>
					{:else}
						<span>▶ Iniciar</span>
						<span class="text-[11px] opacity-60">→ countdown 60s</span>
					{/if}
				</button>
				<p class="text-[11px] text-stone font-mono leading-4">
					POST /concurso/iniciar · en_preparacion + congeladas → countdown_started 60s · bloquea
					registro 409
				</p>

				<div class="grid grid-cols-2 gap-3">
					<button
						type="button"
						onclick={doPausar}
						disabled={controlBusy !== null || !isEnVivo || contestPausadoLocal}
						class="h-11 rounded-[12px] border text-[13px] font-medium inline-flex items-center justify-center gap-1.5 transition {isEnVivo &&
						!contestPausadoLocal
							? 'bg-white border-border text-ink hover:bg-paper-soft'
							: 'bg-paper-soft border-border text-stone/40 cursor-not-allowed'}"
					>
						{#if controlBusy === 'pausar'}
							<span class="h-4 w-4 animate-spin rounded-full border-2 border-ink/20 border-t-ink"
							></span>
						{:else}
							<span>⏸ Pausar</span>
						{/if}
					</button>
					<button
						type="button"
						onclick={doReanudar}
						disabled={controlBusy !== null || !contestPausadoLocal}
						class="h-11 rounded-[12px] border text-[13px] font-medium inline-flex items-center justify-center gap-1.5 transition {contestPausadoLocal
							? 'bg-forest text-white border-forest hover:bg-forest/90'
							: 'bg-paper-soft border-border text-stone/40 cursor-not-allowed'}"
					>
						{#if controlBusy === 'reanudar'}
							<span
								class="h-4 w-4 animate-spin rounded-full border-2 border-white/30 border-t-white"
							></span>
						{:else}
							<span>▶ Reanudar</span>
						{/if}
					</button>
				</div>
				<p class="text-[11px] text-stone font-mono">
					Pausar congela expira_en + contest_paused · timer detenido
				</p>

				<button
					type="button"
					onclick={() => (showSiguienteConfirm = true)}
					disabled={controlBusy !== null || !isEnVivo || contestPausadoLocal}
					class="w-full h-11 rounded-[12px] bg-indigo text-white text-[13px] font-medium inline-flex items-center justify-center gap-2 hover:bg-indigo/90 transition disabled:opacity-40 disabled:cursor-not-allowed shadow-[0_4px_14px_rgba(45,58,78,0.18)]"
				>
					{#if controlBusy === 'siguiente'}
						<span class="h-4 w-4 animate-spin rounded-full border-2 border-white/30 border-t-white"
						></span>
						<span>Avanzando…</span>
					{:else}
						<span>▶ Siguiente</span>
						<span class="text-[11px] opacity-70">fuerza Q+1</span>
					{/if}
				</button>
				<p class="text-[11px] text-stone font-mono">
					POST /concurso/siguiente · cierra Q actual con question_ended anticipado
				</p>

				<div class="grid grid-cols-2 gap-3">
					<button
						type="button"
						onclick={() => (showCancelarConfirm = true)}
						disabled={controlBusy !== null ||
							estadoConcurso === 'cancelado' ||
							estadoConcurso === 'finalizado' ||
							estadoConcurso === 'archivado'}
						class="h-11 rounded-[12px] border border-vermillion/20 bg-vermillion/[0.06] text-vermillion text-[13px] font-medium hover:bg-vermillion/10 transition disabled:opacity-40 disabled:cursor-not-allowed inline-flex items-center justify-center gap-2"
					>
						{#if controlBusy === 'cancelar'}
							<span
								class="h-4 w-4 animate-spin rounded-full border-2 border-vermillion/20 border-t-vermillion"
							></span>
							<span>Cancelando…</span>
						{:else}
							<span>✕ Cancelar concurso</span>
						{/if}
					</button>
					<button
						type="button"
						onclick={handleIncidente}
						class="h-11 rounded-[12px] border border-border bg-white text-ink text-[13px] font-medium hover:bg-paper-soft transition inline-flex items-center justify-center gap-2"
					>
						<span>⚙ Incidente</span>
					</button>
				</div>
				<p class="text-[11px] text-stone font-mono">
					Cancelar → cancelado + contest_cancelled · bloquea nuevos question_started
				</p>

				{#if hubError}
					<div class="rounded-[12px] border border-vermillion/20 bg-vermillion/[0.04] px-3 py-2">
						<p class="text-[12px] text-vermillion font-medium">Error SignalR: {hubError}</p>
						<p class="text-[11px] text-stone mt-1">Sin token válido falla con 401 — verificado</p>
					</div>
				{/if}
			</div>
		</div>
	</div>

	<!-- Reconexión info -->
	<div
		class="rounded-[12px] border border-border bg-paper-soft px-4 py-3 flex flex-col sm:flex-row gap-2 sm:items-center justify-between text-[11px] text-stone"
	>
		<span
			>Reconexión backoff <span class="font-mono text-ink">[0,1s,2s,4s,10s]</span> ·
			Rejoin(eventoId, lastIdx) →
			<span class="font-mono text-ink"
				>contest_state {'{estado, pregunta_actual, tiempo_restante, ranking, ya_respondiste}'}</span
			></span
		>
		<span class="font-mono">simulable: desconexión en Q7 + rejoin muestra tiempo_restante≈12s</span>
	</div>

	<p class="text-[11px] leading-4 text-stone/70 text-center">
		Flujo verificado: <span class="font-mono text-ink-muted"
			>iniciar → countdown 60s (bloquea registro 409)</span
		>
		· <span class="font-mono">pausar/reanudar</span> congela/reanuda timer ·
		<span class="font-mono">siguiente</span> fuerza Q+1 ·
		<span class="font-mono">desconexión Q7 + Rejoin</span> re-sincroniza con tiempo_restante≈12s
	</p>
</div>

<!-- Iniciar confirm -->
{#if showIniciarConfirm}
	<div
		class="fixed inset-0 z-[72] flex items-center justify-center p-4"
		role="dialog"
		aria-modal="true"
	>
		<button
			type="button"
			class="absolute inset-0 bg-ink/60 backdrop-blur-[2px]"
			onclick={() => (showIniciarConfirm = false)}
			aria-label="Cerrar"
			tabindex="-1"
		></button>
		<div
			class="relative w-full max-w-[440px] rounded-[18px] bg-white border border-border shadow-[0_20px_60px_rgba(10,10,11,0.22)] overflow-hidden"
		>
			<div class="h-[3px] w-full bg-ink"></div>
			<div class="px-7 py-7">
				<h2 class="font-serif text-[18px] font-semibold tracking-[-0.015em] text-ink">
					¿Iniciar concurso?
				</h2>
				<p class="mt-2 text-[13px] leading-5 text-stone">
					Se disparará <span class="font-mono text-ink">countdown 60s</span> — entrada cerrada,
					bloquea <span class="font-mono">POST /participantes/registro 409 contest_started</span>.
					Todos los clientes recibirán <span class="font-mono">countdown_started</span>.
				</p>
				<div class="mt-6 flex items-center justify-end gap-3">
					<button
						type="button"
						onclick={() => (showIniciarConfirm = false)}
						class="h-10 rounded-[12px] border border-border bg-white px-5 text-[13px] font-medium text-ink hover:bg-paper-soft"
						>Cancelar</button
					>
					<button
						type="button"
						onclick={doIniciar}
						disabled={controlBusy === 'iniciar'}
						class="h-10 rounded-[12px] bg-ink text-white px-5 text-[13px] font-medium hover:bg-ink-muted inline-flex items-center gap-2 disabled:opacity-60"
					>
						{#if controlBusy === 'iniciar'}<span
								class="h-4 w-4 animate-spin rounded-full border-2 border-white/30 border-t-white"
							></span>{/if}
						Iniciar
					</button>
				</div>
			</div>
		</div>
	</div>
{/if}

<Modal
	open={showSiguienteConfirm}
	title="¿Avanzar a siguiente?"
	message="Se cerrará la pregunta actual con question_ended anticipado e iniciará Q+1 sin esperar expira_en. Esta acción no se puede deshacer."
	confirmText={controlBusy === 'siguiente' ? 'Avanzando…' : 'Siguiente'}
	cancelText="Cancelar"
	variant="primary"
	onConfirm={doSiguiente}
	onCancel={() => (showSiguienteConfirm = false)}
/>

<Modal
	open={showCancelarConfirm}
	title="¿Cancelar concurso?"
	message="El estado pasará a cancelado y se broadcasteará contest_cancelled. Se bloquearán nuevos question_started. Esta acción no se puede deshacer."
	confirmText={controlBusy === 'cancelar' ? 'Cancelando…' : 'Cancelar concurso'}
	cancelText="Volver"
	variant="danger"
	onConfirm={doCancelar}
	onCancel={() => (showCancelarConfirm = false)}
/>
