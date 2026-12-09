# Plan the weekly menu

**Work item:** [#38](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/38) (parent epic [#33](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/33))
**Status:** Needs refinement

## User story

As a member of the household, I want to plan the lunches and dinners of the week from our recipes, so that both of us know what is cooked and the shopping can be derived from the menu.

*(Role, capability and benefit drafted from the title and the epic; pending the final confirmation, round 5.)*

## Context and problem

From the epic (#33): the household (two members, Spanish, phone access, shared data) keeps a recipe book and wants to go from recipe to menu to shopping list. Users should be able to plan the weekly menu; the shopping list is generated from it in a later story (#39). Menus belong to the household and are shared by its members.

From the existing recipe book (checked in the code): "deleting" a recipe only hides it. It is never physically removed, a hidden recipe cannot be published again, it disappears from the recipe list, and its detail can still be read.

## Terms

- **Meal:** the lunch or the dinner of one day, for example Monday lunch.
- **Planned recipe:** a recipe placed in a meal, with its own number of servings. A meal can hold several planned recipes.

## Business rules

- The menu belongs to the household and is shared by both members.
- The meals are lunch and dinner. In this story only Monday to Friday are planned; weekends are a later extension.
- A meal can hold several planned recipes, for example a main dish and a side. A meal may stay empty.
- The same recipe can appear in different meals (lentils for 2 on Monday, lentils for 1 on Wednesday) but not twice in the same meal; to eat more, change its servings.
- Each planned recipe has its own number of servings, at least one. The default is the number of members of the household, even when the recipe has more servings.
- When the servings of a planned recipe are more than the number of household members, the member is warned. The warning does not block saving. Each planned recipe is compared on its own, not the sum of the meal or of the day.
- Weeks start on Monday. The current week and any future week can be planned; past weeks are read only.
- Both members can add, change the servings of, replace and remove planned recipes. The last change saved wins and both see the same menu.
- Only recipes visible in the recipe list can be chosen for a new planned recipe. A hidden recipe is not offered.
- A hidden recipe that was already planned stays in the menu and can still be read, with a warning that it is hidden. The user decides whether to keep it or replace it.
- The weekly view is the main, default and priority view. A day view may also be offered.

## Acceptance criteria

### Happy path

- Given a household with recipes, when a member opens the menu, then the current week is shown from Monday to Friday, with lunch and dinner for each day, and each planned recipe shows its name and its servings.
- Given an empty meal in the current or a future week, when a member adds a recipe, then it appears for both members with the household member count as servings.
- Given a planned recipe, when a member changes its servings, replaces it or removes it, then both members see the change.
- Given a meal with one planned recipe, when a member adds another recipe, then the meal shows both.
- Given a member who wants to see one day, when they open the day view, then they see lunch and dinner of that day.
- Given a planned recipe whose servings are more than the household members, when a member saves it, then a warning is shown and it is saved anyway.

### Errors

- Given a past week, when a member tries to change it, then the change is refused and the week stays as it was.
- Given a number of servings below one, when a member saves it, then it is refused with a clear message.
- Given a recipe already in a meal, when a member adds it again to the same meal, then it is refused and the existing one is kept.

### Edge cases

- Given a recipe hidden after being planned, when a member opens the menu, then the planned recipe is still there with a hidden warning and the recipe can be opened for reading.
- Given a hidden recipe, when a member chooses a recipe for a new planned recipe, then the hidden recipe is not offered.
- Given a recipe with more servings than household members, when it is planned, then the default servings are the member count, not the recipe's.
- Given the same recipe in two different meals, when a member changes one, then the other is not affected.

## Out of scope

The shopping list (#39, #40), the export (#41), weekends, and editing or publishing recipes. Confirmed in round 3.

Proposed in round 5 (pending): adjusting ingredient quantities to the chosen servings. A later phase will let each recipe have default servings and scale its ingredients to the servings chosen when planning. Here the servings are only stored and shown.

## Confirmed decisions

- Round 1: lunch and dinner, Monday to Friday to start with; several recipes per meal; servings per planned recipe defaulting to the household member count; Monday-based weeks with past weeks read only.
- Round 2: weekends out of this story; hidden planned recipes stay readable with a warning; hidden recipes not offered for new planned recipes; both members edit, last change wins; weekly view is the main one, with an optional day view.
- Round 3: out of scope confirmed as listed; servings above the member count raise a warning.
- Round 4: the same recipe cannot be twice in one meal; the warning compares each planned recipe with the member count. The word "slot" was confusing and is replaced by "meal" and "planned recipe".

## Pending proposals

Round 5 (see the questions below).

## Open questions

Blocking, round 5:

1. Out of scope: do you confirm that scaling ingredient quantities to the servings is a later phase and not part of this story? Proposal (pending): yes.
2. Acceptance criteria: do you confirm them as written above, with the new "same recipe twice in one meal" error and the "two different meals" edge case? Proposal (pending): yes.

Non-blocking, technical, for planning: how the planner knows the number of members of the household. Options: a claim in the session token, or a local replica of the household data in the planner.

## Dependencies

- Recipes reach the planner through story #48 (messages), already delivered.
- Session and household checks from #45, already delivered. A member count claim would change what #45 issues.
