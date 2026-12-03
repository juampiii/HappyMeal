# Schedule automatic database backups, keep a copy off the server and verify restoration

**Work item:** [49](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/49)
**Status:** Ready for technical planning

## User story

As the owner of HappyMeal, I want the household data to be backed up automatically, with
a copy off the server and a proven way to restore it, so that a failure or a mistake does
not make us lose our data.

## Context and problem

- The work item has only its title: scheduled automatic database backups, a copy kept off
  the server, and a verified restoration (work item 49, no description or comments).
- HappyMeal keeps the recipes of one household with two members, and menus and shopping
  lists are planned to follow. The application runs in the owner's homelab (epic 33).
- Scheduled backups and a tested restoration must be available by the first release that
  stores real household data (epic 33).
- Backup restoration must have been verified to complete the epic (epic 33).
- No paid services are enabled without the owner's explicit confirmation (wiki,
  Deployments).

## Business rules

1. The household data in the database is backed up automatically every day, so at most one
   day of changes can be lost.
2. Every backup is also copied outside the home, so that it survives the loss of the
   server or of the house.
3. The copy outside the home is encrypted and is kept in the household's shared free
   Google Drive account. No paid service is used.
4. The encryption password is kept in Bitwarden, with a paper copy in a safe place at home.
5. Backups of the last 7 days are kept, plus one backup per week for the last 4 weeks, both
   on the server and off it.
6. The owner receives an email, without having to look for it, when a backup or its
   off-server copy fails, and also when there has been no successful backup, with its
   off-server copy, for more than 48 hours.
7. Before the story is closed, a restoration from the off-server copy is done on a clean
   environment, without touching the real data, following a written procedure. The
   procedure also says how to set up again the configuration and secrets that are not
   backed up.
8. The owner repeats the restoration check every three months.
9. The backups can be applied to the new databases that are created later. Each later
   story that adds a database with household data includes it in the backups.
10. How backups work and how to add a new database to them is documented in an
    architecture decision record, in technical wiki pages, or both.

## Acceptance criteria

### Happy path

- Given the application is running, when a day has passed since the last backup, then a
  new backup exists on the server without anyone starting it.
- Given a backup has been taken, when it finishes, then an encrypted copy of it is in the
  household's Google Drive account.
- Given the off-server copy, the stored password and the written procedure, when the owner
  restores it on a clean environment, then the household data of that backup is available
  and the real data has not changed.
- Given a clean environment without the previous configuration and secrets, when someone
  follows the written procedure, then they can set them up again and restore the data.
- Given a new database is created, when someone follows the documentation, then they know
  what to do to include it in the backups and how to restore it.

### Errors

- Given a backup or its off-server copy fails, then the owner receives an email saying so.
- Given the off-server copy fails, then the backup on the server is still kept.

### Edge cases

- Given backups older than the retention period, then they are removed on the server and
  off it, and those within the period remain.
- Given there has been no successful backup with its off-server copy for more than 48
  hours, even without a reported failure, then the owner receives an email.
- Given the server and the house are lost, then the data can still be recovered with the
  copy in Google Drive and the password in Bitwarden.

## Out of scope

- Backing up anything other than the household data in the database, such as server
  configuration or secrets.
- Household data export (work item 41).

## Confirmed decisions

- Daily backup. It replaces the earlier choice of every 2 days (owner).
- Off-server copy outside the home, encrypted, without paid services, in the shared free
  Google Drive account of the household (owner).
- Encryption password in Bitwarden plus a paper copy at home (owner).
- Retention of 7 days plus 4 weekly backups, on and off the server (owner).
- Notices by email, on any failure and after more than 48 hours without a successful
  backup (owner).
- Restoration verified before closing and repeated every three months (owner).
- Only the household data in the database is backed up (owner).
- The restoration procedure covers setting up configuration and secrets again (owner).
- Later databases are included by the story that adds them, and the approach is documented
  so that it can be reused (owner).

## Pending proposals

None.

## Open questions

- Architecture decision record, wiki pages or both (rule 10). Does not block: to be decided
  in technical planning.
