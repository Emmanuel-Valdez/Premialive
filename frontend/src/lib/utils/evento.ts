/**
 * evento.ts — utilidades centralizadas para vistas admin de eventos.
 *
 * Centraliza lógica duplicada detectada en el review de admin-panel-ui:
 * - (admin)/eventos/[id]/metricas, operacion, participantes, preparacion, resultado
 * - (admin)/organizadores (sin estado de evento, no aplica)
 *
 * Sin dependencias extra. TypeScript strict.
 */

/** Extrae el id de evento desde `window.location.pathname`. SSR-safe. */
export function getEventoId(): number {
	if (typeof window === 'undefined') return 0;
	const m = window.location.pathname.match(/\/eventos\/(\d+)(?:\/|$)/);
	if (m) return Number(m[1]);
	const parts = window.location.pathname.split('/').filter(Boolean);
	const idx = parts.indexOf('eventos');
	if (idx >= 0 && parts[idx + 1]) return Number(parts[idx + 1]);
	return 0;
}

/** Clases Tailwind para el badge de estado del evento. */
export function estadoBadge(estado: string): string {
	const e = estado.toLowerCase();
	if (e === 'en_vivo') return 'bg-vermillion text-white border-vermillion';
	if (e === 'finalizado') return 'bg-forest text-white border-forest';
	if (e === 'programado') return 'bg-indigo text-white border-indigo';
	if (e === 'en_preparacion') return 'bg-amber-500 text-white border-amber-500';
	if (e === 'cancelado') return 'bg-red-500 text-white border-red-500';
	return 'bg-white text-stone border-border';
}

/** Normaliza estado numérico o string a etiqueta legible. */
export function estadoLabel(estado: string | number | unknown): string {
	if (typeof estado === 'string') return estado;
	if (typeof estado === 'number') {
		const map: Record<number, string> = {
			0: 'borrador',
			1: 'programado',
			2: 'en_preparacion',
			3: 'en_vivo',
			4: 'finalizado',
			5: 'archivado',
			6: 'cancelado'
		};
		return map[estado] ?? String(estado);
	}
	return String(estado ?? '—');
}

/** Detecta si las preguntas están congeladas (soporta snake/camel/PascalCase). */
export function isCongelado(evento: Record<string, unknown> | null): boolean {
	if (!evento) return false;
	if (typeof evento['preguntasCongeladas'] === 'boolean')
		return evento['preguntasCongeladas'] as boolean;
	if (typeof evento['preguntas_congeladas'] === 'boolean')
		return evento['preguntas_congeladas'] as boolean;
	if (typeof evento['PreguntasCongeladas'] === 'boolean')
		return evento['PreguntasCongeladas'] as boolean;
	return false;
}

/** Trunca código de acceso por privacidad: 6 primeros + *** o 3 + *** si es corto. */
export function truncarCodigo(codigo: string | null | undefined): string {
	if (!codigo) return '—';
	const s = String(codigo).trim();
	if (!s) return '—';
	if (s.length <= 6) return s.slice(0, 3) + '***';
	return s.slice(0, 6) + '***';
}

/** Formatea precio con Intl es-AR; si no hay moneda usa $ + decimal. */
export function formatPrecio(precio: number | null, moneda: string | null): string {
	if (precio == null) return '—';
	try {
		const fmt = new Intl.NumberFormat('es-AR', {
			style: moneda ? 'currency' : 'decimal',
			currency: moneda ?? undefined,
			minimumFractionDigits: 0,
			maximumFractionDigits: 2
		});
		if (moneda) return fmt.format(precio);
		return `$ ${fmt.format(precio)}`;
	} catch {
		return `${precio}${moneda ? ' ' + moneda : ''}`;
	}
}

/** Formatea número con separadores es-AR. */
export function formatNumber(n: number): string {
	try {
		return new Intl.NumberFormat('es-AR').format(n);
	} catch {
		return String(n);
	}
}

/** Formatea ISO string a fecha es-AR short. */
export function formatFecha(iso: string): string {
	if (!iso) return '—';
	try {
		const d = new Date(iso);
		if (Number.isNaN(d.getTime())) return iso;
		return new Intl.DateTimeFormat('es-AR', {
			dateStyle: 'short',
			timeStyle: 'short'
		}).format(d);
	} catch {
		return iso;
	}
}
