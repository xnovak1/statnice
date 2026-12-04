# CLAUDE.md

Guidance for Claude Code (and other AI assistants) working in this repository.

## Project overview

**Statnice** is a study tool for preparing for a final master's degree exam (státnice).
It is a single-page web application with an AI chatbot that answers questions **only on
the basis of uploaded school coursework**, using Retrieval-Augmented Generation (RAG).

> Status: walking skeleton (issue #7), admin login (issue #9), PDF upload (issue #10), asking a
> question (issue #11), Word upload (issue #12), exam topics (issue #13) and the chat's topic filter
> (issue #16), the citation viewer (issue #15), deleting a document (issue #22), re-indexing outdated documents (issue #14),
> follow-ups with browser chat history (issue #17), HTML documents (issue #21), the per-IP question limit (issue #18) and
> asynchronous processing through a persistent queue (issue #43): the admin
> manages exam topics, uploads PDFs, HTML pages (sanitized) and Word files (converted to PDF by
> Gotenberg) with their topics, deletes documents after confirming (also while processing, issue #46) and re-indexes those processed with old settings; uploads are
> queued and converted, extracted, chunked and embedded by a background worker, which also re-indexes (issue #45); visitors list them, filter the list by one topic, open them in the viewer (PDF, or HTML in a
> sandboxed frame) and download them once their file is stored (a re-indexed one stays available), and
> chat on the home page `/`, optionally limited to one exam topic, with follow-up questions answered over SSE with citations that open the cited
> passage highlighted; conversations are kept only in the browser, listed in a history sidebar; each visitor's
> address may ask 20 questions per hour (the admin is not limited), and a daily cap on AI cost (issue #19)
> refuses every question once the day's spending reaches it, until midnight Europe/Prague. The quiz (issues #39, #40) on `/quiz` asks questions generated from the documents,
> optionally of one exam topic and avoiding passages already used, and evaluates free-text answers with citations, under the same limits. A visitor's chat question and quiz requests carry a solved
> proof-of-work CAPTCHA challenge (issues #41, #42, L2). The production stack (issue #20) is
> `deploy/docker-compose.yml` for Coolify (base directory `/deploy`), deployed automatically when CI passes on a push to `main` (issue #47).

### Core features
The full list of use cases and features, with acceptance criteria, is in
[`features.md`](./features.md). Keep it up to date when features change.

- Upload coursework documents and chat with an assistant grounded in them.
- Supported formats:
  - **PDF** – ingested directly.
  - **HTML** – ingested directly (sanitized, converted to text).
  - **Microsoft Word** (`.doc`, `.docx`) – **converted to PDF on upload**, then ingested
    through the PDF pipeline. The PDF is the stored canonical document.
- Answers must cite the source documents/passages they rely on. If the documents do not
  contain the answer, the assistant should say so rather than hallucinate.

## Tech stack

Decided in a `/grilling` session; hard-to-reverse decisions are recorded as ADRs in
[`docs/adr/`](./docs/adr/). Use the latest stable version of each library when it is
first added, then pin it.

### Backend (`backend/`, .NET 10 LTS)
| Concern                | Choice                                                                 |
|------------------------|------------------------------------------------------------------------|
| Architecture           | **Clean architecture**: Domain ← Application ← Infrastructure / Api ([ADR-0006](./docs/adr/0006-clean-architecture-backend.md)); see *Backend architecture* below |
| Web API                | ASP.NET Minimal APIs (`Statnice.Api`) – HTTP only, calls application use cases |
| Use cases              | Plain use-case handler classes in `Statnice.Application`; no mediator library |
| Orchestration (local)  | .NET Aspire (`Statnice.AppHost`, `Statnice.ServiceDefaults`)           |
| Data access            | EF Core + Npgsql + `Pgvector.EntityFrameworkCore`, EF Core migrations  |
| Vector search          | pgvector `vector` column (fixed dimension), HNSW index, cosine distance |
| AI client              | `Microsoft.Extensions.AI` (`IChatClient`, `IEmbeddingGenerator`) with the official `OpenAI` .NET SDK pointed at **OpenRouter** ([ADR-0001](./docs/adr/0001-openrouter-with-configurable-models.md)) |
| Citations              | Own `[n]` scheme mapped to chunk locations in code ([ADR-0003](./docs/adr/0003-own-citation-scheme.md)) |
| PDF text extraction    | PdfPig (text with page number and word coordinates)                    |
| HTML                   | AngleSharp (parsing, text by heading), HtmlSanitizer (cleaning)        |
| Word → PDF             | Gotenberg container (LibreOffice behind an HTTP API)                   |
| Chunking               | Own chunker (headings/paragraphs), token counting with `Microsoft.ML.Tokenizers`; chunk length and overlap configurable |
| Streaming              | Server-Sent Events (`text/event-stream`)                               |
| API contract           | `Microsoft.AspNetCore.OpenApi` → OpenAPI document                       |
| Auth (F7)              | ASP.NET Identity, single admin seeded from configuration, cookie auth  |
| Rate limiting (F9)     | `System.Threading.RateLimiting` partitioned limiter (fixed window per IP, own `ClockedFixedWindowRateLimiter` so tests can move a `TimeProvider`), taken in the chat endpoint after validation |
| Cost cap (F9)          | Own table summing OpenRouter's per-request `cost`; credit limit on the OpenRouter key as a backstop |
| CAPTCHA (L2)           | Self-hosted ALTCHA proof-of-work: challenges signed with BCL SHA-256/HMAC, solved by `altcha-lib` (v1) in Web Workers ([ADR-0008](./docs/adr/0008-captcha-by-self-hosted-proof-of-work-altcha.md)) |
| File storage           | Files on a Docker volume behind a storage interface; metadata in Postgres |
| Background processing (L3) | `ProcessingJobs` table in Postgres behind `IProcessingJobs`, claimed with `FOR UPDATE SKIP LOCKED` under a lease, run by a hosted `BackgroundService` ([ADR-0009](./docs/adr/0009-persistent-processing-queue-in-postgresql.md)) |
| Configuration          | Options pattern with `ValidateOnStart`; secrets via env vars / Aspire parameters / user-secrets; `.env.example` lists every key |
| Logging                | OpenTelemetry via ServiceDefaults (Aspire dashboard locally), structured console logs in production; never log question text |
| Tests                  | xUnit, `WebApplicationFactory`, Testcontainers (`pgvector/pgvector` image); AI provider faked at its port; NetArchTest for the dependency rule |
| Quality                | `dotnet format`, .NET analyzers, warnings as errors in CI; central package management (`Directory.Packages.props`) |

### Frontend (`frontend/`, Node.js LTS, npm)
| Concern            | Choice                                                                  |
|--------------------|-------------------------------------------------------------------------|
| Build              | Vite + React + TypeScript                                               |
| Styling            | Tailwind CSS with our own components; Radix UI primitives only for dialog, dropdown and select |
| Routing            | React Router                                                            |
| Server state       | TanStack Query                                                          |
| API client         | `openapi-typescript` + `openapi-fetch`, generated from the backend's OpenAPI document |
| Chat history (F8)  | `localStorage` behind a small storage module                            |
| Texts (F5)         | Czech only, one strings module, no i18n library                         |
| Answers            | `react-markdown` with raw HTML disabled; `[n]` rendered as citation chips |
| Document viewer    | `react-pdf` (pdf.js) with our own highlight layer; HTML in a sandboxed iframe |
| Tests              | Vitest, React Testing Library, MSW; Playwright for end-to-end tests and PR screenshots |
| Quality            | ESLint, Prettier                                                        |
| Container          | nginx serving the build and proxying `/api` to the backend ([ADR-0005](./docs/adr/0005-nginx-frontend-proxies-api.md)) |

### Infrastructure
| Concern       | Choice                                                                       |
|---------------|------------------------------------------------------------------------------|
| Hosting       | VPS with **Coolify** (handles HTTPS certificates)                            |
| Deployment    | Hand-written `deploy/docker-compose.yml` built and run by Coolify on the server; `.github/workflows/deploy.yml` (same pipeline as the maintainer's guess-who project) reruns CI on each push to `main`, then triggers Coolify, waits for the deployment and smoke-tests the app ([ADR-0004](./docs/adr/0004-aspire-locally-handwritten-compose-for-coolify.md)) |
| Network       | Only the frontend container is public; backend, Postgres and Gotenberg are internal |
| Database      | PostgreSQL with pgvector (`pgvector/pgvector` image), not reachable from the internet |
| CI            | GitHub Actions on every PR to `main` and reused by the deploy workflow: build, lint, tests, `actionlint` on the workflows; the `CI result` job is the required check (`.github/rulesets/protect-main.json`) |
| Dependencies  | Updated by hand (no Dependabot)                                               |
| Backups       | None for now                                                                  |

### Backend architecture (clean architecture)
Dependencies point **inwards only**: `Api → Application → Domain` and
`Infrastructure → Application → Domain`. `Api` references `Infrastructure` only to register
it in dependency injection (composition root).

| Project                   | Contains                                                         | May depend on |
|---------------------------|------------------------------------------------------------------|---------------|
| `Statnice.Domain`         | Entities and value objects (Document, Chunk, ExamTopic, Citation, …) and their invariants; no framework code | nothing |
| `Statnice.Application`    | Use cases (ask a question, generate/evaluate a quiz question, upload/delete a document, manage topics, re-index, issue/verify CAPTCHA challenges), ports (interfaces such as `IDocumentRepository`, `IFileStorage`, `IPdfConverter`, `IPdfTextExtractor`, `IHtmlTextExtractor`, `IUsageLedger`, `IQuizPassages`, `IUsedChallenges`, `IProcessingJobs`), the chunker and citation mapping | Domain, `Microsoft.Extensions.AI.Abstractions`, `Microsoft.Extensions.Logging.Abstractions`, `Microsoft.Extensions.Options` |
| `Statnice.Infrastructure` | Adapters for the ports: EF Core `DbContext`, migrations and pgvector, ASP.NET Identity stores, OpenRouter clients, PdfPig, AngleSharp/HtmlSanitizer, Gotenberg client, file storage on the volume, the processing queue and its worker | Application, Domain |
| `Statnice.Api`            | Minimal API endpoints, request/response contracts, SSE, auth, rate limiting, OpenAPI, DI composition | Application (+ Infrastructure for DI only) |

### Repository layout (target)
```
backend/
  src/
    Statnice.AppHost/          # Aspire orchestration (local)
    Statnice.ServiceDefaults/  # Aspire shared settings (OpenTelemetry, health checks)
    Statnice.Api/              # presentation: Minimal API endpoints
    Statnice.Application/      # use cases + ports
    Statnice.Domain/           # entities, value objects
    Statnice.Infrastructure/   # EF Core, pgvector, OpenRouter, PdfPig, Gotenberg, storage
  tests/
    Statnice.Application.Tests/  # use cases with in-memory fakes at the ports
    Statnice.Api.Tests/          # WebApplicationFactory + Testcontainers, end to end through the API
    Statnice.Architecture.Tests/ # enforces the dependency rule
  Statnice.slnx
frontend/                    # Vite + React + TS, Dockerfile with nginx (nginx/default.conf.template)
backend/Dockerfile           # Statnice.Api image
deploy/docker-compose.yml    # for Coolify, which builds the app images on the server (`build:`)
deploy/smoke-check.sh        # builds the stack (with the smoke overlay), checks the commit and SSE streams through nginx
deploy/wait-for-commit.sh    # polls /api/status until it reports a commit (smoke check)
.github/workflows/ci.yml
.github/workflows/deploy.yml # push to main: reuse ci.yml, trigger Coolify, wait for the deployment, smoke-test
.github/rulesets/protect-main.json  # importable ruleset: PRs only, "CI result" required
```

### Commands
Run from the repository root unless a directory is given.

| Task | Command |
|------|---------|
| Run everything locally (Aspire) | `dotnet run --project backend/src/Statnice.AppHost` → app on http://localhost:5173 |
| Backend build / all tests | `cd backend && dotnet build` / `dotnet test` (API tests need Docker) |
| One backend test project | `cd backend && dotnet test --project tests/Statnice.Api.Tests` |
| Backend formatting | `cd backend && dotnet format` (`--verify-no-changes` to check) |
| New EF Core migration | `cd backend && dotnet tool restore && dotnet ef migrations add <Name> --project src/Statnice.Infrastructure --startup-project src/Statnice.Infrastructure --output-dir Persistence/Migrations` |
| Frontend tests / types / lint / format | `cd frontend && npm test` / `npm run typecheck` / `npm run lint` / `npm run format:check` |
| End-to-end tests | `cd frontend && npm run fake:openrouter`, start Aspire with `OpenRouter__BaseUrl=http://localhost:4010`, then `E2E_ADMIN_PASSWORD=<password> npm run test:e2e` (set `PLAYWRIGHT_CHROMIUM_PATH` to reuse an installed Chromium) |
| Smoke check of the production Compose stack | `deploy/smoke-check.sh` (Docker + Node; frontend on port `SMOKE_PORT`, default 8088) |
| Lint the GitHub Actions workflows | `docker run --rm -v "$PWD:/repo" --workdir /repo rhysd/actionlint:1.7.12 -color` |
| Regenerate the API client | `cd frontend && npm run generate:api` (builds the API, which writes `backend/src/Statnice.Api/openapi/statnice-api.json`, then runs `openapi-typescript`); commit both files |

Notes for working in the skeleton (the code and tests are the reference for details; these are the
invariants and gotchas that are not obvious from them):

**General**
- Tests run on Microsoft.Testing.Platform (xUnit v3), opted in via `backend/global.json`. Each `ApiFactory(postgres)`
  gets a fresh database. API tests fake the AI at its port (`FakeChatClient`, `FakeEmbeddingGenerator`, both reachable
  through `ApiFactory`), move time with `ApiFactory.Clock`, override settings with `ApiFactory.Settings` and read logs
  from `ApiFactory.Logs`; look at the existing tests for the helpers before writing new ones.
- Configuration: each setting is an options class validated with `ValidateOnStart` and an `IValidateOptions<T>` that
  names the missing key; add every new key to `.env.example`.
- Build-time OpenAPI generation starts the API without a database, so Infrastructure is not registered in that mode
  (`StatniceRegistration.IsGeneratingOpenApiDocument`). CI fails when the committed OpenAPI document or
  `frontend/src/api/schema.d.ts` is out of date.
- The pgvector image is pinned to `pgvector/pgvector:0.8.7-pg17` in `Statnice.AppHost` and `Statnice.Api.Tests`;
  PostgreSQL 18+ images moved the data directory and break Aspire's `WithDataVolume`. Keep the Gotenberg and pgvector
  images in sync between `deploy/docker-compose.yml`, `Statnice.AppHost` and the tests.
- The frontend tests need Node 22 (`frontend/.nvmrc`); with Node 26 multipart upload tests fail in MSW. The frontend
  uses TypeScript 5.9 because `typescript-eslint` and `openapi-typescript` do not yet support 6.1+/7.
- Running without an OpenRouter key: point `OpenRouter:BaseUrl` at any OpenAI-compatible endpoint with `/embeddings`
  (1536 dimensions) and streaming `/chat/completions`, e.g. `npm run fake:openrouter`.
- **Never log question, answer or document text** (`ChatTests` checks no text reaches a table or a log); provider
  failures log only the exception type.

**Admin and exam topics (F6, F7)**
- `Admin:UserName`/`Admin:Password` seed the single Identity account at start (`AdminAccountSeeder`). The cookie is
  `__Host-statnice-auth`; admin endpoints go in the `/api/admin` group, admin UI routes under `RequireAdmin`.
- Failed log-ins are throttled per client IP, not by account lockout ([ADR-0007](./docs/adr/0007-per-ip-log-in-throttling-instead-of-account-lockout.md));
  every rejected log-in returns the same 401. The client IP comes from `X-Forwarded-For` (`UseForwardedHeaders`), so nginx
  must forward it with `$proxy_add_x_forwarded_for`; API tests pass `clientAddress` to `ApiFactory.CreateBrowserClient`.
- Topic names are trimmed, white space collapsed and compared ignoring case by the use cases (`TopicNames`; a unique
  index is the backstop). Documents and topics are many-to-many (`DocumentTopics`, cascade on both sides). Without a
  topic filter every document is searched, those with no topic included.

**Documents and processing (F2, F3, L3, ADR-0002, ADR-0009)**
- An upload (`UploadDocumentHandler`) checks only size, extension and topics, stages the original, adds the `Document`
  as `Processing`, enqueues a `ProcessingJob` in one `SaveChanges` and answers **202**. Problem responses carry a
  machine-readable `code`; the frontend maps codes to Czech in `strings.ts` (failures in `strings.admin.failures`).
- The worker (`ProcessDocumentJobHandler`) makes the canonical file (Word → PDF through `IPdfConverter`, HTML sanitized),
  extracts, chunks and embeds it; the document ends `Ready` (with its `ProcessingSettings`) or `Failed` with a
  `DocumentFailure`. Only the canonical file is stored and served (a Word file is stored as PDF, `OriginalFormat` `Word`).
  Extraction, chunking and embedding live in `DocumentIndexer`, shared by upload and re-index, so a new format needs only
  a branch in `Extract`.
- Queue: `ClaimNextAsync` claims with `FOR UPDATE SKIP LOCKED` under a lease and counts an attempt; every other call takes
  the claim and matches its id **and** `Attempts`, so a stale worker changes nothing. `CompleteAsync` saves the result,
  replaces the chunks and deletes the job in one transaction that locks the document row. A job must be safe to run
  again. A failed attempt goes back with exponential back-off; after `Processing:MaxAttempts` the document fails.
  Unreadable files and `noExtractableText` fail at once. Logs carry ids, kind, attempt and outcome, never text.
- Re-indexing: `Document.IsOutdated` is true for a ready document whose embedding model, chunk length or overlap
  differ from the current settings; `POST /api/admin/documents/reindex` queues them. Chat keeps answering from the old
  chunks until the new ones replace them in one transaction; the quiz skips a document while it is re-indexed. A change
  of embedding dimension (`Chunk.EmbeddingDimension`, 1536) needs a migration.
- Deleting works while a document is processing: rows go before files, and `CompleteAsync` returns `DocumentDeleted`
  when the row is gone, so the job removes any files it stored. A missing document is a 404 `documentNotFound`; the file
  of a failed or not yet stored document is 409 `documentNotReady`, so the staged original is never served.
- HTML: `Sanitize` (upload only) cleans with HtmlSanitizer and gives each text block `data-anchor="a<n>"`; only that
  UTF-8 file is stored, served with `Content-Security-Policy: sandbox`. `ChunkLocation.Anchors` lists a chunk's anchors.
- Word tests run a real Gotenberg (`GotenbergFixture`); other tests point Gotenberg at an unreachable address.
- API tests wait for processing with `DocumentApi.ProcessedAsync`/`UploadProcessedAsync`; tests that expect a failure at
  once set `Processing:MaxAttempts` 1; `FakeEmbeddingGenerator.Gate` holds embedding up mid-job.

**Chat, follow-ups and limits (F1, F4, F5, F8, F9, ADR-0003)**
- `POST /api/chat` validates (`AskQuestionHandler.CheckAsync`), then streams SSE `delta`* → `citations` → `done`, or
  `error` (`providerError`). Retrieval is raw SQL `ORDER BY "Embedding" <=> …` on HNSW; with a topic it runs with
  `SET LOCAL hnsw.iterative_scan = strict_order` so `TopK` chunks still come back. `CitationFilter` drops `[n]` numbers
  that were not in the prompt from the text itself. The stream is typed in OpenAPI by `AnswerStreamEvents`; the frontend
  reads it with `fetch` (EventSource cannot POST) in `answerStream.ts`.
- The server stores no conversation. The request's `history` is put in an escaped `<conversation>` element of the user
  message with its `[n]` markers removed, never as chat messages (the browser can forge them). The browser keeps
  conversations in `localStorage` (`conversationStorage.ts`, at most 50).
- Order of checks for a visitor's AI request: validation → (topic/passages) → CAPTCHA → daily cap (`AiRequestGuard`) →
  rate-limit permit (`QuestionRateLimiter`, taken in the endpoint, not as middleware, so rejected requests do not use up
  the limit) → AI call. 429s carry `retryAt`; the frontend shows it with `askAgainAt`.
- CAPTCHA (ADR-0008): ALTCHA proof of work, signed with `Captcha:HmacKey` (required, ≥ 32 characters), each solution
  usable once. API tests send `CaptchaApi.SolveAsync(client)` for every visitor request. The frontend's `useCaptcha`
  prepares a solution ahead and retries once on `captchaFailed`; jsdom has no workers, so `solveInWorkers` is mocked in
  `src/test/setup.ts`. E2E specs that call the API directly use `e2e/captcha.ts`.
- Cost cap: every AI call is recorded in `UsageEntries` (kind, cost, time; no text) through `IUsageLedger`; the day runs
  midnight to midnight `Europe/Prague`. Chat costs are recorded in a `finally`, so also when the stream breaks (an unknown
  cost counts as 0, ADR-0001). Costs travel in `AdditionalProperties["cost"]`; the admin is not exempt from the cap.

**Quiz (L1)**
- `POST /api/quiz/questions` and `/evaluations` keep no server state. A question picks a random chunk of a ready document
  plus its neighbours (`Quiz:PassagesPerQuestion`); `excludeChunkIds` only sort last. An evaluation re-loads the chunks by
  id, asks for structured output (`verdict`, `feedback`) and runs the feedback through `CitationFilter`. Handlers split
  into `PrepareAsync` (no AI call) and `GenerateAsync`/`EvaluateAsync`, with the rate-limit permit between.

**Viewer and frontend (F3, F4)**
- `PdfViewer` (`react-pdf`, lazy) draws a citation's `regions` (PDF points from the page's top-left corner) as fractions
  of the page, so highlights line up at every zoom; `HtmlViewer` shows the file in `<iframe sandbox="allow-same-origin"
  srcdoc>` (no scripts) and `highlightAnchors` marks the cited elements. jsdom has no pdf.js and does not render
  `srcdoc`: component tests use `src/test/reactPdfStub.tsx`, and `e2e/citations.spec.ts` and `e2e/html.spec.ts`
  check the real rendering in a browser.
- The upload form sends one `POST` per file, sequentially (`useUploadDocuments`); a rejected file does not stop the rest.
  The admin list refetches every 2 s while a document is processing.

**Production (L4, ADR-0004, ADR-0005)**
- `deploy/docker-compose.yml` is built by Coolify on the server (base directory `/deploy`); only `frontend` is public,
  `postgres` and `gotenberg` have no internet access. nginx proxies `/api` with buffering off on `/api/chat` (the backend
  also sends `X-Accel-Buffering: no`). Migrations run at start. Every variable the Compose file reads is in `.env.example`.
- `deploy/smoke-check.sh` checks that answers stream through nginx; run it after changing the Compose file, a Dockerfile
  or the nginx config (CI does not).
- `ci.yml` (PRs and `workflow_call`) has the one required check, `CI result`; `deploy.yml` (push to `main`) reuses it,
  triggers Coolify, waits for the deployment and smoke-tests `/` and `/api/status`. Keep it in step with the maintainer's
  guess-who repository. After editing a workflow, run the `actionlint` command from the table.
- `GET /api/status` reports `commit` from `Build:Commit` (`BUILD_COMMIT`, best effort from Coolify's `SOURCE_COMMIT`).

### RAG pipeline (target design)
1. **Upload** – file is validated (type, size); Word files are converted to PDF (Gotenberg).
2. **Extract** – text is extracted from PDF (PdfPig) / HTML (AngleSharp), keeping page,
   heading and coordinate metadata.
3. **Chunk** – own chunker splits text into overlapping chunks (configurable length and
   overlap) with source metadata (document id, page, heading, coordinates).
4. **Embed** – chunks are embedded with the configured `EmbeddingModel` and stored in a
   `vector` column. Each document records the embedding model and chunk settings it was
   processed with ([ADR-0002](./docs/adr/0002-fixed-vector-dimension-and-reindexing.md)).
5. **Retrieve** – the question is embedded; top-k similar chunks are fetched (cosine
   distance, HNSW index), optionally limited to one exam topic.
6. **Generate** – the configured `ChatModel` answers using only the numbered chunks and
   cites them as `[n]`; the backend maps citations to document locations and drops any
   that were not retrieved. The answer is streamed over SSE.

## Conventions
- Follow the clean-architecture rules above: business logic lives in `Statnice.Domain`
  and `Statnice.Application`, never in endpoints or infrastructure adapters. New external
  dependencies get a port in Application and an adapter in Infrastructure. The dependency
  rule is enforced by `Statnice.Architecture.Tests` (NetArchTest), so a violation fails CI.
- API endpoints and UI routes are in English: API paths (`/api/auth/login`, `/api/admin/...`),
  request and response field names, enum values and error titles, and frontend route paths
  (`/login`, `/admin`, defined in `frontend/src/paths.ts`). Czech is only for text shown to
  users, which lives in the frontend's strings module (F5).
- Database schema changes go through migrations (e.g. EF Core migrations) — never
  hand-edit a production schema.
- Never commit secrets (API keys, connection strings). Use environment variables /
  user secrets and provide `.example` files instead.
- **Develop using test-driven development (TDD).** For every change in behaviour, first
  write a failing test that captures it, then write the minimal code to make it pass,
  then refactor with the tests green (red → green → refactor). This applies to both the
  backend and the frontend; bug fixes start with a test that reproduces the bug.
- Keep this `CLAUDE.md` and `README.md` up to date when commands, structure, or
  architecture change.

## Workflow rules (mandatory)

1. **After every task, create a pull request.** Commit the work on a feature branch,
   push it, and open a PR describing what changed and why. Do not leave finished work
   uncommitted or only on a local branch.
2. **Name pull requests and branches with a `feat` or `fix` keyword.**
   - PR titles start with `feat:` (new functionality or other additions) or `fix:` (a bug
     fix), followed by a short imperative summary, e.g. `feat: add document upload`.
   - The branch has the same name as the PR: the same keyword as a prefix, then the
     summary in kebab-case, e.g. `feat/add-document-upload`, `fix/citation-highlight-offset`.
3. **If the change involves the UI, include screenshots in the pull request.**
   Run the app, capture screenshots of the affected screens/states (before/after when
   relevant, e.g. with Playwright), and embed them in the PR description.
4. Before larger features or architectural decisions, consider using the
   `/grilling` (or `/grill-me`) skill to clarify and stress-test the plan with the user.

## Available project skills
Vendored unchanged from [mattpocock/skills](https://github.com/mattpocock/skills)
(MIT License, © 2026 Matt Pocock), commit `bbadaa6`. Skills marked *(user-invoked)* only
run when the user types the slash command.

**Setup**
- `/setup-matt-pocock-skills` *(user-invoked)* – run once to configure the issue tracker,
  triage labels and domain docs (`docs/agents/`) that the engineering skills read.
- `/ask-matt` *(user-invoked)* – router: ask which skill or flow fits your situation
  (idea → `/grill-with-docs` → `/to-spec` → `/to-tickets` → `/implement` → `/code-review`).
  It also mentions upstream skills not vendored here (`/improve-codebase-architecture`,
  `/to-questionnaire`, `/wizard`, `/wait-what`, `/teach`); add them before following
  those branches.

**Planning**
- `/grilling` – interviews the user relentlessly about a plan, decision, or idea, in rounds
  of numbered questions with recommended answers, until a shared understanding is reached.
- `/grill-me` *(user-invoked)* – shortcut that runs `grilling`.
- `/grill-with-docs` *(user-invoked)* – grilling combined with `domain-modeling`, so the
  glossary and ADRs are written as decisions are made.
- `/domain-modeling` – builds and sharpens the domain model: challenges terms, keeps
  `GLOSSARY.md` up to date and records ADRs in `docs/adr/` (both created lazily).
- `/to-spec` *(user-invoked)* – turns the current conversation into a spec and publishes
  it to the issue tracker.
- `/to-tickets` *(user-invoked)* – breaks a spec or plan into tracer-bullet tickets with
  blocking edges and publishes them to the issue tracker.
- `/wayfinder` *(user-invoked)* – for efforts too big and foggy for one session: charts a
  map of decision tickets (`wayfinder:*` labels) on the issue tracker and resolves them one
  per session, then hands off to `/to-spec`. Research tickets run `research`.
- `/research` – a background agent investigates a question against primary sources
  (official docs, source code, specs) and writes a cited Markdown file into the repo.
- `/prototype` – throwaway code that answers one design question: a single-file HTML logic
  demo, or several UI variants on one route behind `?variant=`; kept on a `prototype/<name>`
  branch, never merged into `main`.
- `/triage` *(user-invoked)* – moves incoming issues through triage roles (category +
  state labels, see `docs/agents/triage-labels.md`) and writes agent briefs; rejected
  enhancements are recorded in `.out-of-scope/`. Not for tickets made by `/to-tickets`.

**Building**
- `/implement` *(user-invoked)* – implements a spec or tickets using `tdd`, then reviews
  the result with `code-review`.
- `/implement-spec` *(user-invoked)* – implements a whole spec and its ticket graph on an
  integration branch, using parallel subagents.
- `/tdd` – test-driven development reference: seams, good tests, mocking, the red → green
  loop.
- `/codebase-design` – shared vocabulary for designing deep modules (module, interface,
  seam, adapter, depth, leverage, locality); consulted by `tdd` when deciding seams.

- `/diagnosing-bugs` – disciplined loop for hard bugs and performance regressions: build a
  tight red-capable feedback loop first, then reproduce, hypothesise, instrument, fix with
  a regression test and clean up.

**Reviewing and shipping**
- `/code-review` – two-axis review of a diff: repo standards and the originating spec.
  This project skill shares its name with Claude Code's built-in `/code-review`.
- `/pr` – template for writing PR bodies (summary visual, before/after evidence, merge
  danger). Screenshots for UI changes still follow the workflow rules above.
- `/retro` *(user-invoked)* – retrospective on a session: suggests improvements to the
  agent's environment (navigation pointers, automated checks, coding standards, steering
  files), using `writing-for-agents` as its style guide.
- `/writing-for-agents` – reference for writing documents agents read (skills,
  `CLAUDE.md`, docs behind pointers): context pointers, information hierarchy, completion
  criteria, leading words, pruning. Use when creating or editing skills or `CLAUDE.md`.

**Sessions**
- `/handoff` *(user-invoked)* – writes a handoff document (saved to the OS temp directory,
  secrets redacted) so a fresh session, another harness or a colleague can continue.

## Agent skills

### Issue tracker

Issues and specs are tracked in GitHub Issues on `xnovak1/statnice`. See `docs/agents/issue-tracker.md`.

### Triage labels

Default vocabulary: `needs-triage`, `needs-info`, `ready-for-agent`, `ready-for-human`, `wontfix` (plus the `bug` / `enhancement` categories). See `docs/agents/triage-labels.md`.

### Domain docs

Single-context: one `GLOSSARY.md` and `docs/adr/` at the repo root, created only when needed. See `docs/agents/domain.md`.
