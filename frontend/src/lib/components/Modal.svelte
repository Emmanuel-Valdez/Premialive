<script lang="ts">
	type Props = {
		open: boolean;
		title: string;
		message: string;
		confirmText?: string;
		cancelText?: string;
		variant?: 'danger' | 'primary';
		onConfirm: () => void;
		onCancel: () => void;
	};

	let {
		open,
		title,
		message,
		confirmText = 'Confirmar',
		cancelText = 'Cancelar',
		variant = 'danger',
		onConfirm,
		onCancel
	}: Props = $props();

	function handleBackdrop(event: MouseEvent) {
		if (event.target === event.currentTarget) onCancel();
	}

	function handleKey(e: KeyboardEvent) {
		if (e.key === 'Escape') onCancel();
	}
</script>

<svelte:window onkeydown={handleKey} />

{#if open}
	<div
		class="fixed inset-0 z-[70] flex items-center justify-center p-4"
		role="dialog"
		aria-modal="true"
		aria-labelledby="modal-title"
	>
		<!-- Backdrop -->
		<button
			type="button"
			class="absolute inset-0 bg-ink/60 backdrop-blur-[2px]"
			onclick={handleBackdrop}
			aria-label="Cerrar modal"
			tabindex="-1"
		></button>

		<!-- Card -->
		<div
			class="relative w-full max-w-[440px] rounded-[18px] bg-white border border-border shadow-[0_20px_60px_rgba(10,10,11,0.22)] overflow-hidden"
		>
			<div class="h-[3px] w-full {variant === 'danger' ? 'bg-vermillion' : 'bg-indigo'}"></div>
			<div class="px-7 py-7">
				<h2
					id="modal-title"
					class="font-serif text-[20px] font-semibold tracking-[-0.015em] text-ink"
				>
					{title}
				</h2>
				<p class="mt-2 text-[13.5px] leading-6 text-stone">
					{message}
				</p>

				<div class="mt-7 flex items-center justify-end gap-3">
					<button
						type="button"
						onclick={onCancel}
						class="h-10 rounded-[12px] border border-border bg-white px-5 text-[13px] font-medium text-ink hover:bg-paper-soft transition"
					>
						{cancelText}
					</button>
					<button
						type="button"
						onclick={onConfirm}
						class="h-10 rounded-[12px] px-5 text-[13px] font-medium text-white shadow-[0_4px_14px_rgba(0,0,0,0.12)] transition
							{variant === 'danger' ? 'bg-vermillion hover:bg-vermillion-dark' : 'bg-ink hover:bg-ink-muted'}"
					>
						{confirmText}
					</button>
				</div>
			</div>
		</div>
	</div>
{/if}
