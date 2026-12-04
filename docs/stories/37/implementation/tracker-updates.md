# Tracker updates · 37 · Enter ingredients as free text

The Azure DevOps connector was not available, so nothing was written to the tracker. Paste these
by hand and change what you need.

## Work item 37: comment

> Delivered on 2026-12-04 and deployed to testing (commit 3a645a9). Free-text ingredient entry
> with review before saving, read by a rule-based Rust service. Pull requests #55 to #58 (story
> branch), #59 and #60 (develop) in GitHub. Partly verified: tried from a browser; pending a
> thorough test from the phone with real household lines and the failure case on the server.
> Closing: docs/stories/37/README.md.

State: your choice. Resolved fits "delivered, partly verified"; Closed after the phone test.

## Work item 39 (shopping list): comment

> From story 37: ingredients now have an optional remark, repeated names are separate entries
> and the units diente and lata exist. There is no ingredient catalog (synonyms, store sections)
> yet; the shopping list will need it to add up quantities.

## Epic 33: comment

> Story 37 includes the ingredient recognizer as a Rust service, which the epic listed as outside
> its scope. It is deployed. Left out: the ingredient catalog and the fallback with a local model.
