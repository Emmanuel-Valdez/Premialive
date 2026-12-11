import { PUBLIC_API_URL } from '$app/env/public';
import { goto } from '$app/navigation';

// Docker compose sete PUBLIC_API_URL=http://api:5000 (DNS interno).
// En browser el host no resuelve "api" -> Failed to fetch. Reescribimos a localhost solo en browser.
// En SSR (window undefined) mantenemos api:5000; en dev (localhost) mantenemos localhost.
function getApiBase(): string {
	const raw = PUBLIC_API_URL || 'http://localhost:5000';
	if (typeof window !== 'undefined' && raw.includes('://api')) {
		return raw.replace('://api', '://localhost');
	}
	return raw;
}

export class ApiError extends Error {
	status: number;
	code: string;
	details?: unknown;

	constructor(status: number, code: string, message: string, details?: unknown) {
		super(message);
		this.status = status;
		this.code = code;
		this.details = details;
		this.name = 'ApiError';
	}
}

export function getToken(): string | null {
	if (typeof window === 'undefined') return null;
	try {
		return localStorage.getItem('token');
	} catch {
		return null;
	}
}

export function setToken(token: string): void {
	if (typeof window === 'undefined') return;
	try {
		localStorage.setItem('token', token);
	} catch {
		// ignore
	}
}

export function clearToken(): void {
	if (typeof window === 'undefined') return;
	try {
		localStorage.removeItem('token');
		localStorage.removeItem('user');
	} catch {
		// ignore
	}
}

function handleUnauthorized(): void {
	if (typeof window === 'undefined') return;
	clearToken();
	const current = window.location.pathname;
	if (current === '/login' || current.startsWith('/login?')) return;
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

export async function apiFetch<T>(path: string, init?: RequestInit): Promise<T> {
	const token = getToken();
	const headers = new Headers(init?.headers as HeadersInit | undefined);

	if (token) {
		headers.set('Authorization', `Bearer ${token}`);
	}

	const isFormData = init?.body instanceof FormData;

	if (!isFormData && !headers.has('Content-Type')) {
		headers.set('Content-Type', 'application/json');
	}

	if (isFormData && headers.has('Content-Type')) {
		headers.delete('Content-Type');
	}

	const base = getApiBase();
	const response = await fetch(`${base}${path}`, {
		...init,
		headers
	});

	if (response.status === 401) {
		handleUnauthorized();
		let message = 'Sesión expirada';
		let code = 'no_autenticado';
		try {
			const raw = await response.text();
			if (raw) {
				try {
					const j = JSON.parse(raw) as Record<string, unknown>;
					const m = (j['message'] as string) ?? (j['Message'] as string);
					const e = (j['error'] as string) ?? (j['Error'] as string) ?? (j['code'] as string);
					if (typeof m === 'string' && m) message = m;
					else if (typeof raw === 'string' && raw) message = raw;
					if (typeof e === 'string' && e) code = e;
				} catch {
					message = raw;
				}
			}
		} catch {
			// ignore
		}
		throw new ApiError(401, code, message);
	}

	if (!response.ok) {
		let raw = '';
		let payload: Record<string, unknown> | null = null;
		try {
			raw = await response.text();
			if (raw) {
				try {
					payload = JSON.parse(raw) as Record<string, unknown>;
				} catch {
					payload = null;
				}
			}
		} catch {
			// ignore
		}

		const code =
			(payload?.['error'] as string) ??
			(payload?.['code'] as string) ??
			(payload?.['Error'] as string) ??
			(payload?.['Code'] as string) ??
			`http_${response.status}`;

		const message =
			(payload?.['message'] as string) ??
			(payload?.['Message'] as string) ??
			(raw || `Error ${response.status}`);

		const details =
			(payload?.['details'] as unknown) ??
			(payload?.['Details'] as unknown) ??
			(payload?.['errors'] as unknown) ??
			undefined;

		throw new ApiError(response.status, String(code), String(message), details);
	}

	if (response.status === 204) {
		return null as T;
	}

	const contentType = response.headers.get('content-type') ?? '';
	if (contentType.includes('application/json') || contentType === '') {
		const text = await response.text();
		if (!text) return null as T;
		try {
			return JSON.parse(text) as T;
		} catch {
			return text as unknown as T;
		}
	}

	return (await response.json()) as T;
}
