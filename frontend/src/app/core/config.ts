/** Everything the screen needs to know about the API it talks to. */
export const API_BASE = '/api';

export const DEFAULT_DAYS = 20;

/** How many of the newest posts one build reads. A page cap is not a bound a person can predict. */
export const DEFAULT_POSTS = 300;

export const POSTS_RANGE = { min: 20, max: 2000 };

export const DAYS_RANGE = { min: 1, max: 3650 };

/** How many builds an account may be given. The API refuses anything outside this too. */
export const ALLOWANCE_RANGE = { min: 0, max: 1000000 };
