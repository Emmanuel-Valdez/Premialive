<script lang="ts">
	import '../../app.css';
	import { auth } from '../../lib/stores/auth.svelte';
	import { goto } from '$app/navigation';
	import Sidebar from '../../lib/components/Sidebar.svelte';
	import Topbar from '../../lib/components/Topbar.svelte';
	import Toast from '../../lib/components/Toast.svelte';
	import type { LayoutProps } from './$types';

	let { children }: LayoutProps = $props();

	let sidebarOpen = $state(false);
	let hasChecked = $state(false);

	function redirectToLogin() {
		if (typeof window === 'undefined') return;
		const current = window.location.pathname + window.location.search;
		if (current.startsWith('/login')) return;
		const dest = `/login?redirect=${encodeURIComponent(current)}`;
		// eslint-disable-next-line svelte/no-navigation-without-resolve
		goto(dest).catch(() => {
			window.location.href = dest;
		});
	}

	$effect(() => {
		if (typeof window === 'undefined') return;
		// Track auth state reactively
		const authed = auth.isAuthenticated;
		void auth.token;

		// Initial sync: auth store already reads from localStorage synchronously on import,
		// but we delay check a tick to allow hydration
		if (!hasChecked) {
			// Use queuemicrotask to allow auth to initialize
			queueMicrotask(() => {
				hasChecked = true;
				if (!auth.isAuthenticated) {
					redirectToLogin();
				}
			});
			return;
		}

		if (!authed) {
			// If token becomes null or expired during session, redirect
			// Avoid redirect loop if already on login (guard only runs inside (admin) group, so not on /login)
			redirectToLogin();
		}
	});

	function closeSidebar() {
		sidebarOpen = false;
	}

	function toggleSidebar() {
		sidebarOpen = !sidebarOpen;
	}
</script>

<div class="min-h-screen bg-paper flex">
	<Sidebar open={sidebarOpen} onClose={closeSidebar} />

	<!-- Content wrapper (offset for sidebar on desktop) -->
	<div class="flex-1 flex flex-col min-w-0 lg:pl-[280px] transition-all">
		<Topbar onMenuClick={toggleSidebar} />

		<main class="flex-1 px-4 sm:px-6 lg:px-8 py-6 sm:py-8">
			{#if !hasChecked}
				<!-- Skeleton loading -->
				<div class="max-w-5xl mx-auto space-y-6 animate-pulse">
					<div class="h-8 w-48 bg-border/60 rounded"></div>
					<div class="h-4 w-80 bg-border/40 rounded"></div>
					<div class="grid grid-cols-1 sm:grid-cols-3 gap-4 pt-4">
						<div class="h-28 bg-white border border-border rounded-[16px]"></div>
						<div class="h-28 bg-white border border-border rounded-[16px]"></div>
						<div class="h-28 bg-white border border-border rounded-[16px]"></div>
					</div>
					<div class="h-64 bg-white border border-border rounded-[16px]"></div>
				</div>
			{:else if auth.isAuthenticated}
				<div class="max-w-5xl mx-auto">
					{@render children()}
				</div>
			{:else}
				<div class="flex items-center justify-center py-20">
					<p class="text-sm text-stone">Redirigiendo a login…</p>
				</div>
			{/if}
		</main>

		<footer class="px-4 sm:px-6 lg:px-8 py-4 border-t border-border bg-white/50">
			<p
				class="max-w-5xl mx-auto text-[11px] tracking-[0.06em] uppercase text-stone flex items-center gap-2"
			>
				<span class="h-1 w-1 rounded-full bg-stone/40"></span>
				PremiaLive · Panel administrativo · es-AR
				<span class="ml-auto hidden sm:inline text-stone/60 normal-case tracking-normal"
					>Server-authoritative · multi-tenant</span
				>
			</p>
		</footer>
	</div>
</div>

<Toast />
