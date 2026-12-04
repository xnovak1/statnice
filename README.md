# Statnice

A study tool for preparing for the final master's degree exam (*státnice*). The admin uploads school
coursework (PDF, HTML, Word); visitors chat with an AI assistant that answers **only from those
documents**, using Retrieval-Augmented Generation (RAG). Every answer cites the passages it relies on,
and a citation opens the source document at the cited place, highlighted. If the documents do not
contain the answer, the assistant says so instead of guessing.

## Features
The full list of use cases, with acceptance criteria, is in [`features.md`](./features.md).

- **Chat** on the home page `/`, optionally limited to one exam topic. Answers stream over SSE, follow-up
  questions work, and conversations are kept only in the browser (`localStorage`) with a history sidebar.
- **Citations** that open the document in the in-app viewer (PDF, or sanitized HTML in a sandboxed frame)
  with the cited lines or section highlighted.
- **Quiz** on `/quiz`: questions generated from the documents, free-text answers evaluated
  (correct / partly correct / incorrect) with cited feedback.
- **Admin area** (`/admin`, one account): manage exam topics, upload PDF, HTML and Word files (`.doc`,
  `.docx`, converted to PDF) with their topics, delete them, re-index documents after a change of the
  embedding model or chunk settings. Uploads are processed in the background.
- **Public document list** (`/documents`), filterable by topic, with viewing and download.
- **Abuse protection**: 20 questions per hour per IP address (admin exempt), a self-hosted proof-of-work
  CAPTCHA on chat and quiz requests, and a daily cap on AI spending.
- **Continuous deployment**: every merge to `main` that passes CI is deployed to Coolify.

## Architecture

```
                 Coolify (HTTPS)
                       │
┌──────────────────────▼─────┐  /api   ┌──────────────────────────┐   SQL   ┌────────────────────────┐
│ frontend (nginx)           │ ──────▶ │ backend (ASP.NET .NET 10)│ ──────▶ │ PostgreSQL + pgvector  │
│ React SPA: chat, documents │ ◀────── │ Api → App → Domain (RAG) │ ◀────── │ (internal only)        │
└────────────────────────────┘   SSE   └───────┬──────────┬───────┘         └────────────────────────┘
                                               │          │
                                    OpenRouter ▼          ▼ Gotenberg (Word → PDF, internal)
                               chat + embedding models
```

| Layer          | Technology                                                       |
|----------------|------------------------------------------------------------------|
| Frontend       | Vite + React + TypeScript, Tailwind CSS, TanStack Query, React Router, `react-pdf` viewer, served by nginx |
| Backend        | ASP.NET Minimal APIs on .NET 10, clean architecture, .NET Aspire for local development |
| Database       | PostgreSQL + pgvector (HNSW index, cosine distance), EF Core migrations |
| AI             | OpenRouter (configurable chat and embedding models) via Microsoft.Extensions.AI |
| Documents      | PdfPig, AngleSharp + HtmlSanitizer, Gotenberg for Word → PDF       |
| Background jobs| Persistent queue in PostgreSQL, run by a hosted worker             |
| Hosting        | VPS with Coolify, Docker Compose                                   |

The backend follows **clean architecture**; dependencies point inwards only, and a NetArchTest test
fails CI on a violation:

| Project                   | Role |
|---------------------------|------|
| `Statnice.Domain`         | Entities and value objects, no framework code |
| `Statnice.Application`    | Use cases (ask a question, quiz, upload/delete/re-index, CAPTCHA), ports, chunker, citation mapping |
| `Statnice.Infrastructure` | Adapters: EF Core and pgvector, OpenRouter, PdfPig, AngleSharp, Gotenberg, file storage, the queue and its worker |
| `Statnice.Api`            | Minimal API endpoints, SSE, auth, rate limiting, OpenAPI |

The frontend's API client is generated from the backend's OpenAPI document, and all user-facing text is
Czech, in one strings module. See the **Tech stack** section in [`CLAUDE.md`](./CLAUDE.md) for the full
list of libraries and [`docs/adr/`](./docs/adr/) for the reasoning behind the key decisions.

### How the RAG pipeline works
**Indexing** (when a document is uploaded, in a background worker,
[ADR-0009](./docs/adr/0009-persistent-processing-queue-in-postgresql.md)):
1. **Validate and queue**: the upload's size, type and topics are checked and a processing job is queued.
2. **Normalize**: Word files are converted to PDF by Gotenberg, HTML is sanitized; the result is the stored document.
3. **Extract** text with its page, heading and word coordinates (PdfPig / AngleSharp).
4. **Chunk** it into overlapping pieces of configurable length, keeping each chunk's location.
5. **Embed** the chunks with the configured embedding model and store the vectors in pgvector. The document
   records the model and chunk settings it was processed with, so outdated ones can be re-indexed
   ([ADR-0002](./docs/adr/0002-fixed-vector-dimension-and-reindexing.md)).

**Answering** (per question, streamed over SSE):
1. The question (with the earlier questions of the conversation) is embedded and the `TopK` most similar chunks
   are fetched by cosine distance, optionally only from one exam topic's documents.
2. The prompt gives the model fixed instructions, the chunks numbered `[1]…[n]` in escaped `<source>` tags and
   the conversation so far, and tells it to answer only from those sources.
3. The streamed answer passes through a filter that drops citation numbers that were not in the prompt
   ([ADR-0003](./docs/adr/0003-own-citation-scheme.md)); the `[n]` markers are mapped to document, page or
   section and highlight regions and sent as a `citations` event.

## Getting started

### Prerequisites
- [.NET 10 SDK](https://dotnet.microsoft.com/download) (pinned in `backend/global.json`)
- [Node.js 22](https://nodejs.org/) with npm (`frontend/.nvmrc`; the frontend tests fail on Node 26)
- Docker (Aspire runs PostgreSQL + pgvector and Gotenberg as containers; the API tests use Testcontainers)
- An [OpenRouter](https://openrouter.ai/) API key (or the fake OpenRouter under *Test*, which needs none)

### Run the app locally
```bash
cd frontend && npm install && cd ..            # first time only
# first time only: the admin password (at least 12 characters); the user name defaults to "admin"
dotnet user-secrets set Parameters:admin-password "<password>" --project backend/src/Statnice.AppHost
# first time only: the OpenRouter API key, used for embeddings and answers
dotnet user-secrets set Parameters:openrouter-api-key "<key>" --project backend/src/Statnice.AppHost
dotnet run --project backend/src/Statnice.AppHost
```
Aspire starts PostgreSQL (`pgvector/pgvector`), Gotenberg, the API and the Vite frontend,
and prints a link to its dashboard. Then:

1. Open the app at <http://localhost:5173>; the home page is the chat.
2. Log in at <http://localhost:5173/login> with the admin credentials to reach `/admin`, create exam
   topics and upload documents. Wait until they are processed, then ask a question.
3. Other pages: the document list at `/documents` (a document opens at `/documents/<id>`, `?page=n` for
   a page) and the quiz at `/quiz`.

The API applies EF Core migrations on startup and creates the admin account from the configured
credentials if it does not exist; there is no registration. Aspire generates the CAPTCHA's signing key
(kept in the AppHost's user secrets) and sets an easy difficulty (`Captcha__MaxNumber` 10000). All
configuration keys are listed in [`.env.example`](./.env.example).

### Test
```bash
# Backend: architecture, application and API tests (the API tests need Docker)
cd backend && dotnet test

# Frontend: unit/component tests, typecheck, lint, formatting
cd frontend && npm test && npm run typecheck && npm run lint && npm run format:check

# End to end: start the fake OpenRouter, then the app with Aspire pointed at it, then the tests
cd frontend && npm run fake:openrouter            # keeps running; port FAKE_OPENROUTER_PORT, default 4010
OpenRouter__BaseUrl=http://localhost:4010 dotnet run --project backend/src/Statnice.AppHost
cd frontend && npx playwright install chromium   # first time only
E2E_ADMIN_PASSWORD="<admin password>" npm run test:e2e
```
The fake OpenRouter ([`frontend/e2e/fake-openrouter.ts`](./frontend/e2e/fake-openrouter.ts))
answers without a key or cost: bag-of-words embeddings, and answers that cite the retrieved
passage sharing the most words with the question. Like OpenRouter it reports a `usage.cost` for each
call (`FAKE_OPENROUTER_EMBEDDING_COST`, `FAKE_OPENROUTER_CHAT_COST`), so starting Aspire with a low
`CostCap__DailyLimit` shows the daily cost cap. The tests that upload documents are skipped
without `E2E_ADMIN_PASSWORD`.

### Continuous integration
[`.github/workflows/ci.yml`](./.github/workflows/ci.yml) runs on every pull request and on
pushes to `main` with two jobs:

- **Backend** – `dotnet restore`, `dotnet build` with warnings as errors, `dotnet format
  --verify-no-changes`, a check that the committed OpenAPI document matches the one the build
  writes, and `dotnet test` (architecture, application and Testcontainers-based API tests).
- **Frontend** – `npm ci`, ESLint, the Prettier check, type checking, the Vitest tests, a check
  that `src/api/schema.d.ts` matches the committed OpenAPI document, and the production build.

To reproduce CI locally, run the commands under *Test*; build the backend with
`CI=true dotnet build`, which turns warnings into errors.

### Regenerate the API client
The backend writes its OpenAPI document to `backend/src/Statnice.Api/openapi/statnice-api.json`
on every build; the typed frontend client is generated from it:
```bash
cd frontend && npm run generate:api
```
Commit both the OpenAPI document and `frontend/src/api/schema.d.ts`.

## Deploy to Coolify
Production runs on a VPS with [Coolify](https://coolify.io/) from the hand-written
[`deploy/docker-compose.yml`](./deploy/docker-compose.yml) ([ADR-0004](./docs/adr/0004-aspire-locally-handwritten-compose-for-coolify.md)).
Every merge to `main` that passes CI is deployed automatically by
[`.github/workflows/deploy.yml`](./.github/workflows/deploy.yml) (see [CI/CD](#cicd-github-actions--coolify)).

| Service    | Image / build                                   | Reachable from                              |
|------------|-------------------------------------------------|---------------------------------------------|
| `frontend` | `statnice-frontend`, built from [`frontend/Dockerfile`](./frontend/Dockerfile): Node builds the SPA, nginx serves it | the internet (the only published port) |
| `backend`  | `statnice-backend`, built from [`backend/Dockerfile`](./backend/Dockerfile): `Statnice.Api` on port 8080 | nginx only (`/api`)                         |
| `postgres` | `pgvector/pgvector:0.8.7-pg17`, volume `postgres-data` | the backend only (network without internet access) |
| `gotenberg`| `gotenberg/gotenberg:9.10.3`                    | the backend only (network without internet access) |

nginx ([`frontend/nginx/default.conf.template`](./frontend/nginx/default.conf.template),
[ADR-0005](./docs/adr/0005-nginx-frontend-proxies-api.md)) serves the SPA with a history fallback
(unknown paths get `index.html`), proxies `/api` to the backend with `X-Forwarded-For`, and turns
response buffering off for the SSE chat endpoint `/api/chat`, so answers stream. Uploaded files are
kept in the `storage` volume. The backend applies EF Core migrations when it starts (before it takes
requests; EF Core holds a migration lock while it does) and creates the admin account if it does not
exist, so a deployment needs no separate migration step.

Coolify builds the two app images on the server from the repository (`build:` in the Compose file) and
runs the stack. `GET /api/status` reports the commit the backend was built from: the Compose file passes
Coolify's `SOURCE_COMMIT` as the `BUILD_COMMIT` build argument. That is best effort: Coolify sets
`SOURCE_COMMIT` only when the resource includes the source commit in the build (an option in the
resource's settings, off by default because it defeats Docker's build cache); otherwise it reports `unknown`.

Without Coolify, the same file runs with Docker Compose: `cp .env.example deploy/.env`, fill it in, then
`docker compose -f deploy/docker-compose.yml -f deploy/docker-compose.local.yml up -d --build` (the second file
publishes the frontend on the host); the app is on
`http://localhost:${FRONTEND_PORT:-8080}`.

### CI/CD (GitHub Actions + Coolify)

| Workflow | Runs on | Does |
|---|---|---|
| [`ci.yml`](.github/workflows/ci.yml) | every pull request to `main` | workflow lint (actionlint), backend build/format/tests (unit, architecture, API with Testcontainers) and OpenAPI check, frontend lint/format/types/tests/build and generated-client check; the **CI result** job sums them up |
| [`deploy.yml`](.github/workflows/deploy.yml) | every push to `main` (and manually) | runs the same CI on the merged code, then has Coolify deploy, waits until the deployment has finished and smoke-tests the live app (`/` and `/api/status`) |

Deployments run one at a time in merge order. A failed test or deployment shows as a failed run on the commit in `main`.
The pipeline is the same as in the maintainer's other projects ([ADR-0004](./docs/adr/0004-aspire-locally-handwritten-compose-for-coolify.md)).

The workflow triggers Coolify with `GET /api/v1/deploy?uuid=<resource>&force=false` and a bearer token, as
the other projects do. Coolify's source (4.7.10) suggests newer versions accept only `POST` there and answer
`GET` with 405; if the *Trigger the deployment* step fails that way, switch its `curl` to `--request POST`.

#### One-time setup

1. **Only merge green pull requests.** Go to *Settings → Rules → Rulesets → New ruleset → Import a ruleset* and choose [`.github/rulesets/protect-main.json`](.github/rulesets/protect-main.json). The ruleset:
   - requires a pull request for every change to `main`;
   - requires the **CI result** check to pass with the branch up to date;
   - blocks force pushes and deleting `main`.

   Rulesets on private repositories need GitHub Pro, Team or Enterprise.
2. **Coolify resource.** Create a *Docker Compose* resource from this repository, branch `main`, base directory `/deploy`, with the compose file `/docker-compose.yml`. The base directory must be
   `deploy`: Coolify resolves the Compose file's relative paths (`../backend`, `../frontend`) against it.
   - Fill in the environment variables Coolify lists. Every key is explained in [`.env.example`](./.env.example);
     `POSTGRES_PASSWORD`, `Admin__Password` (at least 12 characters), `OpenRouter__ApiKey` and
     `Captcha__HmacKey` (a random secret of at least 32 characters, e.g. `openssl rand -base64 48`) are
     required, the rest have defaults. Set `POSTGRES_PASSWORD` before the first deployment: the
     database keeps the password it was created with.
   - Assign your domain to the `frontend` service (port 80 in the container); Coolify's proxy provides
     HTTPS. The admin cookie is `Secure`, so the app must be opened over HTTPS. Do not give a domain or
     a port to the other services, and do not add `docker-compose.local.yml` (it publishes a host port).
   - **Turn off the resource's automatic deployment on push.** GitHub Actions deploys after the tests pass.
   - No container registry is involved: Coolify builds the images itself, so the VPS needs no `docker login`.
3. **Coolify API token.** In *Keys & Tokens → API tokens*, create a token with the *deploy* permission
   (and enable **API access** in Coolify's settings).
4. **GitHub environment.** Go to *Settings → Environments → New environment* and name it `production`. Add:
   - the variables `COOLIFY_URL`, `COOLIFY_RESOURCE_UUID` (from the resource's URL in Coolify) and `APP_URL`;
   - the secret `COOLIFY_TOKEN`.

   Optionally, add required reviewers there to approve each production deployment.
5. Run the deploy workflow once by hand (Actions → Deploy → Run workflow), then log in at
   `https://<domain>/login` with `Admin__UserName` / `Admin__Password`.
6. Optionally check that answers stream through the proxies: `cd frontend && SMOKE_BASE_URL=https://<domain> npm run smoke:stream`
   (asks one question, so it makes one paid OpenRouter request).

The volumes keep the database and the uploaded files across deployments. There are no backups yet.
To roll back, revert the commit on `main` (through a pull request); the revert deploys like any other merge.
A rollback does not undo database migrations.

### Smoke check of the Compose stack
Run this by hand before merging a change to the Compose file, the Dockerfiles or the nginx
configuration; CI does not run it (the images are large).
```bash
deploy/smoke-check.sh
```
It builds the images from source (with the checked-out commit as `SOURCE_COMMIT`, so as the backend's commit) and starts the Compose stack on port `SMOKE_PORT`
(default 8088) with the fake OpenRouter in place of the real one ([`deploy/docker-compose.smoke.yml`](./deploy/docker-compose.smoke.yml),
pausing 150 ms between pieces of the answer), checks that `/api/status` reports that commit (with
[`deploy/wait-for-commit.sh`](./deploy/wait-for-commit.sh)), that `/` and a client-side route serve the SPA,
asks a question through nginx and fails unless the answer arrives as several `delta` events read
at different times ([`frontend/e2e/stream-smoke-check.ts`](./frontend/e2e/stream-smoke-check.ts)),
then removes the stack and its volumes. It needs Docker with Compose, Node.js, curl and jq.

## Working with AI assistants
This repository is set up for [Claude Code](https://claude.com/claude-code):
- [`CLAUDE.md`](./CLAUDE.md) — project context and mandatory workflow rules
  (a pull request after every task; screenshots in PRs for UI changes).
- [`.claude/skills/`](./.claude/skills/) — skills from
  [mattpocock/skills](https://github.com/mattpocock/skills) (MIT License,
  © 2026 Matt Pocock), see `CLAUDE.md` for what each one does:
  `grilling`, `grill-me`, `grill-with-docs`, `domain-modeling`, `to-spec`, `to-tickets`,
  `implement`, `implement-spec`, `tdd`, `codebase-design`, `code-review`, `pr`,
  `setup-matt-pocock-skills`, `ask-matt`, `wayfinder`, `prototype`, `triage`,
  `diagnosing-bugs`, `retro`, `handoff`, `research`, `writing-for-agents`.
