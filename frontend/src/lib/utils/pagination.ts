/**
 * pagination.ts — paginación centralizada.
 *
 * Unifica lógica duplicada en:
 * - eventos/[id]/metricas (rankingPage inline)
 * - eventos/[id]/participantes (paginationNumbers delta=2)
 * - eventos/[id]/resultado (paginationNumbers delta=2)
 * - organizadores (pagesToShow con límite 7)
 * - eventos (paginación URL-synced, paginationNumbers delta=2)
 *
 * Sin dependencias extra. -1 representa ellipsis "…".
 */

/**
 * Paginación con ventana deslizante y ellipsis.
 * Usada en participantes / resultado / eventos (delta 2).
 * @param current - página actual (1-indexed)
 * @param totalPages - total de páginas (>=1)
 * @param delta - ventana a cada lado (default 2)
 * @returns array con números y -1 como ellipsis
 * @example paginationNumbers(5,10) => [1,-1,3,4,5,6,7,-1,10]
 */
export function paginationNumbers(
	current: number,
	totalPages: number,
	delta: number = 2
): number[] {
	if (totalPages <= 0) return [];
	if (totalPages === 1) return [1];
	const cur = Math.max(1, Math.min(totalPages, Math.floor(current)));
	const range: number[] = [];
	for (let i = Math.max(1, cur - delta); i <= Math.min(totalPages, cur + delta); i++) {
		range.push(i);
	}
	if (range[0] > 1) {
		if (range[0] > 2) range.unshift(-1);
		range.unshift(1);
	}
	if (range[range.length - 1] < totalPages) {
		if (range[range.length - 1] < totalPages - 1) range.push(-1);
		range.push(totalPages);
	}
	return range;
}

/**
 * Variante compacta usada en organizadores (límite visual 7).
 * Muestra 1, ellipsis, ventana cur±1, ellipsis, última.
 * @param current - página actual
 * @param totalPages - total de páginas
 * @returns array con -1 como ellipsis
 * @example pagesToShow(5,10) => [1,-1,4,5,6,-1,10]
 */
export function pagesToShow(current: number, totalPages: number): number[] {
	if (totalPages <= 0) return [];
	const tp = Math.max(1, Math.floor(totalPages));
	const cur = Math.max(1, Math.min(tp, Math.floor(current)));
	if (tp <= 7) return Array.from({ length: tp }, (_, i) => i + 1);
	const res: number[] = [];
	res.push(1);
	if (cur > 3) res.push(-1);
	for (let i = Math.max(2, cur - 1); i <= Math.min(tp - 1, cur + 1); i++) res.push(i);
	if (cur < tp - 2) res.push(-1);
	res.push(tp);
	return res;
}

/**
 * Rango visible "Mostrando X–Y de Z".
 * @param page - página actual 1-indexed
 * @param pageSize - tamaño por página (>0)
 * @param total - total de elementos
 */
export function getPaginationRange(
	page: number,
	pageSize: number,
	total: number
): { start: number; end: number; totalPages: number } {
	const safePageSize = Math.max(1, Math.floor(pageSize));
	const totalPages = Math.max(1, Math.ceil(total / safePageSize));
	if (total === 0) return { start: 0, end: 0, totalPages };
	const safePage = Math.max(1, Math.min(totalPages, Math.floor(page)));
	const start = (safePage - 1) * safePageSize + 1;
	const end = Math.min(total, safePage * safePageSize);
	return { start, end, totalPages };
}
