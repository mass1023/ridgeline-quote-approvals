# Ridgeline Quote Approvals

A .NET 10 service that takes the draft quotes produced by the extraction team, prices them, checks stock, decides who must approve each one, and records every step. A quote specialist signs off on every quote; larger discounts and larger quotes also need a regional manager or the VP of Sales. Duplicates are set aside without an approval step.

## Repository

https://github.com/mass1023/ridgeline-quote-approvals

| Path | Contents |
|---|---|
| `src/Ridgeline.Core` | Pricing, routing, stock flags, duplicates and quote lifecycle. No I/O. |
| `src/Ridgeline.Api` | HTTP endpoints, CSV reader, stock API client, SQLite storage |
| `tests/Ridgeline.Tests` | Unit, API and acceptance tests |
| `rules/approval-rules.json` | The approval policy as data |
| `data/` | The sample data pack, including the mock stock API |

## How to Run

You need the .NET 10 SDK and Python 3.9 or later. Run everything from the repo root.

1. Start the mock stock API on port 8080. It fails 10% of requests on purpose; set `MOCK_FAILURE_RATE=0` to turn that off.

   ```
   python data/mock_stock_api.py
   ```

2. In a second terminal, start the API:

   ```
   dotnet run --project src/Ridgeline.Api -- --urls http://localhost:5080
   ```

3. In a third terminal, process the sample drafts. In Windows PowerShell, type `curl.exe` instead of `curl`.

   ```
   curl -X POST http://localhost:5080/drafts/process -H "X-User-Id: S01"
   ```

   This saves the quotes in `ridgeline.db` and writes `outputs/routing_results.json`.

4. Approve a quote that needs two people, then see who did what:

   ```
   curl -X POST http://localhost:5080/quotes/DQ-24102/approve -H "X-User-Id: S01"
   curl -X POST http://localhost:5080/quotes/DQ-24102/approve -H "X-User-Id: U01"
   curl http://localhost:5080/quotes/DQ-24102/audit -H "X-User-Id: S01"
   ```

Run the tests with `dotnet test`. They don't need the mock or the API. On Windows, stop the API first, because a running copy locks the files that the build replaces.

| Endpoint | Purpose |
|---|---|
| `POST /drafts/process` | Process `data/draft_quotes.json` |
| `GET /quotes?status=...` | List quotes, optionally by status |
| `GET /quotes/{id}` and `GET /quotes/{id}/audit` | One quote, and its history |
| `POST /quotes/{id}/approve` | Approve the current step |
| `POST /quotes/{id}/reject` | Reject, with a JSON body: `{"reason": "..."}` |

Two optional environment variables, listed in `.env.example`, change the defaults. The API doesn't load `.env` files, so set them in your shell.

- `STOCK_API_URL`: defaults to `http://127.0.0.1:8080`
- `REPORTING_DATA_PATH`: defaults to `data/reporting_db`

To start over, stop the API and delete `ridgeline.db`.

## Approach

**The decision that matters most: what the discount is measured against.** The policy defines the effective discount against the *list* price, so a customer's contract price counts towards it. Measured against the contract price instead, only the discount added on this quote would count. That changes who approves two of the ten sample drafts:

| Draft | Against list (the policy) | Against contract price |
|---|---|---|
| DQ-24103 | 26.22%: VP of Sales | 22%: regional manager |
| DQ-24107 | 15.38%: regional manager | 12%: specialist only |

The service follows the written policy. The choice is one setting, `discountBasis`, because contract customers can reach a manager with a modest extra discount, and Ridgeline should confirm that this is intended.

**Pricing.** Each line uses the contract price if it is valid today, otherwise the list price. An expired contract also flags the line. The proposed discount is applied on top. Amounts are exact decimals: unit prices are never rounded, and the net total and effective discount are rounded once, at the end.

**Stock checks.** One request covers all the parts in a draft. Lines are flagged when a part is unknown, out of stock in every warehouse, or has a reading older than 24 hours. Flags tell the specialist what to check; they don't change who approves.

**Routing.**

| Condition | Approval after the specialist |
|---|---|
| Discount up to 15% and net total under $25,000 | None |
| Discount over 15% and up to 25%, or net total of $25,000 or more | Regional manager for the customer's region |
| Discount over 25% | VP of Sales |

If the approver is out of office today, the quote goes to their backup, and on to the backup's backup if needed. Limits are compared with the rounded discount, so the decision always matches the number people see.

**Where the rules live.** Limits, time windows, the discount basis and role names are in `rules/approval-rules.json`. A missing or misspelled setting stops the API at startup instead of weakening the policy. Changes take effect on restart.

**Testing.** The pricing, routing, stock-flag and duplicate rules were written as failing tests first, then implemented. An acceptance test runs all ten sample drafts against the real CSVs and the stock fixture, and compares the results with `tests/expected_routing_results.json`.

**What is stubbed or left out**

- Sign-in: the `X-User-Id` header is checked against `approvers.csv` but otherwise trusted.
- The stock API is the supplied mock, and the reporting database is the supplied CSV export.
- The clock is fixed at October 12, 2026, 09:30 Central, as the policy asks for the sample data. Remove `Clock:FixedNow` from `appsettings.json` to use the real time.
- Approvers aren't notified, and there is no user interface.
- Specialists can approve or reject a quote but can't edit its lines.

## Reliability

- **Stock retries.** Timeouts, network errors and server errors such as 503 are retried, up to 4 attempts of 2 seconds each. The wait grows between attempts, with jitter, or follows the API's `retry_after_seconds` up to 10 seconds. Every retry is logged.
- **Unavailable stock.** When retries run out, the quote is still priced and routed, with a whole-quote flag: "stock unavailable after retries". The service never guesses, and never uses a partial answer.
- **Stale data.** Stock readings older than 24 hours flag the line. A reporting export older than 36 hours flags the whole quote.
- **Duplicates.** A draft with the same RFQ, parts and quantities as one received in the previous 24 hours is stored as a duplicate of the original, with no approval step. Quotes saved in earlier runs are checked too.
- **Safe to repeat.** Processing the same drafts again leaves stored quotes and their approvals untouched. That also means a stored quote keeps its original stock flags.
- **Roles.** Only a quote specialist can act on the first step, and only the routed approver on the second. Anyone else gets a 403, and an unknown user gets a 401.
- **Double clicks.** A status change succeeds only if the quote hasn't changed since it was read, so two simultaneous approvals count once. The other request gets a 409.
- **Audit.** Each change and its audit entry are saved together. Database triggers block edits and deletions in the audit log.

## Production

This is the proposed production design, not what is in this repo today.

```mermaid
flowchart LR
  EX[AI extraction service] -->|draft quote + idempotency key| Q[(Queue)]
  Q --> SVC[Quote Approval Service<br/>container, Ridgeline network]
  SVC -->|read-only creds| RDB[(Reporting DB replica<br/>nightly from SAP)]
  SVC -->|retry + backoff| STK[Stock API<br/>hourly]
  SVC --> DB[(Postgres<br/>quotes, approvals,<br/>append-only audit)]
  SVC --> RULES[(Approval rules<br/>versioned table + admin UI)]
  SVC -->|approval request| N[Teams / email]
  N --> AP[Specialist / manager / VP<br/>SSO with roles]
  AP -->|approve / reject| SVC
  SVC -->|approved quote PDF| SALES[Sales rep sends to customer]
  SALES -.->|keyed in as today| SAP[(SAP - never written by us)]
  SVC --> OBS[Metrics + logs + alerts]
```

- **Deployment without SAP writes.** The service runs as a container inside Ridgeline's network. It gets read-only credentials for the reporting replica and none for SAP. Its own data lives in Postgres, and sales reps key approved quotes into SAP as they do today.
- **Monitoring.** Track stock API failures and retries, the age of the reporting export, queue length, the share of quotes flagged, and how long quotes wait at each step. Alert when the nightly export is late, stock stays unavailable, or approvals stall.
- **Changing rules without a release.** Move the rules to a versioned table with an admin screen. Each version records who changed it and when it takes effect, and each quote records the version that routed it. Before a change goes live, replay recent quotes to show whose approver would differ.
- **Two more weeks.** In this order:
  1. Single sign-on with roles, and Postgres
  2. The queue, so that one bad draft no longer stops the whole batch
  3. Teams and email approval requests, with reminders
  4. A review screen where specialists can edit lines (with before and after values in the audit log) and refresh stock
  5. The versioned rules table and the approved quote PDF
