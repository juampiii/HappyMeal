# Step 4 evidence · 49 · Scheduled database backups

Installation on the server by the owner on 2026-12-03, from the story branch. The owner
ran the commands in a side session and pasted or reported the output; that session relayed
it here. The orchestrator did not access the server, Drive or healthchecks.io.

| Check | Reported result |
| --- | --- |
| Server | Debian 13.7, `rclone` 1.60.1-DEV, timezone Europe/Madrid, clock synchronized |
| Installation | Installer run; `rclone.conf` and `ping-url` created |
| Owners and modes (`stat`) | `/etc/happymeal` and `backup/` 700 root; `databases.conf`, `rclone.conf`, `ping-url` 600; script 755; units 644 |
| Google | Own project published; Drive authorized with `rclone config reconnect` through the SSH tunnel |
| Manual run, 14:53 CET | Result 0; `20261203T135302452196815.dump` (23040 bytes); `cryptcheck` 0 differences; file listed in `happymeal-crypt:happymeal`. Owner reports Drive and healthchecks.io correct |
| Forced failure, 14:56 CET (`rclone.conf` moved aside) | Local dump `20261203T135644577509713.dump` kept and the earlier one of the day removed; run failed with "rclone configuration not found" and "Upload to Drive skipped". Configuration restored |
| Notice | Owner reports that the failure email arrived and the check went green after a new run |

## Pending

- First scheduled run (2026-12-04 03:30).
- Step 6: restoration on the PC.
- Upload still working more than 7 days after authorizing (from 2026-12-11).
- Quarterly calendar reminder.
- Deployment triggered by merging the final pull request.
- Wiki entries.
