# AGENTS.md — Lingarr (refactored fork)

Self-hosted subtitle translation manager (AGPL-3.0): integrates Radarr/Sonarr, auto-translates missing subtitles via a configurable provider chain, with queue/proofread/statistics UI. Heavily refactored personal fork of upstream Lingarr — upstream comparisons in README do not apply to this fork's code.

Docs are written in Chinese (`docs/*.zh-CN.md`); commit messages are English conventional commits with scope (`feat(subtitle-search): B12 ...`). Work is often organized as lettered batches tracked in `docs/`.

## Layout

- `Lingarr.Server` — ASP.NET Core API + Hangfire jobs + SignalR hubs. Code lives in `Modules/<domain>`: Auth, Infrastructure, Integration, Media, Settings, Statistics, Subtitle, SubtitleSearch, Sync, Translation. Each domain has a static `XModule.cs` with an `AddXModule()` DI extension wired in `Program.cs` — register new services there, keep interface + implementation in the same domain directory.
- `Lingarr.Core` — domain entities and configuration.
- `Lingarr.Contracts` — shared interfaces/models, including the translation-plugin contracts.
- `Lingarr.Migrations` — FluentMigrator, **SQLite only** (29 historical migrations squashed into a single baseline). Do not reintroduce MySQL/Postgres.
- `Lingarr.Client` — Vue 3 + Vite + Tailwind 4 SPA, see "Frontend cells" below.
- Solution file is `Lingarr.slnx` (XML format). Central package versions live in `Directory.Packages.props` — add versions there, not in `.csproj`.

## Commands

Local .NET 10 SDK is installed (2026-10-27, cask 10.0.403, constrained by `global.json`), so backend build/test runs natively; the container invocation below remains a working fallback (needed when the local SDK is missing — note the workspace path contains a space, always quote docker `-v` mounts):

```bash
# Backend tests (Integration tests excluded)
docker run --rm -v "$PWD:/src" -w /src mcr.microsoft.com/dotnet/sdk:10.0 \
  dotnet test Lingarr.slnx --filter "Category!=Integration"

# Migrations tests (separate CI job, no filter)
docker run --rm -v "$PWD:/src" -w /src mcr.microsoft.com/dotnet/sdk:10.0 \
  dotnet test Lingarr.Migrations.Tests/Lingarr.Migrations.Tests.csproj
```

Frontend (in `Lingarr.Client/`): `npm run test` (vitest), `npm run build` (includes `vue-tsc --noEmit`), `npm run lint` (oxlint), `npm run format` (oxfmt).

Logging convention gate: `bash scripts/check-logging.sh --gate` — ratchets against `scripts/logging-baseline.txt`; CI fails if counts rise. Never interpolate `ex.Message` into log templates; pass the exception object structured. To lower counts, tighten the baseline with `--update-baseline`.

Dev stack: `docker compose -f docker-compose.dev.yml up -d` (Server Debug + Vite + Traefik + radarr/sonarr). Gotcha: `lingarr.localhost` serves the build baked into the Server image — after frontend changes run `up -d --build Lingarr.Server` for that URL; `localhost:9876` hits Vite directly with HMR.

CI (`.github/workflows/ci.yml`): logging gate → backend Release build+test → migrations tests → frontend build + `vue-tsc`.

## Frontend cells (enforced by a test)

`Lingarr.Client/src/cells/architecture.spec.ts` fails the build on violations:

- `kernel/` — pure components; may import only vue, vue-i18n, `@/types`, and kernel internals.
- `app/` — shared application assembly; may use kernel, must NOT import business cells. Sole exception: `app/router` (composition root) lazily imports every cell's pages.
- Business cells (`dashboard`, `library`, `proofread`, `queue`, `settings`, `auth`, `import`) are self-contained — they never import each other; allowed outside their own dir: kernel, app, `@/types`, `@/i18n`, `@/assets`.
- Pre-migration top-level dirs (`components/`, `pages/`, `store/`, `services/`, `composables/`, `utils/`, `router/`, `directives/`) were deleted — never reference them.

Design system: `docs/DESIGN.md` ("Timeline" NLE aesthetic, dark-first). Use the semantic CSS tokens (`--primary`, `--accent` NLE orange, `--line`, `--success/--warning/--danger/--info`, `--track-a/b`); 14 themes share this token contract, so no raw colors. Numerals/timecodes use JetBrains Mono. UI copy is bilingual — add strings to both `src/i18n/locales/en.json` and `zh-CN.json`.

## Tests & known gotchas

- Integration tests are tagged `[Trait("Category", "Integration")]` and skipped in CI's default run.
- Tests that swap the process-global `Hangfire.JobStorage.Current` must join the `HangfireGlobalStorage` collection (`DisableParallelization`) — see `SettingChangedListenerTests.cs` / `ScheduleServiceTests.cs`. A concurrent swap corrupts the other class's `GetRecurringJobs`.
- Workspace path contains a space (`/Volumes/Data Vault/...`) — always quote paths, including docker `-v` mounts.
- `media/` and `data/` are gitignored host data mounts (SQLite DBs, media library) — never commit or delete their contents.
- Auth is enabled by default (PBKDF2, session revocation, login rate-limit, forced first-login password change). Single-user model: no telemetry, no onboarding, no multi-user — do not reintroduce; the only outbound calls allowed are the translation services themselves.
- Env-var defaults for app settings are documented in `SETTINGS.md`; cron jobs are interpreted in the `TZ` timezone (UI shows a warning when unset).

## Docs to read before touching sensitive areas

- `docs/refactoring-status.zh-CN.md` — full refactor history, batch acceptance records, known leftovers.
- `docs/module-analysis.zh-CN.md` — server module analysis (P0–P2).
- `docs/prototype-spec/` — per-screen specs for all 12 screens (element lists, interactions, states = functional acceptance criteria).
- `docs/DESIGN.md` — design tokens and component rules.
- `docs/cell-migration-plan.zh-CN.md` — the cells layer rules cited by the architecture test.
- Active feature PRDs: `docs/subtitle-search-*.md`, `docs/language-pair-routing-design.zh-CN.md`, `docs/library-enhancements-prd.zh-CN.md`.
