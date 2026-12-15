/** Everything the screen needs to know about the API it talks to. */
export const API_BASE = '/api';

export const DEFAULT_DAYS = 20;

export const DAYS_RANGE = { min: 1, max: 3650 };

/** How many builds an account may be given. The API refuses anything outside this too. */
export const ALLOWANCE_RANGE = { min: 0, max: 1000000 };
