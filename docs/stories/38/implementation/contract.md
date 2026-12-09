# Contract · 38 · Plan the weekly menu

Proposed at intake (2026-12-09). It becomes binding when the owner approves it; changing
it afterwards needs a new approval. Fields are only added.

## Session token (addition to the contract of story 45)

| Claim | Type | Meaning |
| --- | --- | --- |
| `household_size` | integer (JSON number) | Number of members of the household of the signed-in member, at the time the token is issued |

The session response body does not change. A token without the claim is still valid for the
recipe book. `MenuPlanning` answers `401` to a token without it (see the plan, "The session
token changes"): the frontend already refreshes the session and retries once.

## Conventions

- Base path `/api/menus`, reverse-proxied to `MenuPlanning`. All routes need a valid session;
  the household is always the one in the token.
- JSON in camelCase. Errors are ProblemDetails with a top-level `code`; validation errors are
  `400` with `validationErrors`, as in `docs/api-error-codes.md`.
- `{weekStart}` is the Monday of the week as `yyyy-MM-dd`. Any other date answers `400`
  `validation.failed` (field `weekStart`, `validation.invalid`).
- `{day}` is `monday`, `tuesday`, `wednesday`, `thursday` or `friday`. `{mealType}` is `lunch`
  or `dinner`. Anything else answers `404`.
- `{plannedRecipeId}` is a uuid chosen by the server.
- "Today" and the current week are computed in the time zone `Europe/Madrid`
  (`MenuPlanning:TimeZone`). A week is **past** when its Monday is earlier than the Monday of
  the current week.

## Week resource

```json
{
  "weekStart": "2026-12-07",
  "isPast": false,
  "householdSize": 2,
  "days": [
    {
      "day": "monday",
      "date": "2026-12-07",
      "meals": [
        {
          "mealType": "lunch",
          "plannedRecipes": [
            {
              "id": "uuid",
              "recipeId": "uuid",
              "name": "Lentils",
              "servings": 2,
              "exceedsHouseholdSize": false,
              "recipeHidden": false
            }
          ]
        },
        { "mealType": "dinner", "plannedRecipes": [] }
      ]
    }
  ]
}
```

The answer always has the five days in order and, in each, `lunch` then `dinner`, even when
nothing is planned. `plannedRecipes` keep the order in which they were added. `name` is the
last known name of the recipe. `exceedsHouseholdSize` is `servings > householdSize`.
`recipeHidden` is true when the recipe was hidden after being planned.

## Routes

| Route | Body | Success | Notes |
| --- | --- | --- | --- |
| `GET /api/menus/{weekStart}` | none | `200` week | Never created by reading; an unplanned week is returned empty. Past weeks can be read. |
| `GET /api/menus/recipes?name=` | none | `200` `{ "items": [ { "id", "name", "servings" } ] }` | Published, not hidden recipes of the household, by name, filtered by `name` (case-insensitive contains, optional), up to 100 items. |
| `POST /api/menus/{weekStart}/days/{day}/meals/{mealType}/recipes` | `{ "recipeId": uuid, "servings": int? }` | `201` the planned recipe (the object above) | `servings` omitted means `householdSize`. |
| `PUT /api/menus/{weekStart}/days/{day}/meals/{mealType}/recipes/{plannedRecipeId}` | `{ "servings": int }` | `200` the planned recipe | Changes only the servings. |
| `PUT /api/menus/{weekStart}/days/{day}/meals/{mealType}/recipes/{plannedRecipeId}/recipe` | `{ "recipeId": uuid }` | `200` the planned recipe | Replaces the dish and keeps the servings and the position. |
| `DELETE /api/menus/{weekStart}/days/{day}/meals/{mealType}/recipes/{plannedRecipeId}` | none | `204` | |

Writes never need the week to exist: the first change creates it. The same request twice has
the effect of one for `PUT` and `DELETE`; `DELETE` of something already removed answers `404`.
The last change saved wins; there is no version in the body.

## Errors

| Situation | HTTP | `code` | Details |
| --- | --- | --- | --- |
| `servings` below 1, or not an integer | 400 | `validation.failed` | field `servings`, `validation.positive` |
| Missing or empty `recipeId` | 400 | `validation.failed` | field `recipeId`, `validation.required` or `validation.emptyId` |
| `weekStart` is not a Monday or not a date | 400 | `validation.failed` | field `weekStart`, `validation.invalid` |
| Change in a past week | 409 | `menu.weekReadOnly` | the week stays as it was |
| The recipe is already in that meal (add, or replace with one already there) | 409 | `menu.recipeAlreadyInMeal` | the existing planned recipe is kept |
| Recipe unknown, hidden or of another household (add, replace) | 404 | `menu.recipeNotAvailable` | |
| Planned recipe not found in that week, day and meal | 404 | `menu.plannedRecipeNotFound` | |
| Token without `household_size`, or no valid session | 401 | none | existing behavior |

Each new code is added to `docs/api-error-codes.md` and translated in the frontend.

## Health

`GET /health` of the `MenuPlanning` service answers `200` without a session. It is not
reachable through the proxy.
