<script lang="ts">
	import { auth } from '../stores/auth.svelte';

	type Props = {
		onMenuClick: () => void;
	};

	let { onMenuClick }: Props = $props();

	function handleLogout() {
		auth.logout();
	}
</script>

<header
	class="h-[68px] bg-white border-b border-border flex items-center gap-4 px-4 sm:px-6 lg:px-8 flex-shrink-0 sticky top-0 z-20"
>
	<!-- Hamburger mobile -->
	<button
		type="button"
		onclick={onMenuClick}
		class="inline-flex lg:hidden h-10 w-10 items-center justify-center rounded-[12px] border border-border bg-white text-ink hover:bg-paper-soft transition"
		aria-label="Abrir menú"
	>
		<svg
			width="18"
			height="18"
			viewBox="0 0 24 24"
			fill="none"
			stroke="currentColor"
			stroke-width="1.8"
			aria-hidden="true"><path d="M4 6h16M4 12h16M4 18h16" /></svg
		>
	</button>

	<!-- Breadcrumb / title area -->
	<div class="flex-1 min-w-0">
		<p class="text-[11px] tracking-[0.1em] uppercase font-medium text-stone">
			Panel administrativo
		</p>
		<h1
			class="font-serif text-[15px] font-semibold tracking-[-0.01em] text-ink hidden sm:block leading-none mt-1"
		>
			Gestión de organización
		</h1>
	</div>

	<!-- Actions -->
	<div class="flex items-center gap-2 sm:gap-3">
		<span
			class="hidden sm:inline-flex items-center gap-2 pl-3 pr-1 py-1 rounded-full bg-paper-soft border border-border text-[12px] text-stone"
		>
			<span class="h-1.5 w-1.5 rounded-full bg-forest animate-pulse" aria-hidden="true"></span>
			sistema operativo
		</span>

		<div
			class="hidden sm:flex items-center gap-2.5 pl-3 pr-1 py-1 rounded-full border border-border bg-white"
		>
			<span class="text-right hidden md:block">
				<span class="block text-[12px] font-medium leading-4 text-ink max-w-[16ch] truncate"
					>{auth.email ?? '—'}</span
				>
				<span class="block text-[10px] tracking-[0.06em] uppercase text-stone leading-none"
					>{auth.isPlatformAdmin ? 'PlatformAdmin' : 'Organizador'}</span
				>
			</span>
			<span
				class="h-8 w-8 rounded-full bg-ink text-paper flex items-center justify-center text-[12px] font-semibold"
				aria-hidden="true">{(auth.email ?? 'U').charAt(0).toUpperCase()}</span
			>
		</div>

		<button
			type="button"
			onclick={handleLogout}
			class="h-9 inline-flex items-center gap-2 rounded-[12px] border border-border bg-white px-3.5 text-[13px] font-medium text-ink hover:bg-paper-soft transition"
			aria-label="Cerrar sesión"
		>
			<svg
				width="14"
				height="14"
				viewBox="0 0 24 24"
				fill="none"
				stroke="currentColor"
				stroke-width="1.7"
				aria-hidden="true"
				><path d="M9 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h4" /><polyline
					points="16 17 21 12 16 7"
				/><line x1="21" y1="12" x2="9" y2="12" /></svg
			>
			<span class="hidden sm:inline">Salir</span>
		</button>
	</div>
</header>
