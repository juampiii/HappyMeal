# 42 · Host the recipe book frontend in a Docker container on the server

**Issue:** [#42](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/42) · refined story: [story.en.md](story.en.md) ([Spanish](story.es.md))
**Plan date:** 2026-11-30
**Plan status:** Agreed (2026-11-30)
**Story status:** Partial (code merged, deployed and used from a phone; recovery and network checks of step 5 not recorded)
**Last review:** 2026-11-30
**Origin:** Plan made before the work

## 1. Objective

Today the recipe book interface only runs through the Angular development server, and the
existing deployment publishes the API and its migrations but nothing for the frontend. The
goal is that the production build of the frontend runs in a Docker container on the
homelab, reachable over HTTPS from another device, so both household members can use the
recipe book from a phone browser without a development machine.

The result is used as a plain web address: a member opens it on their phone, signs in with
Google and uses the existing flows (list, view, draft, publish, hide, Spanish/English). The
story adds no recipe features, does not complete the access rules of #35 and does not
install the app as a PWA (#36). Opening it on both phones outside the home network is the
check that decides whether #36 is reactivated.

## 2. Context

- The Angular app calls the API with relative paths (`/api/recipes`, `/api/auth/google`, ...)
  and the repository states that no CORS policy is needed. In production the frontend and
  the API must therefore share one origin, with a proxy forwarding `/api` to the API.
- The Google client id is empty in the build. The app already accepts a runtime override
  (`window.__HAPPYMEAL_GOOGLE_CLIENT_ID__`) that a hosting page can define before the bundle
  loads; the client id is public, not a secret.
- The deployment pipeline (`.github/workflows/testing.yml`) runs tests, publishes the `api`
  and `migrate` images to GHCR and asks the server, over a restricted SSH command, to run
  `happymeal-deploy`. That script and `compose.testing.yml` are copies installed by `root`
  with `install.sh`; the pipeline cannot change them.
- The homelab has no reverse proxy or certificates yet. Its router forwards only TCP 2222 to
  SSH, and a custom firewall needs explicit rules for every public port (SSH needed two
  systemd drop-ins). Docker, the wiki and the DuckDNS updater are the only fixed services
  reported; the name `homepilab-juampi.duckdns.org` already points at the public address.
- The API publishes port 8091 on the whole local network; `happymeal-deploy` checks
  `http://127.0.0.1:8091/health` from the server itself.

### Impact on what is already deployed

- **Server files.** The new `web` service and its settings only reach the
  server when an administrator reinstalls `compose.testing.yml` and `happymeal-deploy` with
  `install.sh`, as happened in #35. Reinstalling both before merging is the safe order. If
  the pieces are mixed, nothing breaks: the old script never starts `web`, and the new
  script fails on `compose pull web` before it stops anything. Step 3 covers this and the
  deploy guide must say it.
- **API port.** After the change the API listens only on the server itself
  (`127.0.0.1:8091`), so the proxy is the only way in. The health check is unaffected.
  Step 3 covers it.
- **Public exposure.** Ports 80 and 443 become reachable from the Internet. The proxy
  forwards only `/api/*`; `/health` and other API paths stay internal. Sign-in rules from
  #35 are the access control. Step 4 covers the router and firewall.
- **Existing SSH deployment.** The name, port 2222 and the restricted deploy command do not
  change.
- **Registry.** The new `happymeal-web` package in GHCR is private by default and must be
  made public by the owner, as the other two were (step 2).

## 3. Starting decisions

| Decision | Reason | Alternative considered |
| --- | --- | --- |
| One container based on Caddy serves the Angular build, forwards `/api` to the API and obtains and renews the HTTPS certificate by itself | Fewest pieces; keeps the same origin the app needs; no certificate scripting | nginx plus a separate TLS proxy container: more flexibility for later services, more to maintain now. Cloudflare Tunnel: avoids open ports but needs an own domain, and the story asked for a free address |
| Reuse `homepilab-juampi.duckdns.org` for the web (confirmed 2026-11-30) | The server already keeps it updated; HTTPS on 443 and SSH on 2222 can share the name | A new DuckDNS name only for HappyMeal: needs registration and a change to the updater timer |
| Ports 80 and 443 are free and will be published (confirmed 2026-11-30) | The certificate is obtained by Caddy over those ports | Other ports or a shared proxy: only if step 4 finds something already listening |
| The API listens only on the server (`127.0.0.1:8091`) once the proxy exists (confirmed 2026-11-30) | Single public path, with only `/api/*` forwarded | Keep it open on the local network: wider exposure for no need |
| The Google client id is injected into the container at start from the existing `GOOGLE_CLIENT_ID` setting | Same value the API already uses; no rebuild per environment | Bake it into the build: ties the image to one client |
| The web image is published in the existing pipeline and deployed by the same `happymeal-deploy` run, after the API is verified | Same trigger and no extra manual step, as agreed in the story | A separate workflow: a second trigger and a second ordering rule |
| If the web container fails after the API is healthy, the run ends in failure but does not create `needs-recovery` | The API and database are fine; blocking future deployments would be disproportionate | Treat it like a migration failure: blocks every later deployment until manual recovery |
| Step 4 (network exposure) is done by the owner, following exact instructions | Router and firewall are outside what this repository or Actions can change | Automate it: not possible from here |

### Pending doubts

| Doubt | How it will be resolved | Step that depends on it |
| --- | --- | --- |
| Does Google accept `homepilab-juampi.duckdns.org` as an authorized JavaScript origin? Research found it likely, not confirmed | Add the origin in the Google Cloud console; it rejects immediately if not. If rejected, the story pauses and the owner decides (see the story) | 4, 5 |
| Does the server firewall keep the new 80/443 rules after Docker restarts, as happened with SSH? | Compare with the SSH drop-ins, apply the same pattern, check after restarting Docker | 4 |
| Is a household member missing from the Google consent screen test users? | Check the consent screen settings when registering the origin | 4, 5 |
| Does the router allow reaching the public name from inside the home? | Not needed: the check uses mobile data outside the home | 5 |

## 4. Overview of the steps

| Step | What we will do | Expected outcome |
| --- | --- | --- |
| 1 · Build the frontend production image with Caddy | Add a Dockerfile that builds Angular and serves it with Caddy: direct URLs reload, `/api` is forwarded, the Google client id is injected at start, HTTPS is automatic when a host name is set. Test it in CI | An image that, started locally with a stub API, serves the app, reloads a detail URL and forwards `/api`, checked in CI |
| 2 · Publish the web image to GHCR with the API and migration images | Extend `publish-images.sh` and the workflow to build and push `happymeal-web:sha-<commit>`, without replacing existing tags | `happymeal-web` exists in GHCR for the merged commit, public and downloadable anonymously |
| 3 · Run the web container from the server Compose through the deployment script | Add the `web` service and the setting for the host name to `compose.testing.yml`, restrict the API port to the server, make `happymeal-deploy` pull and start `web` after the API is healthy, and extend `test-deploy.sh` | A simulated deployment updates `web` after the API, and a web failure ends in error without blocking later deployments |
| 4 · Expose ports 80 and 443 and register the HTTPS origin in Google (owner-run) | Reinstall the server files, forward 80/443 in the router, open them in the firewall, register the origin in Google | The public name answers on 443 with a valid certificate and Google accepts the origin |
| 5 · Verify sign-in and the main flows from both phones outside the home, and document | Merge, deploy, both members test on mobile data, record the results and update the guides | A recorded result per flow and per phone, and updated deploy and frontend guides |

```mermaid
flowchart TD
    P1["1. Frontend production image with Caddy"] --> P2["2. Publish web image to GHCR"]
    P2 --> P3["3. Web container in server Compose and deployment script"]
    P4["4. Ports 80/443 and Google origin (owner-run)"] --> P5["5. Phone verification and documentation"]
    P3 --> P5
```

Step 4 does not depend on the code steps and can be prepared in parallel; its server file
reinstall needs the files produced in step 3.

## 5. Description of the steps

### Step 1 · Build the frontend production image with Caddy

**What we want to achieve**

A single image that contains the production build and everything needed to serve it, so the
rest of the story only has to publish and run it.

**What we will do**

- Add `Happymeal-FE/Dockerfile` with two stages: build with the Node version from
  `.nvmrc` (`npm ci`, `ng build`), then copy the output into a Caddy image.
- Add a Caddy configuration that: falls back to `index.html` for unknown paths (so a detail
  URL opens directly and on reload), forwards `/api/*` to the `api` service, and uses a
  host name setting so that a real name enables automatic HTTPS and an empty or local value
  serves plain HTTP for tests.
- Inject the Google client id at container start: the page loads a small generated script
  that defines `window.__HAPPYMEAL_GOOGLE_CLIENT_ID__` before the bundle. Add the matching
  script tag to `index.html` and an empty default for development.
- Add `Happymeal-FE/.dockerignore` and a health endpoint for the container.
- Add a CI smoke test in `testing.yml`: build the image, start it next to a stub API and
  check the points under acceptance.
- Mention the packaging and the runtime settings in `Happymeal-FE/README.md`.

**What you need to understand**

*Single-page app fallback:* Angular handles routes in the browser, so the server must answer
any path such as `/recipes/123` with `index.html`; otherwise reloading that page gives a
404. *Same origin:* the browser sees one address; the proxy sends `/api` calls to the API
behind it, which is why no CORS is needed. *Automatic HTTPS:* when Caddy knows a public
host name and can be reached on ports 80 and 443, it requests and renews the certificate
itself.

**How we will check it is finished**

- Started with the stub API, `/` returns the app and a detail path such as `/recipes/abc`
  returns the same page, not a 404.
- `/api/recipes` reaches the stub API and `/health` is not forwarded.
- The generated script contains the client id given at start and is empty when none is
  given.
- The image build and smoke test pass in CI; formatting, unit tests and the existing
  Playwright checks still pass.

**If something fails**

Check the Angular output folder name in `angular.json`, the Caddy configuration with its
validate command, and that the proxy target name matches the Compose service.

**Result this step leaves**

`Happymeal-FE/Dockerfile`, the Caddy configuration, `.dockerignore`, the `index.html`
change, the CI smoke test and the frontend README update.

### Step 2 · Publish the web image to GHCR with the API and migration images

**What we want to achieve**

Make the frontend available to the server as a versioned, anonymously downloadable image,
the same way the API already is.

**What we will do**

- Extend `deploy/publish-images.sh` so it also builds `Happymeal-FE` and pushes
  `ghcr.io/juampiii/happymeal-web:sha-<commit>`, keeping the rule that an existing tag is
  never replaced and a partial publication can be retried. The script currently uses one
  build context; each component gets its own.
- Update the `publish` job summary in the workflow.
- Ask the owner to switch the new GHCR package to **Public** after the first publication.

**What you need to understand**

*GHCR packages* are created private by default even in a public repository; the server
downloads without credentials, so the package must be public. The same commit tag for the
three images lets one deployment refer to a coherent version.

**How we will check it is finished**

- A run on `develop` publishes the three images for the same commit.
- Re-running it preserves existing tags and publishes only a missing one.
- `docker manifest inspect` on the web image works without signing in.

**If something fails**

If the anonymous check fails, the package is probably still private.

**Result this step leaves**

Updated `publish-images.sh` and workflow, and the public `happymeal-web` package.

### Step 3 · Run the web container from the server Compose through the deployment script

**What we want to achieve**

Have the same deployment that updates the API also start or update the web container, with
the API reachable only through the proxy.

**What we will do**

- Add the `web` service to `deploy/compose.testing.yml`: the GHCR image for the commit tag,
  ports 80 and 443, a volume for certificates, the host name and the client id from
  `runtime.env`, `restart: unless-stopped` and a health check.
- Publish the API only on `127.0.0.1:8091`.
- Make `happymeal-deploy` pull `web` with the other images before stopping anything, and,
  after the API is verified and the recovery marker removed, start `web` and wait for it
  to be healthy. A web failure exits with an error and does not create `needs-recovery`; a
  re-run with the same commit retries it.
- Extend `test-deploy.sh` with: web updated after the API, web failing without blocking
  later deployments, missing web image failing before the API is stopped.
- Document the new setting for `runtime.env`, the reinstall order and the new checks in
  `Happymeal-BE/deploy/README.md` and the local `docker-compose.prod.yml` if it applies.

**What you need to understand**

The server runs copies of these files installed by `root`; the pipeline cannot edit them.
A change here is inert until the administrator reinstalls it with `install.sh`. The API
failure rules stay as they are: only a failure after migrations starts blocks later
deployments.

**How we will check it is finished**

- The simulated deployment tests pass for the three scenarios above, in CI.
- `compose config` is valid with the new setting present and fails with a clear message
  when it is missing.
- The API still answers its health check on `127.0.0.1:8091` and is not reachable from
  another device on the local network.

**If something fails**

If `compose config` fails on the server, the setting is missing from `runtime.env`; add it
before reinstalling and relaunch.

**Result this step leaves**

Updated `compose.testing.yml`, `happymeal-deploy`, `test-deploy.sh` and deploy guide.

### Step 4 · Expose ports 80 and 443 and register the HTTPS origin in Google (owner-run)

**What we want to achieve**

Make the public name reachable over HTTPS and accepted by Google sign-in. This is done by
the owner because it touches the router, the server firewall and the Google console.

**What we will do**

- Check that nothing already listens on 80 and 443 on the server.
- Add the host name and the other web settings to `/etc/happymeal/runtime.env`, then
  reinstall the Compose and `happymeal-deploy` with `install.sh` (after step 3 is ready).
- Forward TCP 80 and 443 in the router to the homelab address that is already reserved.
- Open 80 and 443 in the server firewall using the same persistent pattern as the SSH
  drop-ins, so Docker restarts do not drop the rules.
- Add `https://homepilab-juampi.duckdns.org` as an authorized JavaScript origin of the
  Google OAuth client and review the consent screen test users.
- Provide the exact commands and the order in the deploy guide.

**What you need to understand**

*Port forwarding:* the router sends outside connections on a port to a chosen device.
*Ports 80 and 443:* 443 serves the site; 80 lets Caddy prove it controls the name when
requesting the certificate and redirects to HTTPS. *Authorized origin:* Google only shows
the sign-in button on web addresses registered for the OAuth client.

**How we will check it is finished**

- From mobile data, the public name answers on 443 with a certificate accepted by the
  browser.
- After a Docker restart on the server, the rules for 80 and 443 are still present.
- The Google console accepts the origin.

**If something fails**

If the certificate is not issued, check that the router forwards 80 as well as 443 and that
the name points at the current public address. If Google rejects the origin, stop and
decide with the owner as agreed in the story.

**Result this step leaves**

A reachable HTTPS address, the recorded router and firewall configuration (without
secrets) and the origin registered in Google.

### Step 5 · Verify sign-in and the main flows from both phones outside the home, and document

**What we want to achieve**

Prove that the delivered result works for the people it is for, and leave the story
documented.

**What we will do**

- Merge to `develop` and follow the deployment; check the commit is served.
- Each household member, on their own phone and on mobile data, signs in with Google, lists
  and views recipes, opens a detail page directly and reloads it, creates a draft,
  publishes, hides, and switches language.
- Record, per phone and flow, what worked and what failed, and give the failures as input to
  decide whether to reactivate #36.
- Check recovery: restart the web container (or the server, if the owner agrees) and
  confirm it comes back; stop the API briefly and confirm the localized error appears.
- Update `Happymeal-BE/deploy/README.md` and `Happymeal-FE/README.md`, and the DuckDNS
  origin note left by #35.

**What you need to understand**

Testing on mobile data matters: from inside the home network, some routers cannot reach
their own public address, which would hide or invent problems.

**How we will check it is finished**

- Each member completes the flows above on their phone outside the home, with the results
  recorded.
- The application comes back by itself after a restart, and the API-down error is
  localized.
- No secrets appear in the repository or in the public frontend files.
- The guides describe deployment and verification of the web container.

**If something fails**

Separate the cause: certificate or network (step 4), sign-in origin (Google), or layout on
small screens (a candidate for reactivating #36).

**Result this step leaves**

The verification record in this folder and the updated guides.

## 6. Story closing

The original plan stays in the sections above.

### Final result

Closed on 2026-11-30 for steps 1-4 and the deployment; step 5 is partial. The owner reports that Google sign-in and use of the app from a phone work.

The recipe book frontend runs in a Caddy container on the homelab, served at
`https://homepilab-juampi.duckdns.org` with an automatic certificate. The API is reachable
only through `/api/*` on that address. Pull request [#37](https://github.com/juampiii/HappyMeal/pull/37)
(merge commit `b98fd53`) deployed on its first run: the `test`, `publish` and `deploy` jobs
of run 46468887887 succeeded, with no manual recovery.

Not met yet: the plan asks for a record per phone and flow, the recovery checks and a decision
about #36. The owner reported the phone check in general terms only (no per-phone, per-flow
record), and the recovery checks are missing, so the story is not closed.

### Changes from the original plan

No deviations are recorded in `implementation/decisions.md`. Decisions the plan left open
(see that file, rows 7-10): images pinned to `node:24.16.0-alpine` and `caddy:2.11.4-alpine`,
container runs as root, a second volume `happymeal-web-config`, the setting named `WEB_HOST`,
and `docker-compose.prod.yml` left unchanged (plan step 3, "if it applies").

Step 2 expected the first deploy to fail at pull until the package was made public. It did
not fail; the package was already downloadable by then.

### Validation performed

Verified (seen in this closing or linked):
- CI of the merge commit: test, publish and deploy succeeded (run 46468887887).
- Read-only requests on 2026-11-30: `/` returned 200 with valid TLS; HTTP on port 80
  returned 308 to HTTPS; `/api/recipes` without a token returned 401; `/health` returned
  the app page (200, `text/html`), so it is not forwarded to the API.
- `docker manifest inspect` of `happymeal-web:sha-b98fd53...` works without signing in.
- Before the merge (pull request description): frontend format check, 98 unit tests and
  build; the image smoke test; `test-deploy.sh`; independent review per substep and for the
  whole branch.

Reported in the deploy guide as done by the owner on 2026-11-30: router forwarding of 80/443,
firewall drop-ins, Google origin and test users.

Reported by the owner (not recorded per phone or flow): Google sign-in and use of the app from a phone.

Not verified: API port closed to the local network and `http://127.0.0.1:8091/health` on
the server; firewall rules after a Docker restart; whether the second household member's phone was also checked; recovery after restarting the web container; the localized
error when the API is down.

### Pending work and limitations

- Recovery checks of step 5 (web container restart, API-down error), the 8091 LAN and firewall checks, and the decision about reactivating #36 from the phone results.
- Google consent screen is in test mode: "unverified app" warning and authorization expires
  after 7 days.
- Container runs as root and base images are pinned by tag, not digest (decision 7).
- Minor smoke-test review notes accepted unfixed (decision 8).
- Playwright, .NET and installer tests ran only in the pull request CI.
- DuckDNS had no AAAA record on the check date; if one appears, certificate validation may
  fail over IPv6.
- A web failure after a healthy API exits with an error but does not block later deployments;
  rerun with the same commit.

## 7. Final technical reference

- **Files:** `Happymeal-FE/Dockerfile`, `Happymeal-FE/docker/` (Caddy configuration, entrypoint,
  `smoke-test.sh`), `Happymeal-FE/.dockerignore`, `Happymeal-FE/src/index.html` (script tag for
  `/runtime-config.js`), `Happymeal-BE/deploy/publish-images.sh`, `compose.testing.yml`,
  `happymeal-deploy`, `test-deploy.sh`, `.github/workflows/testing.yml`.
- **Settings (names only):** `WEB_HOST` (public host name; empty serves plain HTTP for tests) and
  `GOOGLE_CLIENT_ID` (public id, reused from the API) in `/etc/happymeal/runtime.env`.
- **Image:** `ghcr.io/juampiii/happymeal-web:sha-<commit>`, public.
- **Volumes:** `happymeal-web-data` (certificates), `happymeal-web-config` (Caddy configuration).
- **Ports:** 80 and 443 published by `web`; API only on `127.0.0.1:8091`; web internal health
  listener on `127.0.0.1:8081`.
- **Guides:** [Happymeal-BE/deploy/README.md](../../../Happymeal-BE/deploy/README.md) (settings,
  reinstall order, owner steps, checks, web recovery) and `Happymeal-FE/README.md`.
- **Records:** [operations.md](implementation/operations.md), [decisions.md](implementation/decisions.md),
  [state.json](implementation/state.json).

## 8. Keywords

frontend, Docker, Caddy, HTTPS, DuckDNS, GHCR, deployment, homelab, Google sign-in, phone check
