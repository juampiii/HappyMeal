# 37 · Contract: free-text ingredient recognition

Approved by the user on 2026-12-03. Changing it needs the user.

## Public API

`POST /api/recipes/ingredients/recognition`

Requires a household member, like the rest of `/api/recipes/**`. Stores nothing.

Request:

```json
{ "text": "200 g de harina\n2-3 dientes de ajo" }
```

Response `200`:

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
| `mark` | string or `null` | `range`, `vagueAmount`, `unknownUnit`, `notUnderstood`, `tooLong`. At most one per line |

A line longer than 200 characters is marked `tooLong`, with its full text kept.
A line without quantity (for example `sal al gusto`) is not marked.

### Limits and errors

| Case | HTTP | Body |
| --- | --- | --- |
| `text` missing, empty or only blank lines | 400 | `validation.failed`, field `text`, `validation.required` |
| More than 100 non-blank lines | 400 | `validation.failed`, field `text`, `validation.maxItems` `{ "max": 100 }` |
| More than 20000 characters | 400 | `validation.failed`, field `text`, `validation.maxLength` `{ "max": 20000 }` |
| Recognizer down, slow or answering something invalid | 503 | `recognition.unavailable` |
| No session / not a household member | 401 / 403 | `auth.unauthenticated` / `auth.notMember` |

## Recipe ingredient changes

- Ingredient objects in requests and responses gain `remark`: string or `null`, at most 200
  characters (`validation.maxLength` `{ "max": 200 }` on `ingredients[i].remark`). A blank
  remark is stored as `null`.
- New unit codes: `diente`, `lata`.
- Repeated ingredient names are accepted. The API no longer answers `validation.duplicate`
  for ingredients.

## API to recognizer (internal)

- `POST /recognize` on port 8080, with the same request and `200` response bodies as above.
- The recognizer answers `400` to a request it cannot read or that exceeds the limits; the
  API validates the limits first, so the API treats any non-200 answer as unavailable.
- `GET /health` answers `200` when the service is ready.

The API reads the address from `Recognizer:BaseUrl`; the default is `http://recognizer:8080`.
