---
name: truemain-data
description: Read TrueMain's live data (Postgres, Mongo logs and process runs, admin /ops views) through the read-only MCP servers `truemain-<env>`. Use whenever an answer depends on what an environment holds or does — "combien de matchs", "est-ce que les données arrivent", "pourquoi cette page est vide", errors, crashes, slow endpoints, Riot quota, a figure that looks off, checking a change after its deploy.
---

# TrueMain data

One MCP server per environment, named after it: `truemain-prod` and `truemain-preprod`, with the same three tools. They are
the first door to the data on every machine. The tools may be deferred: load them with ToolSearch,
`select:mcp__truemain-prod__postgres_query,mcp__truemain-prod__mongo_aggregate,mcp__truemain-prod__ops_read`.

**Pick the environment, and name it in every answer.** A question about the site means prod. Preprod is for checking a
change on `develop`: it holds a smaller, sometimes stalled copy, so its figures say nothing about what visitors see. If
only preprod answers, say so instead of substituting it.

## Pick the tool

| Question | Tool |
| --- | --- |
| Health, quota, detectors, funnel, table sizes, latency: a view the admin already computes | `ops_read`, path `pipeline-health`, `health-alerts`, `riot-quota`, `data-quality/detectors`, `db/tables`, `request-latency`… An unknown path answers the full list |
| Matches, players, champions, aggregates | `postgres_query` |
| Logs, crashes, ingestor runs over time | `mongo_aggregate`. An unknown collection answers the full list |

Start with `ops_read` when a view exists: it is the figure the operator sees, already defined in code.

## Postgres

Tables are snake_case, columns quoted PascalCase. Look the schema up rather than recalling it:

```sql
SELECT column_name, data_type FROM information_schema.columns WHERE table_name = 'matches' ORDER BY ordinal_position
```

```sql
SELECT "PlatformId", "Patch", count(*) AS matches, max("GameStartTimeUtc") AS latest
FROM matches GROUP BY 1, 2 ORDER BY 1, 2 DESC
```

- `count(*)` on a table of millions of rows can hit the time limit: read `reltuples` in `pg_class` for an order of
  magnitude, or filter on an indexed column (patch, champion, account).
- `matches` and `match_participants` only hold the recent window; retention moves older games to
  `truncated_match_seats` and the `champion_*` aggregates. An old game missing from `matches` is expected.
- An aggregate is folded after ingestion, so a fresh match is not in `champion_*` yet.
- What a column means is in its entity (`backend/Data/Entities`) and in `.claude/docs/glossary.md`.

## Mongo

Fields are camelCase, dates extended JSON. The time field differs: `timestampUtc` in `logs`, `startedAtUtc` in
`process_runs`. For another collection, read one document first with `[{"$limit": 1}]`.

```json
[{"$match": {"startedAtUtc": {"$gte": {"$date": "2026-12-26T00:00:00Z"}}}},
 {"$group": {"_id": {"process": "$processName", "status": "$status"}, "runs": {"$sum": 1}}},
 {"$sort": {"runs": -1}}]
```

`Abandoned` on a run usually means a deploy restarted the ingestor during it: compare its end with the deploy runs before
calling it a failure. `Skipped` means it was not due yet.

## Limits

30 s, 500 rows and 100 000 characters a call, two calls at a time, shared by every session. On prod a heavy query runs
on the database that serves the site: filter first, and try an expensive shape on preprod. An answer ending in
`TRUNCATED` is partial: aggregate or filter, never total it. A refusal comes back as an error text that names what is
allowed. The servers only read; a fix goes through a PR, or through the user for a restart or a database write.

Live figures stay in the conversation: the repository, its issues and its PRs are public.

## When the server is missing

Say it is missing and why, then use another door only if this machine has one:

1. `sh .claude/scripts/mcp-truemain.sh <prod|preprod> </dev/null` prints `no address or key` when the credentials are absent. In
   the cloud they are two variables of the environment, `TRUEMAIN_<ENV>_MCP_URL` and `TRUEMAIN_<ENV>_MCP_KEY`;
   elsewhere, `~/.config/truemain/mcp-<env>.env`. The user sets them; report the names, never the values.
2. A connection error with credentials present is a network rule or a deploy in progress: retry once after a minute.
3. On the Mac and in claude-rc, `CLAUDE.local.md` describes the SSH reads. They also cover what no MCP server does: host,
   containers and disk.
