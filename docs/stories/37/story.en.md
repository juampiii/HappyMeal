# Enter ingredients as free text

**Work item:** 37 - https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/37
**Status:** Ready for technical planning

## User story

As a household member, I want to enter the ingredients of a recipe as free text, so that I
can add them from my phone faster than filling in one field at a time.

## Context and problem

- Work item 37 (User Story, priority 2, value area Business): only a title, no description
  and no comments.
- From epic 33: the first release serves one shared household with two members, who use
  Spanish and access the application from their phones. Recipes belong to the household and
  are shared by its members.
- From epic 33: recipes need the ingredients and cooking information required to plan meals
  and calculate a shopping list. Free-text ingredient entry "adds recognition with user
  correction" as a capability that follows the usable shared recipe book.
- From epic 33: the application should deliver useful functionality before advanced AI
  capabilities.
- From the wiki page Product-vision: it does not cover ingredient entry.

## Business rules

1. Either household member can use free-text entry while creating or editing a recipe.
2. The member types or pastes several ingredients at once, one per line, in Spanish.
3. From each line the application recognizes the quantity, the unit, the ingredient name and
   any remaining remark (for example "picada" or "al gusto"). For example, "200 g de harina"
   gives 200, grams, flour ("harina").
4. Quantities written as digits, decimals with comma or point, fractions ("1/2") and common
   words ("un", "dos", "media") are recognized.
5. A range ("2-3 dientes") or a vague amount ("un puñado") is never turned into an invented
   number: the line is marked.
6. A line with a unit the application does not know is marked, and the member chooses a unit
   or leaves the ingredient without one. Nothing is converted between units.
7. A line without a quantity (for example "sal al gusto") is valid.
8. The member sees how each line was understood and can correct or discard it. Nothing is
   added to the recipe until the member confirms.
9. No line is lost. A line that is partly understood or not understood is marked, keeps its
   original text, and the member can complete it.
10. Free-text entry complements the current way of entering ingredients; it does not replace
    it. Recognized ingredients are added to those the recipe already has, without
    overwriting them.
11. A repeated ingredient, in the recipe or within the text, is added as a separate entry.
    Quantities are not merged or added up.
12. If recognition fails or is unavailable, the member is told, the typed text is not lost,
    and the member can retry or enter the ingredients in the current way.
13. The feature adds no recurring cost, and the recipe text is not sent to third-party
    services.

## Acceptance criteria

### Happy path

- Given a household member creating or editing a recipe, when they type or paste several
  ingredients, one per line, then they see for each line the recognized quantity, unit,
  ingredient name and remark.
- Given the line "200 g de harina", when it is recognized, then it shows quantity 200, unit
  grams and ingredient "harina".
- Given quantities written as "1,5", "1.5", "1/2", "un", "dos" or "media", when the lines are
  recognized, then each shows the corresponding number.
- Given the line "sal al gusto", when it is recognized, then it is accepted without a
  quantity, with "sal" as ingredient and "al gusto" as remark.
- Given the recognized lines, when the member corrects some, discards others and confirms,
  then the recipe gets exactly the kept ingredients, with the corrections.
- Given a recipe that already has ingredients, when the member confirms recognized ones, then
  they are added and the existing ones do not change.
- Given the 30 lines in [ingredient-examples.md](ingredient-examples.md), when they are
  recognized, then at least 80% are fully correct without any correction.

### Errors

- Given that recognition fails or is unavailable, when the member asks for it, then they are
  told, the typed text is still there, and they can retry or enter the ingredients in the
  current way.

### Edge cases

- Given a line that is partly understood or not understood, when the result is shown, then
  the line is marked, keeps its original text and can be completed or discarded; no line
  disappears.
- Given a line with a range ("2-3 dientes de ajo") or a vague amount ("un puñado de nueces"),
  when it is recognized, then it is marked and no number is made up.
- Given a line with a unit the application does not know, when the result is shown, then the
  line is marked and the member can choose a unit or leave the ingredient without one.
- Given an ingredient already in the recipe or repeated in the text, when the member
  confirms, then each appears as a separate entry and no quantities are added up.
- Given recognized lines not yet confirmed, when the member leaves without confirming, then
  the recipe gets none of them.

## Out of scope

- Recognizing the recipe name, steps, times or servings from the text.
- Importing from URLs or photos.
- Converting between units.
- Merging repeated ingredients or adding up their quantities.
- From epic 33, outside the whole epic: semantic search or RAG, and recipe import from
  URLs, pasted text or photos (a future candidate that needs its own refinement).

## Confirmed decisions

- Round 1: the user accepted the seven proposals on role and benefit, one ingredient per
  line, recognized data, review before saving, lines not understood, coexistence with the
  current entry, and scope limited to ingredients.
- Round 2: the user accepted the five proposals on ways of writing quantities, unknown units,
  repeated ingredients, recognition failures, and the acceptable result with its cost and
  privacy limits.
- After round 2 (2026-12-03): the user asked Claude to write the example lines used for
  validation, instead of gathering them from the household's recipes.
- Technical planning (2026-12-03): the user decided to build the recognizer as a Rust service
  in this story, to learn Rust. Epic 33 had left that service out of its scope.

## Pending proposals

None.

## Open questions

None.

## Dependencies

- Work item 34 (recipes with ingredients, closed): the recognized ingredients become part of
  those recipes.
- The example lines are invented, so passing them does not show how well the household's own
  way of writing is recognized. The user reviews them before the result is validated. This
  does not block planning.
