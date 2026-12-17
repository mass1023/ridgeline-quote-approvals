# Prompts

## Prompt 0: Chat log

````text
Create a configuration file for this project that permanently instructs you to:

1. At the start of each session, read `.chat-history/log.md` for previous context.
2. After each response, automatically append to that file using this exact format:

---
- timestamp: "<ISO 8601 timestamp if available, otherwise estimate based on conversation order>"
- user_prompt: "<the user's original prompt>"
- assistant_response_summary: "<summary of what you generated or answered for this prompt>"
- files_affected: "<comma-separated list of files created or modified, or none>"

3. Create the file/folder if they don't exist. Never delete previous entries.
4. Do all of this silently - never ask for confirmation.

Rules:
- Be precise about Files Affected, only include files explicitly created or modified during this response
- Never skip an exchange, every prompt/response pair must be logged
- Keep Assistant Response Summary concise but specific, mention function names, endpoints, or key decisions made
- Never write secrets to the log: replace API keys, tokens, passwords and .env values with *** in every field, including user_prompt

Use whatever config format or file your tool natively supports (e.g. CLAUDE.md, .cursor/rules, .github/copilot-instructions.md, GEMINI.md, or any equivalent).
````

## Prompt 1: Scaffold, reporting data and rules file

````text
Create a .NET 10 solution "Ridgeline" in this folder with three projects:
- src/Ridgeline.Core (class library): domain + pure logic, no I/O
- src/Ridgeline.Api (ASP.NET Core minimal API, references Core)
- tests/Ridgeline.Tests (xUnit, references Core and Api)
Add a .gitignore for .NET (bin, obj, *.db*, .env).

Sample data is in data/. Read data/approval_rules.md, data/stock_api.md and data/reporting_db/*.csv first.

In Core, add:
- Records: Product, Customer, ContractPrice, Approver, DraftQuote, DraftLine (match the CSV/JSON columns).
- IReportingData (read-only): GetProduct, GetCustomer, GetContractPrices(customerId, partNumber),
  GetApprovers, ExportedAt.
- IStockService: GetStockAsync(partNumbers) returning per-part readings (warehouses, as_of),
  a not-found list, and an "unavailable" result when the API can't be reached.
- RoutingResult: DraftId, Status, NetTotal, EffectiveDiscountPct, ApproverId, Flags (Line?, Reason), DuplicateOf.
  Status is the routing outcome: specialist_only | approver_required | duplicate.
In Api, add CsvReportingData implementing IReportingData by reading the CSVs once at startup (read-only).
CSV folder from configuration/env var REPORTING_DATA_PATH (default data/reporting_db).

Add rules/approval-rules.json (copied to output) holding the policy as data:
specialistOnlyMaxDiscountPct 15, managerMaxDiscountPct 25, largeQuoteThresholdUsd 25000,
discountBasis "list", minExtractionConfidence 0.85, maxStockAgeHours 24, maxReportingAgeHours 36,
duplicateWindowHours 24, and the role names (quote_specialist, regional_manager, vp_sales).
Load it into an ApprovalRules options class.

Use decimal for all money. Use TimeProvider for "now"; configurable via
appsettings "Clock:FixedNow" = "2026-10-12T09:30:00-05:00".
Don't implement pricing, routing or endpoints yet.
````

## Prompt 2a: Tests first: pricing and routing

````text
Write xUnit tests FIRST — no implementation yet — for two Core classes that don't exist yet:
QuotePricer and ApprovalRouter. Use small in-memory test data (a fake IReportingData), a fixed clock
of 2026-10-12, and ApprovalRules loaded with the values from rules/approval-rules.json.
Follow data/approval_rules.md exactly. One test per rule, named after the rule:

Pricing
- valid contract price is used instead of list price
- expired contract -> list price used AND a flag on that line
- proposed discount is applied on top of the line price (contract or list)
- effective discount = (1 - net / total at list price) * 100, 2 decimals
- effective discount follows ApprovalRules.DiscountBasis: "list" -> measured against list price (the policy);
  "contract" -> measured against the line price before the proposed discount (contract if valid, else list)
- discounted unit price is NOT rounded: 100 x 1.01 at 5% -> net 95.95, not 96.00
- net total is rounded once at the end, AwayFromZero: 1 x 0.25 at 50% -> 0.13, not 0.12

Routing (the specialist always signs off; these decide who approves after)
- 15.00% and net 24,999.99 -> specialist only
- 15.01% -> regional manager of the customer's region
- 10% but net exactly 25,000.00 -> regional manager
- 25.00% -> regional manager; 25.01% -> VP of sales
- manager out of office today -> their backup_approver_id
- backup also out of office -> backup's backup
- out-of-office dates are inclusive (first and last day count)

Flags
- extraction_confidence 0.84 -> flagged; 0.85 -> not flagged

Make it compile with minimal stubs that throw NotImplementedException. Run dotnet test: all should fail.
````

## Prompt 2b: Implement until green

````text
Now implement QuotePricer and ApprovalRouter in Core so all tests pass. Don't change the tests.
Pricing: contract price if valid today (valid_from <= today <= valid_to) else list price;
expired contract -> list price + line flag; apply proposed_discount_pct on top; exact decimals,
never round the unit price; round net total and effective discount to 2 decimals at the end with
MidpointRounding.AwayFromZero. Effective discount reads ApprovalRules.DiscountBasis ("list" or "contract").
Routing: thresholds only from ApprovalRules; regional manager by the customer's region;
follow backup_approver_id while the approver is out of office today.
Run dotnet test.
````

## Prompt 3: Stock client with retries

````text
In Api, implement IStockService as a typed HttpClient StockApiClient (see data/stock_api.md).
Base URL from configuration/env var STOCK_API_URL (default http://127.0.0.1:8080).
Use the batch endpoint GET /v1/stock?part_numbers=... (max 50 per call) for all parts in a draft.

Resilience with Microsoft.Extensions.Http.Resilience: retry on 503/timeouts/network errors,
exponential backoff with jitter, honor retry_after_seconds if present, ~4 attempts, per-attempt timeout ~2s.
When retries are exhausted, do NOT throw and do NOT guess: return "unavailable", so the quote gets
a whole-quote flag "stock unavailable after retries". Log each retry.

In Core, add StockFlagger (pure) with tests first:
- part in not_found -> line flag "not found in stock API"
- all warehouses 0 -> line flag "out of stock in all warehouses"
- as_of older than maxStockAgeHours -> line flag "stock reading is N h old"
- unavailable -> whole-quote flag (line null)
- reporting export older than maxReportingAgeHours -> whole-quote flag "reporting data is N h old"

Do not start the API or the mock; I run them myself. You can run dotnet build and dotnet test.
````

## Prompt 4: Pipeline, store, API, roles and audit

````text
Add SQLite persistence in Api with Dapper (SQL only in a repository class). Tables:
quotes (draft_id, rfq_id, customer_id, status, net_total, effective_discount_pct, approver_id,
flags_json, duplicate_of, lines_hash, received_at, version),
audit_log (id, quote_id, actor_id, action, status_before, status_after, details_json, at) — append only.

Quote lifecycle: pending_specialist -> (pending_approver if an approver is required) -> approved;
either step can go to rejected. Duplicates are stored with status duplicate and never get an approval step.
This lifecycle status (quotes.status) is separate from the routing outcome (RoutingResult.Status).

Put the draft-processing pipeline in a Core class QuoteProcessor (IReportingData, IStockService, TimeProvider,
ApprovalRules); the API only calls it and saves the result. Duplicate detection comes in the next step:
for now duplicate_of is always null.

outputs/routing_results.json: one object per draft, same order as draft_quotes.json, snake_case
(draft_id, status, net_total, effective_discount_pct, approver_id, specialist_review_flags [{line, reason}],
duplicate_of). status is the routing outcome. Write nulls (don't ignore them).

The database file is ridgeline.db in the repo root; create it and the tables at startup if missing.
Resolve data/, rules/ and outputs/ from the repo root too, whatever folder the API is started from.

Endpoints (user id from header X-User-Id, checked against approvers.csv):
- POST /drafts/process : process data/draft_quotes.json, persist, write outputs/routing_results.json
- GET /quotes?status=... : list
- GET /quotes/{id} and GET /quotes/{id}/audit
- POST /quotes/{id}/approve (no body) and POST /quotes/{id}/reject (JSON body: reason)
Only a quote_specialist can act on pending_specialist; only the routed approver_id can act on
pending_approver; anyone else -> 403. Unknown user -> 401.
Status updates use "WHERE status = @expected AND version = @version" so a double click can't approve twice.
Every action (processed, routed, approved, rejected) writes an audit row: who, what, when, before/after.

Do not start the API or the mock; I run them myself. You can run dotnet build and dotnet test.
````

## Prompt 5: Duplicates and acceptance test

````text
1) Tests first, then implement in Core a DuplicateDetector and use it in QuoteProcessor:
- same rfq_id + same lines (part_number + quantity, order-independent) within duplicateWindowHours
  -> duplicate of the earlier draft
- same rfq_id but different lines -> not a duplicate
- same rfq_id + same lines but more than 24 h apart -> not a duplicate
A duplicate gets status "duplicate", duplicate_of = original draft_id, approver_id null, flags [],
and no approval request. net_total and effective_discount_pct are still computed (informational).

2) Acceptance test: run QuoteProcessor on data/draft_quotes.json with the real CSVs, a fixed clock of
2026-10-12T09:30:00-05:00, and a fake IStockService that reads data/stock_fixture.json (no HTTP). Compare with this expected file
(tests/expected_routing_results.json). Compare status, net_total, effective_discount_pct,
approver_id, duplicate_of, and the LINE NUMBERS of the flags (reason wording may differ):
[
  { "draft_id": "DQ-24101", "status": "specialist_only",   "net_total": 435.23,   "effective_discount_pct": 8.00,  "approver_id": null,  "flag_lines": [],        "duplicate_of": null },
  { "draft_id": "DQ-24102", "status": "approver_required", "net_total": 132.46,   "effective_discount_pct": 18.00, "approver_id": "U01", "flag_lines": [],        "duplicate_of": null },
  { "draft_id": "DQ-24103", "status": "approver_required", "net_total": 728.80,   "effective_discount_pct": 26.22, "approver_id": "U05", "flag_lines": [3],       "duplicate_of": null },
  { "draft_id": "DQ-24104", "status": "approver_required", "net_total": 2191.00,  "effective_discount_pct": 30.00, "approver_id": "U05", "flag_lines": [1],       "duplicate_of": null },
  { "draft_id": "DQ-24105", "status": "specialist_only",   "net_total": 471.20,   "effective_discount_pct": 5.00,  "approver_id": null,  "flag_lines": [3],       "duplicate_of": null },
  { "draft_id": "DQ-24106", "status": "approver_required", "net_total": 47652.00, "effective_discount_pct": 5.00,  "approver_id": "U04", "flag_lines": [],        "duplicate_of": null },
  { "draft_id": "DQ-24107", "status": "approver_required", "net_total": 456.54,   "effective_discount_pct": 15.38, "approver_id": "U01", "flag_lines": [1],       "duplicate_of": null },
  { "draft_id": "DQ-24108", "status": "specialist_only",   "net_total": 1517.40,  "effective_discount_pct": 10.00, "approver_id": null,  "flag_lines": [1],       "duplicate_of": null },
  { "draft_id": "DQ-24109", "status": "approver_required", "net_total": 1409.86,  "effective_discount_pct": 18.36, "approver_id": "U04", "flag_lines": [3, 6],    "duplicate_of": null },
  { "draft_id": "DQ-24110", "status": "duplicate",         "net_total": 132.46,   "effective_discount_pct": 18.00, "approver_id": null,  "flag_lines": [],        "duplicate_of": "DQ-24102" }
]

Do not start the API or the mock; I run them myself. You can run dotnet build and dotnet test.
````

## Prompt 6: README

````text
Write README.md using exactly these headings, in this order:
# Ridgeline Quote Approvals, ## Repository, ## How to Run, ## Approach, ## Reliability, ## Production.
Repository: https://github.com/mass1023/ridgeline-quote-approvals
How to Run: start the mock (port 8080), run the API with
dotnet run --project src/Ridgeline.Api -- --urls http://localhost:5080, POST /drafts/process with header
X-User-Id: S01, dotnet test.
Approach: pricing, stock checks, routing, where the rules live (rules/approval-rules.json), what is stubbed,
test-first on the rules + the acceptance test, and the one decision that matters most (discount basis).
Reliability: stock retries/backoff, stale and unavailable data, duplicates, roles.
Production: this Mermaid diagram plus short bullets for: deployment without SAP writes, monitoring,
changing rules without a release, two more weeks. Also create .env.example with STOCK_API_URL and
REPORTING_DATA_PATH (names only, no values).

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
````

# API calls

```powershell
# 1. Process the drafts
curl.exe -i -X POST http://localhost:5080/drafts/process -H "X-User-Id: S01"

# 2. Specialist approves
curl.exe -i -X POST http://localhost:5080/quotes/DQ-24102/approve -H "X-User-Id: S01"

# 3. Manager approves
curl.exe -i -X POST http://localhost:5080/quotes/DQ-24102/approve -H "X-User-Id: U01"

# 4. Who did what
curl.exe -i http://localhost:5080/quotes/DQ-24102/audit -H "X-User-Id: S01"
```
