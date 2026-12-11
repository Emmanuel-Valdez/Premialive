<script lang="ts">
	import { goto } from '$app/navigation';
	import { auth } from '../../../lib/stores/auth.svelte';
	import { ApiError } from '../../../lib/api';

	let email = $state('');
	let password = $state('');
	let showPassword = $state(false);
	let error = $state<string | null>(null);
	let fieldErrors = $state<{ email?: string; password?: string }>({});
	let isSubmitting = $state(false);

	function getRedirect(): string {
		if (typeof window === 'undefined') return '/admin/eventos';
		const params = new URLSearchParams(window.location.search);
		const r = params.get('redirect');
		if (r && r.startsWith('/') && !r.startsWith('//') && !r.includes('..')) return r;
		return '/admin/eventos';
	}

	function validate(): boolean {
		const errs: typeof fieldErrors = {};
		if (!email.trim()) errs.email = 'El email es requerido';
		else if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email.trim()))
			errs.email = 'Formato de email inválido';
		if (!password) errs.password = 'La password es requerida';
		else if (password.length < 8) errs.password = 'Mínimo 8 caracteres';
		fieldErrors = errs;
		return Object.keys(errs).length === 0;
	}

	// Si ya está autenticado, redirigir inmediatamente
	$effect(() => {
		if (auth.isAuthenticated) {
			const dest = getRedirect();
			// eslint-disable-next-line svelte/no-navigation-without-resolve
			goto(dest).catch(() => {
				window.location.href = dest;
			});
		}
	});

	async function handleSubmit(event: SubmitEvent) {
		event.preventDefault();
		error = null;
		if (!validate()) return;
		isSubmitting = true;
		try {
			await auth.login(email.trim().toLowerCase(), password);
			const dest = getRedirect();
			// eslint-disable-next-line svelte/no-navigation-without-resolve
			await goto(dest);
		} catch (e) {
			if (e instanceof ApiError) {
				if (e.status === 401) {
					error = 'Email o password incorrectos';
				} else if (
					e.code === 'organizador_inactivo' ||
					e.message.toLowerCase().includes('inactivo')
				) {
					error = 'Organizador inactivo. Contactá al administrador.';
				} else {
					error = e.message || 'Error al iniciar sesión';
				}
				// Mapear details si vienen errores de validación
				if (e.details && typeof e.details === 'object') {
					const d = e.details as Record<string, unknown>;
					for (const k of Object.keys(d)) {
						const low = k.toLowerCase();
						if (low.includes('email')) fieldErrors.email = String((d[k] as string[])?.[0] ?? d[k]);
						if (low.includes('password'))
							fieldErrors.password = String((d[k] as string[])?.[0] ?? d[k]);
					}
				}
			} else if (e instanceof Error) {
				error = e.message || 'Error inesperado';
			} else {
				error = 'Error inesperado al iniciar sesión';
			}
		} finally {
			isSubmitting = false;
		}
	}
</script>

<svelte:head>
	<title>Ingresar — PremiaLive</title>
</svelte:head>

<div class="min-h-screen flex items-center justify-center px-4 py-10 sm:py-16 bg-paper">
	<!-- Decorative vertical line + subtle kanji watermark -->
	<div class="absolute inset-0 overflow-hidden pointer-events-none" aria-hidden="true">
		<div
			class="absolute top-0 left-[50%] -translate-x-1/2 w-[1px] h-[140px] bg-gradient-to-b from-transparent via-border to-transparent"
		></div>
		<div
			class="absolute -right-8 top-[18%] font-serif text-[220px] leading-none tracking-[-0.04em] text-ink/[0.035] select-none hidden lg:block"
		>
			活
		</div>
		<div
			class="absolute -left-6 bottom-[12%] font-serif text-[180px] leading-none tracking-[-0.04em] text-ink/[0.03] select-none hidden lg:block"
		>
			祭
		</div>
	</div>

	<div class="w-full max-w-[440px] relative">
		<!-- Brand header outside card -->
		<div class="text-center mb-8">
			<div class="inline-flex items-center gap-3">
				<span
					class="inline-flex h-10 w-10 items-center justify-center rounded-[12px] bg-ink text-paper font-serif text-[20px] font-bold tracking-tight shadow-[0_2px_12px_rgba(10,10,11,0.18)]"
					aria-hidden="true"
				>
					◈
				</span>
				<span class="font-serif text-[22px] font-semibold tracking-[-0.02em] text-ink"
					>PremiaLive</span
				>
				<span class="h-5 w-px bg-border mx-1"></span>
				<span class="text-[11px] font-medium tracking-[0.14em] uppercase text-stone">Panel</span>
			</div>
			<p class="mt-3 text-[13px] leading-5 text-stone max-w-[36ch] mx-auto">
				Acceso para organizadores y administración. Operación en vivo y gestión de eventos.
			</p>
		</div>

		<!-- Card -->
		<div
			class="bg-white rounded-[20px] border border-border shadow-[0_12px_48px_rgba(10,10,11,0.08),0_1px_3px_rgba(10,10,11,0.06)] overflow-hidden"
		>
			<!-- Vermillion top accent -->
			<div class="h-[3px] w-full bg-vermillion"></div>

			<div class="px-7 sm:px-9 py-8 sm:py-9">
				<div class="mb-7">
					<h1 class="font-serif text-[26px] font-semibold tracking-[-0.02em] leading-none text-ink">
						Ingresar
					</h1>
					<p class="mt-2 text-[13.5px] leading-5 text-stone">
						Usá las credenciales de tu organizador para continuar.
					</p>
				</div>

				{#if error}
					<div
						role="alert"
						class="mb-6 flex gap-3 rounded-[12px] border border-vermillion/20 bg-vermillion/[0.06] px-4 py-3.5 text-[13px] leading-5 text-ink"
					>
						<span class="mt-[1px] text-vermillion flex-shrink-0" aria-hidden="true">●</span>
						<span>{error}</span>
					</div>
				{/if}

				<form class="space-y-5" onsubmit={handleSubmit} novalidate>
					<!-- Email -->
					<div class="space-y-2">
						<label
							for="email"
							class="text-[12px] font-medium tracking-[0.06em] uppercase text-ink-muted"
						>
							Email
						</label>
						<input
							id="email"
							type="email"
							autocomplete="email"
							placeholder="organizador@ejemplo.com"
							bind:value={email}
							disabled={isSubmitting}
							class="w-full h-11 rounded-[12px] border bg-paper-soft px-4 text-[14px] text-ink placeholder:text-stone/70 outline-none transition focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 disabled:opacity-60 {fieldErrors.email
								? 'border-vermillion bg-vermillion/[0.03]'
								: 'border-border'}"
							aria-invalid={!!fieldErrors.email}
							aria-describedby={fieldErrors.email ? 'err-email' : undefined}
						/>
						{#if fieldErrors.email}
							<p id="err-email" class="text-[12px] leading-4 text-vermillion">
								{fieldErrors.email}
							</p>
						{/if}
					</div>

					<!-- Password -->
					<div class="space-y-2">
						<div class="flex items-center justify-between">
							<label
								for="password"
								class="text-[12px] font-medium tracking-[0.06em] uppercase text-ink-muted"
							>
								Password
							</label>
							<button
								type="button"
								onclick={() => (showPassword = !showPassword)}
								class="text-[12px] font-medium text-stone hover:text-ink transition underline-offset-4 hover:underline"
								aria-label={showPassword ? 'Ocultar password' : 'Mostrar password'}
							>
								{showPassword ? 'Ocultar' : 'Mostrar'}
							</button>
						</div>
						<div class="relative">
							<input
								id="password"
								type={showPassword ? 'text' : 'password'}
								autocomplete="current-password"
								placeholder="••••••••"
								bind:value={password}
								disabled={isSubmitting}
								class="w-full h-11 rounded-[12px] border bg-paper-soft px-4 pr-11 text-[14px] text-ink placeholder:text-stone/70 outline-none transition focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 disabled:opacity-60 {fieldErrors.password
									? 'border-vermillion bg-vermillion/[0.03]'
									: 'border-border'}"
								aria-invalid={!!fieldErrors.password}
								aria-describedby={fieldErrors.password ? 'err-password' : undefined}
							/>
							<span
								class="absolute right-3 top-1/2 -translate-y-1/2 text-stone/40 pointer-events-none"
								aria-hidden="true"
							>
								{#if showPassword}
									<svg
										width="18"
										height="18"
										viewBox="0 0 24 24"
										fill="none"
										stroke="currentColor"
										stroke-width="1.6"
										><path d="M1 12s4-7 11-7 11 7 11 7-4 7-11 7S1 12 1 12z" /><circle
											cx="12"
											cy="12"
											r="3.5"
										/></svg
									>
								{:else}
									<svg
										width="18"
										height="18"
										viewBox="0 0 24 24"
										fill="none"
										stroke="currentColor"
										stroke-width="1.6"
										><path d="M1 12s4-7 11-7 11 7 11 7-4 7-11 7S1 12 1 12z" /><circle
											cx="12"
											cy="12"
											r="3.5"
										/><path d="M3 3l18 18" /></svg
									>
								{/if}
							</span>
						</div>
						{#if fieldErrors.password}
							<p id="err-password" class="text-[12px] leading-4 text-vermillion">
								{fieldErrors.password}
							</p>
						{/if}
					</div>

					<button
						type="submit"
						disabled={isSubmitting}
						class="w-full h-11 rounded-[12px] bg-ink text-paper font-medium text-[14px] tracking-[-0.01em] shadow-[0_6px_18px_rgba(10,10,11,0.14)] hover:bg-ink-muted active:scale-[0.99] transition disabled:opacity-60 disabled:cursor-not-allowed inline-flex items-center justify-center gap-2 group"
					>
						{#if isSubmitting}
							<svg
								class="animate-spin h-4 w-4 text-paper/80"
								viewBox="0 0 24 24"
								fill="none"
								aria-hidden="true"
							>
								<circle
									class="opacity-30"
									cx="12"
									cy="12"
									r="10"
									stroke="currentColor"
									stroke-width="3"
								></circle>
								<path
									class="opacity-90"
									fill="currentColor"
									d="M4 12a8 8 0 018-8V0C5.373 0 0 5.373 0 12h4z"
								></path>
							</svg>
							<span>Ingresando…</span>
						{:else}
							<span>Ingresar al panel</span>
							<span
								class="inline-flex h-6 w-6 items-center justify-center rounded-full bg-white/10 group-hover:bg-white/15 transition text-[13px] leading-none"
								aria-hidden="true">→</span
							>
						{/if}
					</button>

					<p class="text-center text-[11px] tracking-[0.06em] uppercase text-stone/80">
						Acceso restringido a organizadores verificados
					</p>
				</form>
			</div>

			<!-- Footer subtle -->
			<div
				class="px-7 sm:px-9 py-4 bg-paper-soft border-t border-border flex items-center justify-between"
			>
				<span class="text-[11px] tracking-[0.08em] uppercase text-stone">es-AR · seguro</span>
				<span class="text-[11px] text-stone flex items-center gap-1.5">
					<span class="h-1.5 w-1.5 rounded-full bg-forest"></span>
					Conexión cifrada
				</span>
			</div>
		</div>

		<!-- Seed hint for local dev -->
		<div class="mt-6 text-center">
			<p class="text-[11px] leading-4 text-stone/70">
				Dev: <span class="font-mono text-ink-muted">organizador@test.com / Password123!</span> ·
				<span class="font-mono text-ink-muted">admin@livecontest.com / AdminPass123!</span>
			</p>
		</div>
	</div>
</div>

<style>
	/* Ensure font loading fallback */
</style>
