# Prepare household authentication for multiple services

**Work item:** [45](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/45)
**Status:** Ready for technical planning

## User story

As a household member, I want the other parts of HappyMeal, such as the menu planner, to
recognize my session and my household, so that I can plan with our recipes without
signing in with Google again.

## Context and problem

- Enabling technical work, not visible to users by itself (work item 45).
- The owner is working on this story so that the menu planner (work item 38) can be built
  next. The planner must be able to know which household the signed-in member belongs to
  from the member's session (owner).
- Intended experience: a member adds a recipe, moves to the menu planner, finds that new
  recipe, can select it, and does not have to sign in with Google again (owner).
- Members sign in with Google, and HappyMeal then keeps its own session for them. Today,
  any other service that had to check that session would also be able to create sessions
  (work item 45 and epic 33 comments).
- Google is used because it was the quickest way to get security. A later phase (2 or 3)
  may replace it with HappyMeal's own identity server (owner).
- The epic plans separate services for recipes and household, menu planning and shopping
  lists, and requires household access to be enforced throughout the flow (epic 33).

## Business rules

1. Other parts of HappyMeal can check a member's session but cannot create one.
2. From the member's session, the other parts of HappyMeal can know which household the
   member belongs to.
3. There is one household. Both current members and all existing recipes belong to it.
4. Every authorized member belongs to exactly one household.
5. Other parts of HappyMeal rely only on HappyMeal's session, never on Google directly,
   so that replacing Google later does not require changing them.
6. Signing in, staying signed in and the web application keep working as they do today.
   Releasing this change does not require anyone to sign in again.
7. The owner can replace the signing key with a documented manual procedure, both planned
   and after a suspected leak, without members having to sign in again.
8. A member whose access is removed may keep using other services until the current
   session expires (at most 15 minutes), and cannot renew it afterwards.

## Acceptance criteria

A "checker" stands in for the menu planner: it can check sessions and cannot create them.

### Happy path

- Given a signed-in member, when the checker receives the member's session, then it
  accepts it and recognizes the member and the household, with no new Google sign-in.
- Given the two current members, when their sessions are checked, then both are
  recognized as members of the same household.
- Given the recipes that existed before the release, when a member opens the recipe book
  afterwards, then all of them are still there and belong to the household.
- Given a signed-in member, when this change is released, then the member keeps using the
  application as before, without signing in again.

### Errors

- Given a forged, altered or expired session, when the checker receives it, then it is
  rejected.

### Edge cases

- Given a replacement of the signing key, planned or after a suspected leak, when a
  signed-in member continues using the application, then no new sign-in is required.
- Given a member whose access was removed, when the current session expires, then it
  cannot be renewed.

## Out of scope

- Building the menu planner or any other new service.
- Finding and selecting a newly added recipe in the planner: delivered and accepted in
  work item 38.
- Managing households: creating them, inviting members or moving members between them.
- Building HappyMeal's own identity server.
- Automatic periodic replacement of the signing key.

## Confirmed decisions

- Identifying the member's household is part of this story, because its purpose is to
  enable the menu planner.
- The household itself is introduced here in its minimal form, since no other story
  covers it.
- The current behaviour for members does not change.
- Manual replacement of the signing key is in scope; automatic replacement is not.
- Up to 15 minutes of remaining access after removing a member is acceptable.
- The story is done when it is demonstrated with a checker, without waiting for a real
  second service.
- In work item 38, a newly added recipe may reach the planner with a short delay
  (eventual consistency). To be taken into account when refining that story.

## Pending proposals

None.

## Open questions

- **Non-blocking (technical planning).** Signing method, how services obtain what they
  need to check sessions and to know the household, and how the key is provisioned on
  the homelab.

## Dependencies

- Work item 38 (Plan the weekly menu) depends on this story.
