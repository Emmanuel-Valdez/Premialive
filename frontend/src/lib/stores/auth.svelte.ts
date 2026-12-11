import { apiFetch, setToken, clearToken, getToken } from '../api';
import { goto } from '$app/navigation';

type JwtPayload = {
	sub?: string;
	email?: string;
	role?: string;
	organizador_id?: string | number;
	organizadorId?: string | number;
	exp?: number;
	iat?: number;
};

function parseJwt(token: string): JwtPayload | null {
	try {
		const parts = token.split('.');
		if (parts.length !== 3) return null;
		let b64 = parts[1].replace(/-/g, '+').replace(/_/g, '/');
		const pad = b64.length % 4;
		if (pad) b64 += '='.repeat(4 - pad);
		const json = atob(b64);
		return JSON.parse(json) as JwtPayload;
	} catch {
		return null;
	}
}

let tokenState = $state<string | null>(null);

if (typeof window !== 'undefined') {
	try {
		const stored = localStorage.getItem('token');
		if (stored) tokenState = stored;
	} catch {
		// ignore
	}
}

const payload = $derived<JwtPayload | null>(tokenState ? parseJwt(tokenState) : null);

const isExpired = $derived.by(() => {
	if (!payload?.exp) return false;
	return payload.exp * 1000 < Date.now();
});

export const auth = {
	get token(): string | null {
		return tokenState;
	},
	get payload(): JwtPayload | null {
		return payload;
	},
	get role(): string | null {
		return (payload?.role as string) ?? null;
	},
	get organizadorId(): number | null {
		const raw = payload?.organizador_id ?? payload?.organizadorId;
		if (raw == null) return null;
		const n = Number(raw);
		return Number.isNaN(n) ? null : n;
	},
	get email(): string | null {
		return (payload?.email as string) ?? null;
	},
	get isPlatformAdmin(): boolean {
		return this.role === 'PlatformAdmin';
	},
	get isOrganizador(): boolean {
		return this.role === 'Organizador';
	},
	get isAuthenticated(): boolean {
		return !!tokenState && !!payload && !isExpired;
	},
	get isExpired(): boolean {
		return isExpired;
	},

	async login(email: string, password: string): Promise<void> {
		const data = await apiFetch<Record<string, unknown>>('/api/auth/login', {
			method: 'POST',
			body: JSON.stringify({ email, password })
		});

		const tokenCandidate =
			(data as Record<string, unknown>)['token'] ??
			(data as Record<string, unknown>)['Token'] ??
			(data as Record<string, unknown>)['access_token'] ??
			(data as Record<string, unknown>)['accessToken'];

		if (typeof tokenCandidate !== 'string' || !tokenCandidate) {
			throw new Error('Respuesta de login sin token');
		}

		tokenState = tokenCandidate;
		setToken(tokenCandidate);
		try {
			const p = parseJwt(tokenCandidate);
			if (p) {
				localStorage.setItem(
					'user',
					JSON.stringify({
						email: p.email ?? email,
						role: p.role ?? null,
						organizadorId: p.organizador_id ?? p.organizadorId ?? null,
						sub: p.sub ?? null
					})
				);
			}
		} catch {
			// ignore
		}
	},

	logout(): void {
		tokenState = null;
		clearToken();
		if (typeof window !== 'undefined') {
			const current = window.location.pathname;
			if (current.startsWith('/admin') || current === '/') {
				try {
					// eslint-disable-next-line svelte/no-navigation-without-resolve
					const result = goto('/login');
					if (result && typeof (result as Promise<void>).catch === 'function') {
						(result as Promise<void>).catch(() => {
							window.location.href = '/login';
						});
					}
				} catch {
					window.location.href = '/login';
				}
			}
		}
	},

	init(): void {
		if (typeof window === 'undefined') return;
		const t = getToken();
		if (t) tokenState = t;
	},

	refresh(): void {
		if (typeof window === 'undefined') return;
		tokenState = getToken();
	}
};
