# Tracker updates · 37 · Enter ingredients as free text

Comments written in Azure DevOps on 2026-12-04, at the owner's request. Work item 37 was then
moved to Closed. No description or link was changed.

## Work item 37: comment

> Delivered on 2026-12-04 and deployed to testing (commit 3a645a9). A member types or pastes one
> ingredient per line, reviews how each line was read and adds the kept ones to the recipe. The
> lines are read by a rule-based Rust service. Pull requests in GitHub: PR 55 to PR 58 (into the
> story branch), PR 59 and PR 60 (into develop). Validated by the owner from a browser and from
> the phone. Not tried on the server: the failure case with the recognizer stopped (verified
> locally). Pending: a more thorough test with real household lines. Closing:
> docs/stories/37/README.md.

## Work item 39 (shopping list): comment

> Input from #37: ingredients now have an optional remark, repeated names are separate entries
> and the units diente and lata exist. There is no ingredient catalog (synonyms, store sections)
> yet; the shopping list will need it to add up quantities.

## Epic 33: comment

> Epic update from #37 (delivered and deployed on 2026-12-04): it includes the ingredient
> recognizer as a Rust service, which the epic listed as outside its scope. Left out: the
> ingredient catalog and the fallback with a local model for doubtful lines.
