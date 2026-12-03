# 37 · Enter ingredients as free text

**Issue:** [#37](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/37) · refined story: [story.en.md](story.en.md) · [example lines](ingredient-examples.md)
**Plan date:** 2026-12-03
**Plan status:** Agreed (2026-12-03)
**Story status:** Not started
**Last review:** 2026-12-03
**Origin:** Plan made before the work

## 1. Objective

Adding ingredients from a phone means filling in name, quantity and unit one field at a time.
We want a household member to type or paste several lines in Spanish, see how each one was
understood, correct or discard it, and add the result to the recipe. No line is lost and no
number is made up.

The lines are recognized by a small rule-based service written in Rust, running in the homelab:
no recurring cost and no text sent to third parties. The story is also a way to learn Rust, so
it ends with a study guide built on that code. Recognizing names, steps or times, importing from
URLs or photos, converting units and merging repeated ingredients stay out of scope.

## 2. Context

- A recipe ingredient has a name, an optional quantity and an optional unit. There is no field
  for a remark such as "picada" or "al gusto".
- The supported unit codes are `g`, `kg`, `ml`, `l`, `ud`, `cucharadita` and `cucharada`.
- The API rejects two ingredients with the same name in a recipe
  (`validation.duplicate`, decided in story 34). Business rule 11 of this story asks for the
  opposite.
- The [roadmap](../roadmap/README.md) planned a .NET recognizer first (step 4) and its
  replacement by a Rust service much later (step 12). The refined story, following epic 33, left
  that replacement out of the epic.
- Production is `compose.testing.yml` on a Debian 13 homelab server (2 cores, 8 GB RAM) with
  PostgreSQL, a migration job, the API and the web container (Caddy). CI publishes three images
  to GHCR and deploys through a restricted SSH command.
- Compose and the deployment scripts reach the server only when an administrator runs
  `Happymeal-BE/deploy/install.sh`. A deployment changes images, not scripts.

### Impact on what is already deployed

- **Repeated ingredients become valid everywhere**, also when entered with the current form or
  directly through the API (step 1).
- **One additive migration**: a nullable remark column. Existing recipes do not change (step 1).
- **A fourth image and container.** The owner must run `install.sh` on the server before the
  final merge and make the new GHCR package public after its first publication (step 5).
- **The API must start without the recognizer.** No new required setting or secret. If the
  service is missing or down, only free-text recognition is unavailable (steps 3 and 5).
- **Going back to an older API image gets a limit.** It cannot read a recipe that uses `diente`
  or `lata`. The deployment guide will say how to recover (step 5).

## 3. Starting decisions

| Decision | Reason | Alternative considered |
| --- | --- | --- |
| The recognizer is a rule-based service in Rust, from the start. There is no .NET version | The owner wants to learn Rust. Rules cost nothing and keep the text at home | A .NET library first, Rust later (roadmap): discarded by the owner |
| This changes the "out of scope" line of the story and joins roadmap steps 4 and 12 in part | The refined story excluded the Rust service | Keep the story as written |
| The service is internal: only the API calls it. No database, no authentication, no published port | The API already checks session and household | The phone calls it directly: sessions would also have to be checked in Rust |
| HTTP with JSON, using `axum`, `tokio` and `serde` | Usual choices in Rust, easy to inspect while learning | gRPC: one more thing to learn, no benefit at this size |
| The code lives in `Happymeal-Recognizer/` in this repository | One pull request and one deployment for the whole feature | A separate repository |
| Claude writes the Rust code, points out what is worth learning and writes a guide in three levels (basics, intermediate, advanced) | The owner chose to learn from finished, explained code | The owner writes it, or both share it |
| The guide is in Spanish, in `Happymeal-Recognizer/docs/learning/`, with the format of `DevFlow/docs/learning/langgraph-01-basics.md` of the `ai-tools` repository. It compares Rust with C#: what is similar and what is different | The owner studies in Spanish, knows that format and learns from what they already know of C# | English, as the story documents |
| Repeated ingredients are allowed in every recipe | One rule, as business rule 11 asks | Only for free-text entries: the origin of each ingredient would have to be stored |
| A new optional remark on each ingredient, also editable in the current form | Keeps the name clean for the future shopping list | Append it to the name |
| `diente` and `lata` become units. "ramita" and others are unknown | Matches the example lines | Treat them all as unknown |
| No ingredient catalog (synonyms, store sections) | The story does not ask for it; it fits the shopping list (#39) | Include it, as roadmap step 4 said |
| Reviewed lines are added to the recipe form and saved with the usual "Save" button | Same behaviour for new and existing recipes; nothing is stored before saving | Save on confirm |
| The original line is shown during the review but not stored | The story only needs it there | Store it, as the roadmap suggested |

The decisions do not leave pending doubts. If the rules cannot reach 24 of the 30 example lines,
that is a deviation to discuss in step 2.

## 4. Overview of the steps

| Step | What we will do | Expected outcome |
| --- | --- | --- |
| 1 · Store repeated ingredients, remarks and the new units | Change domain, database, API and recipe form | A recipe can be saved with two "ajo", a remark, `diente` and `lata` |
| 2 · Build the Rust service that recognizes ingredient lines | New service, rules and tests | It answers over HTTP and gets at least 24 of the 30 examples fully right |
| 3 · Expose recognition in the API through the Rust service | Authenticated endpoint that calls the service | A member gets every line interpreted, or a clear "unavailable" error |
| 4 · Add paste-and-review to the recipe editor | Text box, review list and confirmation | From a phone, lines are corrected, discarded and added to the recipe |
| 5 · Publish and deploy the recognizer container | Image, CI, Compose, deployment scripts and guide | A merge into `develop` runs the recognizer in the homelab |
| 6 · Write the Rust learning guide in three levels | Theory, real code and exercises | Three documents explain the service from basics to advanced |
| 7 · Validate free-text entry from the phone | Check the acceptance criteria in `testing` | The story is verified with the real application |

```mermaid
flowchart TD
    P1["1. Store repeated ingredients, remarks and the new units"] --> P3["3. Expose recognition in the API through the Rust service"]
    P2["2. Build the Rust service that recognizes ingredient lines"] --> P3
    P3 --> P4["4. Add paste-and-review to the recipe editor"]
    P3 --> P5["5. Publish and deploy the recognizer container"]
    P2 --> P6["6. Write the Rust learning guide in three levels"]
    P3 --> P6
    P4 --> P7["7. Validate free-text entry from the phone"]
    P5 --> P7
```

## 5. Description of the steps

### Step 1 · Store repeated ingredients, remarks and the new units

**What we want to achieve**

A recipe can hold everything the recognizer returns.

**What we will do**

- Remove the repeated-ingredient rule from the domain validation.
- Add an optional remark (up to 200 characters) to the ingredient: domain, migration, request and
  response.
- Add the units `diente` and `lata`, with their Spanish and English labels.
- Show and edit the remark in the current form and in the recipe detail.

**How we will check it is done**

- Tests save and read back repeated ingredients, remarks and both units.
- The migration applies to a database with existing recipes and leaves them unchanged.
- Existing tests pass, except those of the removed rule, which now expect success.

**Result this step leaves**

Changes in `Happymeal-BE` and `Happymeal-FE`, and one migration.

### Step 2 · Build the Rust service that recognizes ingredient lines

**What we want to achieve**

Turn a block of Spanish text into structured lines, in a small service that is pleasant to study.

**What we will do**

- Create `Happymeal-Recognizer/` with an HTTP endpoint that receives text and returns, for each
  non-blank line and in order: original text, quantity, unit code, name, remark and mark.
- Write the rules: digits, decimals with comma or point, fractions, "un", "una", "dos", "media"
  and similar words; units and their plurals; remarks.
- Mark ranges, vague amounts ("puñado", "pizca", "chorrito"), unknown units and lines not
  understood. A marked line keeps its text and gets no invented number.
- Limit the request to 100 lines. A line too long to be an ingredient is marked, not cut away.
- Turn the 30 example lines into a test.
- Keep a list of the points worth learning, for step 6.

**What you need to understand**

The recognizer applies written rules; it does not learn and has no AI model. For example,
"2 dientes de ajo" matches number, known unit, "de", name. Telling a remark ("tomates maduros")
from part of the name ("carne picada") needs word lists, so unusual wording can be misread. The
review screen is where that is corrected.

Rust is not installed on the development PC. The service can be built and tested in a Docker
container; installing Rust with `rustup` is needed to do the guide exercises directly.

**How we will check it is done**

- At least 24 of the 30 examples are fully correct; the test reports which ones are not.
- No input line disappears from the answer, whatever it contains.
- Format check, linter (`clippy`) and tests pass.

**Result this step leaves**

The service, its tests and its `Dockerfile` in `Happymeal-Recognizer/`.

### Step 3 · Expose recognition in the API through the Rust service

**What we want to achieve**

The application uses the recognizer with the same protection as the rest of the recipe book.

**What we will do**

- Add `POST /api/recipes/ingredients/recognition`, restricted to household members. It stores
  nothing.
- Call the Rust service with a short timeout. Return a "recognition unavailable" error when it
  does not answer or answers something invalid.
- Add the service to the local development Compose file.
- Record the contract between API and recognizer in `docs/adr/0002-ingredient-recognizer.md`.

**What you need to understand**

The contract is the shape of the request and response between two programs. Writing it down lets
either side be rewritten without touching the other.

**How we will check it is done**

- Tests cover a correct answer, a service that is down or slow, and a user outside the household.
- The API starts and serves recipes with the recognizer stopped.
- A request through the running API returns the lines recognized by the real service.

**Result this step leaves**

Endpoint, client, tests and ADR.

### Step 4 · Add paste-and-review to the recipe editor

**What we want to achieve**

The member enters several ingredients at once and stays in control of the result.

**What we will do**

- Add, in the ingredient section of the editor, a text box for several lines and a "recognize"
  action, for new and existing drafts.
- Show each line with its original text and editable quantity, unit, name and remark; highlight
  marked lines and say why; allow discarding.
- On confirmation, append the kept lines to the form without touching the existing ones. Warn
  before exceeding 100 ingredients.
- Keep the typed text when recognition fails and allow retrying.

**How we will check it is done**

- Unit and browser tests (desktop and mobile) cover correcting, discarding, confirming, leaving
  without confirming and failure.
- The recipe is not changed on the server until "Save".

**Result this step leaves**

Changes in `Happymeal-FE` with their tests, in Spanish and English.

### Step 5 · Publish and deploy the recognizer container

**What we want to achieve**

The recognizer reaches `testing` the same way as the other images.

**What we will do**

- Add format, linter and tests of the Rust service to CI.
- Publish `happymeal-recognizer` to GHCR with the commit tag.
- Add the container to `compose.testing.yml` without published ports and with a memory limit.
- Update `happymeal-deploy` and its tests: a recognizer that fails to start does not block the
  API deployment.
- Update the deployment guide: reinstallation, public package, and recovery when going back to an
  older API image.

**What you need to understand**

Containers of the same Compose project reach each other by service name on a private network. No
published port means nothing outside that network can call the recognizer.

**How we will check it is done**

- Deployment and installer tests pass, including a missing or unhealthy recognizer.
- Owner: `install.sh` run on the server before the final merge, and the package made public.
- After the merge the deployment ends healthy and the container is running.

**If something fails**

If the container is missing, check that `install.sh` was run and that the package is public; the
rest of the application keeps working meanwhile.

**Result this step leaves**

Changes in `.github/workflows/testing.yml` and `Happymeal-BE/deploy/`.

### Step 6 · Write the Rust learning guide in three levels

**What we want to achieve**

The owner learns Rust from code that is theirs and in use.

**What we will do**

- Write `rust-01-basics.md`, `rust-02-intermediate.md` and `rust-03-advanced.md` in Spanish.
- Per chapter: theory, the comparison with C#, the real code of the service and exercises of the
  types "predict", "check" and "modify", with solutions at the end.
- In each comparison, say both the analogy and the difference, including what Rust uses instead
  of a C# construct: traits instead of interfaces, `Result` instead of exceptions, `Option`
  instead of `null`, ownership instead of the garbage collector. A short C# fragment next to the
  Rust one where it helps, and a warning where the analogy misleads.
- Order the points of interest collected in step 2: for example ownership and borrowing,
  `Option` and `Result`, and pattern matching first; traits, error design and tests next;
  asynchronous code and the web server last. The final list follows the code that exists.
- Include how to install and run Rust for the exercises.

**How we will check it is done**

- Every code fragment matches the repository and every command works.
- Every chapter states how its concept differs from C#, not only what it resembles.
- The solutions of the "check" and "modify" exercises have been tried.
- Owner: reads the first part and confirms the level fits.

**Result this step leaves**

Three guides in `Happymeal-Recognizer/docs/learning/`.

### Step 7 · Validate free-text entry from the phone

**What we want to achieve**

The acceptance criteria are shown to hold in the deployed application.

**What we will do**

- Owner: review the example lines, and try them and some real household lines from the phone.
- Check the failure case with the recognizer stopped.
- Update the roadmap with what was delivered and what remains of steps 4 and 12.

**How we will check it is done**

- Each acceptance criterion is recorded as verified, reported by the owner or not verified.
- Real lines that are read badly are written down. Passing the 30 invented lines does not show how
  well the household's own wording is recognized.

**Result this step leaves**

The closing section of this document and the updated roadmap. Updating epic 33 in Azure DevOps,
which excludes the Rust service, is left to the owner.

## 6. Closing the story

Pending until the end. The original plan is preserved in the sections above.

## 7. Final technical reference

Pending until the end.

## 8. Keywords

ingredients, free text, recognition, Rust, axum, recipe editor, units, learning guide
