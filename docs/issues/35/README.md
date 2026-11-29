# 35 · Access the shared household recipe book

[Español](README.es.md)

**Story:** [Azure DevOps #35](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/35) · refined story: [story.en.md](../../stories/35/story.en.md)
**Plan date:** 2026-11-29
**Plan status:** Agreed on 2026-11-29 (starting decisions, session approach and five-step breakdown)
**Story status:** Not started
**Last review:** 2026-11-29
**Origin:** Plan written before the work

## 1. Objective

Today nobody controls who can open the recipe book: the API has no authentication and
the Angular app has no sign-in. The goal is that the two members of the household,
identified by their Google account, can open the same recipe book, and nobody else
can see any recipe data.

A member signs in with Google, stays in until they sign out, and can sign out. A
person without a session is asked to sign in. A person who signs in with a Google
account that is not authorized sees a "no access" notice and no data. Managing
members, other sign-in methods, several households, mobile usability (#36) and public
exposure over HTTPS (#42) are outside this story.

## 2. Context

- The API has no authentication. `HttpCurrentUser` already reads the `sub` claim and
  `ApiServiceExtensions` has a `TODO` for authentication. `/health` must stay open.
- There is no `Household` and no members table. `HouseholdId` on recipes belongs to a
  later roadmap step, not to this story.
- The frontend (`Happymeal-FE`) is an Angular app with the routes `/`, `/recipes/new`
  and `/recipes/:id`, Spanish/English localization and a dev proxy to `/api`.
- The roadmap baseline chose Google OIDC validated as a JWT by the API and allowed
  users stored in a members table seeded from configuration. This plan follows it.
- Story #42 decides how and where the frontend is deployed and exposed. HTTPS, public
  hostname and reverse proxy are not planned here.

## 3. Starting decisions

| Decision | Reason | Alternative considered |
| --- | --- | --- |
| Angular signs in with Google once; the API verifies the Google token, checks membership and issues its own short-lived JWT plus a rotating refresh token (`AddJwtBearer` validates the API's own JWT). No separate identity server. Agreed 2026-11-29. | The API stores no passwords, Google stays the identity provider, and the session renews silently against the API, so "stay signed in until sign-out" does not depend on Google's one-hour token. | Silent re-authentication with Google: fragile on iOS Safari and installed PWAs. Cookie session issued by the API: simplest, but needs same origin (depends on #42). Both kept as fallbacks. |
| Authorized members live in a database table, with the two first members created from configuration on startup | Adding or replacing a member later does not need a redeploy, and the table is the base for the household. Agreed 2026-11-29. | Email list only in configuration. Simpler, but every change needs a redeploy and it would be redone with households. |
| Access requires a valid token **and** a member row. A valid Google account alone is not enough | Story rules 7 and 8: a stranger must see no data. | Trust any valid Google token. Rejected. |
| This story covers sign-in and access control only; HTTPS, hostname and frontend hosting stay in #42 | Keeps the story verifiable locally and avoids overlapping #42. Agreed 2026-11-29. | Include the proxy and outside-the-home access. Rejected as too broad. |
| Members are matched by the verified Google email | The owner authorizes people by their Google account. | Match by `sub`: stable, but unknown until the person signs in once. |

### Pending doubts

| Doubt | How it will be resolved | Step that depends on it |
| --- | --- | --- |
| Where does Angular keep the refresh token: an HttpOnly cookie (safer, needs a compatible origin, depends on #42) or browser storage (simpler, exposed to script injection)? | Compare both with the origin layout known at step 3 and agree it with the owner. | 3, 4 |
| Is the API's JWT signing key symmetric (simplest, one service) or asymmetric (other services could validate it later)? | Decide at step 3 against the roadmap's future services. | 3 |
| Does the OAuth client accept the redirect/origin of the testing environment? | Create the Google client with the local origin first. The testing origin depends on #42 and is recorded there. | 1, 5 |

## 4. Steps overview

| Step | What we will do | Expected outcome |
| --- | --- | --- |
| 1 · Prove Google sign-in from Angular and Google token validation in the API | Create the Google OAuth client (local origin), prototype sign-in in Angular and validate the Google token in a test API call. | A local Angular page obtains a Google token and the API verifies it and reads the verified email. |
| 2 · Store the authorized members and seed the two first ones | Add the members table and migration, the membership check and seeding from configuration. | The database holds exactly the two configured members, and an email can be checked as authorized or not. |
| 3 · Exchange the Google token for an API session and restrict the recipe API to members | Add the token-exchange endpoint, the refresh-token table with rotation and revocation, the API's own JWT validation and the membership policy on the recipe endpoints; keep `/health` open; add stable error codes. | A member's Google token yields a session that renews and can be revoked; no token gets 401, a non-member gets 403 and no data, a member gets the recipes. |
| 4 · Add sign-in, sign-out, silent session renewal and the "no access" screen to Angular | Guard the routes, attach the session token, renew it silently with the refresh token, show sign-in, sign-out and the localized notice. | A member signs in, stays in across token expiry and app restarts, and signs out; a stranger sees the notice and no data. |
| 5 · Verify the full access flow and document configuration | Run both members and an unauthorized account end to end, update guides and error-code contract. | The story's acceptance criteria are checked with real Google accounts and the configuration is documented. |

```mermaid
flowchart TD
    P1["1. Prove Google sign-in and token validation"] --> P4["4. Sign-in, sign-out, renewal and no-access screen in Angular"]
    P1 --> P3["3. Exchange Google token for API session and restrict recipe API"]
    P2["2. Store authorized members and seed them"] --> P3
    P3 --> P4
    P4 --> P5["5. Verify the full access flow and document configuration"]
```

Steps 1 and 2 do not depend on each other and can progress in parallel.

## 5. Step descriptions

### Step 1 · Prove Google sign-in from Angular and Google token validation in the API

**What we want to achieve**

Confirm the first link of the chain before building on it: a browser app obtains a
Google token and the API can verify it and trust the email inside.

**What we will do**

- Create the Google OAuth client with the local development origin. Its secrets are not committed.
- Prototype the Google sign-in in Angular and send the token to a test API call.
- Verify the token in the API (signature, issuer, audience, expiry) and read the verified email.

**What you need to understand**

Google proves who the user is and signs a short-lived token (JWT, about one hour). We
use it only once, at sign-in: the API then issues its own session (step 3), so the
renewal does not depend on Google's token lifetime.

**How we will check it is finished**

- A local sign-in returns a Google token and the test call returns the verified email.
- A tampered, expired or wrong-audience token is rejected.

**If something fails**

Check the authorized origin and redirect URIs of the Google client before the code.

**Result that this step leaves**

Prototype code that steps 3 and 4 reuse and the names (not the values) of the configuration keys.

### Step 2 · Store the authorized members and seed the two first ones

**What we want to achieve**

Give "who is authorized" a durable home that can change without redeploying.

**What we will do**

- Add a household member entity (Google email, unique ignoring case) and its EF Core migration.
- Add the application query that tells whether an email is authorized.
- Seed the two members from configuration on startup, idempotently.
- Cover rules with unit tests and persistence with integration tests (ask before running the slow ones).

**How we will check it is finished**

- On an empty database, startup creates exactly the two configured members; a second startup creates no duplicates.
- Tests show an authorized email is recognized ignoring case and any other email is not.

**Result that this step leaves**

Domain/Application/Infrastructure code, one migration and tests.

### Step 3 · Exchange the Google token for an API session and restrict the recipe API to members

**What we want to achieve**

Make the server, not the interface, enforce that only members read or change recipes,
and give members a session that renews without asking Google again.

**What we will do**

- Add the exchange endpoint: it verifies the Google token (step 1), checks the member table (step 2) and returns the API's own short-lived JWT plus a refresh token.
- Add the refresh-token table (stored hashed), the refresh endpoint with rotation and the sign-out endpoint that revokes it.
- Configure `AddJwtBearer` for the API's own JWT and an authorization policy that requires membership; apply it to the recipe endpoints. Keep `/health` public and API docs development-only.
- Return `401` without a valid token and `403` for a non-member, with stable error codes in the existing ProblemDetails contract.
- Decide the pending doubts (refresh-token storage, signing key) and update the tests with a test authentication scheme.

**What you need to understand**

Authentication says who you are (valid token); authorization says what you may do (is a
member). The short-lived JWT proves the session on every call; the refresh token is a
long-lived secret used only to get a new JWT, so it is stored hashed, replaced on each
use and revoked on sign-out. No separate identity server is needed: Google remains the
identity provider and the API only issues sessions.

**How we will check it is finished**

- Integration tests: no token → 401, non-member Google token → 403 with no session and no recipe data, member → session and recipes.
- Refreshing returns a new JWT and invalidates the used refresh token; a reused or revoked one is rejected.
- `/health` still answers without a token.

**Result that this step leaves**

API configuration, the exchange/refresh/sign-out endpoints, a migration, new error codes in [api-error-codes.md](../../../Happymeal-BE/docs/api-error-codes.md) and tests.

### Step 4 · Add sign-in, sign-out, silent session renewal and the "no access" screen to Angular

**What we want to achieve**

Let members use the access flow from a phone or a computer browser and make strangers' outcome understandable.

**What we will do**

- Add the sign-in screen, route guard and an HTTP interceptor that attaches the token and reacts to 401/403.
- Renew the session silently with the refresh token before and after the JWT expires, and add sign-out that revokes it.
- Show the localized (Spanish/English) "no access to this recipe book" notice for 403, with no recipe data rendered.
- Add unit and Playwright tests with controlled responses.

**How we will check it is finished**

- A member signs in, stays in after the JWT expires (shortened lifetime in tests) and after closing and reopening the app; after signing out they must sign in again.
- A non-member sees the notice and no recipe data; an unsigned visitor is sent to sign in.
- Unit and browser tests pass, desktop and mobile layouts.

**Result that this step leaves**

Frontend code and tests, and translated texts in the existing i18n files.

### Step 5 · Verify the full access flow and document configuration

**What we want to achieve**

Show that the story is done: both members open the same book and nobody else can.

**What we will do**

- Run the six acceptance criteria with the two real Google accounts and one unauthorized account, against a local API and database.
- Update the frontend and backend guides and the error-code contract; list the configuration and secret names and their purpose.
- Record what remains for #42 (public origin, HTTPS, hosting).

**How we will check it is finished**

- Each acceptance criterion has a recorded result; anything not checked (for example outside the home) is stated as such.

**Result that this step leaves**

Closing section of this document and updated guides.

## 6. Story closing

Pending. The original plan stays in the sections above.

### Final result

Pending.

### Changes from the original plan

Pending.

### Validation done

Pending.

### Pending work and limits

Pending.

## 7. Final technical reference

Pending.

## 8. Keywords

access, authentication, authorization, Google sign-in, JWT, household members, recipe book, Angular, ASP.NET Core
