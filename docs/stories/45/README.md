# 45 · Prepare household authentication for multiple services

**Issue:** [#45](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/45) · refined story: [story.en.md](story.en.md) ([Spanish](story.es.md))
**Plan date:** 2026-12-02
**Plan status:** Agreed (2026-12-02)
**Story status:** Closed (2026-12-02)
**Last review:** 2026-12-02 (closing)
**Origin:** Plan made before the work

## 1. Objective

The API signs its session tokens with a shared secret. Any other service that had to check a
session would need that secret, and with it could also create sessions. The token does not say
which household the member belongs to, and the application has no household at all. The goal is
that other parts of HappyMeal, starting with the menu planner (#38), can check a member's
session and know their household without being able to create sessions.

Members see no difference: they keep signing in as today and nobody has to sign in again when
this is released. The story builds no new service and no household management. It is done when
a checker that cannot create sessions accepts real ones, recognizes the member and the
household, and rejects bad ones.

## 2. Context

- `AccessTokenIssuer` signs with HS256 and the same `Authentication:Jwt:SigningKey` is used to
  validate. The token carries `sub` (member id) and `email` and lasts 15 minutes.
- The refresh token is a random value stored hashed in the database and rotated on each use. It
  does not depend on the signing key.
- The frontend renews the session shortly before it expires and, after a `401`, renews and
  retries once.
- The API checks on every request that the email still belongs to a household member.
- There are tables for members, refresh tokens and recipes, but nothing links them to a
  household. Recipe names are unique across all visible recipes.
- Caddy forwards only `/api/*` to the API, so any other path of the API is reachable only from
  inside the server.
- There is no message broker and no second service.

### Impact on what is already deployed

- **The new API does not start without the private key.** Before merging into `develop`, the
  owner adds it to `/etc/happymeal/runtime.env` and reinstalls `compose.testing.yml` with
  `install.sh`, with no other deployment in between. Otherwise the deployment ends in
  `needs-recovery` and blocks later ones, as warned in #35. Steps 4 and 5 cover it.
- **Tokens issued before the release stop being accepted.** The next request answers `401` and
  the frontend renews the session by itself with the refresh token. Nobody signs in again.
  Steps 2 and 5 cover it.
- **The database changes.** A migration creates the household and assigns members and recipes to
  it. Going back to the previous image after the migration is not enough: it does not know the
  household columns, so the recovery has to be reviewed, using the backup that the deployment
  takes before migrating. Step 1 covers the migration; step 5 the backup check.
- **The old secret.** `JWT_SIGNING_KEY` stays in `runtime.env` until the release is verified, in
  case it is needed to go back, and is removed afterwards (step 5).
- **A guide is wrong today.** The deployment guide says that changing the signing key closes all
  sessions. It does not, because renewal uses the refresh token. Step 4 corrects it.

## 3. Starting decisions

| Decision | Reason | Alternative considered |
| --- | --- | --- |
| Sign session tokens with ES256. Only the API holds the private key | Other services can check sessions and cannot create them (business rule 1) | RS256: equally valid, with bigger keys and tokens. Keep HS256 and share the secret: any service could create sessions |
| The API publishes the public key with the standard OIDC discovery and JWKS documents, reachable only inside the server | A service only needs the address of the API, and a key replacement needs no change in it | Copy the public key into the configuration of each service: every replacement touches all of them |
| The token carries a `household_id` claim | The household comes from the session (rule 2) with no table, message or call in the other services. The delay of up to 15 minutes is already accepted (rule 8) | Replicate membership through `HouseholdMembershipChanged` events, as the [roadmap](../roadmap/README.md) planned: needs RabbitMQ, which does not exist yet. Ask the API on each request: the planner would stop when the API is down. Configure the single household id in each service: it would not come from the session |
| Introduce the household in minimal form: a household table, `HouseholdId` on members and recipes, and recipe queries filtered by the caller's household | Adding it later means migrating more data, and the epic requires household access to be enforced | Store the household without filtering: less work, but access by household would not be applied |
| The private key is one single-line setting in `runtime.env`, like today's secret | Same mechanism the server already uses; best option until there is a key vault | A key file mounted in the container: adds file permission handling |
| The checker is a minimal service inside the tests, configured only with the address of the API | Demonstrates the story without deploying anything new | A separate container deployed on the server |
| Replacing the key is manual. After a suspected leak, the services that check sessions are restarted | They cache the public key; a restart makes them drop the leaked one | Accept both keys for a while: not needed, because members renew their session without signing in |

The `household_id` claim departs from the roadmap only for **membership**. The way recipes reach
the menu planner is not decided here; it belongs to #38. If a service ever needs the list of
members without a request in progress (for example a weekly notice), membership replication can
be added then without undoing the claim.

## 4. Overview of the steps

| Step | What we will do | Expected outcome |
| --- | --- | --- |
| 1 · Add the household to members and recipes | Create the household, assign existing data to it with a migration and filter recipes by the caller's household | Every member and recipe belongs to the single household, none is lost, and recipe queries only return that household's recipes |
| 2 · Sign session tokens with ES256 and include the household | Replace the shared secret with a private key and add the `household_id` claim | The API issues and accepts the new tokens, and an open session renews without signing in again |
| 3 · Publish the public key and prove it with a checker | Expose the discovery and JWKS documents and write the test checker | A checker without the private key recognizes member and household, and rejects forged, altered and expired tokens |
| 4 · Prepare the key in the deployment and document its replacement | Update Compose files, examples and guides, with the planned and emergency procedures | The owner can install and replace the key by following the guide |
| 5 · Release to the homelab and verify | Prepare the server, merge, deploy and check | The application works, the recipes are there, nobody signed in again, and the old secret is removed |

```mermaid
flowchart TD
    P1["1. Household for members and recipes"] --> P2["2. ES256 tokens with household"]
    P2 --> P3["3. Public key and checker"]
    P2 --> P4["4. Key in deployment and replacement guide"]
    P3 --> P5["5. Release and verification"]
    P4 --> P5
```

## 5. Description of the steps

### Step 1 · Add the household to members and recipes

**What we want to achieve**

The household exists as data, so the session can name it and recipes can be restricted to it.

**What we will do**

- Add a household table with one household.
- Add `HouseholdId` to members and recipes, with a migration that assigns all existing rows.
- Make configured members and new recipes belong to a household.
- Filter every recipe query and change by the caller's household.
- Make the unique recipe name apply within a household.

**What you need to understand**

A migration is a versioned change of the database schema. This one also fills the new column in
existing rows, which is why it is tested against a database that already holds recipes.

**How we will check it is done**

- A test migrates a database with members and recipes and finds all of them in the household.
- A member added by configuration after the migration belongs to it too.
- A test with a recipe of another household shows that it cannot be listed, read or changed.
- The existing recipe tests still pass.

**Result of this step**

Domain, persistence and migration changes in `Happymeal-BE`, with their tests.

### Step 2 · Sign session tokens with ES256 and include the household

**What we want to achieve**

Only the API can create sessions, and each session says which household it belongs to.

**What we will do**

- Replace the signing key setting with a private key, and stop the application at startup with a
  clear message when it is missing or invalid.
- Give each key an identifier (`kid`) in the token header.
- Add the `household_id` claim and accept only ES256 tokens.
- Update the test setup, which signs tokens with the current secret.

**What you need to understand**

With a key pair, the private key signs and the public key only verifies. The token content is
readable by whoever holds it; the signature stops it from being altered.

**How we will check it is done**

- Sign-in and refresh return an ES256 token with `sub`, `email` and `household_id`.
- A token signed with HS256 receives `401`.
- A test shows that a refresh token issued before the change obtains a new session.
- The API does not start with a missing or invalid key.

**Result of this step**

Authentication changes in `Happymeal-BE`. The sign-in flow and the frontend do not change.

### Step 3 · Publish the public key and prove it with a checker

**What we want to achieve**

Another service can check sessions knowing only where the API is.

**What we will do**

- Expose the OIDC discovery document and the JWKS with the public key, without authentication.
- Write a minimal checker in the tests that is configured only with the address of the API.
- Test rejection of forged, altered and expired tokens, and the key replacement.

**What you need to understand**

JWKS is a standard document listing public keys by `kid`. The discovery document tells where it
is. The .NET JWT validation reads both, caches them and asks again when it sees an unknown `kid`.

**How we will check it is done**

- The checker accepts a session of each of the two members and reads the same household.
- It rejects a token signed with another key, an altered one and an expired one.
- The published documents contain no private key material.
- After replacing the key, the checker accepts new tokens, and after a restart it rejects the
  old ones.
- The documents are not reachable through the public web address.

**Result of this step**

The two endpoints and the checker tests, which also serve as the example for #38.

### Step 4 · Prepare the key in the deployment and document its replacement

**What we want to achieve**

The owner can install the key and replace it without help.

**What we will do**

- Pass the new setting in `compose.testing.yml` and `docker-compose.prod.yml`, and update
  `.env.example`.
- Document how to generate the key, where it goes, and the order of the release.
- Document the planned replacement and the one after a suspected leak, and correct the statement
  that changing the key closes sessions.

**How we will check it is done**

- Compose refuses to start with a clear message when the setting is missing.
- The deployment and installation tests pass.
- A key generated with the documented command starts the API.
- No real key is in the repository.

**Result of this step**

Updated files in `Happymeal-BE`, with the instructions in `deploy/README.md` and the backend
`README.md`.

### Step 5 · Release to the homelab and verify

**What we want to achieve**

The change runs on the server and members do not notice it.

**What we will do**

- Owner: add the key to `runtime.env`, keep `JWT_SIGNING_KEY`, and reinstall the Compose file.
- Merge into `develop` and follow the deployment.
- Check the application with a session that was open before the release.
- Owner: remove `JWT_SIGNING_KEY` once verified.

**How we will check it is done**

- The deployment is healthy and a pre-migration backup exists.
- A member who was signed in keeps using the application without signing in.
- The recipes that existed before are still there.

**If something fails**

If the deployment ends in `needs-recovery`, follow the recovery section of the deployment guide:
check the key setting, the installed Compose file and the migration log before retrying.

**Result of this step**

A recorded result of the checks.

## 6. Closing the story

The original plan stays in the sections above.

### Final result

Delivered and deployed on 2026-12-02. Other parts of HappyMeal can check a member's session and
read their household with the public key of the API, and cannot create sessions. The owner
reports that the open session kept working after the release, with no new sign-in, and that the
earlier recipes are there.

Pull requests: [#42](https://github.com/juampiii/HappyMeal/pull/42) (backend),
[#43](https://github.com/juampiii/HappyMeal/pull/43) (deployment) and
[#44](https://github.com/juampiii/HappyMeal/pull/44) (into `develop`, merge commit `428839e`).
The deployment succeeded on its first run
([run 46876131113](https://github.com/juampiii/HappyMeal/actions/runs/46876131113)), with no
manual recovery.

After the checks, the owner removed `JWT_SIGNING_KEY` from `runtime.env` (reported).

Follow-up: [task 47](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/47) holds the minor
findings listed below.

### Changes from the original plan

| Plan step | Planned | Done | Reason |
| --- | --- | --- | --- |
| 1 | A household table with one household | The household also has a name (`Home`) | Owner's decision before implementation |
| 4 | `compose.testing.yml` and `docker-compose.prod.yml` | Also `docker-compose.yml` | It reads the same setting |

The first key generation command agreed for step 4 produced SEC1 instead of PKCS#8, so the API
would not have started with it. It was corrected before any code used it. Other choices the plan
left open are in [implementation/decisions.md](implementation/decisions.md); the most visible one
is that the API takes the caller's household from the member record, and the `household_id`
claim is for other services.

### Validation performed

Verified:

- CI of the final pull request and of the merge commit: tests (including .NET on Linux and the
  frontend tests), publication and deployment succeeded.
- Before the merge, locally: build with code style, 161 unit and 118 integration tests; web
  smoke test and deployment and installation tests; an upgrade rehearsal over a database with
  data, where the old access token got 401, the old refresh token obtained an ES256 session with
  `household_id` and the earlier recipe remained.
- Independent review of each substep and of each whole branch.
- Read-only requests after the deployment: `/` 200; `/api/recipes` without a token 401; on the
  public address `/.well-known/jwks.json`, `/.well-known/openid-configuration` and `/health`
  return the application page and not the API; `/health` inside the server 200.

Reported by the owner, not seen in this closing:

- `JWT_PRIVATE_KEY` added to the server and the Compose file reinstalled before the merge.
- On the server: the key documents hold one EC P-256 key with `kid` and no private member, the
  migration log ends with `Done.`, the deployed commit is `428839e` and its backup exists.
- The session opened before the release kept working and the earlier recipes are listed.
- `JWT_SIGNING_KEY` was removed from `runtime.env` after the verification.

Not verified: replacing the key on the server (planned or after a leak), the recovery steps of
the guide, and a new Google sign-in after the release. Rejection of forged, altered and expired
sessions is shown by the test checker, not against the server.

### Pending work and limitations

- A service that checks sessions rejects the first request with a new `kid` before reading the
  documents again, reads them again at most every 5 minutes, and without a restart still
  accepted tokens of the old key. Restart those services after a suspected leak (matters for #38).
- A member whose access was removed keeps access to other services until the session expires
  (at most 15 minutes), as agreed.
- The issuer is `happymeal`, not a URL. A strict OIDC library outside .NET may reject it.
- Going back to the previous image needs a reviewed recovery: it does not write the household
  columns.
- Guide: `openssl` is not listed among the server tools, and the procedure after a leak does not
  say what to do while `needs-recovery` exists.
- Code: `Household.Create` guards its arguments instead of returning `Result`;
  `JwtSigningKey.PrivateKey` could be internal; decoded key bytes are not zeroed.
- The architecture skill says every recipe read takes the household id; the id existence check
  does not.

## 7. Final technical reference

| Topic | Reference |
| --- | --- |
| Public contract (token, key documents, recipes, data model) | [implementation/contract.md](implementation/contract.md) |
| Setting | `Authentication:Jwt:PrivateKey` (`JWT_PRIVATE_KEY`): private key that signs session tokens |
| Endpoints | `GET /.well-known/openid-configuration`, `GET /.well-known/jwks.json` (anonymous, inside the server only) |
| Database | `Households`; `HouseholdId` on `HouseholdMembers` and `Recipes`; migration `20261202105445_AddHousehold` |
| Key code | `JwtSigningKey`, `AccessTokenIssuer`, `KeyDocumentsController`, `ICurrentHousehold` |
| Example of a service that checks sessions | `tests/Happymeal.IntegrationTests/Auth/SessionCheckerService.cs` |
| Install and replace the key, release order, recovery | [deployment guide](../../../Happymeal-BE/deploy/README.md) |
| Operational requirements of the release | [implementation/operations.md](implementation/operations.md) |

## 8. Keywords

authentication, JWT, ES256, JWKS, OIDC discovery, household, key rotation, migration
