import { defineEnvVars } from '@sveltejs/kit/env';

export const variables = defineEnvVars({
	PUBLIC_API_URL: {
		public: true,
		description: 'URL base de la API de LiveContest',
		schema: (value) => value ?? 'http://localhost:5000'
	}
});
