# Plan the weekly menu

**Work item:** [#38](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/38) (parent epic [#33](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/33))
**Status:** Needs refinement

## User story

As a member of the household, I want to plan the lunches and dinners of the week from our recipes, so that both of us know what is cooked and the shopping can be derived from the menu.

*(Role, capability and benefit drafted from the title and the epic; pending confirmation, round 3.)*

## Context and problem

From the epic (#33): the household (two members, Spanish, phone access, shared data) keeps a recipe book and wants to go from recipe to menu to shopping list. Users should be able to plan the weekly menu; the shopping list is generated from it in a later story (#39). Menus belong to the household and are shared by its members.

From the existing recipe book (checked in the code): "deleting" a recipe only hides it. It is never physically removed, a hidden recipe cannot be published again, it disappears from the recipe list, and its detail can still be read.

## Business rules

- The menu belongs to the household and is shared by both members.
- Planned meals are lunch and dinner. In this story only Monday to Friday are planned; weekends are a later extension.
- One meal slot can hold several recipes. A slot may stay empty.
- Each planned meal has its own number of servings. The default is the number of members of the household, even when the recipe has more servings.
- Weeks start on Monday. The current week and any future week can be planned; past weeks are read only.
- Both members can add, change the servings of, replace and remove planned meals. The last change saved wins and both see the same menu.
- When the servings of a planned meal are more than the number of household members, the member is warned. The warning does not block saving. (Pending round 4: what exactly is compared.)
- Only recipes visible in the recipe list can be chosen for a new meal. A hidden recipe is not offered.
- A hidden recipe that was already planned stays in the menu and can still be read, with a warning that it is hidden. The user decides whether to keep it or replace it.
- The weekly view is the main, default and priority view. A day view may also be offered.

## Acceptance criteria

### Happy path

- Given a household with recipes, when a member opens the menu, then the current week is shown from Monday to Friday, with lunch and dinner for each day, and each planned meal shows the recipe name and its servings.
- Given an empty slot in the current or a future week, when a member adds a recipe, then the meal appears for both members with the household member count as servings.
- Given a planned meal, when a member changes its servings, replaces its recipe or removes it, then both members see the change.
- Given a slot with one recipe, when a member adds another, then the slot shows both.
- Given a member who prefers one day, when they open the day view, then they see lunch and dinner of that day.

- Given a planned recipe whose servings are more than the household members, when a member saves it, then a warning is shown and the meal is saved anyway.

### Errors

- Given a past week, when a member tries to change it, then the change is refused and the week stays as it was.
- Given a number of servings below one, when a member saves it, then it is refused with a clear message.

### Edge cases

- Given a recipe hidden after being planned, when a member opens the menu, then the meal is still there with a hidden warning and the recipe can be opened for reading.
- Given a hidden recipe, when a member chooses a recipe for a new meal, then the hidden recipe is not offered.
- Given a recipe with more servings than household members, when it is planned, then the default servings are the member count, not the recipe's.

## Out of scope

The shopping list (#39, #40), the export (#41), weekends, and editing or publishing recipes. Confirmed in round 3.

## Confirmed decisions

- Round 1: lunch and dinner, Monday to Friday to start with; several recipes per slot; servings per planned meal defaulting to the household member count; Monday-based weeks with past weeks read only.
- Round 3: out of scope confirmed as listed; servings above the member count raise a warning (what is compared is still open).
- Round 2: weekends out of this story; hidden planned recipes stay readable with a warning; hidden recipes not offered for new meals; both members edit, last change wins; weekly view is the main one, with an optional day view.

## Pending proposals

Round 4 (see the questions below).

## Open questions

Blocking, round 4:

1. Same recipe twice in one slot (same day and same meal): your lentils example (2 servings on Monday, 1 on Wednesday) is different slots and is allowed. Proposal (pending): the same recipe cannot be added twice to the same slot; change its servings instead.
2. Servings warning: what is compared? Proposal (pending): each planned recipe against the household member count, because a slot may hold a main and a side that are each for everybody. Adding the servings of the whole day or slot would warn all the time.
3. Acceptance criteria: to be reviewed together; they are listed in the chat.

Non-blocking, technical, for planning: how the planner knows the number of members of the household. The user suggests a claim in the session token or a local replica of the household data in the planner; to be weighed during planning.

## Dependencies

- Recipes reach the planner through story #48 (messages), already delivered.
- Session and household checks from #45, already delivered. A member count claim would change what #45 issues.
