/**
 * normalize.ts — helpers centralizados de normalización.
 *
 * Centraliza lógica duplicada detectada en:
 * - (admin)/eventos/[id]/metricas (+page.svelte 62-139)
 * - (admin)/eventos/[id]/resultado (+page.svelte 62-294)
 * - (admin)/eventos/[id]/preparacion (+page.svelte 195-230)
 * - stores/contest.svelte.ts (parseTime, toNumber)
 * - (admin)/organizadores (+page.svelte 68-113)
 *
 * Objetivos:
 * - Sin duplicación: un único punto para conversión number/string/bool con aliases.
 * - Manejo robusto de: number directo, string numérico, string vacío, null/undefined.
 * - Soporte multi-alias: snake_case, camelCase, PascalCase (vía lista de keys).
 * - API limpia, tipada, genérica donde aporta valor.
 * - Sin dependencias externas. TypeScript strict.
 */

// ---------------------------------------------------------------------------
// Tipos exportados
// ---------------------------------------------------------------------------

export type RankingEntry = {
	participanteId: number;
	nombre: string | null;
	puntajeTotal: number;
	bonusTotal: number;
	perfectas: number;
	posicion: number;
	tiempoPromedio?: number | null;
	empateCompartido?: boolean;
};

export type MetricaElemento = {
	elementoId: number;
	nombre: string;
	impresiones: number;
	clicsExternos: number;
	votos1ra: number;
	votos2da: number;
	votos3ra: number;
	popularidad: number;
};

export type FavoritoSnapshot = {
	nombre: string;
	descripcion: string | null;
	imagenPrincipal: string | null;
	precio: number | null;
	moneda: string | null;
	categoria: string | null;
};

export type FavoritoItem = {
	posicion: number;
	elementoId: number | null;
	elementoSnapshot: FavoritoSnapshot | null;
	rawSnapshotObj?: Record<string, unknown> | null;
};

export type Ganador = {
	participanteId: number;
	nombre: string;
	puntajeTotal: number;
	bonusTotal: number;
	perfectas: number;
	posicion: number;
	tiempoPromedio?: number | null;
	empateCompartido?: boolean;
};

export type EventoPregunta = {
	preguntaId: number;
	orden: number;
	snapshotEnunciado: string;
	snapshotOpciones: string[];
	snapshotCategoria?: string | null;
	snapshotDificultad?: string | null;
};

export type Organizador = {
	id: number;
	nombre: string;
	slug: string;
	email: string;
	contacto: string | null;
	activo: boolean;
	createdAt?: string;
	updatedAt?: string;
};

// Alias genérico para raw records
export type RawRecord = Record<string, unknown>;

// ---------------------------------------------------------------------------
// Helpers primitivos genéricos
// ---------------------------------------------------------------------------

/**
 * Genérico: retorna el primer valor definido no-nulo y no-vacío entre los aliases.
 * Útil para soportar snake_case / camelCase / PascalCase sin duplicar loops.
 * Filtra: null, undefined y strings vacíos/blancos.
 */
export function getField<T = unknown>(
	raw: RawRecord,
	...keys: string[]
): T | undefined {
	for (const k of keys) {
		if (!(k in raw)) continue;
		const v = raw[k] as T;
		if (v == null) continue;
		if (typeof v === 'string' && (v as unknown as string).trim() === '') continue;
		return v;
	}
	return undefined;
}

/**
 * Helper interno: obtiene el primer valor crudo no vacío.
 * Reutilizado por get*Field para no duplicar iteración.
 */
function pickRaw(raw: RawRecord, keys: string[]): unknown | undefined {
	for (const k of keys) {
		if (!(k in raw)) continue;
		const v = raw[k];
		if (v == null) continue;
		if (typeof v === 'string' && v.trim() === '') continue;
		return v;
	}
	return undefined;
}

/**
 * Convierte unknown a number con fallback. Soporta number directo y string numérico.
 * Strings vacíos/blancos retornan fallback.
 */
export function toNumber(v: unknown, fallback = 0): number {
	if (typeof v === 'number') {
		return Number.isNaN(v) ? fallback : v;
	}
	if (typeof v === 'string') {
		const t = v.trim();
		if (t === '') return fallback;
		const n = Number(t);
		return Number.isNaN(n) ? fallback : n;
	}
	return fallback;
}

/**
 * Parsea tiempo a epoch ms. Soporta:
 * - number (ya es ms o epoch)
 * - string ISO (Date.parse)
 * - string numérico (Number)
 * Retorna null si no es parseable.
 */
export function parseTime(v: unknown): number | null {
	if (v == null) return null;
	if (typeof v === 'number') {
		return Number.isNaN(v) ? null : v;
	}
	if (typeof v === 'string') {
		const t = v.trim();
		if (t === '') return null;
		const d = Date.parse(t);
		if (!Number.isNaN(d)) return d;
		const n = Number(t);
		if (!Number.isNaN(n)) return n;
		return null;
	}
	return null;
}

// ---------------------------------------------------------------------------
// Field getters — soportan múltiples aliases
// ---------------------------------------------------------------------------

/**
 * Busca el primer entero (o número) entre los aliases.
 * Acepta: number directo o string numérico (con trim). Ignora null, string vacío, NaN.
 * Retorna 0 si ningún alias matchea.
 */
export function getIntField(raw: RawRecord, ...keys: string[]): number {
	const v = pickRaw(raw, keys);
	if (v == null) return 0;
	if (typeof v === 'number' && !Number.isNaN(v)) return v;
	if (typeof v === 'string') {
		const t = v.trim();
		if (t === '') return 0;
		const n = Number(t);
		if (!Number.isNaN(n)) return n;
	}
	// también soporta boolean 1/0? no, retorna 0 para boolean
	return 0;
}

/**
 * Similar a getIntField pero retorna null si no encuentra valor.
 * Útil para campos opcionales (precio, tiempoPromedio, elementoId nullable).
 */
export function getNumField(raw: RawRecord, ...keys: string[]): number | null {
	const v = pickRaw(raw, keys);
	if (v == null) return null;
	if (typeof v === 'number' && !Number.isNaN(v)) return v;
	if (typeof v === 'string') {
		const t = v.trim();
		if (t === '') return null;
		const n = Number(t);
		if (!Number.isNaN(n)) return n;
	}
	return null;
}

/**
 * Retorna el primer string no vacío entre los aliases (trimmeado).
 * Si ninguno, retorna ''.
 */
export function getStrField(raw: RawRecord, ...keys: string[]): string {
	for (const k of keys) {
		if (!(k in raw)) continue;
		const v = raw[k];
		if (typeof v === 'string') {
			const t = v.trim();
			if (t !== '') return t;
		}
	}
	return '';
}

/**
 * Retorna el primer booleano entre los aliases.
 * Soporta: boolean directo, string "true"/"false"/"1"/"0"/"yes"/"no"/"si",
 * number 1/0. Retorna undefined si no encuentra.
 */
export function getBoolField(raw: RawRecord, ...keys: string[]): boolean | undefined {
	for (const k of keys) {
		if (!(k in raw)) continue;
		const v = raw[k];
		if (v == null) continue;
		if (typeof v === 'boolean') return v;
		if (typeof v === 'string') {
			const t = v.trim().toLowerCase();
			if (t === '') continue;
			if (t === 'true' || t === '1' || t === 'yes' || t === 'si') return true;
			if (t === 'false' || t === '0' || t === 'no') return false;
			continue;
		}
		if (typeof v === 'number') {
			if (v === 1) return true;
			if (v === 0) return false;
			continue;
		}
	}
	return undefined;
}

// ---------------------------------------------------------------------------
// Normalizadores genéricos
// ---------------------------------------------------------------------------

/**
 * Normaliza una entrada de ranking. Soporta todos los aliases vistos en
 * metricas y resultado (puntaje/puntaje_total/PuntajeTotal, etc.).
 * Los campos opcionales tiempoPromedio y empateCompartido se incluyen si existen.
 */
export function normalizeRankingEntry(raw: RawRecord): RankingEntry {
	const participanteId = getIntField(
		raw,
		'participanteId',
		'participante_id',
		'ParticipanteId',
		'id',
		'Id'
	);

	const nombreRaw =
		getStrField(raw, 'nombre', 'Nombre') ||
		getStrField(raw, 'participante', 'Participante');
	const nombre = nombreRaw ? nombreRaw : null;

	const puntajeTotal = getIntField(
		raw,
		'puntajeTotal',
		'puntaje_total',
		'PuntajeTotal',
		'puntaje',
		'Puntaje'
	);
	const bonusTotal = getIntField(
		raw,
		'bonusTotal',
		'bonus_total',
		'BonusTotal',
		'bonus',
		'Bonus'
	);
	const perfectas = getIntField(raw, 'perfectas', 'Perfectas');
	const posicion = getIntField(raw, 'posicion', 'Posicion', 'pos', 'Pos');

	const tiempoPromedio = getNumField(
		raw,
		'tiempoPromedio',
		'tiempo_promedio',
		'TiempoPromedio',
		'tiempo_promedio_sec'
	);

	const empateCompartido = getBoolField(
		raw,
		'empateCompartido',
		'empate_compartido',
		'EmpateCompartido'
	);

	return {
		participanteId,
		nombre,
		puntajeTotal,
		bonusTotal,
		perfectas,
		posicion,
		tiempoPromedio,
		empateCompartido
	};
}

/**
 * Normaliza un elemento de métricas de catálogo.
 * Calcula popularidad como votos ponderados si el campo viene vacío/0.
 */
export function normalizeMetricaElemento(raw: RawRecord): MetricaElemento {
	const elementoId = getIntField(raw, 'elementoId', 'elemento_id', 'ElementoId', 'id', 'Id');
	const nombre = getStrField(raw, 'nombre', 'Nombre');
	const impresiones = getIntField(raw, 'impresiones', 'Impresiones');
	const clicsExternos = getIntField(
		raw,
		'clicsExternos',
		'clics_externos',
		'ClicsExternos',
		'clics',
		'Clics',
		'clics_externo',
		'impresiones'
	);
	const v1 = getIntField(
		raw,
		'votos1ra',
		'votos_1ra',
		'Votos1ra',
		'votos_1_ra',
		'Votos_1_ra',
		'Votos1Ra'
	);
	const v2 = getIntField(raw, 'votos2da', 'votos_2da', 'Votos2da', 'votos_2_da', 'Votos_2_da');
	const v3 = getIntField(raw, 'votos3ra', 'votos_3ra', 'Votos3ra', 'votos_3_ra', 'Votos_3_ra');
	const popRaw = getIntField(raw, 'popularidad', 'Popularidad');
	const popularidad = popRaw || v1 * 3 + v2 * 2 + v3 * 1;

	return {
		elementoId,
		nombre,
		impresiones,
		clicsExternos,
		votos1ra: v1,
		votos2da: v2,
		votos3ra: v3,
		popularidad
	};
}

/**
 * Normaliza el snapshot inmutable de un favorito.
 * Soporta múltiples aliases de backend para cada campo.
 */
export function normalizeSnapshot(raw: RawRecord | null): FavoritoSnapshot | null {
	if (!raw) return null;

	const nombre = getStrField(raw, 'nombre', 'Nombre') || '—';

	// descripcion: null si no hay string no vacío
	const descStr = getStrField(raw, 'descripcion', 'Descripcion');
	const descripcion = descStr ? descStr : null;

	const imagenPrincipal =
		getStrField(
			raw,
			'imagen_principal',
			'imagenPrincipal',
			'ImagenPrincipal',
			'imagen_url',
			'imagenUrl',
			'ImagenUrl',
			'url_publica',
			'urlPublica',
			'UrlPublica'
		) || null;

	const precio = getNumField(raw, 'precio', 'Precio');

	const monedaRaw = getStrField(raw, 'moneda', 'Moneda');
	const moneda = monedaRaw ? monedaRaw : null;

	const categoriaRaw = getStrField(raw, 'categoria', 'Categoria');
	const categoria = categoriaRaw ? categoriaRaw : null;

	return {
		nombre,
		descripcion,
		imagenPrincipal,
		precio,
		moneda,
		categoria
	};
}

/**
 * Extrae el objeto snapshot desde un favorito crudo.
 * Soporta: objeto directo, string JSON, o string url fallback.
 */
function getSnapshotObjFromFavorito(raw: RawRecord): RawRecord | null {
	const keys = [
		'elemento_snapshot',
		'elementoSnapshot',
		'ElementoSnapshot',
		'snapshot',
		'Snapshot'
	];
	for (const k of keys) {
		const v = raw[k];
		if (v && typeof v === 'object' && !Array.isArray(v)) {
			return v as RawRecord;
		}
		if (typeof v === 'string' && v.trim()) {
			try {
				const parsed = JSON.parse(v) as RawRecord;
				if (parsed && typeof parsed === 'object' && !Array.isArray(parsed)) return parsed;
			} catch {
				// ignore parse error
			}
			// string no-JSON: tratar como url/nombre minimal
			return { nombre: v, imagen_principal: v } as unknown as RawRecord;
		}
	}
	return null;
}

/**
 * Normaliza un favorito (posicion + elementoId + snapshot).
 * Soporta aliases de posicion/orden y snapshot en múltiples formatos.
 */
export function normalizeFavorito(raw: RawRecord): FavoritoItem {
	const posicion =
		getIntField(raw, 'posicion', 'Posicion', 'orden', 'Orden') ||
		getIntField(raw, 'posicion', 'Posicion') ||
		0;

	const elementoId = getNumField(raw, 'elemento_id', 'elementoId', 'ElementoId', 'id', 'Id');

	const snapObj = getSnapshotObjFromFavorito(raw);
	let snapshot = normalizeSnapshot(snapObj);

	// Fallback si snapshot null pero hay objeto `elemento` directo
	const elementoFallback = raw['elemento'] as RawRecord | undefined;
	if (!snapshot && elementoFallback && typeof elementoFallback === 'object') {
		const nombre = getStrField(elementoFallback, 'nombre', 'Nombre') || '—';
		snapshot = {
			nombre,
			descripcion: null,
			imagenPrincipal: null,
			precio: null,
			moneda: null,
			categoria: null
		};
	}

	// Si sigue null, crear placeholder
	if (!snapshot) {
		snapshot = {
			nombre: '—',
			descripcion: null,
			imagenPrincipal: null,
			precio: null,
			moneda: null,
			categoria: null
		};
	}

	return {
		posicion: posicion || 0,
		elementoId: elementoId ?? null,
		elementoSnapshot: snapshot,
		rawSnapshotObj: snapObj
	};
}

/**
 * Normaliza un ganador. Retorna null si no hay participanteId válido.
 */
export function normalizeGanador(raw: RawRecord): Ganador | null {
	if (!raw || typeof raw !== 'object') return null;

	const participanteId = getIntField(
		raw,
		'participanteId',
		'participante_id',
		'ParticipanteId',
		'id',
		'Id'
	);
	if (!participanteId) return null;

	const nombre = getStrField(raw, 'nombre', 'Nombre') || `Participante #${participanteId}`;
	const puntajeTotal = getIntField(raw, 'puntajeTotal', 'puntaje_total', 'PuntajeTotal');
	const bonusTotal = getIntField(raw, 'bonusTotal', 'bonus_total', 'BonusTotal');
	const perfectas = getIntField(raw, 'perfectas', 'Perfectas');
	const posicion = getIntField(raw, 'posicion', 'Posicion') || 1;
	const tiempoPromedio = getNumField(raw, 'tiempoPromedio', 'tiempo_promedio', 'TiempoPromedio');
	const empateCompartido = getBoolField(raw, 'empateCompartido', 'empate_compartido', 'EmpateCompartido');

	return {
		participanteId,
		nombre,
		puntajeTotal,
		bonusTotal,
		perfectas,
		posicion,
		tiempoPromedio,
		empateCompartido
	};
}

/**
 * Normaliza una EventoPregunta (snapshot de pregunta dentro de evento).
 * Soporta aliases snake/camel/Pascal y valores numéricos como string.
 */
export function normalizeEventoPregunta(raw: RawRecord): EventoPregunta {
	const preguntaId = getIntField(raw, 'preguntaId', 'pregunta_id', 'PreguntaId');
	const orden = getIntField(raw, 'orden', 'Orden');

	const snapshotEnunciado = getStrField(
		raw,
		'snapshotEnunciado',
		'snapshot_enunciado',
		'SnapshotEnunciado'
	);

	// snapshotOpciones puede venir como array directa o string JSON
	const rawOpciones = getField<unknown>(
		raw,
		'snapshotOpciones',
		'snapshot_opciones',
		'SnapshotOpciones'
	);
	let snapshotOpciones: string[] = [];
	if (Array.isArray(rawOpciones)) {
		snapshotOpciones = rawOpciones as string[];
	} else if (typeof rawOpciones === 'string' && rawOpciones.trim()) {
		try {
			const parsed = JSON.parse(rawOpciones);
			if (Array.isArray(parsed)) snapshotOpciones = parsed as string[];
		} catch {
			// ignore
		}
	}

	const catRaw = getStrField(raw, 'snapshotCategoria', 'snapshot_categoria', 'SnapshotCategoria');
	const snapshotCategoria = catRaw ? catRaw : null;

	const difRaw = getStrField(raw, 'snapshotDificultad', 'snapshot_dificultad', 'SnapshotDificultad');
	const snapshotDificultad = difRaw ? difRaw : null;

	return {
		preguntaId,
		orden,
		snapshotEnunciado,
		snapshotOpciones,
		snapshotCategoria,
		snapshotDificultad
	};
}

/**
 * Normaliza un organizador.
 * @param raw - objeto crudo del backend
 * @param localActivo - overrides locales cuando el DTO no expone `activo` (opcional)
 */
export function normalizeOrganizador(
	raw: RawRecord,
	localActivo?: Record<number, boolean>
): Organizador {
	const id = toNumber(getField<unknown>(raw, 'id', 'Id', 'ID') ?? 0, 0);

	const nombre = getStrField(raw, 'nombre', 'Nombre', 'name');
	const slug = getStrField(raw, 'slug', 'Slug');
	const email = getStrField(
		raw,
		'email',
		'Email',
		'contactoEmail',
		'ContactoEmail',
		'contacto_email',
		'Contacto_Email'
	);

	const contactoRaw = getStrField(
		raw,
		'contacto',
		'contactoTelefono',
		'ContactoTelefono',
		'contacto_telefono',
		'Contacto_telefono'
	);
	const contacto = contactoRaw ? contactoRaw : null;

	// activo: prioriza DTO si existe, sino override local, sino true por defecto
	let activo: boolean;
	const activoFromDto = getBoolField(raw, 'activo', 'Activo', 'isActivo', 'IsActivo');
	if (activoFromDto !== undefined) {
		activo = activoFromDto;
	} else if (localActivo && id in localActivo) {
		activo = localActivo[id]!;
	} else {
		activo = true;
	}
	// Si hay override local y el DTO no trae el campo, usar override (reafirma)
	if (localActivo && id in localActivo && !('activo' in raw) && !('Activo' in raw)) {
		activo = localActivo[id]!;
	}

	const createdAtRaw = getStrField(raw, 'createdAt', 'CreatedAt', 'created_at', 'Created_at');
	const createdAt = createdAtRaw ? createdAtRaw : undefined;

	const updatedAtRaw = getStrField(raw, 'updatedAt', 'UpdatedAt', 'updated_at');
	const updatedAt = updatedAtRaw ? updatedAtRaw : undefined;

	return {
		id,
		nombre,
		slug,
		email,
		contacto,
		activo,
		createdAt,
		updatedAt
	};
}

// ---------------------------------------------------------------------------
// Helpers genéricos adicionales (reutilizables)
// ---------------------------------------------------------------------------

/**
 * Normaliza una lista genérica usando un normalizador.
 * Evita mapear manualmente en cada loader.
 * @example normalizeList(items, normalizeRankingEntry)
 */
export function normalizeList<T, R>(
	items: T[],
	normalizer: (raw: RawRecord) => R
): R[] {
	return (items as unknown as RawRecord[]).map(normalizer);
}

/**
 * Extrae array de `data` soportando múltiples envoltorios (items/Items/data/Ranking/ranking).
 * Genérico para paginados variados del backend.
 */
export function extractArray(
	data: RawRecord | unknown[],
	...keys: string[]
): unknown[] {
	if (Array.isArray(data)) return data;
	if (data && typeof data === 'object') {
		const rec = data as RawRecord;
		const candidateKeys = keys.length > 0 ? keys : ['items', 'Items', 'data', 'Data', 'ranking', 'Ranking'];
		for (const k of candidateKeys) {
			const v = rec[k];
			if (Array.isArray(v)) return v;
		}
	}
	return [];
}
