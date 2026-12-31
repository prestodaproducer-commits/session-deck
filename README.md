# Session Deck download accounting

This branch is a reporting feed. Keep it separate from the application and release branches. [Download ledger](downloads.json) · [Current software](https://prestodaproducer-commits.github.io/install.html)

Each snapshot lists GitHub's native release asset counters at the stated time. Refresh those counters from [Session Deck](https://api.github.com/repos/prestodaproducer-commits/session-deck/releases?per_page=100) and [the original Beta 1 release](https://api.github.com/repos/prestodaproducer-commits/prestodaproducer-commits.github.io/releases/tags/session-deck-v1.1.0-beta.1) when reporting. Reading metadata does not require a binary download.

Match repository and asset ID. Subtract the sum of confirmed event counts from the raw count for each asset. The assets table already contains this subtraction at snapshot time. Do not subtract it again. A count of zero on an unresolved event contributes nothing. Report negative differences, missing IDs or absent baselines as unresolved. Separate installer ZIPs from checksums and release notes.

For a period use raw counter changes and events after the start through the end, both in UTC. A newly created asset starts at zero. Report the actual interval if no aligned 24-hour baseline exists. Historical times use verification or receipt completion. Eastern timestamps include the applicable offset. A single event may record multiple confirmed transfers. Repeated downloads and unidentified automation can remain in the external estimate. These numbers do not measure installations or unique users.

Only sanitized verification records are included. Builds, uploads, local copies, cached checks, source archives and documentation visits are excluded.
