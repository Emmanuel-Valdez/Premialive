import {
	HubConnectionBuilder,
	HubConnection,
	LogLevel,
	HubConnectionState
} from '@microsoft/signalr';
import { PUBLIC_API_URL } from '$app/env/public';

function getHubBase(): string {
	const raw = PUBLIC_API_URL || 'http://localhost:5000';
	if (typeof window !== 'undefined' && raw.includes('://api')) return raw.replace('://api', '://localhost');
	return raw;
}

export type CountdownPayload = {
	evento_id?: number;
	eventoId?: number;
	countdown_sec?: number;
	countdownSec?: number;
	segundos?: number;
	inicia_en?: string;
	expira_en?: string;
	iniciaEn?: string;
	expiraEn?: string;
	[key: string]: unknown;
};

export type QuestionStartedPayload = {
	evento_id?: number;
	eventoId?: number;
	pregunta_id?: number;
	preguntaId?: number;
	indice?: number;
	enunciado?: string;
	opciones_barajadas?: string[];
	opcionesBarajadas?: string[];
	opciones?: string[];
	tiempo_total_sec?: number;
	tiempo_total?: number;
	tiempoTotal?: number;
	inicia_en?: string;
	expira_en?: string;
	iniciaEn?: string;
	expiraEn?: string;
	imagen_url?: string | null;
	imagenUrl?: string | null;
	[key: string]: unknown;
};

export type QuestionEndedPayload = {
	evento_id?: number;
	pregunta_id?: number;
	indice?: number;
	[key: string]: unknown;
};

export type RankingUpdatedPayload = {
	evento_id?: number;
	top10?: unknown[];
	top5?: unknown[];
	ranking?: unknown[];
	tu_posicion?: number;
	tu_puntaje?: number;
	[key: string]: unknown;
};

export type ContestStatePayload = {
	evento_id?: number;
	estado?: string;
	countdown_restante?: number | null;
	countdownRestante?: number | null;
	pregunta_actual?: unknown;
	preguntaActual?: unknown;
	ranking?: unknown[];
	contest_pausado?: boolean;
	contestPausado?: boolean;
	tiempo_restante?: number | null;
	[key: string]: unknown;
};

export type GanadorConfirmadoPayload = {
	evento_id?: number;
	eventoId?: number;
	ganador?: unknown;
	participante_id?: number;
	ganador_participante_id?: number;
	ganador_confirmado?: boolean;
	confirmado_at?: string;
	[key: string]: unknown;
};

export type ConsueloSorteadoPayload = {
	evento_id?: number;
	eventoId?: number;
	ganador?: unknown;
	consuelo_ganador_id?: number;
	consueloGanadorId?: number;
	elegibles_count?: number;
	sorteado_at?: string;
	[key: string]: unknown;
};

type Handler<T> = (data: T) => void;

export function createContestHub(getToken: () => string | null): any {
	if (typeof window === 'undefined') {
		// SSR guard: return dummy that throws on use
		const dummy = {
			connection: null as unknown as HubConnection,
			get state() {
				return HubConnectionState.Disconnected;
			},
			async connect() {
				throw new Error('SSR: cannot connect');
			},
			async rejoin() {
				throw new Error('SSR');
			},
			disconnect() {},
			onCountdown() {
				return () => {};
			},
			onQuestionStarted() {
				return () => {};
			},
			onQuestionEnded() {
				return () => {};
			},
			onRankingUpdated() {
				return () => {};
			},
			onContestEnded() {
				return () => {};
			},
			onContestPaused() {
				return () => {};
			},
			onContestResumed() {
				return () => {};
			},
			onContestCancelled() {
				return () => {};
			},
			onContestState() {
				return () => {};
			},
			onGanadorConfirmado() {
				return () => {};
			},
			onConsueloSorteado() {
				return () => {};
			},
			onReconnected() {
				return () => {};
			},
			onReconnecting() {
				return () => {};
			},
			onClose() {
				return () => {};
			},
			off() {}
		};
		return dummy as unknown as ReturnType<typeof createContestHub>;
	}

	let connection: HubConnection | null = null;
	let eventoIdRef: number | null = null;

	function ensureConnection(): HubConnection {
		if (connection) return connection;
		const tokenFactory = () => getToken() ?? '';
		const hubBase = getHubBase();
		connection = new HubConnectionBuilder()
			.withUrl(`${hubBase}/hub/contest`, {
				accessTokenFactory: tokenFactory
			})
			.withAutomaticReconnect([0, 1000, 2000, 4000, 10000])
			.configureLogging(LogLevel.Information)
			.build();
		return connection;
	}

	function on<T>(event: string, cb: Handler<T>): () => void {
		const conn = ensureConnection();
		conn.on(event, cb as unknown as (...args: unknown[]) => void);
		return () => {
			try {
				conn.off(event, cb as unknown as (...args: unknown[]) => void);
			} catch {
				// ignore
			}
		};
	}

	async function connect(eventoId: number): Promise<unknown> {
		const conn = ensureConnection();
		eventoIdRef = eventoId;
		if (conn.state === HubConnectionState.Connected) {
			try {
				await conn.stop();
			} catch {
				// ignore
			}
		}
		// start will trigger negotiate with access_token via accessTokenFactory
		await conn.start();
		// After start, invoke JoinEvent
		const state = await conn.invoke('JoinEvent', eventoId);
		return state;
	}

	async function rejoin(eventoId: number, lastIdx: number): Promise<unknown> {
		const conn = ensureConnection();
		eventoIdRef = eventoId;
		if (conn.state !== HubConnectionState.Connected) {
			await conn.start();
		}
		const state = await conn.invoke('Rejoin', eventoId, lastIdx);
		return state;
	}

	function disconnect(): void {
		if (!connection) return;
		try {
			void connection.stop();
		} catch {
			// ignore
		}
	}

	return {
		get connection(): HubConnection | null {
			return connection;
		},
		get eventoId(): number | null {
			return eventoIdRef;
		},
		get state(): HubConnectionState {
			return connection ? connection.state : HubConnectionState.Disconnected;
		},
		ensureConnection,
		connect,
		rejoin,
		disconnect,
		onCountdown(cb: Handler<CountdownPayload>): () => void {
			return on('countdown_started', cb);
		},
		onQuestionStarted(cb: Handler<QuestionStartedPayload>): () => void {
			return on('question_started', cb);
		},
		onQuestionEnded(cb: Handler<QuestionEndedPayload>): () => void {
			return on('question_ended', cb);
		},
		onRankingUpdated(cb: Handler<RankingUpdatedPayload>): () => void {
			return on('ranking_updated', cb);
		},
		onContestEnded(cb: Handler<unknown>): () => void {
			return on('contest_ended', cb);
		},
		onContestPaused(cb: Handler<unknown>): () => void {
			return on('contest_paused', cb);
		},
		onContestResumed(cb: Handler<unknown>): () => void {
			return on('contest_resumed', cb);
		},
		onContestCancelled(cb: Handler<unknown>): () => void {
			return on('contest_cancelled', cb);
		},
		onContestState(cb: Handler<ContestStatePayload>): () => void {
			return on('contest_state', cb);
		},
		onGanadorConfirmado(cb: Handler<GanadorConfirmadoPayload>): () => void {
			return on('ganador_confirmado', cb);
		},
		onConsueloSorteado(cb: Handler<ConsueloSorteadoPayload>): () => void {
			return on('consuelo_sorteado', cb);
		},
		onReconnected(cb: (connectionId?: string) => void): () => void {
			const conn = ensureConnection();
			const handler = (id?: string) => cb(id);
			conn.onreconnected(handler);
			return () => {
				// HubConnection has no off for onreconnected in v11, so we replace by no-op
			};
		},
		onReconnecting(cb: (error?: Error) => void): () => void {
			const conn = ensureConnection();
			conn.onreconnecting(cb);
			return () => {};
		},
		onClose(cb: (error?: Error) => void): () => void {
			const conn = ensureConnection();
			conn.onclose(cb);
			return () => {};
		},
		off(event: string, cb: Handler<unknown>): void {
			if (!connection) return;
			try {
				connection.off(event, cb as unknown as (...args: unknown[]) => void);
			} catch {
				// ignore
			}
		}
	};
}
