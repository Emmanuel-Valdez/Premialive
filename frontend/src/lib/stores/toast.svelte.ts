export type ToastType = 'success' | 'error' | 'info';

export type ToastItem = {
	id: number;
	message: string;
	type: ToastType;
	duration: number;
};

let items = $state<ToastItem[]>([]);
let nextId = 1;

function add(message: string, type: ToastType, duration: number): number {
	const id = nextId++;
	const entry: ToastItem = { id, message, type, duration };
	items = [...items, entry];
	if (duration > 0) {
		setTimeout(() => dismiss(id), duration);
	}
	return id;
}

function dismiss(id: number): void {
	items = items.filter((t) => t.id !== id);
}

export const toast = {
	get items(): ToastItem[] {
		return items;
	},
	success(message: string, duration = 3000): number {
		return add(message, 'success', duration);
	},
	error(message: string, duration = 4200): number {
		return add(message, 'error', duration);
	},
	info(message: string, duration = 3000): number {
		return add(message, 'info', duration);
	},
	show(message: string, type: ToastType = 'info', duration = 3000): number {
		return add(message, type, duration);
	},
	dismiss,
	clear(): void {
		items = [];
	}
};
