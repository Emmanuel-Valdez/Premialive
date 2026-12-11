<script lang="ts">
	import { auth } from '../stores/auth.svelte';
	import { goto } from '$app/navigation';

	type Props = {
		open: boolean;
		onClose: () => void;
	};

	let { open, onClose }: Props = $props();

	type NavItem = {
		label: string;
		href: string;
		icon: string;
		adminOnly?: boolean;
	};

	const items: NavItem[] = [
		{ label: 'Eventos', href: '/admin/eventos', icon: '◈' },
		{ label: 'Preguntas', href: '/admin/preguntas', icon: '◎' },
		{ label: 'Elementos', href: '/admin/elementos', icon: '⬔' },
		{ label: 'Organizadores', href: '/admin/organizadores', icon: '⬡', adminOnly: true }
	];

	let currentPath = $state('');
	if (typeof window !== 'undefined') {
		currentPath = window.location.pathname;
		// Update on navigation (popstate)
		window.addEventListener('popstate', () => {
			currentPath = window.location.pathname;
		});
	}

	function isActive(href: string): boolean {
		if (href === '/admin/eventos') {
			return (
				currentPath.startsWith('/admin/eventos') ||
				currentPath === '/admin' ||
				currentPath === '/admin/'
			);
		}
		return currentPath.startsWith(href);
	}

	function navigate(href: string) {
		currentPath = href;
		// eslint-disable-next-line svelte/no-navigation-without-resolve
		goto(href).catch(() => {
			window.location.href = href;
		});
		onClose();
	}

	let visibleItems = $derived(items.filter((i) => !i.adminOnly || auth.isPlatformAdmin));
</script>

<!-- Overlay for mobile -->
{#if open}
	<button
		type="button"
		class="fixed inset-0 z-30 bg-ink/40 backdrop-blur-[1px] lg:hidden"
		onclick={onClose}
		aria-label="Cerrar menú"
	></button>
{/if}

<aside
	class="fixed inset-y-0 left-0 z-40 flex w-[280px] flex-col bg-ink text-paper border-r border-white/[0.06] shadow-[4px_0_32px_rgba(10,10,11,0.18)] transition-transform duration-300 lg:translate-x-0
		{open ? 'translate-x-0' : '-translate-x-full lg:translate-x-0'}"
	aria-label="Navegación principal"
>
	<!-- Brand -->
	<div class="h-[68px] flex items-center gap-3 px-6 border-b border-white/[0.08] flex-shrink-0">
		<span
			class="inline-flex h-9 w-9 items-center justify-center rounded-[10px] bg-white text-ink font-serif text-[18px] font-bold shadow-sm"
			aria-hidden="true">◈</span
		>
		<div class="flex flex-col">
			<span class="font-serif text-[17px] font-semibold tracking-[-0.02em] leading-none"
				>PremiaLive</span
			>
			<span class="text-[11px] tracking-[0.12em] uppercase text-paper/60 leading-none mt-1"
				>Panel</span
			>
		</div>
		<span
			class="ml-auto hidden lg:inline-flex h-6 items-center rounded-full bg-white/10 px-2.5 text-[10px] tracking-[0.1em] uppercase font-medium text-paper/80"
			>{auth.role ?? '—'}</span
		>
	</div>

	<!-- Nav -->
	<nav class="flex-1 overflow-y-auto py-6 px-3 space-y-1">
		<p class="px-3 mb-3 text-[10px] tracking-[0.14em] uppercase font-medium text-paper/40">
			Gestión
		</p>
		{#each visibleItems as item (item.href)}
			<button
				type="button"
				onclick={() => navigate(item.href)}
				class="w-full flex items-center gap-3 rounded-[12px] px-3.5 py-3 text-left text-[13.5px] font-medium transition
					{isActive(item.href)
					? 'bg-white text-ink shadow-[0_2px_10px_rgba(0,0,0,0.12)]'
					: 'text-paper/75 hover:bg-white/[0.08] hover:text-paper'}"
				aria-current={isActive(item.href) ? 'page' : undefined}
			>
				<span
					class="inline-flex h-7 w-7 items-center justify-center rounded-[9px] text-[13px] flex-shrink-0
						{isActive(item.href) ? 'bg-ink text-paper' : 'bg-white/10 text-paper/80'}"
					aria-hidden="true">{item.icon}</span
				>
				<span class="tracking-[-0.01em]">{item.label}</span>
				{#if isActive(item.href)}
					<span class="ml-auto h-1.5 w-1.5 rounded-full bg-vermillion" aria-hidden="true"></span>
				{/if}
			</button>
		{/each}

		<div class="mt-6 pt-6 border-t border-white/10">
			<p class="px-3 mb-3 text-[10px] tracking-[0.14em] uppercase font-medium text-paper/40">
				Operación
			</p>
			<button
				type="button"
				onclick={() => navigate('/admin/eventos')}
				class="w-full flex items-center gap-3 rounded-[12px] px-3.5 py-3 text-left text-[13.5px] font-medium text-paper/55 hover:bg-white/[0.06] hover:text-paper/80 transition"
			>
				<span
					class="inline-flex h-7 w-7 items-center justify-center rounded-[9px] bg-white/10 text-paper/60 text-[12px]"
					aria-hidden="true">⬢</span
				>
				<span>En vivo</span>
				<span
					class="ml-auto text-[10px] tracking-[0.08em] uppercase bg-white/10 px-2 py-1 rounded-full"
					>Próximamente</span
				>
			</button>
		</div>
	</nav>

	<!-- User footer -->
	<div class="border-t border-white/10 p-4 bg-white/[0.03]">
		<div class="flex items-center gap-3">
			<span
				class="h-9 w-9 rounded-full bg-white/10 border border-white/15 flex items-center justify-center text-[12px] font-semibold text-paper flex-shrink-0"
				aria-hidden="true"
			>
				{(auth.email ?? 'U').charAt(0).toUpperCase()}
			</span>
			<div class="min-w-0 flex-1">
				<p class="text-[13px] font-medium leading-4 truncate text-paper">{auth.email ?? '—'}</p>
				<p class="text-[11px] tracking-[0.04em] text-paper/50 truncate">
					{auth.isPlatformAdmin ? 'PlatformAdmin' : (auth.role ?? '—')}{auth.organizadorId
						? ` · #${auth.organizadorId}`
						: ''}
				</p>
			</div>
		</div>
	</div>
</aside>
