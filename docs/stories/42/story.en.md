# Host the recipe book frontend in a Docker container on the server

**Work item:** [#42](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/42) (parent epic [#33](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/33))
**Status:** Ready for technical planning

## User story

As a HappyMeal household member, I want to open the recipe book in a browser, including the one on my phone, through a frontend hosted in a Docker container on the homelab server, so that I can use the application without running Angular on a development machine.

## Context and problem

- From the work item: story #34 delivers the Angular interface and verifies its production build. The existing deployment publishes the API and migrations but does not package or host the frontend. This story completes that operational capability without adding recipe book features.
- From the work item comment of 2026-11-30: story #36 (mobile/PWA) was postponed, so this story is now what makes the recipe book usable from a phone: with the frontend hosted and reachable over HTTPS, the phone browser is enough. The refinement must include the check "open it from a phone and use the main flows"; whatever fails there decides whether #36 is reactivated.
- From the epic: both household members use the application from their phones, including outside the home; access is restricted to household members with Google sign-in and HTTPS; it runs in the existing homelab.
- From the work item comment of 2026-11-29 (inputs from #35): Google sign-in only works from `localhost` or an HTTPS origin, so the real HTTPS address of the frontend must be known to the sign-in provider. Whether Google accepts a DuckDNS name is still an open question. Real sign-in from a phone outside the home network was not tested in #35.

## Business rules

- The production frontend runs in a Docker container on the server, with no development server involved.
- The interface is reachable from outside the home over HTTPS, not only from the local network. Access control stays with the household sign-in of #35.
- The interface uses one stable HTTPS address. For this trial the address must be free of cost.
- A new frontend version is published in the same way and on the same trigger as the existing API deployment, with no extra manual steps for the owner.
- The frontend comes back by itself after a server restart. The owner can tell whether it is up with a simple check.
- If the API is unreachable, the user sees a clear localized error instead of a blank page.
- The recipe flows and the Spanish/English localization delivered in #34 are preserved.
- No secrets in the repository or in the public frontend resources.

## Acceptance criteria

### Happy path

- Given the Docker server is available, when the production frontend image is deployed, then the interface can be opened from another device, inside or outside the home network, through the agreed HTTPS address, without a development server.
- Given the deployed interface, when a user lists and views recipes and completes the draft, publish and hide flows, then they work against the deployed API.
- Given a recipe detail URL, when it is opened directly or reloaded, then the detail page is shown.
- Given the deployed interface, when the language is Spanish or English, then texts and localized errors work as in #34.
- Given a new frontend version is merged, when the same deployment trigger as the API runs, then the new version is served without extra manual steps.
- Given each household member's own phone, including outside the home network, when they sign in, list and view recipes, create a draft, publish, hide and switch language, then the outcome of each flow is recorded, and any failure is the input to decide whether #36 is reactivated.

### Errors

- Given the API is unreachable, when a user opens or uses the interface, then a clear localized error is shown instead of a blank page.
- Given the server restarts, when it is back up, then the frontend is available again without manual action.
- Given the owner wants to know the state, when they run the simple check, then it tells whether the frontend is up.

### Edge cases

- Given a recipe detail URL on a phone outside the home network, when it is reloaded, then the detail page is still shown.

## Out of scope

- New recipe book features.
- Completing the household access controls (#35).
- Installing the application as a PWA (#36, postponed).
- A paid domain, unless the owner decides otherwise (see the fallback decision under Confirmed decisions).

## Confirmed decisions

- Network scope: reachable from outside the home over HTTPS (confirmed 2026-11-30).
- Address: one stable HTTPS address, preferably free for this trial, such as a free subdomain service, rather than a purchased domain (confirmed 2026-11-30, with the free preference).
- Release: same way and trigger as the existing API deployment (confirmed 2026-11-30).
- Failure behavior: automatic recovery after a restart, clear localized error when the API is down, simple up/down check for the owner (confirmed 2026-11-30).
- Phone check: both members on their own phones, also outside the home network, covering sign-in, listing and viewing, creating a draft, publishing, hiding and switching language; failures are recorded and feed the #36 decision (confirmed 2026-11-30).

- Fallback for the address: if no free address is accepted by Google sign-in, the story pauses and the owner decides then whether to pay for a cheap own domain; the story does not assume a paid domain on its own (confirmed 2026-11-30).

## Pending proposals

None.

## Open questions

1. Technical, non-blocking, to solve during planning: whether Google accepts the free address as a sign-in origin. Research of 2026-11-30: Google's documented rules (HTTPS, no raw IPs, no wildcards, host under a public suffix) are met by a `duckdns.org` subdomain, which is in the Public Suffix List, and no Google document or user report found excludes it. No source confirms a successful registration, so it is likely but not confirmed; the Google console shows an immediate rejection if it fails. Other free dynamic DNS names (no-ip, dynu, freeddns, dynv6) are in the same list as fallbacks. A GitHub subdomain only serves static pages hosted by GitHub, so it does not fit a container hosted on the homelab.

## Dependencies

- #34 (done): provides the interface and API to deploy.
- #35: household sign-in; its Google client must accept the real HTTPS address chosen here, and the API needs its runtime settings on the server.
- #36 (postponed): reactivated only if the phone check fails on layout or if installation as a PWA is wanted.
