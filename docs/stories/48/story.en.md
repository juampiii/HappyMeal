# Deploy multiple services with reliable messaging over RabbitMQ

**Work item:** [48](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/48)
**Status:** Ready for technical planning

## User story

As the owner who runs the application, I want a common and reliable way for services to
exchange information, so that menu planning and shopping can be added without putting
the recipe book or its data at risk.

## Context and problem

From the parent epic [33](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/33):

- The household application will grow beyond the recipe book to weekly menu planning
  (work item 38) and shopping lists (work items 39 and 40).
- The roadmap chooses separate services for recipes and household, menu planning and
  shopping list, integrated through RabbitMQ. Deployment and reliable messaging are
  enabling work planned separately from those capabilities.

The recipe book currently holds only test data (confirmed by the owner).

This story prepares that integration before the first additional service exists.

## Business rules

- The messaging is deployed on the server.
- The recipe book publishes recipe creations, changes and deletions.
- Services share a basic common library that each one uses to publish and consume
  messages according to its needs. The library covers only what the services need today.
- A service that uses the library gets the failure behaviour below without building it
  again.
- The recipe book keeps working when the messaging or a consuming service is down.
- Pending changes arrive automatically after recovery. None is lost, a repeated delivery
  has no additional effect and there is no maximum delay.
- A change that cannot be processed is set aside and kept without blocking the others.
  The owner can find it and retry it by following a documented procedure.
- Only if it does not add much complexity to this first version: a consuming service added
  later receives all existing recipes, including the ones saved before this deployment.
- Household members notice no change in how the application works.

## Acceptance criteria

The reception of messages is proven with integration tests, because no consuming service
is deployed yet.

### Happy path

- Given the story is deployed, then the messaging is running on the server.
- Given a consumer built with the common library, when a member creates, changes or
  deletes a recipe, then the consumer receives that change.

### Errors

- Given the messaging is down, when a member uses the recipe book, then it works as usual,
  and the changes are published after recovery without manual action.
- Given the consumer is down, when it comes back, then it receives the pending changes.
- Given a change that cannot be processed, when later changes are sent, then they are
  processed, and the owner can find the failed one and retry it.

### Edge cases

- Given a change already received, when it is delivered again, then nothing else changes.
- Only if that rule is included: given recipes saved before, when a consuming service is
  added later, then it receives all of them.
- Given the application in use, when this is deployed, then no data is lost.
- Given the deployment, then nothing new is reachable from the internet and any new
  household data is included in the scheduled backups.

## Out of scope

- Creating or deploying a second service, including menu planning (work item 38).
- Menu planning and shopping features.
- Automatic alerts about changes that cannot be processed.
- Use of the common library by the ingredient recognizer.

## Confirmed decisions

- This is enabling work delivered as its own story instead of being built inside work
  item 38.
- No second service is created in this story, so the exchange between two deployed
  services is not seen until work item 38.
- The exchange is checked with integration tests; no documented manual check of the
  received recipes is needed.
- The owner wants a common messaging library reused by the services.
- A short interruption while deploying is acceptable, and so is having to sign in again.
- Sending the existing recipes to a later consumer is optional: it is left out if it adds
  much complexity.

## Pending proposals

None.

## Open questions

- Does sending the existing recipes to a later consumer add much complexity? Does not
  block: technical planning answers it and agrees with the owner whether to include it.

## Dependencies

- Work item 45 (authentication for multiple services), closed: it had to be done before
  the multi-service deployment.
- Work item 49 (scheduled database backups), closed.
- Work item 38 (plan the weekly menu), new: it creates the first consuming service and
  uses what this story delivers.
