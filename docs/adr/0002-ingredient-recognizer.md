# ADR 0002 · Ingredient recognizer service

- **Date:** 2026-12-03
- **Status:** Accepted. Implemented in the repository; not yet verified in `testing`.
- **Story:** [37](../stories/37/README.md)

## Context

Adding ingredients from a phone means filling in name, quantity and unit one field at a time.
A household member should be able to paste several lines in Spanish, see how each one was
understood and correct them before saving. No line may be lost and no number may be made up.

It runs in the homelab (2 cores, 8 GB RAM), with no recurring cost and no text sent to third
parties. The owner also wants to learn Rust from code that is in use.

## Options considered

| Topic | Chosen | Discarded, and why |
| --- | --- | --- |
| How lines are read | Written rules, no AI model | Sending the text to third parties or paying per use is ruled out |
| Where the rules live | A service in Rust, from the start | A .NET library first and Rust later (the roadmap): discarded by the owner |
| Who calls it | Only the API | The phone directly: sessions and household would also have to be checked in Rust |
| Protocol | HTTP with JSON (`axum`, `tokio`, `serde`) | gRPC: one more thing to learn, no benefit at this size |
| Code location | `Happymeal-Recognizer/` in this repository | A separate repository: more than one pull request and deployment for one feature |

## Decisions

### Service

- The recognizer applies written rules. It does not learn, has no database and no
  authentication, and stores nothing.
- It is internal: only the API calls it, and in `testing` it has no published port. Local
  development publishes it on `127.0.0.1:8092`, so that an API started with `dotnet run`
  reaches it.
- The API reads its address from `Recognizer:BaseUrl`; the default, also used for a blank
  value, is `http://recognizer:8080`. The setting is optional and the API starts and serves
  recipes without the recognizer.

## Contract

Changing it needs the owner's agreement.

### Shapes

The public endpoint is `POST /api/recipes/ingredients/recognition`, which requires a household
member and stores nothing. The recognizer offers `POST /recognize` on port 8080. Both take the
same request and give the same `200` response.

```json
{ "text": "200 g de harina\n2-3 dientes de ajo" }
```

```json
{
  "lines": [
    { "text": "200 g de harina", "quantity": 200, "unit": "g", "name": "harina", "remark": null, "mark": null },
    { "text": "2-3 dientes de ajo", "quantity": null, "unit": "diente", "name": "ajo", "remark": null, "mark": "range" }
  ]
}
```

| Field | Type | Meaning |
| --- | --- | --- |
| `text` | string | The original line. Every non-blank input line appears, in order |
| `quantity` | number or `null` | Greater than zero when present. Never invented |
| `unit` | string or `null` | One of `g`, `kg`, `ml`, `l`, `ud`, `cucharadita`, `cucharada`, `diente`, `lata` |
| `name` | string or `null` | `null` when the line is not understood |
| `remark` | string or `null` | For example `picada`, `al gusto` |
| `mark` | string or `null` | Why the line needs review. At most one per line |

### Marks

When several apply, the first in this order is given.

| Mark | Meaning |
| --- | --- |
| `tooLong` | The line is longer than 200 characters. It is not read and its full text is kept |
| `notUnderstood` | The line could not be read |
| `range` | The line gives a range of amounts |
| `vagueAmount` | The amount is vague, for example a pinch |
| `unknownUnit` | The unit is not one of the supported ones |

A line without quantity (for example `sal al gusto`) is not marked.

### Limits and errors of the public endpoint

| Case | HTTP | Body |
| --- | --- | --- |
| `text` missing, empty or only blank lines | 400 | `validation.failed`, field `text`, `validation.required` |
| More than 100 non-blank lines | 400 | `validation.failed`, field `text`, `validation.maxItems` `{ "max": 100 }` |
| More than 20000 characters | 400 | `validation.failed`, field `text`, `validation.maxLength` `{ "max": 20000 }` |
| Recognizer down, slow or answering something invalid | 503 | `recognition.unavailable` |
| No session / not a household member | 401 / 403 | `auth.unauthenticated` / `auth.notMember` |

### Between the API and the recognizer

- The recognizer answers `400` to a request it cannot read or that exceeds the limits. The API
  validates the limits first, so it treats any non-200 answer as unavailable.
- The API calls once, without retries, and waits at most 3 seconds for the whole answer.
- An answer is also invalid when it has a different number of lines than the request has
  non-blank lines, a line without `text`, a quantity that is not a number greater than zero,
  or a unit or mark outside the lists above.
- A `Recognizer:BaseUrl` that is not an absolute `http` or `https` address gives
  `recognition.unavailable`.

### Health

`GET /health` on the recognizer answers `200` when the service is ready. The container health
check runs the `healthcheck` subcommand of the binary, so the image needs no `curl`. The API
does not depend on this health: neither its start nor its `/health` waits for the recognizer.

## Consequences and limits

- Rules depend on word lists, so unusual wording can be misread. The review before saving is
  where it is corrected.
- Another image and container have to be built, published and deployed.
- Without the recognizer only free-text recognition is unavailable.
- Either side can be rewritten without touching the other while the contract holds.
- The manual `docker-compose.prod.yml` does not include the recognizer: recognition is
  unavailable in a deployment made with it.
