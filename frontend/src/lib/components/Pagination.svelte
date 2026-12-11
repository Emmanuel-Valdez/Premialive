<script lang="ts">
	type Props = {
		page: number;
		totalPages: number;
		total?: number;
		pageSize?: number;
		onPageChange: (n: number) => void;
		showNumbers?: boolean;
	};

	let {
		page,
		totalPages,
		total,
		pageSize,
		onPageChange,
		showNumbers = true
	}: Props = $props();

	let safeTotalPages = $derived(Math.max(1, totalPages));
	let isFirst = $derived(page <= 1);
	let isLast = $derived(page >= safeTotalPages);

	function buildNumbers(): number[] {
		const tp = safeTotalPages;
		const cur = page;
		if (tp <= 1) return [1];
		if (tp <= 7) return Array.from({ length: tp }, (_, i) => i + 1);
		const delta = 2;
		const range: number[] = [];
		for (let i = Math.max(1, cur - delta); i <= Math.min(tp, cur + delta); i++) range.push(i);
		if (range[0] > 1) {
			if (range[0] > 2) range.unshift(-1);
			range.unshift(1);
		}
		if (range[range.length - 1] < tp) {
			if (range[range.length - 1] < tp - 1) range.push(-1);
			range.push(tp);
		}
		return range;
	}

	let numbers = $derived(showNumbers ? buildNumbers() : []);

	let rangeStart = $derived(
		total !== undefined && pageSize !== undefined ? (page - 1) * pageSize + 1 : null
	);
	let rangeEnd = $derived(
		total !== undefined && pageSize !== undefined ? Math.min(page * pageSize, total) : null
	);

	function goPrev(): void {
		if (!isFirst) onPageChange(page - 1);
	}
	function goNext(): void {
		if (!isLast) onPageChange(page + 1);
	}
</script>

<div class="flex flex-col sm:flex-row items-center justify-between gap-4 w-full">
	<p class="text-[12px] text-stone">
		{#if total !== undefined && pageSize !== undefined && rangeStart !== null && rangeEnd !== null}
			Mostrando {rangeStart}–{rangeEnd} de {total} · página {page} / {safeTotalPages}
		{:else if total !== undefined}
			{total} participantes · página {page} / {safeTotalPages}
		{:else}
			página {page} / {safeTotalPages}
		{/if}
	</p>
	<div class="flex items-center gap-2">
		<button
			type="button"
			onclick={goPrev}
			disabled={isFirst}
			class="h-9 rounded-[12px] border border-border bg-white px-3.5 text-[13px] font-medium text-ink hover:bg-paper-soft transition disabled:opacity-40"
			aria-label="Página anterior"
		>
			Anterior
		</button>

		{#if showNumbers}
			<div class="hidden sm:flex items-center gap-1.5">
				{#each numbers as n, idx (String(n) + '-' + idx)}
					{#if n === -1}
						<span class="px-2 text-stone" aria-hidden="true">…</span>
					{:else}
						<button
							type="button"
							onclick={() => onPageChange(n)}
							class="h-9 min-w-9 rounded-[10px] border text-[13px] font-medium transition {n === page
								? 'bg-ink text-paper border-ink shadow'
								: 'bg-white border-border text-ink hover:bg-paper-soft'}"
							aria-current={n === page ? 'page' : undefined}
							aria-label={`Ir a página ${n}`}
						>
							{n}
						</button>
					{/if}
				{/each}
			</div>
			<span class="sm:hidden text-[12px] text-stone font-mono">{page} / {safeTotalPages}</span>
		{:else}
			<span class="text-[12px] text-stone font-mono">{page} / {safeTotalPages}</span>
		{/if}

		<button
			type="button"
			onclick={goNext}
			disabled={isLast}
			class="h-9 rounded-[12px] border border-border bg-white px-3.5 text-[13px] font-medium text-ink hover:bg-paper-soft transition disabled:opacity-40"
			aria-label="Página siguiente"
		>
			Siguiente
		</button>
	</div>
</div>
