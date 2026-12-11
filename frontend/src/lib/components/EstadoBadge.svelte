<script lang="ts">
	// Envuelve estadoBadge de '$lib/utils/evento' (alias '../utils/evento')
	import { estadoBadge } from '../utils/evento';

	type Props = {
		estado: string;
		label?: string;
	};

	let { estado, label }: Props = $props();

	let classes = $derived(estadoBadge(estado));
	let display = $derived(label ?? estado);
</script>

<span
	class="inline-flex items-center gap-1.5 rounded-full border px-2.5 py-1 text-[11px] font-medium tracking-[0.06em] uppercase {classes}"
>
	{display}
</span>
