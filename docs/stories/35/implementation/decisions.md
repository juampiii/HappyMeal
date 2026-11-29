# Decisions · 35 · Access the shared household recipe book

| # | Date | Decision | Why | Alternative discarded | How to undo | Taken by |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | 2026-11-29 | BE and FE live in one git repo; two branches/PRs from `develop`: `feature/35-access-household-recipe-book-be` and `-fe`, one worktree each | User choice | One branch/one PR | Delete branches/worktrees | User |
| 2 | 2026-11-29 | Mode `parallel`, base `develop`, contract in `contract.md` | User choice | Sequential | Switch mode in state.json | User |
| 3 | 2026-11-29 | HS256 signing key; refresh token in browser storage (localStorage) with rotation; cookie HttpOnly deferred to #42 | Recommended, approved | Asymmetric key; HttpOnly cookie | Change in BE auth config / FE storage service | User |
| 4 | 2026-11-29 | New production packages: Microsoft.AspNetCore.Authentication.JwtBearer, Google.Apis.Auth (BE); Google Identity Services loaded by script (FE, no npm) | Approved | Hand-written JWT/Google validation | Remove packages | User |
| 5 | 2026-11-29 | New tables HouseholdMember (email unique, case-insensitive) and RefreshToken (hashed) with migrations | Approved | Config-only email list | Revert migrations | User |
| 6 | 2026-11-29 | Story docs and `implementation/` stay in the checkout on branch `docs/35-access-household-recipe-book`, not in feature branches | Feature branches start from `develop`, which lacks the plan | Copy docs into feature branches | n/a | Orchestrator |
| 7 | 2026-11-29 | Integration and Playwright tests run locally; commit and push+PRs allowed | User choice | Leave to CI | n/a | User |

## Deviations from the plan

| Plan step | Planned | Done | Reason |
| --- | --- | --- | --- |

## Addendum
| # | Date | Decision | Why | Taken by |
| --- | --- | --- | --- | --- |
| 8 | 2026-11-29 | Story docs live in `docs/stories/35/` (README, implementation/); AGENTS.md convention updated. Older issues 14, 23, 34 remain in `docs/issues/` | User correction | User |
| 9 | 2026-11-29 | FE: client id via `GOOGLE_CLIENT_ID` injection token with placeholder; refresh ends session only on 401/403; sign-out clears local session first | Implementer choices, easily reversible | Orchestrator |
| 10 | 2026-11-29 | be-1: email stored normalized (trim+lowercase) with plain unique index; query uses IHouseholdMemberRepository directly; seeder from Program.cs, no-op without config. Review minors logged: verify migrate-before-API ordering in compose (phase 3) | Reviewer pass; reversible | Orchestrator |
| 11 | 2026-11-29 | `dotnet format --verify-no-changes` is red before this story (29 errors, generated migrations); not used as a blocker, only new non-generated files must be clean | Pre-existing | Orchestrator |
| 12 | 2026-11-29 | Node/npm not installed: FE format check, unit tests, build and Playwright are left to the PR CI. FE substeps get code review only; PR must say FE was not verified locally | User: "Déjala para el CI" | User |
| 13 | 2026-11-29 | be-2: added ErrorType.Unauthorized (+401 mapping) so auth.invalidGoogleToken returns 401 per contract; Google options not validated at startup; InternalsVisibleTo DynamicProxyGenAssembly2 for NSubstitute | Needed by contract; reviewer pass | Orchestrator |
| 14 | 2026-11-29 | fe-3: opt-in live lifecycle e2e (HAPPYMEAL_LIVE_API=1) sends no bearer token and will get 401 against the protected API; left as is and noted in the PR. Default suite is unaffected | Easy to undo, not default CI, BE test setup unknown | Orchestrator |
| 15 | 2026-11-29 | be-3: RefreshToken stores nullable DisplayName (copied on rotation) so refresh can return member.displayName; no FK RefreshToken→HouseholdMember (removed member must yield 403, not cascade); xmin row version guards rotation races; startup fails without a >=32-byte Authentication:Jwt:SigningKey (except Testing); ErrorType.Forbidden→403 added | Implementer choices inside the approved RefreshToken table; reversible via migration | Orchestrator |
| 16 | 2026-11-29 | be-3 review minors accepted and listed as limits in the PR: sign-out racing a refresh rotation can leave the successor token valid until expiry; expired RefreshTokens are never purged (follow-up) | Rare for a household app; not in story | Orchestrator |
| 17 | 2026-11-29 | Deployment wiring of new settings (Authentication__Jwt__SigningKey, Authentication__Google__ClientId, Household__Members__N) goes in the BE branch: required `${VAR:?}` in docker-compose.yml, docker-compose.prod.yml, deploy/compose.testing.yml; names only in .env.example; documented in README. Real values on the testing server are a user step | User answer 2026-11-29 ("En esta rama") | User |
| 18 | 2026-11-29 | FE: Google client id is a public identifier (not a secret); it is set in a tracked config constant and the placeholder must fail visibly with a localized "not configured" message. FE hosting/deploy stays in #42 | Reversible, keeps story local; client ids are not secrets | Orchestrator |
| 19 | 2026-11-29 | FE: an ended session mid-edit redirects to sign-in and loses unsaved recipe input (documented; no draft restore). Cross-tab sign-out sync and clearing the local session on 403 notMember are added | Story does not require draft restore; rare event | Orchestrator |
| 20 | 2026-11-29 | BE: `deploy/happymeal-deploy` readiness check now polls only /health (the /api/recipes probe would return 401 and fail every automated deploy); deploy/README.md updated. Existing servers need the 4 new variables in /etc/happymeal/runtime.env before the next deploy | Direct consequence of protecting the recipe API and of approved decision 17; reversible | Orchestrator (flag in PR) |
| 21 | 2026-11-29 | Node 24.16.0 installed per-user (zip from nodejs.org, SHA-256 verified, user PATH) at the user's request; FE verified locally: format:check OK, 98 unit tests pass, build OK, Playwright 38 passed / 6 skipped (live suite). BE: build OK, 153 unit + 93 integration tests pass | User: "instala node local" | User |
| 22 | 2026-11-29 | Local Docker deployment (postgres, migrate, api on :8080; FE `ng serve` on :4200 proxied to it) uses dummy Google client id and member emails in `C:/Repos/HappyMeal-wt/local.env` (outside git); real Google sign-in not exercised | Real client id/emails not provided yet | Orchestrator |
