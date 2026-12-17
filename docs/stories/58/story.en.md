# Trace a published recipe across services with OpenTelemetry

**Work item:** [#58](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/58)
**Status:** Ready for technical planning

## User story

As the owner of the household application, who also runs it in the homelab, I want to
follow a published recipe from the API to the weekly menu service as one trace, and to
see why a request or a message failed, so that I understand what happens between the
services and find the cause of a failure without guessing.

## Context and problem

Source: work item #58 and its parent epic #33 (both read on 2026-12-17).

HappyMeal is split into separate services that talk over RabbitMQ. When a recipe is
published, the change travels from the API through the outbox and the message queue to
`MenuPlanning`. Today there is no way to see that whole path, nor to find out why a
request or a message failed along it. The epic ends with the minimum observability
needed to know what happens between those services.

## Business rules

- Only the owner can open the traces and logs. They are not reachable by the other
  household member or from the public internet.
- Traces and logs never contain credentials, sign-in tokens or the personal data of
  household members (such as email addresses).
- Only a share of the traces is kept, chosen when a request starts, so a given failure
  may have no trace to open. Logs are written for every request.

## Acceptance criteria

### Happy path

- Given a recipe is published and its trace is kept, when the owner opens that trace in
  Grafana, then it shows in order, with their durations, the steps in the API, the
  delivery of the event and its handling in `MenuPlanning`, as one trace.
- Given a request that uses the ingredient recognizer and whose trace is kept, when the
  owner opens that trace, then the recognizer step is part of it.
- Given a trace is open, when the owner follows it to its logs, then the logs of that
  same trace are shown, and from a log the owner can reach its trace.

### Errors

- Given a request or a message fails and its trace is kept, when the owner opens the
  trace, then the failing step shows its error and the logs of that trace are available.
- Given a request or a message fails and its trace was not kept, when the owner looks in
  the logs, then the error is there.
- Given any trace or log, when the owner reads it, then it holds no credentials, tokens
  or personal data of household members.

### Edge cases

- Given the tracing and logging tools are down, when a household member uses recipes or
  the weekly menu, then everything works as usual.
- Given the event of a published recipe is handled later than the publication (a delay
  or a retry), when the owner opens the trace, then that handling is part of the same
  trace as the publication.

## Out of scope

- Metrics and alerts.
- Keeping every failed trace (#59).
- Showing traces or logs to household members other than the owner.
- Following flows other than the publication of a recipe and the use of the recognizer.
  They are left out of this story only, not for good: the owner intends to follow the
  other flows later (see the decision on future flows).

## Confirmed decisions

- Future flows (round 7): the story follows only the two flows above, but it must leave
  the owner able to follow other flows later in the same way, in the same Grafana views
  and with the same rules of access and content. Whether this needs a more generic
  approach is a technical question, solved during planning, and it does not add flows to
  this story.
- Edge cases (round 6): if the tracing and logging tools are down, recipes and menus keep
  working as usual for the household and the owner only loses visibility meanwhile. If
  the event of a published recipe is handled later than the publication (a delay or a
  retry), that handling still appears in the same trace as the publication.
- Access and content (round 5): only the owner can open the traces and logs, and they
  never contain credentials, sign-in tokens or personal data of household members.
- Role and benefit (round 1): the owner of the household application, who also runs it
  in the homelab, benefits by understanding what happens between services and finding
  the cause of a failure without guessing.
- Observable result (round 2): in Grafana, the owner can open the trace of one published
  recipe and see, in order and with their durations, the steps in the API, the delivery
  of the event and its handling in `MenuPlanning`. For a failed request or message, the
  owner sees the error on the trace and the logs of that same trace, and can go from a
  log to its trace and back.
- Flows to follow (round 3): the publication of a recipe is followed end to end (API,
  delivery of the event, `MenuPlanning`). The ingredient recognizer is also part of it:
  when a request uses the recognizer, the owner sees that step on the trace of the
  request and sees its error if it fails. No other flow has to be followed in this story.
- Completeness of traces (round 4, accepted "for now"): in this story only a share of
  the traces is kept, chosen when a request starts, so a given failure may have no trace
  to open. Logs are written for every request, so a failure always leaves its error in
  the logs. Keeping every failed trace belongs to #59; the owner may revisit this
  compromise when #59 is decided.

## Pending proposals

None.

## Open questions

None that block. Technical, to solve during planning: how to instrument so that adding
other flows later is cheap.

## Dependencies

- Parent epic #33. The epic completion criteria say that a published recipe can be
  followed in Grafana as one trace from the API through the outbox and RabbitMQ to
  `MenuPlanning`, and that a failed request or message shows its error and related logs.
