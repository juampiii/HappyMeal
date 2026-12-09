# Plan the weekly menu

**Work item:** [#38](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/38) (parent epic [#33](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/33))
**Status:** Needs refinement

## User story

As a member of the household, I want to plan the meals of the week, so that both members know what is cooked and the shopping can be derived from it.

*(Draft from the title and the epic; role, capability and benefit are still pending confirmation, round 2.)*

## Context and problem

From the epic (#33): the household (two members, Spanish, phone access, shared data) keeps a recipe book and wants to go from recipe to menu to shopping list. Users should be able to plan the weekly menu; the shopping list is generated from it in a later story (#39). Menus belong to the household and are shared by its members.

From the work item comments: recipes reach the planner as published or hidden recipes with name, servings, tags and ingredients (story #48).

From the existing recipe book (checked in the code, round 2): "deleting" a recipe only hides it. It is never physically removed, a hidden recipe cannot be published again, it disappears from the recipe list, and its detail can still be read by its identifier.

## Business rules

- The menu belongs to the household and is shared by both members.
- Planned meals are lunch and dinner. For now, only Monday to Friday are planned.
- One meal slot can hold several recipes.
- Each planned meal has its own number of servings. The default is the number of members of the household, even when the recipe has more servings.
- Weeks start on Monday. The current week and any future week can be planned; past weeks are read only.

## Acceptance criteria

To be written once the round 2 decisions are confirmed.

## Out of scope

From the epic and the backlog (pending confirmation, round 2): the shopping list (#39, #40) and the export (#41).

## Confirmed decisions

- Round 1: slots are lunch and dinner, Monday to Friday "to start with".
- Round 1: several recipes per slot.
- Round 1: servings per planned meal, defaulting to the number of household members, which may be lower than the recipe's servings.
- Round 1: Monday-based weeks; current and future weeks editable, past weeks read only.
- Round 1: a hidden recipe should stay accessible, for reading.

## Pending proposals

Round 2 (each with its question below).

## Open questions

All blocking, round 2:

1. Weekends: does "to start with" mean Saturday and Sunday are a later extension? Proposal (pending): yes, weekends are out of scope for this story.
2. Hidden recipe already in a menu: proposal (pending): the planned meal stays in the menu, marked as hidden, and its recipe can still be opened for reading. The user may keep it or replace it.
3. Hidden recipe and new meals: proposal (pending): a hidden recipe cannot be chosen for a new meal, only recipes visible in the recipe list.
4. Editing: proposal (pending): both members can add, change the servings of, replace and remove planned meals; a slot may stay empty; the last change saved wins and both see the same menu.
5. Weekly view: proposal (pending): the menu is one view per week, from Monday to Friday, with lunch and dinner for each day, and each meal shows the recipe name and its servings.

Non-blocking, technical, for planning: how the planner knows the number of members of the household.

## Dependencies

- Recipes reach the planner through story #48 (messages), already delivered.
- Session and household checks from #45, already delivered.
