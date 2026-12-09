# API error codes

Clients localize error messages using stable codes, field paths and parameters.
Do not compare or parse English `detail`, `title` or `errors` messages to select a
translation. These remain available as human-readable diagnostics and for clients
using the previous response shape. HTTP status codes and success bodies are unchanged.

Every application ProblemDetails response includes a top-level `code`. Validation
responses also include `validationErrors`: JSON field path to an array of objects
with `code` and `parameters`. Field paths match the existing `errors` dictionary;
indexed paths such as `ingredients[0].unit` remain indexed. Parameters without
values serialize as `{}`. Parameters are data for interpolation, not translated text.

```json
{
  "title": "One or more validation errors occurred.",
  "status": 400,
  "code": "validation.failed",
  "errors": {
    "tags[0]": ["Tag name must be 50 characters or fewer."]
  },
  "validationErrors": {
    "tags[0]": [
      { "code": "validation.maxLength", "parameters": { "max": 50 } }
    ]
  },
  "traceId": "..."
}
```

## Recipe outcomes

| Code | HTTP | Meaning |
| --- | --- | --- |
| `recipe.notFound` | 404 | Requested recipe does not exist in the caller's household. |
| `recipe.nameAlreadyExists` | 409 | Another visible recipe of the household reserves the name. |
| `recipe.idAlreadyExists` | 409 | The requested recipe ID already exists. |
| `recipe.notEditable` | 409 | Published or hidden content cannot be edited. |
| `recipe.hidden` | 409 | A hidden recipe cannot be published. |
| `recipe.concurrentChange` | 409 | The loaded recipe was changed by another write. |
| `recipe.saveFailed` | 500 | The operation did not persist. |

Application prechecks and the database uniqueness fallback return the same code
for the same conflict. No constraint names or database details are exposed.

## Menu outcomes

Served by the `MenuPlanning` service under `/api/menus`, with the same ProblemDetails shape.
The household is always the one in the session token. A token without the claim
`household_size` is answered `401` `auth.unauthenticated`, like a missing session.

| Situation | Code | HTTP |
| --- | --- | --- |
| Change (add, servings, replace, remove) in a week whose Monday is before the Monday of the current week; the week stays as it was | `menu.weekReadOnly` | 409 |
| The recipe is already in that meal (add, or replace with the one it already has or one already there); the existing planned recipe is kept | `menu.recipeAlreadyInMeal` | 409 |
| Recipe unknown, hidden or of another household (add, replace) | `menu.recipeNotAvailable` | 404 |
| Planned recipe not found in that household, week, day and meal; also a remove of one already removed | `menu.plannedRecipeNotFound` | 404 |
| `servings` below 1 or not an integer | `validation.failed` (field `servings`, `validation.positive`) | 400 |
| `recipeId` missing or empty | `validation.failed` (field `recipeId`, `validation.required` or `validation.emptyId`) | 400 |
| `weekStart` is not a real date or not a Monday | `validation.failed` (field `weekStart`, `validation.invalid`) | 400 |
| `day` is not `monday` to `friday`, or `mealType` is not `lunch` or `dinner` | `resource.notFound` | 404 |

Weeks are read-only from midnight of Monday in the time zone `MenuPlanning:TimeZone` (default
`Europe/Madrid`). Reading a past week is allowed. A concurrent add of the same recipe to a meal is
retried once on the stored data and, if it still collides, answers `menu.recipeAlreadyInMeal`.
Every other rule of the week (such as servings above the household size) is not an error: the week
answer carries `exceedsHouseholdSize` and `recipeHidden` instead.

## Ingredient recognition outcomes

`POST /api/recipes/ingredients/recognition` receives `{ "text": "..." }`, one ingredient
per line, and stores nothing. Blank lines are ignored.

| Outcome | Code | HTTP |
| --- | --- | --- |
| Every non-blank line returned, in order | none | 200 |
| `text` is missing, empty or only blank lines | `validation.failed` (field `text`, `validation.required`) | 400 |
| More than 100 non-blank lines | `validation.failed` (field `text`, `validation.maxItems`, `{ "max": 100 }`) | 400 |
| More than 20000 characters | `validation.failed` (field `text`, `validation.maxLength`, `{ "max": 20000 }`) | 400 |
| The recognizer is down, slow or answers something invalid | `recognition.unavailable` | 503 |

A 503 means the same request can be retried later; the rest of the API keeps working.
The 401 and 403 outcomes are those of every recipe route.

Each line of a 200 response has `text` (the original line), `quantity`, `unit`, `name`,
`remark` and `mark`; all but `text` can be `null`. The `mark` codes are `range`,
`vagueAmount`, `unknownUnit`, `notUnderstood` and `tooLong`.

## Authentication outcomes

Session endpoints are anonymous. A session is an access token (the API's own JWT, short
lived) plus an opaque refresh token that is stored hashed and returned only once.

| Endpoint | Outcome | Code | HTTP |
| --- | --- | --- | --- |
| `POST /api/auth/google` | Session issued | none | 200 |
| `POST /api/auth/google` | `idToken` is missing | `validation.failed` (field `idToken`, `validation.required`) | 400 |
| `POST /api/auth/google` | Google token invalid, expired, wrong audience or email not verified | `auth.invalidGoogleToken` | 401 |
| `POST /api/auth/google` | Valid Google account that is not a household member (no session issued) | `auth.notMember` | 403 |
| `POST /api/auth/refresh` | New session issued; the used refresh token stops working (rotation) | none | 200 |
| `POST /api/auth/refresh` | `refreshToken` is missing | `validation.failed` (field `refreshToken`, `validation.required`) | 400 |
| `POST /api/auth/refresh` | Refresh token unknown, expired, already used or revoked | `auth.invalidRefreshToken` | 401 |
| `POST /api/auth/refresh` | Member was removed since sign-in | `auth.notMember` | 403 |
| `POST /api/auth/sign-out` | Refresh token revoked, or unknown token ignored (idempotent) | none | 204 |
| `POST /api/auth/sign-out` | `refreshToken` is missing | `validation.failed` (field `refreshToken`, `validation.required`) | 400 |

Presenting a refresh token that was already rotated is always rejected with
`auth.invalidRefreshToken`; the client must sign in again with Google.

## Access to the recipe API

Every `/api/recipes/**` endpoint requires `Authorization: Bearer <accessToken>` and that the
token's email belongs to a household member at the time of the request. `/health`,
`/api/auth/*` and the `/.well-known` key documents stay anonymous. Neither response carries recipe data.

| Outcome | Code | HTTP |
| --- | --- | --- |
| Token missing, malformed, wrongly signed, wrong issuer or audience, or expired | `auth.unauthenticated` | 401 |
| Valid token whose member was removed or never existed | `auth.notMember` | 403 |

A 401 means the client should refresh the session or sign in again; a 403 means the
account has no access and refreshing will not help.

## Validation rules

Domain validation uses top-level `validation.failed` with one or more field rules.
Use field labels from the client UI alongside these generic rule translations.

| Field code | Parameters | Meaning |
| --- | --- | --- |
| `validation.required` | none | A value is required. |
| `validation.maxLength` | `max` | Text exceeds its maximum length. |
| `validation.maxItems` | `max` | A collection exceeds its allowed count. |
| `validation.minItems` | `min` | A collection needs more elements to publish. |
| `validation.positive` | none | Number must be greater than zero. |
| `validation.unsupportedValue` | none | Unit code is unsupported. |
| `validation.emptyId` | none | Empty GUID is not allowed. |
| `validation.invalid` | none | Generic fallback for a rule without a specific code. |

Maximum parameters are the rule's actual configured limits. For tags, the count
can refer to either incoming entries (100) or distinct nonempty tags (20).

## Request and fallback codes

| Code | Meaning |
| --- | --- |
| `request.invalid` | Invalid request; also the top-level code for automatic model-binding 400 responses. |
| `request.invalidValue` | Field-level fallback for model-binding errors such as invalid JSON value types. |
| `resource.notFound` | Generic not-found response, including unmatched routes. |
| `resource.conflict` | Generic conflict when no domain code was supplied. |
| `http.methodNotAllowed` | HTTP 405: the route does not support the requested method. |
| `http.unsupportedMediaType` | HTTP 415: the request content type is unsupported. |
| `http.error` | Other HTTP errors without a more specific code; inspect the status. |
| `error.failure` | Explicit failure without a more specific code. |
| `error.unexpected` | Unexpected server exception handled by the API middleware. |

Automatic binding errors keep ASP.NET's field paths and diagnostic messages.
Their codes are assigned without interpreting framework-generated English text.
Unhandled exceptions expose a generic code and do not disclose exception details.
Only HTTP 400 uses the automatic `request.invalid` mapping. Missing or null recipe
names in otherwise valid JSON reach domain validation and return
`validation.required` under the `name` field, for both create and update requests.

`RecipePersistenceErrorCodes` in Application owns `recipe.concurrentChange` and
`recipe.saveFailed`. Their serialized values remain unchanged. Domain owns its
business outcome codes; Infrastructure consumes the Application persistence codes.

Each ingredient accepts an optional `remark` of at most 200 characters; a longer one
returns `validation.maxLength` with `{ "max": 200 }` on `ingredients[i].remark`, and a
blank one is stored as `null`.

The unit codes `g`, `kg`, `ml`, `l`, `ud`, `cucharadita`, `cucharada`, `diente` and
`lata` are stable transport values,
not UI labels. The frontend translates their labels while sending these same
codes in either language. Recipe names and user-written contents are not translated.

Clients should keep a localized generic fallback for unknown future codes. A
code's meaning is a public contract: changing diagnostic wording does not change
the code, and a new meaning needs a new code. Domain and Common do not depend on
the UI language or translation resources. No database migration is needed.
