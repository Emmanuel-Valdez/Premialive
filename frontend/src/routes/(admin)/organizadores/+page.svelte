<script lang="ts">
	import { goto } from '$app/navigation';
	import { ApiError, apiFetch } from '../../../lib/api';
	import { auth } from '../../../lib/stores/auth.svelte';
	import { toast } from '../../../lib/stores/toast.svelte';
	import Modal from '../../../lib/components/Modal.svelte';
	import { normalizeOrganizador, type Organizador } from '../../../lib/utils/normalize';
	import { pagesToShow as pagesToShowUtil } from '../../../lib/utils/pagination';

	let items = $state<Organizador[]>([]);
	let total = $state(0);
	let page = $state(1);
	const pageSize = 10;
	let loading = $state(true);
	let fetchError = $state<string | null>(null);

	let buscarInput = $state('');
	let buscar = $state('');
	let debounceTimer: ReturnType<typeof setTimeout> | undefined = undefined;

	let totalPages = $derived(Math.max(1, Math.ceil(total / pageSize)));
	let rangeStart = $derived(total === 0 ? 0 : (page - 1) * pageSize + 1);
	let rangeEnd = $derived(Math.min(total, page * pageSize));

	// Local overrides for activo when backend DTO doesn't expose it
	let localActivo = $state<Record<number, boolean>>({});

	// Guard redirect for non-PlatformAdmin
	$effect(() => {
		if (typeof window === 'undefined') return;
		if (auth.isAuthenticated && !auth.isPlatformAdmin) {
			toast.error('Acceso denegado — solo PlatformAdmin puede gestionar organizadores.');
			const t = setTimeout(() => {
				// eslint-disable-next-line svelte/no-navigation-without-resolve
				goto('/admin/eventos').catch(() => {
					window.location.href = '/admin/eventos';
				});
			}, 900);
			return () => clearTimeout(t);
		}
	});

	// Debounce buscarInput -> buscar
	$effect(() => {
		const v = buscarInput;
		if (debounceTimer) clearTimeout(debounceTimer);
		debounceTimer = setTimeout(() => {
			const trimmed = v.trim();
			if (trimmed !== buscar) {
				buscar = trimmed;
				page = 1;
			}
		}, 300);
		return () => {
			if (debounceTimer) clearTimeout(debounceTimer);
		};
	});

	async function fetchList(currentPage: number, term: string): Promise<void> {
		if (!auth.isPlatformAdmin) {
			loading = false;
			return;
		}
		loading = true;
		fetchError = null;
		try {
			const params = new URLSearchParams();
			if (term) params.set('buscar', term);
			params.set('page', String(currentPage));
			params.set('pageSize', String(pageSize));
			const qs = params.toString();
			const path = `/api/organizadores${qs ? `?${qs}` : ''}`;
			const raw = await apiFetch<Record<string, unknown>>(path);

			// Normalize paginated shape: supports {items, total, page, pageSize} with any casing
			const itemsRaw = (raw['items'] ??
				raw['Items'] ??
				raw['data'] ??
				raw['Data'] ??
				[]) as unknown[];
			const totalRaw = (raw['total'] ?? raw['Total'] ?? 0) as number;
			const pageRaw = (raw['page'] ?? raw['Page'] ?? currentPage) as number;

			const normalized = (itemsRaw as Record<string, unknown>[]).map((r) =>
				normalizeOrganizador(r, localActivo)
			);

			items = normalized;
			total = Number(totalRaw ?? normalized.length);
			const p = Number(pageRaw);
			if (!Number.isNaN(p) && p !== currentPage) {
				page = p;
			}
		} catch (e) {
			if (e instanceof ApiError) {
				if (e.status === 403) {
					toast.error('Acceso denegado. Solo PlatformAdmin.');
					// eslint-disable-next-line svelte/no-navigation-without-resolve
					goto('/admin/eventos').catch(() => {
						window.location.href = '/admin/eventos';
					});
					return;
				}
				if (e.status === 401) {
					// apiFetch already handles logout+redirect
					return;
				}
				fetchError = e.message;
				toast.error(e.message);
			} else {
				const msg = e instanceof Error ? e.message : 'Error inesperado';
				fetchError = msg;
				toast.error(msg);
			}
		} finally {
			loading = false;
		}
	}

	// Fetch on mount and when page/buscar change (and isPlatformAdmin true)
	$effect(() => {
		// track dependencies
		const p = page;
		const b = buscar;
		const isAdmin = auth.isPlatformAdmin;
		const authed = auth.isAuthenticated;
		if (typeof window === 'undefined') return;
		if (!authed) return;
		if (!isAdmin) return;
		void fetchList(p, b);
	});

	// Also trigger initial load after auth sync (microtask)
	$effect(() => {
		void auth.token;
		if (typeof window === 'undefined') return;
		if (auth.isAuthenticated && auth.isPlatformAdmin && items.length === 0 && loading) {
			// initial fetch already handled above, this ensures first load
		}
	});

	function goToPage(n: number): void {
		const clamped = Math.max(1, Math.min(totalPages, n));
		if (clamped !== page) page = clamped;
	}

	function pagesToShow(): number[] {
		return pagesToShowUtil(page, totalPages);
	}

	// --- Create modal state ---
	let showCreate = $state(false);
	let createForm = $state({
		nombre: '',
		slug: '',
		email: '',
		password: '',
		contacto: ''
	});
	let createErrors = $state<Record<string, string>>({});
	let createSubmitting = $state(false);

	function resetCreate(): void {
		createForm = { nombre: '', slug: '', email: '', password: '', contacto: '' };
		createErrors = {};
		createSubmitting = false;
	}

	function openCreate(): void {
		resetCreate();
		showCreate = true;
	}

	function closeCreate(): void {
		if (createSubmitting) return;
		showCreate = false;
		resetCreate();
	}

	function validateCreate(): boolean {
		const errs: Record<string, string> = {};
		if (!createForm.nombre.trim()) errs.nombre = 'El nombre es requerido';
		const slugVal = createForm.slug.trim().toLowerCase();
		if (!slugVal) errs.slug = 'El slug es requerido';
		else if (!/^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(slugVal))
			errs.slug = 'Solo minúsculas, números y guiones (ej: ukiyo-studio)';
		if (!createForm.email.trim()) errs.email = 'El email es requerido';
		else if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(createForm.email.trim()))
			errs.email = 'Formato de email inválido';
		if (!createForm.password) errs.password = 'La password es requerida';
		else if (createForm.password.length < 8) errs.password = 'Mínimo 8 caracteres';
		else if (!/(?=.*[A-Za-z])(?=.*\d)/.test(createForm.password))
			errs.password = 'Debe incluir letras y números';
		createErrors = errs;
		return Object.keys(errs).length === 0;
	}

	function handleSlugInputCreate(e: Event): void {
		const target = e.target as HTMLInputElement;
		const lower = target.value.toLowerCase().replace(/\s+/g, '-');
		createForm.slug = lower;
		target.value = lower;
	}

	async function submitCreate(event: SubmitEvent): Promise<void> {
		event.preventDefault();
		if (!validateCreate()) return;
		createSubmitting = true;
		createErrors = {};
		try {
			const slugLower = createForm.slug.trim().toLowerCase();
			const emailLower = createForm.email.trim().toLowerCase();
			const nombreTrim = createForm.nombre.trim();
			const contactoTrim = createForm.contacto.trim();
			// Send both snake and Pascal for compatibility
			const body: Record<string, unknown> = {
				nombre: nombreTrim,
				Nombre: nombreTrim,
				slug: slugLower,
				Slug: slugLower,
				email: emailLower,
				Email: emailLower,
				password: createForm.password,
				Password: createForm.password
			};
			if (contactoTrim) {
				body['contactoTelefono'] = contactoTrim;
				body['ContactoTelefono'] = contactoTrim;
				body['contacto_telefono'] = contactoTrim;
				body['contacto'] = contactoTrim;
			}
			await apiFetch('/api/auth/registro', {
				method: 'POST',
				body: JSON.stringify(body)
			});
			toast.success(`Organizador "${nombreTrim}" creado — ${emailLower}`);
			showCreate = false;
			resetCreate();
			// Reset to first page to show new item (sorted by Id asc, new is last, but we want feedback)
			// Keep current filter; fetch will show it if fits, else go to page 1 and clear buscar if needed
			// Simplify: go to page 1 and clear search to ensure visibility
			if (buscar) {
				buscarInput = '';
				buscar = '';
			}
			page = 1;
			await fetchList(1, '');
			// Also if totalPages increased, show last page hint
		} catch (e) {
			if (e instanceof ApiError) {
				if (e.status === 409) {
					const code = String(e.code ?? '').toLowerCase();
					const msgLower = e.message.toLowerCase();
					if (code.includes('slug') || msgLower.includes('slug')) {
						createErrors.slug = 'Slug ya existe';
						createErrors = { ...createErrors };
						toast.error('Slug ya existe — elegí otro');
						createSubmitting = false;
						return;
					}
					if (code.includes('email') || msgLower.includes('email')) {
						createErrors.email = 'Email ya existe';
						createErrors = { ...createErrors };
						toast.error('Email ya existe');
						createSubmitting = false;
						return;
					}
					// generic 409
					toast.error(e.message);
				} else if (e.status === 400 && e.details && typeof e.details === 'object') {
					const d = e.details as Record<string, unknown>;
					for (const [k, v] of Object.entries(d)) {
						const msg = Array.isArray(v) ? String((v as unknown[])[0] ?? v) : String(v);
						const low = k.toLowerCase();
						if (low.includes('nombre')) createErrors.nombre = msg;
						else if (low.includes('slug')) createErrors.slug = msg;
						else if (low.includes('email')) createErrors.email = msg;
						else if (low.includes('password')) createErrors.password = msg;
						else if (low.includes('contacto')) createErrors.contacto = msg;
						else {
							// unknown field
						}
					}
					createErrors = { ...createErrors };
					toast.error(e.message || 'Datos inválidos');
				} else {
					toast.error(e.message);
				}
			} else {
				toast.error(e instanceof Error ? e.message : 'Error al crear organizador');
			}
		} finally {
			createSubmitting = false;
		}
	}

	// --- Edit modal ---
	let showEdit = $state(false);
	let editingOrg = $state<Organizador | null>(null);
	let editForm = $state({
		nombre: '',
		slug: '',
		email: '',
		contacto: ''
	});
	let editErrors = $state<Record<string, string>>({});
	let editSubmitting = $state(false);

	function openEdit(org: Organizador): void {
		editingOrg = org;
		editForm = {
			nombre: org.nombre,
			slug: org.slug,
			email: org.email,
			contacto: org.contacto ?? ''
		};
		editErrors = {};
		showEdit = true;
	}

	function closeEdit(): void {
		if (editSubmitting) return;
		showEdit = false;
		editingOrg = null;
		editErrors = {};
	}

	function handleSlugInputEdit(e: Event): void {
		const target = e.target as HTMLInputElement;
		const lower = target.value.toLowerCase().replace(/\s+/g, '-');
		editForm.slug = lower;
		target.value = lower;
	}

	function validateEdit(): boolean {
		const errs: Record<string, string> = {};
		if (!editForm.nombre.trim()) errs.nombre = 'El nombre es requerido';
		const slugVal = editForm.slug.trim().toLowerCase();
		if (!slugVal) errs.slug = 'El slug es requerido';
		else if (!/^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(slugVal))
			errs.slug = 'Solo minúsculas, números y guiones';
		if (!editForm.email.trim()) errs.email = 'El email es requerido';
		else if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(editForm.email.trim()))
			errs.email = 'Formato de email inválido';
		editErrors = errs;
		return Object.keys(errs).length === 0;
	}

	async function submitEdit(event: SubmitEvent): Promise<void> {
		event.preventDefault();
		if (!editingOrg) return;
		if (!validateEdit()) return;
		editSubmitting = true;
		editErrors = {};
		try {
			const slugLower = editForm.slug.trim().toLowerCase();
			const emailLower = editForm.email.trim().toLowerCase();
			const nombreTrim = editForm.nombre.trim();
			const contactoTrim = editForm.contacto.trim();
			const body: Record<string, unknown> = {
				nombre: nombreTrim,
				Nombre: nombreTrim,
				slug: slugLower,
				Slug: slugLower,
				contactoEmail: emailLower,
				ContactoEmail: emailLower,
				contacto_email: emailLower,
				email: emailLower,
				Email: emailLower
			};
			// contacto telefono optional
			if (contactoTrim) {
				body['contactoTelefono'] = contactoTrim;
				body['ContactoTelefono'] = contactoTrim;
				body['contacto_telefono'] = contactoTrim;
				body['contacto'] = contactoTrim;
			} else {
				body['contactoTelefono'] = null;
				body['ContactoTelefono'] = null;
				body['contacto_telefono'] = null;
			}
			await apiFetch(`/api/organizadores/${editingOrg.id}`, {
				method: 'PUT',
				body: JSON.stringify(body)
			});
			toast.success('Organizador actualizado');
			showEdit = false;
			editingOrg = null;
			await fetchList(page, buscar);
		} catch (e) {
			if (e instanceof ApiError) {
				if (e.status === 409) {
					const code = String(e.code ?? '').toLowerCase();
					const msgLower = e.message.toLowerCase();
					if (code.includes('slug') || msgLower.includes('slug')) {
						editErrors.slug = 'Slug ya existe';
						editErrors = { ...editErrors };
						toast.error('Slug ya existe');
						editSubmitting = false;
						return;
					}
					toast.error(e.message);
				} else if (e.status === 400 && e.details && typeof e.details === 'object') {
					const d = e.details as Record<string, unknown>;
					for (const [k, v] of Object.entries(d)) {
						const msg = Array.isArray(v) ? String((v as unknown[])[0] ?? v) : String(v);
						const low = k.toLowerCase();
						if (low.includes('nombre')) editErrors.nombre = msg;
						else if (low.includes('slug')) editErrors.slug = msg;
						else if (low.includes('email') || low.includes('contacto')) editErrors.email = msg;
						else if (low.includes('contacto')) editErrors.contacto = msg;
					}
					editErrors = { ...editErrors };
					toast.error(e.message || 'Datos inválidos');
				} else if (e.status === 404) {
					toast.error('Organizador no encontrado');
				} else {
					toast.error(e.message);
				}
			} else {
				toast.error(e instanceof Error ? e.message : 'Error al actualizar');
			}
		} finally {
			editSubmitting = false;
		}
	}

	// --- Toggle activo ---
	let confirmActivoOpen = $state(false);
	let pendingActivoOrg = $state<Organizador | null>(null);
	let pendingActivoValue = $state<boolean | null>(null);
	let toggleSubmitting = $state(false);

	function openActivoConfirm(org: Organizador): void {
		pendingActivoOrg = org;
		pendingActivoValue = !org.activo;
		confirmActivoOpen = true;
	}

	function closeActivoConfirm(): void {
		if (toggleSubmitting) return;
		confirmActivoOpen = false;
		pendingActivoOrg = null;
		pendingActivoValue = null;
	}

	async function confirmToggleActivo(): Promise<void> {
		if (!pendingActivoOrg || pendingActivoValue === null) return;
		toggleSubmitting = true;
		try {
			const body: Record<string, unknown> = {
				activo: pendingActivoValue,
				Activo: pendingActivoValue
			};
			await apiFetch(`/api/organizadores/${pendingActivoOrg.id}/activo`, {
				method: 'PATCH',
				body: JSON.stringify(body)
			});
			// Local override + optimistic update
			localActivo[pendingActivoOrg.id] = pendingActivoValue;
			localActivo = { ...localActivo };
			items = items.map((o) =>
				o.id === pendingActivoOrg!.id ? { ...o, activo: pendingActivoValue! } : o
			);
			toast.success(
				pendingActivoValue
					? 'Organizador reactivado'
					: 'Organizador desactivado — no podrá iniciar sesión'
			);
			confirmActivoOpen = false;
			pendingActivoOrg = null;
			pendingActivoValue = null;
			await fetchList(page, buscar);
		} catch (e) {
			if (e instanceof ApiError) {
				if (e.status === 404) toast.error('Organizador no encontrado');
				else toast.error(e.message);
			} else {
				toast.error(e instanceof Error ? e.message : 'Error al cambiar estado');
			}
		} finally {
			toggleSubmitting = false;
		}
	}

	function handleBackdropCreate(e: MouseEvent): void {
		if (e.target === e.currentTarget) closeCreate();
	}
	function handleBackdropEdit(e: MouseEvent): void {
		if (e.target === e.currentTarget) closeEdit();
	}
	function handleKeyCreate(e: KeyboardEvent): void {
		if (e.key === 'Escape') closeCreate();
	}
	function handleKeyEdit(e: KeyboardEvent): void {
		if (e.key === 'Escape') closeEdit();
	}
</script>

<svelte:head>
	<title>Organizadores — PremiaLive</title>
</svelte:head>

{#if !auth.isAuthenticated}
	<div class="flex items-center justify-center py-20">
		<p class="text-sm text-stone">Redirigiendo a login…</p>
	</div>
{:else if !auth.isPlatformAdmin}
	<div class="max-w-3xl mx-auto">
		<div
			class="rounded-[18px] border border-vermillion/20 bg-white overflow-hidden shadow-[0_8px_28px_rgba(10,10,11,0.06)]"
		>
			<div class="h-[3px] w-full bg-vermillion"></div>
			<div class="px-7 py-10 text-center">
				<div
					class="mx-auto mb-4 inline-flex h-12 w-12 items-center justify-center rounded-full bg-vermillion/10 border border-vermillion/20 text-vermillion text-[18px]"
					aria-hidden="true"
				>
					⛔
				</div>
				<h1 class="font-serif text-[22px] font-semibold tracking-[-0.015em] text-ink">
					403 — Acceso denegado
				</h1>
				<p class="mt-2 text-[13.5px] leading-6 text-stone max-w-[42ch] mx-auto">
					Solo usuarios con rol <span class="font-medium text-ink">PlatformAdmin</span> pueden
					gestionar organizadores. Tu sesión actual es
					<span class="font-mono text-[12px] bg-paper px-1.5 py-1 rounded border border-border"
						>{auth.role ?? '—'}</span
					>.
				</p>
				<div class="mt-7 flex justify-center">
					<button
						type="button"
						onclick={() => goto('/admin/eventos')}
						class="h-10 rounded-[12px] bg-ink text-paper px-5 text-[13px] font-medium hover:bg-ink-muted transition inline-flex items-center gap-2"
					>
						<span aria-hidden="true">←</span> Volver a Eventos
					</button>
				</div>
			</div>
		</div>
	</div>
{:else}
	<!-- Header -->
	<div class="mb-6 sm:mb-8">
		<div class="flex flex-wrap items-start justify-between gap-4">
			<div>
				<div class="flex items-center gap-3">
					<span
						class="inline-flex h-8 w-8 items-center justify-center rounded-[10px] bg-ink text-paper font-serif text-[14px] font-bold"
						aria-hidden="true">⬡</span
					>
					<h1 class="font-serif text-[28px] font-semibold tracking-[-0.02em] text-ink leading-none">
						Organizadores
					</h1>
					<span
						class="hidden sm:inline-flex items-center rounded-full bg-indigo-soft border border-indigo/10 px-2.5 py-1 text-[11px] tracking-[0.08em] uppercase font-medium text-indigo"
						>PlatformAdmin</span
					>
				</div>
				<p class="mt-2 text-[13.5px] leading-5 text-stone max-w-[54ch]">
					Gestión multi-tenant — listado paginado con búsqueda, creación vía
					<span class="font-mono text-[12px] bg-white border border-border px-1.5 py-0.5 rounded"
						>POST /api/auth/registro</span
					>
					y control de acceso. Solo visibles para PlatformAdmin.
				</p>
			</div>
			<button
				type="button"
				onclick={openCreate}
				class="inline-flex items-center gap-2 h-10 rounded-[12px] bg-vermillion text-white px-5 text-[13.5px] font-medium shadow-[0_4px_14px_rgba(232,74,58,0.28)] hover:bg-vermillion-dark active:scale-[0.98] transition"
			>
				<span class="text-[16px] leading-none" aria-hidden="true">＋</span>
				Nuevo organizador
			</button>
		</div>
		<div class="mt-4 h-px w-full bg-gradient-to-r from-border via-border to-transparent"></div>
	</div>

	<!-- Toolbar: search + meta -->
	<div class="mb-4 flex flex-col sm:flex-row gap-3 sm:items-center sm:justify-between">
		<div class="relative flex-1 max-w-[420px]">
			<span
				class="absolute left-3 top-1/2 -translate-y-1/2 text-stone/60 pointer-events-none"
				aria-hidden="true"
			>
				<svg
					width="16"
					height="16"
					viewBox="0 0 24 24"
					fill="none"
					stroke="currentColor"
					stroke-width="1.7"><circle cx="11" cy="11" r="7" /><path d="M16.5 16.5L21 21" /></svg
				>
			</span>
			<input
				type="search"
				placeholder="Buscar por nombre o slug…"
				bind:value={buscarInput}
				class="w-full h-10 rounded-[12px] border border-border bg-white pl-9 pr-9 text-[13.5px] text-ink placeholder:text-stone/60 outline-none focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 transition"
				aria-label="Buscar organizadores"
			/>
			{#if buscarInput}
				<button
					type="button"
					onclick={() => {
						buscarInput = '';
					}}
					class="absolute right-2 top-1/2 -translate-y-1/2 h-7 w-7 inline-flex items-center justify-center rounded-full bg-paper border border-border text-stone hover:text-ink hover:bg-white transition"
					aria-label="Limpiar búsqueda"
				>
					<svg
						width="12"
						height="12"
						viewBox="0 0 24 24"
						fill="none"
						stroke="currentColor"
						stroke-width="1.8"><path d="M6 6l12 12M18 6L6 18" /></svg
					>
				</button>
			{/if}
		</div>
		<div class="flex items-center gap-3 text-[12px]">
			<span
				class="inline-flex items-center gap-2 rounded-full bg-white border border-border px-3 py-1.5 text-stone"
			>
				<span class="h-1.5 w-1.5 rounded-full bg-forest"></span>
				Total: <span class="font-medium text-ink">{total}</span>
				{#if buscar}
					<span class="text-stone/60">· filtrado por “{buscar}”</span>
				{/if}
			</span>
			<span class="hidden sm:inline text-stone/60">10 por página</span>
		</div>
	</div>

	<!-- Card / Table -->
	<div
		class="rounded-[18px] border border-border bg-white overflow-hidden shadow-[0_4px_20px_rgba(10,10,11,0.04)]"
	>
		<div class="h-[3px] w-full bg-ink"></div>

		{#if loading}
			<!-- Skeleton -->
			<div class="p-4 sm:p-6 space-y-4 animate-pulse">
				<div class="hidden sm:grid grid-cols-[1.4fr_1fr_1.6fr_110px_160px] gap-3 px-3">
					<div class="h-3 bg-border/60 rounded w-20"></div>
					<div class="h-3 bg-border/60 rounded w-12"></div>
					<div class="h-3 bg-border/60 rounded w-24"></div>
					<div class="h-3 bg-border/60 rounded w-16"></div>
					<div class="h-3 bg-border/60 rounded w-20 ml-auto"></div>
				</div>
				<div class="space-y-3">
					{#each Array(5) as _, i (i)}
						<div
							class="h-[56px] rounded-[12px] border border-border/60 bg-paper-soft/50 flex items-center gap-4 px-4"
						>
							<div class="h-9 w-9 rounded-full bg-border/40"></div>
							<div class="flex-1 space-y-2">
								<div class="h-3 bg-border/50 rounded w-28"></div>
								<div class="h-2.5 bg-border/30 rounded w-20"></div>
							</div>
							<div class="hidden sm:block h-3 bg-border/40 rounded w-20"></div>
							<div class="hidden sm:block h-3 bg-border/40 rounded w-32"></div>
							<div class="h-6 bg-border/40 rounded-full w-16"></div>
							<div class="h-8 bg-border/30 rounded-[10px] w-24"></div>
						</div>
					{/each}
				</div>
				<div class="flex justify-between items-center pt-2">
					<div class="h-3 bg-border/40 rounded w-32"></div>
					<div class="flex gap-2">
						<div class="h-8 w-8 bg-border/40 rounded-[10px]"></div>
						<div class="h-8 w-8 bg-border/40 rounded-[10px]"></div>
						<div class="h-8 w-8 bg-border/40 rounded-[10px]"></div>
					</div>
				</div>
			</div>
		{:else if fetchError}
			<div class="px-6 py-10 text-center">
				<div
					class="mx-auto inline-flex h-10 w-10 items-center justify-center rounded-full bg-vermillion/10 text-vermillion border border-vermillion/20 mb-3"
					aria-hidden="true"
				>
					!
				</div>
				<p class="text-[13.5px] font-medium text-ink">Error al cargar</p>
				<p class="mt-1 text-[13px] text-stone max-w-[40ch] mx-auto">{fetchError}</p>
				<button
					type="button"
					onclick={() => fetchList(page, buscar)}
					class="mt-4 h-9 rounded-[12px] border border-border bg-white px-4 text-[13px] font-medium text-ink hover:bg-paper-soft transition"
				>
					Reintentar
				</button>
			</div>
		{:else if items.length === 0}
			<div class="px-6 py-12 sm:py-14 text-center">
				<div class="mx-auto max-w-[420px]">
					<div
						class="mx-auto inline-flex h-14 w-14 items-center justify-center rounded-[16px] bg-paper border border-border text-ink/40 text-[20px] mb-4"
						aria-hidden="true"
					>
						⬡
					</div>
					<h3 class="font-serif text-[18px] font-semibold tracking-[-0.015em] text-ink">
						No hay organizadores
					</h3>
					<p class="mt-1.5 text-[13.5px] leading-5 text-stone">
						{#if buscar}
							No se encontraron resultados para “<span class="font-medium text-ink">{buscar}</span
							>”. Probá con otro término o limpiá el filtro.
						{:else}
							Aún no hay organizadores registrados. Creá el primero para comenzar.
						{/if}
					</p>
					<div class="mt-6 flex justify-center gap-3">
						{#if buscar}
							<button
								type="button"
								onclick={() => {
									buscarInput = '';
								}}
								class="h-10 rounded-[12px] border border-border bg-white px-5 text-[13px] font-medium text-ink hover:bg-paper-soft transition"
							>
								Limpiar búsqueda
							</button>
						{/if}
						<button
							type="button"
							onclick={openCreate}
							class="h-10 rounded-[12px] bg-ink text-paper px-5 text-[13px] font-medium hover:bg-ink-muted transition inline-flex items-center gap-2"
						>
							<span aria-hidden="true">＋</span> Crear organizador
						</button>
					</div>
				</div>
			</div>
		{:else}
			<!-- Table header (desktop) -->
			<div
				class="hidden sm:grid grid-cols-[1.5fr_1fr_1.7fr_110px_170px] gap-0 bg-paper-soft border-b border-border text-[11px] tracking-[0.08em] uppercase font-medium text-stone"
			>
				<div class="px-5 py-3">Nombre</div>
				<div class="px-3 py-3">Slug</div>
				<div class="px-3 py-3">Email</div>
				<div class="px-3 py-3 text-center">Estado</div>
				<div class="px-5 py-3 text-right">Acciones</div>
			</div>

			<!-- Rows -->
			<ul class="divide-y divide-border/70" role="list" aria-label="Organizadores">
				{#each items as org (org.id)}
					<li
						class="group grid grid-cols-1 sm:grid-cols-[1.5fr_1fr_1.7fr_110px_170px] gap-2 sm:gap-0 px-4 sm:px-0 py-4 sm:py-0 items-start sm:items-center hover:bg-paper-soft/60 transition"
					>
						<!-- Nombre -->
						<div class="flex items-center gap-3 sm:px-5 sm:py-4 min-w-0">
							<span
								class="hidden sm:inline-flex h-9 w-9 items-center justify-center rounded-full bg-ink text-paper text-[13px] font-semibold flex-shrink-0"
								aria-hidden="true"
							>
								{org.nombre.charAt(0).toUpperCase()}
							</span>
							<div class="min-w-0 flex-1">
								<p
									class="text-[13.5px] font-medium leading-4 tracking-[-0.01em] text-ink truncate"
									title={org.nombre}
								>
									{org.nombre}
								</p>
								<p class="sm:hidden mt-1 text-[12px] leading-4 text-stone font-mono truncate">
									/{org.slug}
								</p>
								<p class="sm:hidden text-[12px] leading-4 text-stone truncate">{org.email}</p>
								{#if org.contacto}
									<p class="hidden sm:block text-[11px] leading-3 text-stone/70 truncate mt-0.5">
										{org.contacto}
									</p>
								{/if}
								<div class="sm:hidden mt-2 flex items-center gap-2">
									<span
										class="inline-flex items-center gap-1.5 rounded-full border px-2.5 py-1 text-[11px] font-medium tracking-[0.02em] {org.activo
											? 'bg-forest/[0.08] border-forest/20 text-forest'
											: 'bg-vermillion/[0.08] border-vermillion/20 text-vermillion'}"
									>
										<span
											class="h-1.5 w-1.5 rounded-full {org.activo ? 'bg-forest' : 'bg-vermillion'}"
										></span>
										{org.activo ? 'Activo' : 'Inactivo'}
									</span>
									<span class="text-[11px] text-stone/60">· #{org.id}</span>
								</div>
							</div>
						</div>

						<!-- Slug (desktop) -->
						<div class="hidden sm:block px-3 py-4 min-w-0">
							<span
								class="inline-flex max-w-full items-center rounded-full bg-white border border-border px-2.5 py-1 text-[12px] font-mono tracking-[-0.01em] text-ink-muted truncate"
								title={org.slug}
							>
								/{org.slug}
							</span>
						</div>

						<!-- Email (desktop) -->
						<div class="hidden sm:block px-3 py-4 min-w-0">
							<p class="text-[13px] leading-4 text-ink truncate" title={org.email}>{org.email}</p>
							{#if org.contacto}
								<p class="text-[11px] text-stone truncate">{org.contacto}</p>
							{/if}
						</div>

						<!-- Activo badge -->
						<div class="hidden sm:flex px-3 py-4 justify-center">
							<span
								class="inline-flex items-center gap-1.5 rounded-full border px-2.5 py-1 text-[11px] font-medium tracking-[0.02em] {org.activo
									? 'bg-forest/[0.08] border-forest/20 text-forest'
									: 'bg-vermillion/[0.08] border-vermillion/20 text-vermillion'}"
							>
								<span class="h-1.5 w-1.5 rounded-full {org.activo ? 'bg-forest' : 'bg-vermillion'}"
								></span>
								{org.activo ? 'Activo' : 'Inactivo'}
							</span>
						</div>

						<!-- Actions -->
						<div class="flex sm:justify-end items-center gap-1.5 sm:px-5 sm:py-4 w-full sm:w-auto">
							<button
								type="button"
								onclick={() => openEdit(org)}
								class="flex-1 sm:flex-none inline-flex items-center justify-center gap-1.5 h-8 rounded-[10px] border border-border bg-white px-3 text-[12.5px] font-medium text-ink hover:bg-paper-soft hover:border-ink/10 transition"
								aria-label={`Editar ${org.nombre}`}
							>
								<svg
									width="13"
									height="13"
									viewBox="0 0 24 24"
									fill="none"
									stroke="currentColor"
									stroke-width="1.7"
									aria-hidden="true"
									><path d="M12 20h9" /><path
										d="M16.5 3.5a2.12 2.12 0 0 1 3 3L7 19l-4 1 1-4z"
									/></svg
								>
								<span>Editar</span>
							</button>
							<button
								type="button"
								onclick={() => openActivoConfirm(org)}
								class="flex-1 sm:flex-none inline-flex items-center justify-center h-8 rounded-[10px] px-3 text-[12.5px] font-medium border transition
									{org.activo
									? 'bg-white border-border text-vermillion hover:bg-vermillion/[0.06] hover:border-vermillion/20'
									: 'bg-white border-forest/20 text-forest hover:bg-forest/[0.06]'}"
								aria-label={org.activo ? `Desactivar ${org.nombre}` : `Reactivar ${org.nombre}`}
							>
								{org.activo ? 'Desactivar' : 'Reactivar'}
							</button>
						</div>
					</li>
				{/each}
			</ul>

			<!-- Paginator -->
			<div
				class="flex flex-col sm:flex-row gap-3 sm:items-center justify-between px-4 sm:px-5 py-4 bg-paper-soft/50 border-t border-border"
			>
				<p class="text-[12px] leading-4 text-stone order-2 sm:order-1">
					Mostrando <span class="font-medium text-ink">{rangeStart}–{rangeEnd}</span> de
					<span class="font-medium text-ink">{total}</span>
					{#if buscar}
						<span class="text-stone/70">· filtro “{buscar}”</span>
					{/if}
				</p>

				<div class="flex items-center gap-1.5 order-1 sm:order-2 self-center sm:self-auto">
					<button
						type="button"
						onclick={() => goToPage(page - 1)}
						disabled={page <= 1 || loading}
						class="h-8 w-8 inline-flex items-center justify-center rounded-[10px] border bg-white text-ink hover:bg-paper-soft disabled:opacity-40 disabled:cursor-not-allowed transition border-border"
						aria-label="Página anterior"
					>
						<svg
							width="14"
							height="14"
							viewBox="0 0 24 24"
							fill="none"
							stroke="currentColor"
							stroke-width="1.8"
							aria-hidden="true"><path d="M15 18l-6-6 6-6" /></svg
						>
					</button>

					<div class="flex items-center gap-1">
						{#each pagesToShow() as p (p === -1 ? `ellipsis-${Math.random()}` : p)}
							{#if p === -1}
								<span class="px-1 text-stone/50 text-[13px]" aria-hidden="true">…</span>
							{:else}
								<button
									type="button"
									onclick={() => goToPage(p)}
									class="h-8 min-w-8 px-2 inline-flex items-center justify-center rounded-[10px] border text-[12.5px] font-medium transition
										{p === page
										? 'bg-ink text-paper border-ink shadow-[0_2px_8px_rgba(10,10,11,0.12)]'
										: 'bg-white border-border text-ink hover:bg-paper-soft'}"
									aria-label={`Ir a página ${p}`}
									aria-current={p === page ? 'page' : undefined}
								>
									{p}
								</button>
							{/if}
						{/each}
					</div>

					<button
						type="button"
						onclick={() => goToPage(page + 1)}
						disabled={page >= totalPages || loading}
						class="h-8 w-8 inline-flex items-center justify-center rounded-[10px] border bg-white text-ink hover:bg-paper-soft disabled:opacity-40 disabled:cursor-not-allowed transition border-border"
						aria-label="Página siguiente"
					>
						<svg
							width="14"
							height="14"
							viewBox="0 0 24 24"
							fill="none"
							stroke="currentColor"
							stroke-width="1.8"
							aria-hidden="true"><path d="M9 6l6 6-6 6" /></svg
						>
					</button>
				</div>
			</div>
		{/if}
	</div>

	<p class="mt-3 text-[11px] leading-4 text-stone/70 flex items-center gap-2">
		<span class="h-1 w-1 rounded-full bg-stone/40"></span>
		Paginado 10 por página ·
		<span class="font-mono bg-white border border-border px-1 py-0.5 rounded text-[10px]"
			>GET /api/organizadores?buscar=&page=&pageSize=10</span
		>
		<span class="hidden sm:inline">· búsqueda con debounce 300 ms</span>
	</p>

	<!-- Create Modal -->
	{#if showCreate}
		<!-- svelte-ignore a11y_click_events_have_key_events -->
		<!-- svelte-ignore a11y_no_static_element_interactions -->
		<div
			class="fixed inset-0 z-[70] flex items-center justify-center p-4"
			role="dialog"
			aria-modal="true"
			aria-labelledby="create-title"
			tabindex="-1"
			onclick={handleBackdropCreate}
			onkeydown={handleKeyCreate}
		>
			<button
				type="button"
				class="absolute inset-0 bg-ink/60 backdrop-blur-[2px]"
				onclick={closeCreate}
				aria-label="Cerrar modal"
				tabindex="-1"
			></button>

			<div
				class="relative w-full max-w-[520px] max-h-[90vh] overflow-auto rounded-[18px] bg-white border border-border shadow-[0_20px_60px_rgba(10,10,11,0.22)]"
			>
				<div class="h-[3px] w-full bg-vermillion"></div>
				<div class="px-6 sm:px-7 py-6 sm:py-7">
					<div class="flex items-start justify-between gap-4">
						<div>
							<h2
								id="create-title"
								class="font-serif text-[20px] font-semibold tracking-[-0.015em] text-ink"
							>
								Nuevo organizador
							</h2>
							<p class="mt-1 text-[13px] leading-5 text-stone">
								Crea vía <span
									class="font-mono text-[11px] bg-paper border border-border px-1.5 py-0.5 rounded"
									>POST /api/auth/registro</span
								> · slug único requerido.
							</p>
						</div>
						<button
							type="button"
							onclick={closeCreate}
							class="h-8 w-8 inline-flex items-center justify-center rounded-full border border-border bg-white text-stone hover:text-ink hover:bg-paper-soft transition flex-shrink-0"
							aria-label="Cerrar"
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

					<form class="mt-6 space-y-4" onsubmit={submitCreate} novalidate>
						<div class="space-y-1.5">
							<label
								for="create-nombre"
								class="text-[12px] font-medium tracking-[0.06em] uppercase text-ink-muted"
								>Nombre *</label
							>
							<input
								id="create-nombre"
								type="text"
								placeholder="Ukiyo Studio"
								bind:value={createForm.nombre}
								disabled={createSubmitting}
								class="w-full h-10 rounded-[12px] border bg-paper-soft px-3.5 text-[14px] text-ink placeholder:text-stone/60 outline-none focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 disabled:opacity-60 transition {createErrors.nombre
									? 'border-vermillion bg-vermillion/[0.03]'
									: 'border-border'}"
								aria-invalid={!!createErrors.nombre}
								aria-describedby={createErrors.nombre ? 'err-create-nombre' : undefined}
							/>
							{#if createErrors.nombre}
								<p id="err-create-nombre" class="text-[12px] leading-4 text-vermillion">
									{createErrors.nombre}
								</p>
							{/if}
						</div>

						<div class="space-y-1.5">
							<label
								for="create-slug"
								class="text-[12px] font-medium tracking-[0.06em] uppercase text-ink-muted"
								>Slug *</label
							>
							<div class="relative">
								<span
									class="absolute left-3 top-1/2 -translate-y-1/2 text-stone/50 text-[13px] font-mono pointer-events-none"
									>/</span
								>
								<input
									id="create-slug"
									type="text"
									placeholder="ukiyo-studio"
									value={createForm.slug}
									oninput={handleSlugInputCreate}
									disabled={createSubmitting}
									class="w-full h-10 rounded-[12px] border bg-paper-soft pl-7 pr-3.5 text-[14px] font-mono tracking-[-0.01em] text-ink placeholder:text-stone/60 outline-none focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 disabled:opacity-60 transition {createErrors.slug
										? 'border-vermillion bg-vermillion/[0.03]'
										: 'border-border'}"
									aria-invalid={!!createErrors.slug}
									aria-describedby={createErrors.slug ? 'err-create-slug' : undefined}
									autocomplete="off"
									spellcheck="false"
								/>
							</div>
							<p class="text-[11px] leading-3 text-stone/70">
								Solo minúsculas, números y guiones. Ej: <span
									class="font-mono bg-paper border border-border px-1 rounded">demo</span
								>
							</p>
							{#if createErrors.slug}
								<p id="err-create-slug" class="text-[12px] leading-4 text-vermillion">
									{createErrors.slug}
								</p>
							{/if}
						</div>

						<div class="space-y-1.5">
							<label
								for="create-email"
								class="text-[12px] font-medium tracking-[0.06em] uppercase text-ink-muted"
								>Email *</label
							>
							<input
								id="create-email"
								type="email"
								placeholder="hola@ukiyo.test"
								bind:value={createForm.email}
								disabled={createSubmitting}
								class="w-full h-10 rounded-[12px] border bg-paper-soft px-3.5 text-[14px] text-ink placeholder:text-stone/60 outline-none focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 disabled:opacity-60 transition {createErrors.email
									? 'border-vermillion bg-vermillion/[0.03]'
									: 'border-border'}"
								aria-invalid={!!createErrors.email}
								aria-describedby={createErrors.email ? 'err-create-email' : undefined}
								autocomplete="email"
							/>
							{#if createErrors.email}
								<p id="err-create-email" class="text-[12px] leading-4 text-vermillion">
									{createErrors.email}
								</p>
							{/if}
						</div>

						<div class="space-y-1.5">
							<label
								for="create-password"
								class="text-[12px] font-medium tracking-[0.06em] uppercase text-ink-muted"
								>Password *</label
							>
							<input
								id="create-password"
								type="password"
								placeholder="••••••••"
								bind:value={createForm.password}
								disabled={createSubmitting}
								class="w-full h-10 rounded-[12px] border bg-paper-soft px-3.5 text-[14px] text-ink placeholder:text-stone/60 outline-none focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 disabled:opacity-60 transition {createErrors.password
									? 'border-vermillion bg-vermillion/[0.03]'
									: 'border-border'}"
								aria-invalid={!!createErrors.password}
								aria-describedby={createErrors.password ? 'err-create-password' : undefined}
								autocomplete="new-password"
							/>
							<p class="text-[11px] leading-3 text-stone/70">
								Mínimo 8 caracteres, letras y números.
							</p>
							{#if createErrors.password}
								<p id="err-create-password" class="text-[12px] leading-4 text-vermillion">
									{createErrors.password}
								</p>
							{/if}
						</div>

						<div class="space-y-1.5">
							<label
								for="create-contacto"
								class="text-[12px] font-medium tracking-[0.06em] uppercase text-ink-muted"
								>Contacto <span class="normal-case tracking-normal font-normal text-stone/70"
									>(opcional)</span
								></label
							>
							<input
								id="create-contacto"
								type="text"
								placeholder="+54 11 5555-0000"
								bind:value={createForm.contacto}
								disabled={createSubmitting}
								class="w-full h-10 rounded-[12px] border bg-paper-soft px-3.5 text-[14px] text-ink placeholder:text-stone/60 outline-none focus:bg-white focus:border-vermillion focus:ring-4 focus:ring-vermillion/10 disabled:opacity-60 transition {createErrors.contacto
									? 'border-vermillion bg-vermillion/[0.03]'
									: 'border-border'}"
								aria-invalid={!!createErrors.contacto}
								aria-describedby={createErrors.contacto ? 'err-create-contacto' : undefined}
							/>
							{#if createErrors.contacto}
								<p id="err-create-contacto" class="text-[12px] leading-4 text-vermillion">
									{createErrors.contacto}
								</p>
							{/if}
						</div>

						<div class="pt-2 flex items-center justify-end gap-3">
							<button
								type="button"
								onclick={closeCreate}
								disabled={createSubmitting}
								class="h-10 rounded-[12px] border border-border bg-white px-5 text-[13px] font-medium text-ink hover:bg-paper-soft disabled:opacity-60 transition"
							>
								Cancelar
							</button>
							<button
								type="submit"
								disabled={createSubmitting}
								class="h-10 rounded-[12px] bg-ink text-paper px-6 text-[13px] font-medium shadow-[0_4px_14px_rgba(10,10,11,0.14)] hover:bg-ink-muted active:scale-[0.99] disabled:opacity-60 transition inline-flex items-center gap-2"
							>
								{#if createSubmitting}
									<svg
										class="animate-spin h-4 w-4 text-paper/80"
										viewBox="0 0 24 24"
										fill="none"
										aria-hidden="true"
										><circle
											class="opacity-30"
											cx="12"
											cy="12"
											r="10"
											stroke="currentColor"
											stroke-width="3"
										></circle><path
											class="opacity-90"
											fill="currentColor"
											d="M4 12a8 8 0 018-8V0C5.373 0 0 5.373 0 12h4z"
										></path></svg
									>
									<span>Creando…</span>
								{:else}
									<span>Crear organizador</span>
								{/if}
							</button>
						</div>
					</form>
				</div>
			</div>
		</div>
	{/if}

	<!-- Edit Modal -->
	{#if showEdit && editingOrg}
		<div
			class="fixed inset-0 z-[70] flex items-center justify-center p-4"
			role="dialog"
			aria-modal="true"
			aria-labelledby="edit-title"
			tabindex="-1"
			onclick={handleBackdropEdit}
			onkeydown={handleKeyEdit}
		>
			<button
				type="button"
				class="absolute inset-0 bg-ink/60 backdrop-blur-[2px]"
				onclick={closeEdit}
				aria-label="Cerrar modal"
				tabindex="-1"
			></button>

			<div
				class="relative w-full max-w-[520px] max-h-[90vh] overflow-auto rounded-[18px] bg-white border border-border shadow-[0_20px_60px_rgba(10,10,11,0.22)]"
			>
				<div class="h-[3px] w-full bg-indigo"></div>
				<div class="px-6 sm:px-7 py-6 sm:py-7">
					<div class="flex items-start justify-between gap-4">
						<div>
							<h2
								id="edit-title"
								class="font-serif text-[20px] font-semibold tracking-[-0.015em] text-ink"
							>
								Editar organizador
							</h2>
							<p class="mt-1 text-[13px] leading-5 text-stone">
								<span
									class="font-mono text-[11px] bg-paper border border-border px-1.5 py-0.5 rounded"
									>PUT /api/organizadores/{editingOrg.id}</span
								>
								· #{editingOrg.id}
							</p>
						</div>
						<button
							type="button"
							onclick={closeEdit}
							class="h-8 w-8 inline-flex items-center justify-center rounded-full border border-border bg-white text-stone hover:text-ink hover:bg-paper-soft transition flex-shrink-0"
							aria-label="Cerrar"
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

					<form class="mt-6 space-y-4" onsubmit={submitEdit} novalidate>
						<div class="space-y-1.5">
							<label
								for="edit-nombre"
								class="text-[12px] font-medium tracking-[0.06em] uppercase text-ink-muted"
								>Nombre *</label
							>
							<input
								id="edit-nombre"
								type="text"
								bind:value={editForm.nombre}
								disabled={editSubmitting}
								class="w-full h-10 rounded-[12px] border bg-paper-soft px-3.5 text-[14px] text-ink placeholder:text-stone/60 outline-none focus:bg-white focus:border-indigo focus:ring-4 focus:ring-indigo/10 disabled:opacity-60 transition {editErrors.nombre
									? 'border-vermillion bg-vermillion/[0.03]'
									: 'border-border'}"
								aria-invalid={!!editErrors.nombre}
								aria-describedby={editErrors.nombre ? 'err-edit-nombre' : undefined}
							/>
							{#if editErrors.nombre}
								<p id="err-edit-nombre" class="text-[12px] leading-4 text-vermillion">
									{editErrors.nombre}
								</p>
							{/if}
						</div>

						<div class="space-y-1.5">
							<label
								for="edit-slug"
								class="text-[12px] font-medium tracking-[0.06em] uppercase text-ink-muted"
								>Slug *</label
							>
							<div class="relative">
								<span
									class="absolute left-3 top-1/2 -translate-y-1/2 text-stone/50 text-[13px] font-mono pointer-events-none"
									>/</span
								>
								<input
									id="edit-slug"
									type="text"
									value={editForm.slug}
									oninput={handleSlugInputEdit}
									disabled={editSubmitting}
									class="w-full h-10 rounded-[12px] border bg-paper-soft pl-7 pr-3.5 text-[14px] font-mono tracking-[-0.01em] text-ink placeholder:text-stone/60 outline-none focus:bg-white focus:border-indigo focus:ring-4 focus:ring-indigo/10 disabled:opacity-60 transition {editErrors.slug
										? 'border-vermillion bg-vermillion/[0.03]'
										: 'border-border'}"
									aria-invalid={!!editErrors.slug}
									aria-describedby={editErrors.slug ? 'err-edit-slug' : undefined}
									spellcheck="false"
								/>
							</div>
							{#if editErrors.slug}
								<p id="err-edit-slug" class="text-[12px] leading-4 text-vermillion">
									{editErrors.slug}
								</p>
							{/if}
						</div>

						<div class="space-y-1.5">
							<label
								for="edit-email"
								class="text-[12px] font-medium tracking-[0.06em] uppercase text-ink-muted"
								>Email *</label
							>
							<input
								id="edit-email"
								type="email"
								bind:value={editForm.email}
								disabled={editSubmitting}
								class="w-full h-10 rounded-[12px] border bg-paper-soft px-3.5 text-[14px] text-ink placeholder:text-stone/60 outline-none focus:bg-white focus:border-indigo focus:ring-4 focus:ring-indigo/10 disabled:opacity-60 transition {editErrors.email
									? 'border-vermillion bg-vermillion/[0.03]'
									: 'border-border'}"
								aria-invalid={!!editErrors.email}
								aria-describedby={editErrors.email ? 'err-edit-email' : undefined}
							/>
							{#if editErrors.email}
								<p id="err-edit-email" class="text-[12px] leading-4 text-vermillion">
									{editErrors.email}
								</p>
							{/if}
						</div>

						<div class="space-y-1.5">
							<label
								for="edit-contacto"
								class="text-[12px] font-medium tracking-[0.06em] uppercase text-ink-muted"
								>Contacto <span class="normal-case tracking-normal font-normal text-stone/70"
									>(opcional)</span
								></label
							>
							<input
								id="edit-contacto"
								type="text"
								bind:value={editForm.contacto}
								disabled={editSubmitting}
								placeholder="+54 11 5555-0000"
								class="w-full h-10 rounded-[12px] border bg-paper-soft px-3.5 text-[14px] text-ink placeholder:text-stone/60 outline-none focus:bg-white focus:border-indigo focus:ring-4 focus:ring-indigo/10 disabled:opacity-60 transition {editErrors.contacto
									? 'border-vermillion bg-vermillion/[0.03]'
									: 'border-border'}"
								aria-invalid={!!editErrors.contacto}
								aria-describedby={editErrors.contacto ? 'err-edit-contacto' : undefined}
							/>
							{#if editErrors.contacto}
								<p id="err-edit-contacto" class="text-[12px] leading-4 text-vermillion">
									{editErrors.contacto}
								</p>
							{/if}
						</div>

						<div class="pt-2 flex items-center justify-end gap-3">
							<button
								type="button"
								onclick={closeEdit}
								disabled={editSubmitting}
								class="h-10 rounded-[12px] border border-border bg-white px-5 text-[13px] font-medium text-ink hover:bg-paper-soft disabled:opacity-60 transition"
							>
								Cancelar
							</button>
							<button
								type="submit"
								disabled={editSubmitting}
								class="h-10 rounded-[12px] bg-ink text-paper px-6 text-[13px] font-medium shadow-[0_4px_14px_rgba(10,10,11,0.14)] hover:bg-ink-muted active:scale-[0.99] disabled:opacity-60 transition inline-flex items-center gap-2"
							>
								{#if editSubmitting}
									<svg
										class="animate-spin h-4 w-4 text-paper/80"
										viewBox="0 0 24 24"
										fill="none"
										aria-hidden="true"
										><circle
											class="opacity-30"
											cx="12"
											cy="12"
											r="10"
											stroke="currentColor"
											stroke-width="3"
										></circle><path
											class="opacity-90"
											fill="currentColor"
											d="M4 12a8 8 0 018-8V0C5.373 0 0 5.373 0 12h4z"
										></path></svg
									>
									<span>Guardando…</span>
								{:else}
									<span>Guardar cambios</span>
								{/if}
							</button>
						</div>
					</form>
				</div>
			</div>
		</div>
	{/if}

	<!-- Confirm toggle activo -->
	<Modal
		open={confirmActivoOpen}
		title={pendingActivoValue ? '¿Reactivar organizador?' : '¿Desactivar organizador?'}
		message={pendingActivoValue
			? `Se reactivará "${pendingActivoOrg?.nombre ?? ''}" y podrá volver a iniciar sesión.`
			: `¿Desactivar "${pendingActivoOrg?.nombre ?? ''}"? No podrá iniciar sesión hasta ser reactivado.`}
		confirmText={pendingActivoValue ? 'Reactivar' : 'Desactivar'}
		cancelText="Cancelar"
		variant={pendingActivoValue ? 'primary' : 'danger'}
		onConfirm={confirmToggleActivo}
		onCancel={closeActivoConfirm}
	/>

	{#if toggleSubmitting}
		<div
			class="fixed inset-0 z-[80] flex items-center justify-center pointer-events-none"
			aria-hidden="true"
		>
			<div
				class="rounded-full bg-ink text-paper px-4 py-2 text-[13px] font-medium shadow-lg flex items-center gap-2"
			>
				<svg class="animate-spin h-4 w-4" viewBox="0 0 24 24" fill="none"
					><circle class="opacity-30" cx="12" cy="12" r="10" stroke="currentColor" stroke-width="3"
					></circle><path
						class="opacity-90"
						fill="currentColor"
						d="M4 12a8 8 0 018-8V0C5.373 0 0 5.373 0 12h4z"
					></path></svg
				>
				Actualizando…
			</div>
		</div>
	{/if}
{/if}

<style>
	/* Ensure font rendering */
</style>
