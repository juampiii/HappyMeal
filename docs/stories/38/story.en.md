# Plan the weekly menu

**Work item:** [#38](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/38) (parent epic [#33](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/33))
**Status:** Needs refinement

## User story

As a member of the household, I want to plan the meals of the week, so that both members know what is cooked and the shopping can be derived from it.

*(Draft from the title and the epic; role, capability and benefit are pending confirmation, round 1.)*

## Context and problem

From the epic (#33): the household (two members, Spanish, phone access, shared data) keeps a recipe book and wants to go from recipe to menu to shopping list. Users should be able to plan the weekly menu; the shopping list is generated from it in a later story (#39). Menus belong to the household and are shared by its members.

From the work item comments: recipes reach the planner as published or hidden recipes with name, servings, tags and ingredients (story #48). A hidden recipe may still appear in the planner's knowledge.

## Business rules

None confirmed yet.

## Acceptance criteria

To be written once the round 1 decisions are confirmed.

## Out of scope

From the epic and the backlog (pending confirmation, round 1): the shopping list (#39, #40) and the export (#41).

## Confirmed decisions

- The menu belongs to the household and is shared by both members (epic).

## Pending proposals

Round 1 (see the questions below, each with its proposal).

## Open questions

All blocking, round 1:

1. Meal slots: which meals of the day are planned? Proposal (pending): lunch and dinner, every day of the week.
2. Can one slot hold more than one recipe (for example a main dish and a side)? Proposal (pending): yes, several recipes per slot.
3. Servings: is the number of people per meal set when planning, or does it come from the recipe? Proposal (pending): each planned meal has its own number of servings, defaulting to the recipe's servings.
4. Which week is shown and can past or future weeks be planned? Proposal (pending): weeks start on Monday; the current and any future week can be planned, past weeks are read only.
5. What happens to a planned meal when its recipe is hidden or deleted afterwards? Proposal (pending): the meal stays in the menu, marked as unavailable, and the user decides whether to replace it.

## Dependencies

- Recipes reach the planner through story #48 (messages), already delivered.
- Session and household checks from #45, already delivered.
