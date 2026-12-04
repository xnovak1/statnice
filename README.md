# Statnice

An AI study assistant for preparing for the final master's degree exam (*státnice*).
Upload your school coursework and chat with an assistant that answers **based only on
your documents**, using Retrieval-Augmented Generation (RAG).

> 🚧 **Status:** in development. The admin can log in, manage exam topics, upload PDFs, HTML pages
> (sanitized) and Word files with their topics, which are processed for search in the background, delete them again and
> re-index them after a change of the embedding model or chunk settings; everyone can list (and filter
> by topic), open in the in-app viewer (PDF, or HTML in a sandboxed frame) and download them, and ask a
> question on the chat page (the home page, `/`), optionally limited to one exam topic, to get a streamed answer
> with citations; clicking a citation opens the document at the cited passage (a PDF's lines, an HTML
> document's section), highlighted. Follow-up questions are answered in the context of
> the conversation, and conversations are kept only in the browser (`localStorage`), listed in a
> history sidebar and can be cleared. Each visitor's IP address may ask 20 questions per hour
> (configurable; the logged-in admin is not limited). On the quiz page (`/quiz`) a visitor answers questions
> generated from the documents (optionally of one exam topic) and gets an evaluation (correct / partly correct / incorrect) with cited
> feedback; the quiz shares the limits of the chat. Each visitor's chat question and quiz request carries a
> proof-of-work CAPTCHA challenge that the browser solves in the background. Every merge to `main` that passes CI is deployed
> to Coolify automatically (see [Deploy to Coolify](#deploy-to-coolify)). The other features in [`features.md`](./features.md) come next.

## Features (planned)
See [`features.md`](./features.md) for the detailed list of use cases and features.

- 📄 Upload coursework documents:
  - **PDF**
  - **HTML**
  - **Microsoft Word** (`.doc`, `.docx`) — automatically converted to PDF while processing
- 💬 Chat with an AI assistant grounded in the uploaded materials
- 📝 Quiz: questions generated from the materials, free-text answers evaluated with citations
- 🔎 Semantic search over document chunks via vector embeddings
- 📚 Answers with citations pointing to the source document and page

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
| Frontend       | Vite + React + TypeScript, Tailwind CSS, served by nginx         |
| Backend        | ASP.NET Minimal APIs on .NET 10, clean architecture, .NET Aspire for local development |
| Database       | PostgreSQL + pgvector, EF Core                                    |
| AI             | OpenRouter (configurable chat and embedding models) via Microsoft.Extensions.AI |
| Documents      | PdfPig, AngleSharp + HtmlSanitizer, Gotenberg for Word → PDF       |
| Hosting        | VPS with Coolify                                                  |

See the **Tech stack** section in [`CLAUDE.md`](./CLAUDE.md) for the full list of
libraries and [`docs/adr/`](./docs/adr/) for the reasoning behind the key decisions.

### RAG flow
1. Upload → validate size, type and topics → queue a processing job (the rest runs in a background
   worker, [ADR-0009](./docs/adr/0009-persistent-processing-queue-in-postgresql.md)) → (Word → PDF
   conversion, HTML sanitizing)
2. Extract text (with page/section metadata)
3. Split into chunks
4. Embed chunks and store them in pgvector
5. On a question: embed it, retrieve the most similar chunks
6. Generate an answer from the retrieved context, with citations

## Getting started

### Prerequisites
- [.NET 10 SDK](https://dotnet.microsoft.com/download) (pinned in `backend/global.json`)
- [Node.js LTS](https://nodejs.org/) with npm
- Docker (Aspire runs PostgreSQL + pgvector and Gotenberg as containers; the API tests use Testcontainers)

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
and prints a link to its dashboard. Open the app at <http://localhost:5173>; the home page is the chat
(`/chat` redirects there); the system status is only served by `GET /api/status`. The API applies EF Core migrations on
startup and creates the admin account from the configured credentials if it does not exist;
log in at <http://localhost:5173/login> to reach the admin area (`/admin`), where PDF, HTML and Word files are
uploaded, deleted and re-indexed after a settings change (re-indexing queues the documents for the background
worker; the API also logs a warning at startup when documents are outdated); the public list is at `/documents` (each document opens in the viewer at
`/documents/<id>`, `?page=n` for a page), the chat at `/` (the home page) and the quiz at `/quiz`. Aspire generates the
CAPTCHA's signing key (kept in the AppHost's user secrets) and sets an easy difficulty
(`Captcha__MaxNumber` 10000). There is no registration. All configuration keys are listed in [`.env.example`](./.env.example).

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

[Dependabot](./.github/dependabot.yml) opens update PRs weekly for NuGet, npm, GitHub
Actions and Docker images.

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
