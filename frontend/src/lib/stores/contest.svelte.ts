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
	reset
};
