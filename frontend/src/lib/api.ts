import { PUBLIC_API_URL } from '$app/env/public';

export async function apiFetch<T>(path: string, init?: RequestInit): Promise<T> {
	const response = await fetch(`${PUBLIC_API_URL}${path}`, {
		...init,
		headers: { 'Content-Type': 'application/json', ...init?.headers }
	});

	if (!response.ok) {
		throw new Error(`API ${response.status}: ${await response.text()}`);
	}

	return (await response.json()) as T;
}
