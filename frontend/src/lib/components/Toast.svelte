<script lang="ts">
	import { toast } from '../stores/toast.svelte';
	import { fly, fade } from 'svelte/transition';
</script>

<div
	class="fixed bottom-4 right-4 left-4 sm:left-auto sm:bottom-6 sm:right-6 z-[60] flex flex-col gap-3 pointer-events-none max-w-[420px] sm:max-w-[380px]"
	aria-live="polite"
	aria-atomic="true"
>
	{#each toast.items as t (t.id)}
		<div
			in:fly={{ y: 16, duration: 220 }}
			out:fade={{ duration: 160 }}
			class="pointer-events-auto relative flex items-start gap-3 rounded-[14px] border px-4 py-3.5 shadow-[0_8px_28px_rgba(10,10,11,0.12)] backdrop-blur-[6px] transition
				{t.type === 'success'
				? 'bg-white border-forest/20 text-ink'
				: t.type === 'error'
					? 'bg-white border-vermillion/20 text-ink'
					: 'bg-white border-border text-ink'}"
			role="status"
		>
			<span
				class="mt-[3px] h-2 w-2 rounded-full flex-shrink-0 {t.type === 'success'
					? 'bg-forest'
					: t.type === 'error'
						? 'bg-vermillion'
						: 'bg-indigo'}"
				aria-hidden="true"
			></span>
			<p class="text-[13.5px] leading-5 flex-1">{t.message}</p>
			<button
				type="button"
				onclick={() => toast.dismiss(t.id)}
				class="ml-1 -mr-1 flex h-7 w-7 items-center justify-center rounded-full text-stone hover:bg-ink/[0.06] hover:text-ink transition flex-shrink-0"
				aria-label="Cerrar notificación"
			>
				<svg
					width="14"
					height="14"
					viewBox="0 0 24 24"
					fill="none"
					stroke="currentColor"
					stroke-width="1.8"
					aria-hidden="true"><path d="M6 6l12 12M18 6L6 18" /></svg
				>
			</button>
		</div>
	{/each}
</div>
