# Statnice

An AI study assistant for preparing for the final master's degree exam (*státnice*).
Upload your school coursework and chat with an assistant that answers **based only on
your documents**, using Retrieval-Augmented Generation (RAG).

> 🚧 **Status:** in development. The admin can log in, manage exam topics, upload PDFs, HTML pages
> (sanitized) and Word files with their topics, which are processed for search in the background, delete them again and
> re-index them after a change of the embedding model or chunk settings; everyone can list (and filter
> by topic), open in the in-app viewer (PDF, or HTML in a sandboxed frame) and download them, and ask a
> question on the chat page (`/chat`), optionally limited to one exam topic, to get a streamed answer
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
and prints a link to its dashboard. Open the app at <http://localhost:5173>; the home page
shows the database status read from `GET /api/status`. The API applies EF Core migrations on
startup and creates the admin account from the configured credentials if it does not exist;
log in at <http://localhost:5173/login> to reach the admin area (`/admin`), where PDF, HTML and Word files are
uploaded, deleted and re-indexed after a settings change (re-indexing queues the documents for the background
worker; the API also logs a warning at startup when documents are outdated); the public list is at `/documents` (each document opens in the viewer at
`/documents/<id>`, `?page=n` for a page), the chat at `/chat` and the quiz at `/quiz`. Aspire generates the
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
[`.github/workflows/deploy.yml`](./.github/workflows/deploy.yml) (see [Automatic deployment](#automatic-deployment)).

| Service    | Image / build                                   | Reachable from                              |
|------------|-------------------------------------------------|---------------------------------------------|
| `frontend` | `ghcr.io/xnovak1/statnice-frontend`, from [`frontend/Dockerfile`](./frontend/Dockerfile): Node builds the SPA, nginx serves it | the internet (the only published port) |
| `backend`  | `ghcr.io/xnovak1/statnice-backend`, from [`backend/Dockerfile`](./backend/Dockerfile): `Statnice.Api` on port 8080 | nginx only (`/api`)                         |
| `postgres` | `pgvector/pgvector:0.8.7-pg17`, volume `postgres-data` | the backend only (network without internet access) |
| `gotenberg`| `gotenberg/gotenberg:9.10.3`                    | the backend only (network without internet access) |

nginx ([`frontend/nginx/default.conf.template`](./frontend/nginx/default.conf.template),
[ADR-0005](./docs/adr/0005-nginx-frontend-proxies-api.md)) serves the SPA with a history fallback
(unknown paths get `index.html`), proxies `/api` to the backend with `X-Forwarded-For`, and turns
response buffering off for the SSE chat endpoint `/api/chat`, so answers stream. Uploaded files are
kept in the `storage` volume. The backend applies EF Core migrations when it starts (before it takes
requests; EF Core holds a migration lock while it does) and creates the admin account if it does not
exist, so a deployment needs no separate migration step.

The app images are not built on the VPS: Coolify pulls them from GitHub Container Registry with the
tag `STATNICE_IMAGE_TAG` (default `main`). One-time setup:

1. In Coolify, create a resource from this Git repository with the **Docker Compose** build pack,
   base directory `/` and Docker Compose location `/deploy/docker-compose.yml`. Turn its
   **Auto Deploy** (deploy on push) off: the deploy workflow triggers deployments once the images exist.
2. Set the environment variables. Every key is explained in [`.env.example`](./.env.example);
   `POSTGRES_PASSWORD`, `Admin__Password` (at least 12 characters), `OpenRouter__ApiKey` and
   `Captcha__HmacKey` (a random secret of at least 32 characters, e.g. `openssl rand -base64 48`) are
   required, the rest have defaults. Set `POSTGRES_PASSWORD` before the first deployment: the
   database keeps the password it was created with.
3. Give the `frontend` service the domain (port 80 in the container); Coolify's proxy provides
   HTTPS. The admin cookie is `Secure`, so the app must be opened over HTTPS. Do not give a domain or
   a port to the other services.
4. Let the VPS pull the private images: on the VPS, as the user that runs Docker for Coolify, run
   `docker login ghcr.io -u <GitHub user>` with a GitHub personal access token (classic) that has only
   the `read:packages` scope (or add the same credentials as a registry in Coolify, if your version has
   registry settings). The packages appear after the first run of the deploy workflow.
5. Set up the deploy workflow (next section), then run it once by hand (Actions → Deploy → Run workflow).
   Log in at `https://<domain>/login` with `Admin__UserName` / `Admin__Password`.
6. Optionally check that answers stream through the proxies: `cd frontend && SMOKE_BASE_URL=https://<domain> npm run smoke:stream`
   (asks one question, so it makes one paid OpenRouter request).

The volumes keep the database and the uploaded files across deployments. There are no backups yet.

Without Coolify, the same file runs with Docker Compose: `cp .env.example deploy/.env`, fill it in, then
`docker compose -f deploy/docker-compose.yml up -d` (pulls the images; needs the `docker login ghcr.io`
above), or build them from source with
`docker compose -f deploy/docker-compose.yml -f deploy/docker-compose.build.yml up -d --build`;
the app is on `http://localhost:${FRONTEND_PORT:-8080}`.

### Automatic deployment
After the CI workflow succeeds on a push to `main` (never for a failed run or a pull request),
[`.github/workflows/deploy.yml`](./.github/workflows/deploy.yml), one run at a time:

1. builds the backend and frontend images with the commit as the backend's `BUILD_COMMIT` build argument
   and pushes them to `ghcr.io/<owner>/statnice-backend` and `…/statnice-frontend`, tagged with the full
   commit SHA and `main` (when the commit's images already exist, it only moves `main` to them);
2. calls Coolify's deploy endpoint, which pulls `main` and replaces the containers (migrations run when
   the backend starts);
3. polls `PRODUCTION_URL/api/status` until its `commit` is the deployed commit, and fails after 10 minutes.

Coolify's deploy API (`POST /api/v1/deploy?uuid=<resource>`, bearer token with the `deploy` permission;
the older `GET` form now answers 405) can choose an image tag only for preview deployments, so
production always runs the `main` tag and the workflow moves it
([`DeployController`](https://github.com/coollabsio/coolify/blob/main/app/Http/Controllers/Api/DeployController.php), checked against Coolify 4.7.10's source).

**Roll back** by running the workflow by hand (Actions → Deploy → Run workflow) with `ref` set to an
earlier commit deployed by this workflow: `main` moves back to its images and production redeploys them.
The next merge to `main` deploys the latest code again. A rollback does not undo database migrations,
and Coolify still reads the Compose file from the tip of `main`.

One-time setup in GitHub (Settings → Environments → **New environment** `production`; restrict it to
the `main` branch if you like):

| Kind     | Name                 | Value                                                                    |
|----------|----------------------|--------------------------------------------------------------------------|
| Secret   | `COOLIFY_DEPLOY_URL` | The resource's **Deploy webhook URL** from Coolify (Webhooks page): `https://<coolify>/api/v1/deploy?uuid=<uuid>&force=false` |
| Secret   | `COOLIFY_TOKEN`      | A Coolify API token (Keys & Tokens → API tokens) with only the `deploy` permission; enable **API access** in Coolify's settings |
| Variable | `PRODUCTION_URL`     | The public address of the app, e.g. `https://statnice.example.com`        |

The workflow pushes with the run's `GITHUB_TOKEN` (`packages: write`); no registry secret is needed.
If the first push of a package fails with a permission error, allow the repository write access in the
package's settings (Packages → statnice-backend → Package settings → Manage Actions access). The
packages stay private.

### Smoke check of the Compose stack
Run this by hand before merging a change to the Compose file, the Dockerfiles or the nginx
configuration; CI does not run it (the images are large).
```bash
deploy/smoke-check.sh
```
It builds the images from source ([`deploy/docker-compose.build.yml`](./deploy/docker-compose.build.yml),
with the checked-out commit as the backend's commit) and starts the Compose stack on port `SMOKE_PORT`
(default 8088) with the fake OpenRouter in place of the real one ([`deploy/docker-compose.smoke.yml`](./deploy/docker-compose.smoke.yml),
pausing 150 ms between pieces of the answer), checks that `/api/status` reports that commit (with
[`deploy/wait-for-commit.sh`](./deploy/wait-for-commit.sh), as the deploy workflow does), that `/` and a client-side route serve the SPA,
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
