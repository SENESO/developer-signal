# Developer Signal

Collects stories from Hacker News, GitHub releases and engineering blogs,
groups items that describe the same event into one story, and prints a ranked
daily digest for a set of followed topics.

Built for Coding Challenge #148. The collectors, clustering, enrichment and
digest all run as workflows on
[durable-execution-dotnet](https://github.com/SENESO/durable-execution-dotnet),
so retries, idempotency and run history come from the engine rather than
being re-implemented here.

## How it maps to the challenge

- **Storage (steps 0–1).** SQLite. `items` holds source, external id,
  canonical URL, title, description, published and fetched timestamps.
  `UNIQUE(source, external_id)` plus a unique index on the canonical URL
  enforce dedupe; stories, story membership, enrichments and run records
  live in the same database.
- **Collectors (steps 1–2).** `collect-hn` (top stories, hourly),
  `collect-github` (releases for the configured repos, every 2 hours) and
  `collect-rss` (RSS/Atom feeds, every 3 hours). They are independent
  workflows writing to the same items table. A feed that 404s or returns
  malformed XML is recorded as an error in that feed's result and skipped;
  the run still completes. GitHub prereleases are skipped by default
  (`GitHubSkipPrereleases` in appsettings.json); set it to false to
  include them.
- **Idempotency (step 3).** URLs are canonicalised before storage:
  scheme/host lowercased, default ports and fragments dropped, trailing
  slash removed, tracking parameters (`utm_*`, `ref`, `fbclid`, `gclid`,
  `mc_cid`, `mc_eid`, `igshid`) stripped, remaining query sorted. Every
  write is keyed by source + external id, and the store counts anything
  already present — by key or by canonical URL — as a duplicate.
- **Retries (step 4).** Fetches run as engine activities with a retry
  policy (4 attempts, exponential backoff from 500 ms, doubling, 10 s cap).
  HTTP 429/5xx, timeouts and network errors are transient and retried;
  other 4xx are permanent and fail the activity without retrying. Failed
  attempts are visible in the engine history.
- **Fan-out (step 5).** HN item fetches and GitHub repo fetches run as
  parallel child activities. Every outbound call passes a per-source gate
  (`ApiGate`, limits in config), so concurrent calls to one API never
  exceed its limit.
- **Clustering (step 6).** Each new item is scored against existing
  stories: `confidence = 0.7 * title Jaccard + 0.3 * shared-entity ratio
  - 0.2 * entity mismatch`, where entities are number-carrying tokens
  (versions like `8.0.11`). The mismatch term keeps different releases of
  the same product apart when their numbers disagree. At or above the
  threshold (0.5, configurable) the item joins the best story, otherwise
  it starts a new one. Assigned items are never moved.
- **Enrichment (step 7).** Each touched story is enriched through
  `IStorySummarizer`: a headline, a short neutral summary, a one-line
  "why it matters", the member item ids as its only citations, and an
  `uncertain` flag when the story rests on a single item or a weak link.
  The shipped implementation is deterministic and local; an LLM-backed
  implementation can replace it behind the same interface. A SHA-256 hash
  of the sorted member ids is stored with each enrichment — if the hash
  is unchanged, enrichment is skipped.
- **Digest (step 8).** `score = 0.5 * relevance + 0.3 * recency
  + 0.2 * source_diversity`, top 10. Relevance is the average, over the
  followed topics, of the fraction of the topic's tokens found in the
  story text (headline + summary + member titles). Recency decays
  linearly from 1.0 at generation time to 0 at the window edge (48 h by
  default). Source diversity is `1 - (the story's dominant source's share
  of all candidate items in the window)`. Ties break on recency, then
  story id, so output is deterministic.
- **Observability (step 9).** Every run is a workflow instance named for
  its source and window (`collect-hn-20261129T0600`), recorded in a runs
  registry with definition, status and timestamps. `runs` lists them;
  `replay <instance-id>` starts a fresh run with the same input. The
  engine keeps the full event history per instance under
  `<data>/history/<instance-id>/`.

The engine has no cron primitive, so `serve` is a host loop that starts
one workflow instance per schedule bucket; re-running a bucket is a no-op
because the engine reports the instance as already completed.

## Running

Requires the .NET 8 SDK. The engine is referenced through the
`DurableEnginePath` property in `Directory.Build.props`, which defaults
to a sibling checkout at `../durable-execution-dotnet/src`; override it
with `-p:DurableEnginePath=...` or the `DurableEnginePath` environment
variable.

```
dotnet build
dotnet run --project src/DeveloperSignal -- collect all
dotnet run --project src/DeveloperSignal -- digest --topics ".NET, distributed systems, PostgreSQL"
dotnet run --project src/DeveloperSignal -- serve
```

Commands: `collect hn|github|rss|all`, `cluster`, `digest`,
`items [--limit n]`, `story <id>`, `runs [--limit n]`,
`replay <instance-id>`, `serve`. Data lives in `./data` by default
(`--data <dir>` or `DEVELOPER_SIGNAL_DATA` to change it).

Configuration is in `src/DeveloperSignal/appsettings.json`: GitHub repos,
RSS feeds, HN item cap, per-source concurrency limits, cluster threshold,
retry policy, digest window and digest time. Default topics are in the
same file; `digest --topics` overrides them per run.

## Tests

```
dotnet build tests/DeveloperSignal.Tests
```

The suite (xUnit) covers URL canonicalisation, dedupe including the
utm-variant case, a bad feed not failing the RSS run, retry after HTTP
500 with the failed attempts recorded in engine history, the concurrency
gate, clustering merge and non-merge cases, enrichment being skipped
while membership is unchanged, and digest ranking. Collectors are tested
against an injected fake fetcher; no test touches the network.

`sample-digest.md` in this repo is real output from a live run.
