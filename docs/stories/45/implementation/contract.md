# Contract · 45 · Household authentication for multiple services

Approved by the owner on 2026-12-02. Changing it needs a new approval.
The generation command was corrected the same day, with approval: the first one produced SEC1
instead of PKCS#8.

## Access token

- Signed JWT, algorithm `ES256` (P-256). HS256 tokens are rejected with `401 auth.unauthenticated`.
- Header `kid`: the RFC 7638 SHA-256 thumbprint of the public key, base64url.
- Claims: `iss` = `happymeal`, `aud` = `happymeal`, `sub` (member id, GUID), `email`,
  `household_id` (household id, GUID), `iat`, `nbf`, `exp` (15 minutes). `iss`, `aud` and
  lifetime keep their current configuration settings and defaults.
- The session response of `/api/auth/google` and `/api/auth/refresh` does not change.

## Key documents (anonymous)

`GET /.well-known/openid-configuration` → `200 application/json`

```json
{
  "issuer": "happymeal",
  "jwks_uri": "<scheme>://<host>/.well-known/jwks.json",
  "id_token_signing_alg_values_supported": ["ES256"]
}
```

`issuer` is the configured issuer. `jwks_uri` uses the scheme and host of the request, so a
service only needs the address of the API.

`GET /.well-known/jwks.json` → `200 application/json`

```json
{
  "keys": [
    { "kty": "EC", "crv": "P-256", "x": "...", "y": "...", "kid": "...", "use": "sig", "alg": "ES256" }
  ]
}
```

No private key member (`d`) is ever published. Only the current key is listed.

These paths are not under `/api`, so the public web proxy does not forward them.

## A service that checks sessions

Configured with the address of the API only. It reads the discovery document, validates the
signature against the JWKS, requires `ES256`, audience `happymeal` (a fixed value of this
contract), the issuer of the discovery document and the lifetime. It reads the member from `sub`
and `email` and the household from `household_id`.

## Recipes

- Payloads, routes and error codes do not change.
- Every list, read, change, publication and removal applies only to recipes of the caller's
  household. A recipe of another household answers `404` with the existing recipe-not-found code.
- The recipe name is unique within a household, with the existing duplicate-name code.
- Creating a recipe with an id already used by any household keeps the existing id-conflict code.

## Data model

- `Households`: `Id`, `Name` and the audit fields. The migration inserts one household with a
  fixed id and the name `Home`.
- `HouseholdMembers.HouseholdId` and `Recipes.HouseholdId`: required, foreign key to
  `Households` without cascade delete. Existing rows are assigned to the fixed household.
- Unique recipe name index: `(HouseholdId, Name)` among recipes that are not hidden.

## Configuration

| Environment variable | Configuration key | Value |
| --- | --- | --- |
| `JWT_PRIVATE_KEY` | `Authentication:Jwt:PrivateKey` | EC P-256 private key, PKCS#8 DER, base64, one line |

Generation (Bash):

```bash
openssl genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-256 | openssl pkcs8 -topk8 -nocrypt -outform DER | base64 -w0
```

`Authentication:Jwt:SigningKey` and `JWT_SIGNING_KEY` are no longer read. Outside the `Testing`
environment the API does not start when the key is missing or is not a P-256 private key, and the
message names `Authentication:Jwt:PrivateKey` without printing the value.
