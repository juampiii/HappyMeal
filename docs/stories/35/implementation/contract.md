# Contract · #35 · Access the shared household recipe book

Status: **proposed — pending user approval** (intake, 2026-11-29). Public contract: do not change without the user.

Base path `/api`. Errors are ProblemDetails with top-level `code` (see Happymeal-BE/docs/api-error-codes.md).
`/health` stays public. Every `/api/recipes/**` endpoint requires `Authorization: Bearer <accessToken>` and membership.

## POST /api/auth/google  (anonymous)
Request: `{ "idToken": "<Google ID token>" }`
- 200: `{ "accessToken": string, "accessTokenExpiresAt": ISO-8601 UTC, "refreshToken": string, "refreshTokenExpiresAt": ISO-8601 UTC, "member": { "email": string, "displayName": string|null } }`
- 400 `validation.failed` (`idToken` missing -> field `idToken`, `validation.required`)
- 401 `auth.invalidGoogleToken` (bad signature/issuer/audience/expiry, or email not verified)
- 403 `auth.notMember` (valid Google account, not in members table; no session issued)

## POST /api/auth/refresh  (anonymous)
Request: `{ "refreshToken": string }`
- 200: same body as exchange. The used refresh token is invalidated (rotation).
- 401 `auth.invalidRefreshToken` (unknown, expired, already used or revoked)
- 403 `auth.notMember` (member removed since sign-in)

## POST /api/auth/sign-out  (anonymous)
Request: `{ "refreshToken": string }`
- 204 always for well-formed requests (idempotent; unknown token is ignored). The refresh token is revoked.

## Recipe endpoints (existing)
- 401 `auth.unauthenticated` when the token is missing, invalid or expired (no body data).
- 403 `auth.notMember` when the token is valid but the email is not a member.

## Access token (API's own JWT)
Symmetric HS256, lifetime configurable (default 15 min). Claims: `sub` (member id), `email`. Refresh token: opaque random, stored hashed, default 90 days sliding by rotation.

## Configuration names (no values committed)
- `Authentication:Google:ClientId`
- `Authentication:Jwt:SigningKey`, `Authentication:Jwt:Issuer`, `Authentication:Jwt:Audience`, `Authentication:Jwt:AccessTokenMinutes`, `Authentication:Jwt:RefreshTokenDays`
- `Household:Members` (array of emails, seeded on startup)
- Frontend: Google client id provided via runtime/build config (name decided in the FE substep).

## Frontend i18n keys (es/en)
Codes `auth.invalidGoogleToken`, `auth.invalidRefreshToken`, `auth.unauthenticated`, `auth.notMember` need translations; plus UI texts for sign-in, sign-out and no-access notice.
