# Access the shared household recipe book

**Work item:** 35 - https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/35
**Status:** Ready for technical planning

## User story

As a household member, I want to access the shared household recipe book, so that both members cook from and maintain the same recipes.

## Context and problem

Sources:

- Work item 35 (User Story, priority 2, value area Business): only a title, no description and no comments.
- Parent epic 33, "Shared household meal planning and shopping": the first release serves one shared household with two members (the owner and their partner). Recipes, menus and shopping lists belong to the household and are shared by its members. Both use Spanish and reach the application from their phones, including outside the home. The epic states that access is restricted to household members, with Google sign-in and HTTPS.
- Sibling stories (titles only): #34 manage recipes (closed), #36 use the recipe book from a mobile phone, #37 to #41 free-text ingredients, menu, shopping list and export.

Today nothing controls who can enter the recipe book. This story defines who can access it and what happens to someone who is not authorized.

## Business rules

1. There is exactly one household with two members: the owner and their partner.
2. Members are the people the owner has explicitly authorized, identified by their Google account. There is no self-service sign-up, invitation or approval flow.
3. Both members have the same permissions. Accessing the book means seeing and using all of its content; what can be done with the recipes (create, edit, delete) is defined by story #34.
4. Members sign in with their Google account and can reach the book from anywhere, including outside the home, over a secure connection, from a phone or a computer.
5. Once signed in, a member stays signed in until they sign out.
6. A member can sign out.
7. A person who signs in with an unauthorized Google account sees no recipe data and is told they have no access to this recipe book.
8. A person who is not signed in sees no recipe data and must sign in first.

## Acceptance criteria

### Happy path

- Given an authorized member, when they sign in with their Google account from a phone or a computer, inside or outside the home, then they access the household's shared recipe book.
- Given the two authorized members, when each one opens the recipe book, then both see the same household recipe book.
- Given a member who already signed in, when they open the recipe book again later, then they get in without signing in again.
- Given a signed-in member, when they sign out, then they no longer see the recipe book and must sign in again to see it.

### Errors

- Given a person with an unauthorized Google account, when they sign in, then they see a notice that they have no access to this recipe book and see no recipe data.
- Given a person who is not signed in, when they try to open the recipe book, then they are asked to sign in and see no recipe data.

## Out of scope

- Adding or removing members from the application.
- Removing someone's access: outside this story.
- More than one household.
- Sign-in methods other than Google.
- Recipe management itself (#34).
- Mobile-specific usability (#36).

## Confirmed decisions

- The feature is about accessing a recipe book shared within a household (from the work item title).
- One household with two members, authorized by the owner through their Google account, with no self-service sign-up.
- Same permissions for both members; actions on recipes are defined by #34.
- A non-member sees a notice that they have no access and no data; someone not signed in must sign in first.
- Google sign-in, from anywhere and over a secure connection; the session lasts until the member signs out; a member can sign out.
- Access works from a phone or a computer (clarified by the owner).
- The benefit is that both members cook from and maintain the same recipes. The story is done when both members can open the same recipe book from a phone or a computer and nobody else can.
- Removing a member's access is outside this story.

## Pending proposals

None.

## Open questions

None.

## Dependencies

- Parent epic 33: the access rules of the whole flow depend on this story.
- Related story #42 (deploy the frontend): it coordinates household access and how far the interface is exposed. It has no description, so I did not take any rule from it.
