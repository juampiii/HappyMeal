# Improve failure handling in the RabbitMQ consumer

**Work item:** [60](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/60) (Bug)
**Status:** Ready for technical planning

## User story

As the person who runs HappyMeal, I want the message
consumer to tell a bad message from an unavailable database, so that bad messages do not
delay the others and a database outage does not leave valid messages for me to recover by hand.

## Context and problem

From the description provided by the owner. The shared message consumer, used today by
MenuPlanning, handles every failure in the same way: 5 retries, after 2, 4, 8, 16 and 32
seconds, and then the message goes to the `<queue>.failed` queue. This causes two problems:

- Messages that cannot be read (invalid JSON, missing or invalid properties) are retried,
  although they can never work. They block their queue for about 62 seconds.
- Database outages longer than the retries send valid messages to `.failed`. Somebody has to
  notice and move them back by hand.

## Business rules

| Situation | Expected behaviour |
| --- | --- |
| The message cannot be read | Move it to `.failed` at once, without retries |
| The consumer database cannot be reached | Wait and try again, without using retries |
| Any other failure | No change: 5 retries, then `.failed` |

- An unreadable message is logged as an error, kept in `.failed` with its body and properties
  as they arrived, and only then removed from its queue.
- While the database cannot be reached, the message is not acknowledged and the database is
  checked every 5 seconds, with no limit. The other messages wait in the queue.
- When the database is back, the message is processed again. The retries already used do not
  change.
- Stopping the service during the wait leaves the message in its queue.
- The log has one warning when the wait starts and one message when it ends.

## Acceptance criteria

### Happy path

- Given a message that cannot be read, when the consumer receives it, then it reaches
  `.failed` without any retry wait, with its original body and properties.
- Given an unreadable message ahead of another in the queue, when both are delivered, then the
  second one is processed without waiting for retries of the first.
- Given the database down for longer than all the retries take, when valid messages arrive,
  then none of them reaches `.failed`.
- Given a pending message, when the database is back, then it is processed without manual
  steps and its effect is applied once.

### Errors

- Given a message that fails for another reason, when it is processed, then it gets 5 retries
  and then goes to `.failed`.

### Edge cases

- Given the consumer waiting for the database, when the service stops, then the message stays
  in its queue.
- Given a long outage, when the log is read, then it shows the start and the end of the wait,
  without one line per check.

### Documentation

- ADR 0003 (`docs/adr/0003-reliable-messaging.md`), its wiki page and the operating guide
  (`Happymeal-BE/deploy/messaging.md`) describe the new behaviour.
- ADR 0003 explains why the project has its own library: to learn RabbitMQ without
  third-party messaging libraries, and to turn it into a reusable NuGet package later.
- ADR 0003 explains why the automatic recovery of the client is disabled: in an experiment, it
  did not register the consumer again after its queue was deleted and created again. The
  reconnection loop of the project covers that case.
- ADR 0003 and the code comments on the 30-minute acknowledgement timeout are corrected: since
  RabbitMQ 4.3 it only applies to quorum queues, and these queues are classic. The configured
  limits do not change.

## Out of scope

- Alerts for messages in `.failed` or set aside in the outbox.
- A background job to delete old outbox and inbox rows.
- Publishing the library as a NuGet package.
- Messages that are already in `.failed`; they are still moved back by hand.
- Outages of external APIs, or a database that accepts connections but fails to write.
- A different log level for wrong RabbitMQ credentials.
- Changes in the message contract, exchanges, queues, configuration or database schema.

## Confirmed decisions

- The three situations and their expected behaviour are those of the business rules.
- The wait for the database has no limit. Messages build up in *Ready* instead of `.failed`.
- The role and benefit are those of the user story.
- Messages that are already in `.failed` are not touched by this story; they are still moved
  back by hand.
- `AutomaticRecoveryExperimentTests.cs`, an uncommitted experiment, was already discarded by
  the owner. Only its conclusion goes into ADR 0003.

## Pending proposals

None.

## Open questions

None.

## Notes for technical planning

Provided by the owner; they are input for the plan, not business rules.

- Main file: `Happymeal-BE/Shared/Messaging/Consuming/RabbitMqConsumer.cs`, methods
  `ProcessAsync`, `HandleOnceAsync` and `Read`. Read the message once, before the retry loop.
- When an attempt fails, check `Database.CanConnectAsync()` (EF Core) before counting the
  failure. No new dependencies.
- `MessagingOptions.cs` holds the text about the acknowledgement timeout.
- Waiting without a limit is safe with classic queues. The repository sets no queue type, and
  classic is the RabbitMQ default.
- Tests: extend the integration test of the unreadable message to check that it is not
  retried; add one with the database unavailable for longer than the retries and then
  available again; the current tests for retries, time limit, broker restart and host shutdown
  must still pass. They are in
  `Happymeal-BE/RecipeBook/tests/Integration/Messaging/ConsumingTests.cs`.
