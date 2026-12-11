/**
 * csv.ts — exportación CSV centralizada.
 *
 * Unifica lógica duplicada en:
 * - eventos/[id]/metricas (exportMetricasCsv)
 * - eventos/[id]/participantes (handleExport + generateLocalCsv)
 * - eventos/[id]/resultado (exportRankingCsv + generateLocalRankingCsv)
 *
 * Sin dependencias extra. Solo APIs del navegador (fetch, Blob, URL).
 */

// --- Tipos para generación local ---

/** Item participante tolerante a camel/snake/Pascal (según normalización backend). */
export interface ParticipanteCsvItem {
	nombre?: string | null;
	Nombre?: string | null;
	email?: string | null;
	Email?: string | null;
	telefono?: string | null;
	Telefono?: string | null;
	consentimientoComercial?: boolean;
	consentimiento_comercial?: boolean;
	ConsentimientoComercial?: boolean;
	createdAt?: string | null;
	created_at?: string | null;
	CreatedAt?: string | null;
	[key: string]: unknown;
}

/** Item ranking tolerante a variantes de casing. */
export interface RankingCsvItem {
	posicion?: number;
	Posicion?: number;
	participanteId?: number;
	nombre?: string | null;
	Nombre?: string | null;
	participante?: string | null;
	Participante?: string | null;
	puntajeTotal?: number;
	puntaje_total?: number;
	PuntajeTotal?: number;
	puntaje?: number;
	Puntaje?: number;
	bonusTotal?: number;
	bonus_total?: number;
	BonusTotal?: number;
	bonus?: number;
	Bonus?: number;
	perfectas?: number;
	Perfectas?: number;
	tiempoPromedio?: number | null;
	tiempo_promedio?: number | null;
	TiempoPromedio?: number | null;
	[key: string]: unknown;
}

// --- Helpers internos ---

/** Escapa campo CSV con comillas dobles. */
function esc(v: string): string {
	return `"${v.replace(/"/g, '""')}"`;
}

function strField(raw: Record<string, unknown>, ...keys: string[]): string {
	for (const k of keys) {
		const v = raw[k];
		if (typeof v === 'string' && v) return v;
	}
	return '';
}

function numField(raw: Record<string, unknown>, ...keys: string[]): number {
	for (const k of keys) {
		const v = raw[k];
		if (typeof v === 'number' && !Number.isNaN(v)) return v;
		if (typeof v === 'string' && v.trim() !== '') {
			const n = Number(v);
			if (!Number.isNaN(n)) return n;
		}
	}
	return 0;
}

function numOrNull(raw: Record<string, unknown>, ...keys: string[]): number | null {
	for (const k of keys) {
		const v = raw[k];
		if (typeof v === 'number' && !Number.isNaN(v)) return v;
		if (typeof v === 'string' && v.trim() !== '') {
			const n = Number(v);
			if (!Number.isNaN(n)) return n;
		}
	}
	return null;
}

function boolField(raw: Record<string, unknown>, ...keys: string[]): boolean {
	for (const k of keys) {
		const v = raw[k];
		if (typeof v === 'boolean') return v;
	}
	return false;
}

/** Parsea Content-Disposition para extraer filename (RFC 6266 / 5987). */
function parseFilename(disposition: string, fallback: string): string {
	let filename = fallback;
	// filename*=UTF-8''... o filename="..."
	const m = disposition.match(/filename\*?=(?:UTF-8''|")?([^";\n]+)/i);
	if (m && m[1]) {
		try {
			filename = decodeURIComponent(m[1].replace(/^"|"$/g, ''));
		} catch {
			filename = m[1].replace(/^"|"$/g, '');
		}
	} else if (disposition.includes('filename=')) {
		const m2 = disposition.match(/filename="?([^"]+)"?/i);
		if (m2 && m2[1]) filename = m2[1];
	}
	return filename;
}

// --- API pública ---

/**
 * Descarga un Blob como archivo (crea ObjectURL temporal).
 * No-op en SSR.
 */
export function downloadBlob(blob: Blob, filename: string): void {
	if (typeof document === 'undefined' || typeof URL === 'undefined') return;
	const url = URL.createObjectURL(blob);
	const a = document.createElement('a');
	a.href = url;
	a.download = filename;
	document.body.appendChild(a);
	a.click();
	a.remove();
	URL.revokeObjectURL(url);
}

/**
 * Exporta CSV vía fetch con Authorization.
 * @param url - URL completa (caller compone con PUBLIC_API_URL).
 * @param token - Bearer token o null. Si es null y se provee getTokenFn, se usa este.
 * @param fallbackFilename - nombre si Content-Disposition no trae filename.
 * @param getTokenFn - opcional lazy getter (ej: getToken de lib/api).
 * @throws Error con `status` si 404 o blob vacío, para que el caller haga fallback local.
 */
export async function exportCsvViaFetch(
	url: string,
	token: string | null,
	fallbackFilename: string,
	getTokenFn?: () => string | null
): Promise<void> {
	const effectiveToken = token ?? getTokenFn?.() ?? null;
	const headers: Record<string, string> = {};
	if (effectiveToken) headers['Authorization'] = `Bearer ${effectiveToken}`;

	const resp = await fetch(url, { headers });

	if (!resp.ok) {
		let msg = `Error ${resp.status}`;
		try {
			const txt = await resp.text();
			if (txt) {
				try {
					const j = JSON.parse(txt) as Record<string, unknown>;
					msg = (j['message'] as string) ?? (j['Message'] as string) ?? txt;
				} catch {
					msg = txt;
				}
			}
		} catch {
			// ignora error de lectura
		}
		const err = new Error(msg) as Error & { status?: number; code?: string };
		err.status = resp.status;
		// deja que caller distinga 404 para fallback o mensaje
		throw err;
	}

	const blob = await resp.blob();

	// Blob vacío o demasiado pequeño (<10 bytes) → trata como fallo para fallback
	if (!blob || blob.size === 0 || blob.size < 10) {
		const err = new Error('CSV vacío — blob sin contenido') as Error & { status?: number };
		err.status = 204;
		throw err;
	}

	const disposition = resp.headers.get('content-disposition') ?? '';
	const filename = parseFilename(disposition, fallbackFilename);
	downloadBlob(blob, filename);
}

/**
 * Genera y descarga CSV de participantes en el cliente.
 * Header: nombre,email,telefono,consentimiento_comercial,created_at
 */
export function generateParticipantesCsv(
	items: ParticipanteCsvItem[],
	eventoId: number | string
): void {
	const header = 'nombre,email,telefono,consentimiento_comercial,created_at';
	const rows = items.map((p) => {
		const raw = p as Record<string, unknown>;
		const nombre = esc(strField(raw, 'nombre', 'Nombre'));
		const email = esc(strField(raw, 'email', 'Email'));
		const telRaw = strField(raw, 'telefono', 'Telefono');
		const telefonoCell = telRaw ? esc(telRaw) : '';
		const cons = boolField(
			raw,
			'consentimientoComercial',
			'consentimiento_comercial',
			'ConsentimientoComercial'
		)
			? 'true'
			: 'false';
		const created = strField(raw, 'createdAt', 'created_at', 'CreatedAt');
		return `${nombre},${email},${telefonoCell},${cons},${created}`;
	});
	const csv = [header, ...rows].join('\n');
	const blob = new Blob([csv], { type: 'text/csv;charset=utf-8;' });
	downloadBlob(blob, `participantes-${eventoId}.csv`);
}

/**
 * Genera y descarga CSV de ranking en el cliente.
 * Header: posicion,participante,puntaje_total,bonus_total,perfectas,tiempo_promedio
 */
export function generateRankingCsv(ranking: RankingCsvItem[], eventoId: number | string): void {
	const header = 'posicion,participante,puntaje_total,bonus_total,perfectas,tiempo_promedio';
	const rows = ranking.map((r) => {
		const raw = r as Record<string, unknown>;
		const posicion = numField(raw, 'posicion', 'Posicion');
		const nombreRaw =
			strField(raw, 'nombre', 'Nombre') ||
			strField(raw, 'participante', 'Participante') ||
			`Participante #${numField(raw, 'participanteId', 'participante_id', 'ParticipanteId', 'id', 'Id')}`;
		const participante = esc(nombreRaw);
		const puntaje = numField(
			raw,
			'puntajeTotal',
			'puntaje_total',
			'PuntajeTotal',
			'puntaje',
			'Puntaje'
		);
		const bonus = numField(raw, 'bonusTotal', 'bonus_total', 'BonusTotal', 'bonus', 'Bonus');
		const perfectas = numField(raw, 'perfectas', 'Perfectas');
		const tiempoVal = numOrNull(raw, 'tiempoPromedio', 'tiempo_promedio', 'TiempoPromedio');
		const tiempo = tiempoVal != null ? String(tiempoVal) : '';
		return `${posicion},${participante},${puntaje},${bonus},${perfectas},${tiempo}`;
	});
	const csv = [header, ...rows].join('\n');
	const blob = new Blob([csv], { type: 'text/csv;charset=utf-8;' });
	downloadBlob(blob, `ranking-${eventoId}.csv`);
}
