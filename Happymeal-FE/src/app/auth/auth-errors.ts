/** Returns the stable API `code` of an HTTP error body, or null when there is none. */
export function apiErrorCode(error: unknown): string | null {
  const body = (error as { error?: unknown } | null)?.error;
  const code = body !== null && typeof body === 'object' ? (body as { code?: unknown }).code : null;
  return typeof code === 'string' ? code : null;
}

/** True when the failure is a network error (no HTTP answer). */
export function isNetworkError(error: unknown): boolean {
  return (error as { status?: unknown } | null)?.status === 0;
}
