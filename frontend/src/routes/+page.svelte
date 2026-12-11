<script lang="ts">
	import { goto } from '$app/navigation';
	import { browser } from '$app/environment';
	import { auth } from '../lib/stores/auth.svelte';

	$effect(() => {
		if (!browser) return;
		// Esperar a que auth lea localStorage
		const check = () => {
			if (auth.isAuthenticated) {
				goto('/admin/eventos').catch(() => (window.location.href = '/admin/eventos'));
			} else {
				goto('/login').catch(() => (window.location.href = '/login'));
			}
		};
		queueMicrotask(check);
	});
</script>

<svelte:head>
	<title>LiveContest — PremiaLive</title>
</svelte:head>

<div class="min-h-screen flex items-center justify-center bg-paper">
	<div class="text-center space-y-3">
		<div class="inline-flex h-10 w-10 items-center justify-center rounded-[12px] bg-ink text-paper font-serif text-[20px] font-bold">◈</div>
		<p class="text-[13px] text-stone animate-pulse">Redirigiendo…</p>
		<p class="text-[11px] text-stone/60">Si no te redirige, <a href="/login" class="text-vermillion underline">ingresá acá</a> o <a href="/admin/eventos" class="text-vermillion underline">al panel</a>.</p>
	</div>
</div>
