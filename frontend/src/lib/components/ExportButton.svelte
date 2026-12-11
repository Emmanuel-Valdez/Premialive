<script lang="ts">
	// Centraliza lógica duplicada de Exportar CSV (metricas:523-548, participantes:540-566, resultado:958-984)
	// Usa getToken de '$lib/api' (alias relativo '../api') y PUBLIC_API_URL para urls relativas
	import { getToken } from '../api'; // '$lib/api'
	import { PUBLIC_API_URL } from '$app/env/public';
	import { toast } from '../stores/toast.svelte';
	import type { Snippet } from 'svelte';

	type Props = {
		label?: string;
		filename?: string;
		url: string;
		exporting?: boolean;
		onFallback?: () => void;
		children?: Snippet;
	};

	let { label = 'Exportar CSV', filename, url, exporting, onFallback, children }: Props = $props();

	let internalExporting = $state(false);
	let isExporting = $derived(exporting !== undefined ? exporting : internalExporting);

	function resolveUrl(u: string): string {
		if (/^https?:\/\//i.test(u)) return u;
		const base = PUBLIC_API_URL ?? '';
		if (!base) return u;
		return `${base}${u.startsWith('/') ? '' : '/'}${u}`;
	}

	function parseFilename(disposition: string, fallback: string): string {
		let fn = fallback;
		const m = disposition.match(/filename\*?=(?:UTF-8''|")?([^";\n]+)/i);
		if (m && m[1]) {
			try {
				fn = decodeURIComponent(m[1].replace(/^"|"$/g, ''));
			} catch {
				fn = m[1].replace(/^"|"$/g, '');
			}
		} else if (disposition.includes('filename=')) {
			const m2 = disposition.match(/filename="?([^"]+)"?/i);
			if (m2) fn = m2[1];
		}
		return fn;
	}

	async function handleClick(): Promise<void> {
		if (isExporting) return;
		const fullUrl = resolveUrl(url);
		const externalControlled = exporting !== undefined;
		if (!externalControlled) internalExporting = true;
		try {
			const token = getToken();
			const headers: Record<string, string> = {};
			if (token) headers['Authorization'] = `Bearer ${token}`;
			const resp = await fetch(fullUrl, { headers });
			if (!resp.ok) {
				if (resp.status === 404) {
					if (onFallback) {
						onFallback();
						return;
					}
					toast.error('Recurso no encontrado');
					return;
				}
				let msg = `Error ${resp.status}`;
				try {
					const txt = await resp.text();
					if (txt) {
						try {
							const j = JSON.parse(txt) as Record<string, unknown>;
							msg = (j['message'] as string) ?? (j['Message'] as string) ?? txt;
						} catch {
							msg = txt;
						}
					}
				} catch {}
				toast.error(msg);
				return;
			}
			const blob = await resp.blob();
			if (!blob || blob.size < 10) {
				if (onFallback) {
					onFallback();
					return;
				}
				toast.error('Archivo vacío');
				return;
			}
			const disposition = resp.headers.get('content-disposition') ?? '';
			const defaultName = filename ?? 'export.csv';
			const finalName = parseFilename(disposition, defaultName);
			const objectUrl = URL.createObjectURL(blob);
			const a = document.createElement('a');
			a.href = objectUrl;
			a.download = finalName;
			document.body.appendChild(a);
			a.click();
			a.remove();
			URL.revokeObjectURL(objectUrl);
			toast.success('Exportado');
		} catch (err: unknown) {
			if (err instanceof Error && err.message) toast.error(err.message);
			else toast.error('Error al exportar');
			if (onFallback) onFallback();
		} finally {
			if (!externalControlled) internalExporting = false;
		}
	}
</script>

<button
	type="button"
	onclick={handleClick}
	disabled={isExporting}
	class="h-10 inline-flex items-center gap-2 rounded-[12px] bg-ink px-5 text-[13px] font-medium text-paper hover:bg-ink-muted shadow-[0_4px_14px_rgba(0,0,0,0.12)] transition disabled:opacity-50 flex-shrink-0 focus-visible:outline-2 focus-visible:outline-vermillion"
	aria-busy={isExporting}
>
	{#if isExporting}
		<span
			class="h-4 w-4 animate-spin rounded-full border-2 border-paper/30 border-t-paper"
			aria-hidden="true"
		></span>
		Exportando…
	{:else}
		<svg
			width="16"
			height="16"
			viewBox="0 0 24 24"
			fill="none"
			stroke="currentColor"
			stroke-width="1.7"
			aria-hidden="true"
			><path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4" /><polyline points="7 10 12 15 17 10" /><line
				x1="12"
				y1="15"
				x2="12"
				y2="3"
			/></svg
		>
		{#if children}
			{@render children()}
		{:else}
			{label}
		{/if}
	{/if}
</button>
