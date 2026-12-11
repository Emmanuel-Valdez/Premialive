type PreguntaActual = {
	indice: number;
	enunciado: string;
	opcionesBarajadas: string[];
	imagen: string | null;
	tiempoTotal: number;
	inicia: number;
	expira: number;
};

let estado = $state<string>('idle');
let countdownRestante = $state<number>(0);
let countdownInicia = $state<number | null>(null);
let countdownExpira = $state<number | null>(null);
let preguntaActual = $state<PreguntaActual | null>(null);
let conectados = $state<number>(0);
let respondieron = $state<number>(0);
let top5 = $state<unknown[]>([]);
let pausado = $state<boolean>(false);
let totalPreguntas = $state<number | null>(null);

let ganadorConfirmado = $state<boolean>(false);
let ganadorParticipanteId = $state<number | null>(null);
let ganadorConfirmadoAt = $state<string | null>(null);
let ganadorConfirmadoPor = $state<string | null>(null);

let consueloHabilitado = $state<boolean>(false);
let consueloPremio = $state<string | null>(null);
let consueloGanadorId = $state<number | null>(null);
let consueloSorteadoAt = $state<string | null>(null);
let consueloSorteoSeed = $state<string | null>(null);
let consueloDescartadoAt = $state<string | null>(null);
let elegiblesCount = $state<number | null>(null);
let consueloSorteado = $state<boolean>(false);
let consueloDescartado = $state<boolean>(false);

let _tick = $state(0);
let _frozenTiempo = $state<number | null>(null);
let _interval: ReturnType<typeof setInterval> | null = null;

if (typeof window !== 'undefined') {
	_interval = setInterval(() => {
		_tick++;
		// countdown auto-decrement visual (if not paused)
		if (!pausado && countdownExpira !== null) {
			const rem = Math.max(0, Math.ceil((countdownExpira - Date.now()) / 1000));
			countdownRestante = rem;
			if (rem <= 0) {
				countdownExpira = null;
				countdownInicia = null;
			}
		}
	}, 250);
}

function parseTime(v: unknown): number | null {
	if (v == null) return null;
	if (typeof v === 'number') return v;
	if (typeof v === 'string') {
		const d = Date.parse(v);
		if (!Number.isNaN(d)) return d;
		const n = Number(v);
		if (!Number.isNaN(n)) return n;
	}
	return null;
}

function toNumber(v: unknown, fallback = 0): number {
	if (typeof v === 'number') return v;
	if (typeof v === 'string') {
		const n = Number(v);
		return Number.isNaN(n) ? fallback : n;
	}
	return fallback;
}

const tiempoRestante = $derived.by(() => {
	void _tick;
	if (pausado && _frozenTiempo !== null) return _frozenTiempo;
	if (!preguntaActual) return 0;
	const remMs = preguntaActual.expira - Date.now();
	if (remMs <= 0) return 0;
	// ceil to seconds for display, but keep fractional for bar precision?
	// Return seconds with one decimal for smooth bar, but display as ceil seconds
	return Math.max(0, remMs / 1000);
});

const tiempoRestanteSeg = $derived.by(() => {
	void _tick;
	if (pausado && _frozenTiempo !== null) return Math.ceil(_frozenTiempo);
	if (!preguntaActual) return 0;
	const remMs = preguntaActual.expira - Date.now();
	return Math.max(0, Math.ceil(remMs / 1000));
});

function handleCountdown(payload: Record<string, unknown>) {
	const rawSec =
		(payload['countdown_sec'] as number) ??
		(payload['countdownSec'] as number) ??
		(payload['countdown_restante'] as number) ??
		(payload['segundos'] as number) ??
		60;
	const iniciaRaw = payload['inicia_en'] ?? payload['iniciaEn'] ?? payload['IniciaEn'];
	const expiraRaw = payload['expira_en'] ?? payload['expiraEn'] ?? payload['ExpiraEn'];
	const inicia = parseTime(iniciaRaw) ?? Date.now();
	const expira = parseTime(expiraRaw) ?? inicia + toNumber(rawSec, 60) * 1000;
	estado = 'countdown';
	countdownInicia = inicia;
	countdownExpira = expira;
	countdownRestante = Math.max(0, Math.ceil((expira - Date.now()) / 1000));
	pausado = false;
	_frozenTiempo = null;
}

function handleQuestionStarted(payload: Record<string, unknown>) {
	const idx = (payload['indice'] as number) ?? (payload['Indice'] as number) ?? 0;
	const enunciado = (payload['enunciado'] as string) ?? (payload['Enunciado'] as string) ?? '';
	const opciones =
		(payload['opciones_barajadas'] as string[]) ??
		(payload['opcionesBarajadas'] as string[]) ??
		(payload['opciones'] as string[]) ??
		(payload['OpcionesBarajadas'] as string[]) ??
		[];
	// Never expose correcta_idx – ensure not present
	const tiempoTotal = toNumber(
		payload['tiempo_total_sec'] ??
			payload['tiempo_total'] ??
			payload['tiempoTotal'] ??
			payload['TiempoTotalSec'] ??
			35,
		35
	);
	const iniciaRaw =
		payload['inicia_en'] ?? payload['iniciaEn'] ?? payload['IniciaEn'] ?? payload['inicia'] ?? null;
	const expiraRaw =
		payload['expira_en'] ?? payload['expiraEn'] ?? payload['ExpiraEn'] ?? payload['expira'] ?? null;
	const inicia = parseTime(iniciaRaw) ?? Date.now();
	const expira = parseTime(expiraRaw) ?? inicia + tiempoTotal * 1000;
	const imagen =
		(payload['imagen_url'] as string | null) ??
		(payload['imagenUrl'] as string | null) ??
		(payload['ImagenUrl'] as string | null) ??
		null;

	estado = 'en_vivo';
	preguntaActual = {
		indice: idx,
		enunciado,
		opcionesBarajadas: opciones,
		imagen,
		tiempoTotal,
		inicia,
		expira
	};
	pausado = false;
	_frozenTiempo = null;
	// Reset respondieron for new question if not provided
	// Keep totalPreguntas if known
}

function handleQuestionEnded(payload: Record<string, unknown>) {
	void payload;
	// ranking will be updated via ranking_updated; we keep preguntaActual until next starts
	// Optionally freeze timer at 0
}

function handleRankingUpdated(payload: Record<string, unknown>) {
	const rawRanking =
		(payload['top10'] as unknown[]) ??
		(payload['ranking'] as unknown[]) ??
		(payload['top5'] as unknown[]) ??
		(payload['Ranking'] as unknown[]) ??
		[];
	// Keep top5
	top5 = (rawRanking as unknown[]).slice(0, 5);
	// Also update respondieron if present? Payload for organizer may not have respondieron; that comes from estado endpoint
}

function handleContestEnded(payload: Record<string, unknown>) {
	void payload;
	estado = 'finalizado';
	pausado = false;
	_frozenTiempo = null;
	// keep preguntaActual? clear?
}

function handleContestPaused(payload: Record<string, unknown>) {
	void payload;
	if (!pausado) {
		// freeze current tiempoRestante
		if (preguntaActual) {
			_frozenTiempo = Math.max(0, (preguntaActual.expira - Date.now()) / 1000);
		} else if (countdownExpira !== null) {
			_frozenTiempo = Math.max(0, (countdownExpira - Date.now()) / 1000);
		}
	}
	pausado = true;
}

function handleContestResumed(payload: Record<string, unknown>) {
	void payload;
	pausado = false;
	// server will have new expira_en – we need to update preguntaActual.expira if provided
	const expiraRaw = payload['expira_en'] ?? payload['expiraEn'] ?? payload['ExpiraEn'] ?? null;
	if (expiraRaw && preguntaActual) {
		const newExpira = parseTime(expiraRaw);
		if (newExpira) {
			preguntaActual = { ...preguntaActual, expira: newExpira };
		}
	}
	// also handle countdown resume
	const countdownRaw = payload['countdown_restante'] ?? payload['countdownRestante'] ?? null;
	if (countdownRaw != null && countdownExpira !== null) {
		const sec = toNumber(countdownRaw, 0);
		countdownExpira = Date.now() + sec * 1000;
		countdownRestante = sec;
	}
	_frozenTiempo = null;
}

function handleContestCancelled(_payload: Record<string, unknown>) {
	estado = 'cancelado';
	pausado = false;
	_frozenTiempo = null;
	countdownExpira = null;
	countdownInicia = null;
}

function handleGanadorConfirmado(payload: Record<string, unknown>) {
	ganadorConfirmado = true;
	const rawId =
		(payload['ganador_participante_id'] as number) ??
		(payload['ganadorParticipanteId'] as number) ??
		(payload['GanadorParticipanteId'] as number) ??
		(payload['participante_id'] as number) ??
		null;
	if (typeof rawId === 'number') ganadorParticipanteId = rawId;
	else {
		const g = payload['ganador'] as Record<string, unknown> | undefined;
		if (g) {
			const gid =
				(g['participante_id'] as number) ??
				(g['participanteId'] as number) ??
				(g['ParticipanteId'] as number) ??
				null;
			if (typeof gid === 'number') ganadorParticipanteId = gid;
		}
	}
	const atRaw =
		(payload['ganador_confirmado_at'] as string) ??
		(payload['confirmado_at'] as string) ??
		(payload['sorteado_at'] as string) ??
		null;
	if (typeof atRaw === 'string') ganadorConfirmadoAt = atRaw;
	const porRaw =
		(payload['ganador_confirmado_por'] as string) ??
		(payload['ganadorConfirmadoPor'] as string) ??
		null;
	if (typeof porRaw === 'string') ganadorConfirmadoPor = porRaw;
	// also propagate via handleContestState merge for consistency
	try {
		handleContestState(payload);
	} catch {
		// ignore
	}
}

function handleConsueloSorteado(payload: Record<string, unknown>) {
	consueloSorteado = true;
	consueloDescartado = false;
	consueloDescartadoAt = null;
	const rawId =
		(payload['consuelo_ganador_id'] as number) ??
		(payload['consueloGanadorId'] as number) ??
		(payload['ConsueloGanadorId'] as number) ??
		(payload['participante_id'] as number) ??
		null;
	if (typeof rawId === 'number') consueloGanadorId = rawId;
	else {
		const g = payload['ganador'] as Record<string, unknown> | undefined;
		if (g) {
			const gid = (g['participante_id'] as number) ?? (g['participanteId'] as number) ?? null;
			if (typeof gid === 'number') consueloGanadorId = gid;
		}
	}
	const atRaw =
		(payload['consuelo_sorteado_at'] as string) ??
		(payload['sorteado_at'] as string) ??
		(payload['SorteadoAt'] as string) ??
		null;
	if (typeof atRaw === 'string') consueloSorteadoAt = atRaw;
	const seedRaw =
		(payload['consuelo_sorteo_seed'] as string) ??
		(payload['consueloSorteoSeed'] as string) ??
		null;
	if (typeof seedRaw === 'string') consueloSorteoSeed = seedRaw;
	const elegiblesRaw =
		(payload['elegibles_count'] as number) ?? (payload['elegiblesCount'] as number) ?? null;
	if (typeof elegiblesRaw === 'number') elegiblesCount = elegiblesRaw;
	try {
		handleContestState(payload);
	} catch {
		// ignore
	}
}

function handleContestState(payload: Record<string, unknown>) {
	const estadoRaw = (payload['estado'] as string) ?? (payload['Estado'] as string) ?? null;
	if (estadoRaw) estado = estadoRaw;

	const pausadoRaw =
		(payload['contest_pausado'] as boolean) ??
		(payload['contestPausado'] as boolean) ??
		(payload['ContestPausado'] as boolean);
	if (typeof pausadoRaw === 'boolean') {
		pausado = pausadoRaw;
		if (pausado) {
			if (preguntaActual) _frozenTiempo = Math.max(0, (preguntaActual.expira - Date.now()) / 1000);
		} else {
			_frozenTiempo = null;
		}
	}

	const countdownRaw =
		(payload['countdown_restante'] as number) ?? (payload['CountdownRestante'] as number) ?? null;
	if (typeof countdownRaw === 'number') {
		countdownRestante = countdownRaw;
		if (payload['countdown_restante'] != null || payload['countdownRestante'] != null) {
			// if we have countdown but no expira, synthesize
			if (countdownRaw > 0) {
				countdownExpira = Date.now() + countdownRaw * 1000;
				countdownInicia = Date.now();
			}
		}
	}

	const preguntaRaw =
		(payload['pregunta_actual'] as Record<string, unknown>) ??
		(payload['preguntaActual'] as Record<string, unknown>) ??
		(payload['PreguntaActual'] as Record<string, unknown>) ??
		null;
	if (preguntaRaw) {
		const idx = toNumber(preguntaRaw['indice'] ?? preguntaRaw['Indice'] ?? 0, 0);
		const enunciado =
			(preguntaRaw['enunciado'] as string) ?? (preguntaRaw['Enunciado'] as string) ?? '';
		const opciones =
			(preguntaRaw['opciones_barajadas'] as string[]) ??
			(preguntaRaw['opcionesBarajadas'] as string[]) ??
			(preguntaRaw['OpcionesBarajadas'] as string[]) ??
			[];
		const tiempoTotal = toNumber(
			preguntaRaw['tiempo_total_sec'] ?? preguntaRaw['tiempoTotal'] ?? 35,
			35
		);
		// tiempo_restante or expira
		let inicia = parseTime(preguntaRaw['inicia_en'] ?? preguntaRaw['iniciaEn']);
		let expira = parseTime(preguntaRaw['expira_en'] ?? preguntaRaw['expiraEn']);
		const tiempoRestanteRaw = toNumber(
			preguntaRaw['tiempo_restante'] ?? preguntaRaw['tiempoRestante'] ?? 0,
			0
		);
		if (expira == null && inicia != null && tiempoRestanteRaw > 0) {
			expira = Date.now() + tiempoRestanteRaw * 1000;
		} else if (expira == null && tiempoRestanteRaw > 0) {
			// fallback
			inicia = Date.now();
			expira = inicia + tiempoRestanteRaw * 1000;
		} else if (expira == null && inicia == null && tiempoRestanteRaw > 0) {
			inicia = Date.now();
			expira = inicia + tiempoRestanteRaw * 1000;
		}
		if (inicia != null && expira != null) {
			preguntaActual = {
				indice: idx,
				enunciado,
				opcionesBarajadas: opciones as string[],
				imagen:
					(preguntaRaw['imagen_url'] as string) ?? (preguntaRaw['imagenUrl'] as string) ?? null,
				tiempoTotal,
				inicia,
				expira
			};
			if (pausado) {
				_frozenTiempo = Math.max(0, (expira - Date.now()) / 1000);
			}
		}
	}

	const rankingRaw = (payload['ranking'] as unknown[]) ?? (payload['Ranking'] as unknown[]) ?? null;
	if (Array.isArray(rankingRaw)) {
		top5 = rankingRaw.slice(0, 5);
	}

	const conectadosRaw = payload['conectados'] as number | undefined;
	if (typeof conectadosRaw === 'number') conectados = conectadosRaw;
	// try to extract from payload if present in other naming
	const tiempoRestanteRaw = payload['tiempo_restante'] as number | undefined;
	if (typeof tiempoRestanteRaw === 'number' && preguntaActual && !pausado) {
		// Adjust expira to match server's tiempo_restante
		const newExpira = Date.now() + tiempoRestanteRaw * 1000;
		preguntaActual = { ...preguntaActual, expira: newExpira };
	}

	// --- winner & consuelo flags propagated via contest_state / Rejoin (Stage 7) ---
	const ganadorConfirmadoRaw =
		(payload['ganador_confirmado'] as boolean) ??
		(payload['ganadorConfirmado'] as boolean) ??
		(payload['GanadorConfirmado'] as boolean);
	if (typeof ganadorConfirmadoRaw === 'boolean') ganadorConfirmado = ganadorConfirmadoRaw;
	else if (payload['ganador_participante_id'] != null || payload['ganadorParticipanteId'] != null) {
		const v =
			payload['ganador_participante_id'] ??
			payload['ganadorParticipanteId'] ??
			payload['GanadorParticipanteId'];
		ganadorConfirmado = v != null;
	}

	const ganadorPidRaw =
		(payload['ganador_participante_id'] as number) ??
		(payload['ganadorParticipanteId'] as number) ??
		(payload['GanadorParticipanteId'] as number) ??
		null;
	if (typeof ganadorPidRaw === 'number') ganadorParticipanteId = ganadorPidRaw;
	else if (payload['ganador_participante_id'] == null && payload['ganadorParticipanteId'] == null) {
		// keep previous if not provided
	}

	const ganadorAtRaw =
		(payload['ganador_confirmado_at'] as string) ??
		(payload['ganadorConfirmadoAt'] as string) ??
		(payload['GanadorConfirmadoAt'] as string) ??
		null;
	if (typeof ganadorAtRaw === 'string') ganadorConfirmadoAt = ganadorAtRaw;

	const ganadorPorRaw =
		(payload['ganador_confirmado_por'] as string) ??
		(payload['ganadorConfirmadoPor'] as string) ??
		(payload['GanadorConfirmadoPor'] as string) ??
		null;
	if (typeof ganadorPorRaw === 'string') ganadorConfirmadoPor = ganadorPorRaw;

	const consueloHabilitadoRaw =
		(payload['consuelo_habilitado'] as boolean) ??
		(payload['consueloHabilitado'] as boolean) ??
		(payload['ConsueloHabilitado'] as boolean);
	if (typeof consueloHabilitadoRaw === 'boolean') consueloHabilitado = consueloHabilitadoRaw;

	const consueloPremioRaw =
		(payload['premio_consuelo'] as string) ??
		(payload['premioConsuelo'] as string) ??
		(payload['PremioConsuelo'] as string) ??
		null;
	if (typeof consueloPremioRaw === 'string') consueloPremio = consueloPremioRaw;

	const consueloGanadorIdRaw =
		(payload['consuelo_ganador_id'] as number) ??
		(payload['consueloGanadorId'] as number) ??
		(payload['ConsueloGanadorId'] as number) ??
		null;
	if (typeof consueloGanadorIdRaw === 'number') consueloGanadorId = consueloGanadorIdRaw;
	else if (
		payload['consuelo_ganador_id'] == null &&
		payload['consueloGanadorId'] == null &&
		payload['ConsueloGanadorId'] == null
	) {
		// keep
	}

	const consueloSorteadoRaw =
		(payload['consuelo_sorteado'] as boolean) ??
		(payload['consueloSorteado'] as boolean) ??
		(payload['ConsueloSorteado'] as boolean);
	if (typeof consueloSorteadoRaw === 'boolean') consueloSorteado = consueloSorteadoRaw;
	else if (consueloGanadorIdRaw != null) consueloSorteado = true;

	const consueloSorteadoAtRaw =
		(payload['consuelo_sorteado_at'] as string) ??
		(payload['consueloSorteadoAt'] as string) ??
		(payload['ConsueloSorteadoAt'] as string) ??
		null;
	if (typeof consueloSorteadoAtRaw === 'string') consueloSorteadoAt = consueloSorteadoAtRaw;

	const consueloSeedRaw =
		(payload['consuelo_sorteo_seed'] as string) ??
		(payload['consueloSorteoSeed'] as string) ??
		(payload['ConsueloSorteoSeed'] as string) ??
		null;
	if (typeof consueloSeedRaw === 'string') consueloSorteoSeed = consueloSeedRaw;

	const consueloDescartadoAtRaw =
		(payload['consuelo_descartado_at'] as string) ??
		(payload['consueloDescartadoAt'] as string) ??
		(payload['ConsueloDescartadoAt'] as string) ??
		null;
	if (typeof consueloDescartadoAtRaw === 'string') consueloDescartadoAt = consueloDescartadoAtRaw;

	const consueloDescartadoRaw =
		(payload['consuelo_descartado'] as boolean) ??
		(payload['consueloDescartado'] as boolean) ??
		(payload['ConsueloDescartado'] as boolean);
	if (typeof consueloDescartadoRaw === 'boolean') consueloDescartado = consueloDescartadoRaw;
	else if (consueloDescartadoAtRaw != null) consueloDescartado = true;

	const elegiblesRaw =
		(payload['elegibles_count'] as number) ??
		(payload['elegiblesCount'] as number) ??
		(payload['ElegiblesCount'] as number) ??
		null;
	if (typeof elegiblesRaw === 'number') elegiblesCount = elegiblesRaw;

	if (payload['consuelo_snapshot_json'] != null || payload['consueloSnapshotJson'] != null) {
		// snapshot_json string maybe, but we treat as length for elegiblesCount if not already set
		if (elegiblesCount == null) {
			const snap =
				(payload['consuelo_snapshot_json'] as string) ??
				(payload['consueloSnapshotJson'] as string) ??
				null;
			if (typeof snap === 'string' && snap.trim().startsWith('[')) {
				try {
					const arr = JSON.parse(snap) as unknown[];
					elegiblesCount = arr.length;
				} catch {
					// ignore
				}
			}
		}
	}
}

function setConectados(n: number) {
	conectados = n;
}
function setRespondieron(n: number) {
	respondieron = n;
}
function setEstado(s: string) {
	estado = s;
}
function setTotalPreguntas(n: number | null) {
	totalPreguntas = n;
}
function reset() {
	estado = 'idle';
	countdownRestante = 0;
	countdownInicia = null;
	countdownExpira = null;
	preguntaActual = null;
	conectados = 0;
	respondieron = 0;
	top5 = [];
	pausado = false;
	_frozenTiempo = null;
	totalPreguntas = null;
	ganadorConfirmado = false;
	ganadorParticipanteId = null;
	ganadorConfirmadoAt = null;
	ganadorConfirmadoPor = null;
	consueloHabilitado = false;
	consueloPremio = null;
	consueloGanadorId = null;
	consueloSorteadoAt = null;
	consueloSorteoSeed = null;
	consueloDescartadoAt = null;
	elegiblesCount = null;
	consueloSorteado = false;
	consueloDescartado = false;
}

export const contestStore = {
	get estado(): string {
		return estado;
	},
	get countdownRestante(): number {
		return countdownRestante;
	},
	get preguntaActual(): PreguntaActual | null {
		return preguntaActual;
	},
	get conectados(): number {
		return conectados;
	},
	get respondieron(): number {
		return respondieron;
	},
	get top5(): unknown[] {
		return top5;
	},
	get pausado(): boolean {
		return pausado;
	},
	get tiempoRestante(): number {
		return tiempoRestante;
	},
	get tiempoRestanteSeg(): number {
		return tiempoRestanteSeg;
	},
	get totalPreguntas(): number | null {
		return totalPreguntas;
	},
	get _tick(): number {
		return _tick;
	},
	get ganadorConfirmado(): boolean {
		return ganadorConfirmado;
	},
	get ganadorParticipanteId(): number | null {
		return ganadorParticipanteId;
	},
	get ganadorConfirmadoAt(): string | null {
		return ganadorConfirmadoAt;
	},
	get ganadorConfirmadoPor(): string | null {
		return ganadorConfirmadoPor;
	},
	get consueloHabilitado(): boolean {
		return consueloHabilitado;
	},
	get consueloPremio(): string | null {
		return consueloPremio;
	},
	get consueloGanadorId(): number | null {
		return consueloGanadorId;
	},
	get consueloSorteadoAt(): string | null {
		return consueloSorteadoAt;
	},
	get consueloSorteoSeed(): string | null {
		return consueloSorteoSeed;
	},
	get consueloDescartadoAt(): string | null {
		return consueloDescartadoAt;
	},
	get elegiblesCount(): number | null {
		return elegiblesCount;
	},
	get consueloSorteado(): boolean {
		return consueloSorteado;
	},
	get consueloDescartado(): boolean {
		return consueloDescartado;
	},
	setConectados,
	setRespondieron,
	setEstado,
	setTotalPreguntas,
	handleCountdown,
	handleQuestionStarted,
	handleQuestionEnded,
	handleRankingUpdated,
	handleContestEnded,
	handleContestPaused,
	handleContestResumed,
	handleContestCancelled,
	handleContestState,
	handleGanadorConfirmado,
	handleConsueloSorteado,
	reset
};
