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

Notes for working in the skeleton:
- Tests run on Microsoft.Testing.Platform (xUnit v3), opted in via `backend/global.json`.
- Configuration: each setting is an options class validated with `ValidateOnStart` and an
  `IValidateOptions<T>` that names the missing key; add every new key to `.env.example`.
- Build-time OpenAPI generation starts the API without a database, so Infrastructure is not
  registered in that mode (`StatniceRegistration.IsGeneratingOpenApiDocument`).
- The pgvector image is pinned to `pgvector/pgvector:0.8.7-pg17` in `Statnice.AppHost` and
  `Statnice.Api.Tests`; PostgreSQL 18+ images moved the data directory and break Aspire's
  `WithDataVolume`.
- Admin auth (F7): `Admin:UserName`/`Admin:Password` seed the single ASP.NET Identity account at
  start (`AdminAccountSeeder` after `DatabaseMigrator`). The cookie is `__Host-statnice-auth`
  (HttpOnly, Secure, SameSite=Strict); admin endpoints go in the `/api/admin` group, which
  requires authorization, and admin UI routes go under `RequireAdmin` in `frontend/src/router.tsx`.
  Failed log-ins are throttled per client IP (`LogInThrottle`), not by account lockout
  ([ADR-0007](./docs/adr/0007-per-ip-log-in-throttling-instead-of-account-lockout.md)); every
  rejected log-in, a blocked address included, returns the same 401. The client IP comes from
  `X-Forwarded-For` (`UseForwardedHeaders`, only the internal network trusted), so the nginx
  container must forward it with `$proxy_add_x_forwarded_for`. API tests send requests as if from
  nginx; pass `clientAddress` to `ApiFactory.CreateBrowserClient` to act as a given browser IP.
- Documents (F2, F3, L3): `UploadDocumentHandler` checks only size, extension and topics (rejections return a problem
  response with a machine-readable `code`; the frontend maps codes to Czech in `strings.ts`), stores the original under
  `DocumentFiles.StagingKey`, adds the `Document` as `Processing` and enqueues a `ProcessingJob` (saved in one
  `SaveChanges`), then answers **202**. The worker's use case `ProcessDocumentJobHandler.RunNextAsync` claims the job,
  makes the canonical file (Word converted through `IPdfConverter`, HTML through `IHtmlTextExtractor.Sanitize`),
  extracts it (which also validates it), stores it under `DocumentFiles.StorageKey`, deletes the staged original, then
  chunks (`Chunker`, lengths via `ITokenCounter`) and embeds through `IEmbeddingGenerator`; the document ends `Ready` with
  its `ProcessingSettings` or `Failed` with a `DocumentFailure` (`InvalidPdf`, `InvalidWord`, `InvalidHtml`,
  `ConversionFailed`, `NoExtractableText`, `EmbeddingFailed`; the frontend maps them in `strings.admin.failures`). Word
  files (`.doc`, `.docx`) go to `GotenbergPdfConverter` (`Gotenberg:BaseUrl`, `Gotenberg:TimeoutSeconds`); only the PDF
  is stored, `Document.OriginalFormat` is `Word` and `Format` (stored) is `Pdf`, and the download is named `<name>.pdf`.
  The embedding dimension is `Chunk.EmbeddingDimension` (1536, ADR-0002); the model's id comes
  from the generator's metadata. API tests replace the generator with `FakeEmbeddingGenerator`
  (`ApiFactory.Embeddings`), build PDFs with `TestPdfs`, and override settings through
  `ApiFactory.Settings`. Chunk worked examples count one token per word. Word tests
  (`WordDocumentsTests`) run a real Gotenberg (`GotenbergFixture`, image pinned like in
  `Statnice.AppHost`) and build `.docx` files with `TestWordDocuments`; the `.doc` fixture in
  `TestData/` was made with that image's LibreOffice. Other tests point Gotenberg at an unreachable
  address (`ApiFactory.UnreachableGotenberg`).
- Processing queue (L3, ADR-0009): `IProcessingJobs` (Application) with `ProcessingJobs` (Infrastructure) over the
  `ProcessingJobs` table (cascade-deleted with its document). `EnqueueAsync` saves the job together with the document
  changes pending in the scope (`IDocumentRepository.Add` only tracks), then wakes the worker through `ProcessingSignal`.
  `ClaimNextAsync` is one `UPDATE … (SELECT … FOR UPDATE SKIP LOCKED) RETURNING *` that counts an attempt and sets
  `LeaseUntil` (`Processing:LeaseMinutes`, default 15). The other calls take the claimed `ProcessingJob` as the claim and
  match its id **and** `Attempts`, so once another worker has claimed the job again a stale worker's call changes nothing:
  `CompleteAsync(claim, document, chunks)` saves the document's result, replaces its chunks and deletes the row in one
  transaction that locks the document's and the job's rows (`JobCompletion.Completed`, `DocumentDeleted` or `LeaseLost`,
  logged as "lost its lease"), `ReleaseAsync` clears the lease when the app stops mid-job, and `RetryLaterAsync` and
  `RenewLeaseAsync` return `false` for a lost claim. `ProcessingWorker` (hosted, after the migrator) runs `Processing:Concurrency` loops,
  each job in its own DI scope, and waits `Processing:PollIntervalSeconds` when idle. A job must be safe to run again: with
  the staged original gone it indexes the stored canonical file, and a document no longer `Processing` is left alone.
  Leases and retries (#44): while a job runs, `ProcessDocumentJobHandler` checks the clock every poll interval and, past
  half the lease, extends it (`RenewLeaseAsync`, in a DI scope of its own because the job's `DbContext` is busy); a job
  whose worker died is claimed again once its lease expires. Any failure of an attempt sends the job back
  (`RetryLaterAsync`: `AvailableAt` after `ProcessDocumentJobHandler.BackOff`, 30 s doubling per attempt, `LastFailure`
  `conversionFailed` for `PdfConversionException`, `embeddingFailed` for `EmbeddingFailedException` (thrown by
  `DocumentIndexer` for any provider error or timeout), none for anything unexpected); after the last of
  `Processing:MaxAttempts` (default 3) it is made available at once, and the next claim, seeing more attempts than allowed,
  fails the document in a fresh scope with `LastFailure` or `processingFailed` (also what a job whose worker kept dying
  ends with) and deletes the staged original. Unreadable files and `noExtractableText` fail at once, without retrying.
  Logs carry job id, document id, kind, attempt and outcome, never text. API tests wait with `DocumentApi.ProcessedAsync`,
  `UploadProcessedAsync` or `WaitUntilProcessedAsync` (polls the admin list); `FakeEmbeddingGenerator.Gate` holds
  embedding up (e.g. to restart the app mid-job in `AsyncProcessingTests`) and `Failures` fails the next calls; tests move
  past a back-off or a lease with `ApiFactory.Clock`, and tests that expect a failure at once set `Processing:MaxAttempts` 1. The admin list refetches every 2 s while a
  document is processing (`useAdminDocuments`, `refetchInterval`); e2e uploads wait with `waitUntilProcessed` in `e2e/admin.ts`.
- Re-indexing (ADR-0002): extraction, chunking and embedding of a stored file live in `DocumentIndexer`
  (`Extract` by stored format, `IndexAsync`, `CurrentSettings`), shared by the `Process` and `Reindex` jobs of
  `ProcessDocumentJobHandler`, so a new format only needs a branch in `Extract`. `Document.IsOutdated(current)`
  is true for a ready document whose `ProcessedWith` differs from the current embedding model, chunk length
  or overlap; the admin list returns it as `outdated`. `POST /api/admin/documents/reindex` (`ReindexDocumentsHandler`)
  marks each outdated document `processing` (`StartReindexing`) and enqueues a `ProcessingJob.Reindex` with it, then
  returns **202** `{ queued }` (0 when another request already queued them). The worker's `ProcessDocumentJobHandler`
  rebuilds it from its stored file and `IProcessingJobs.CompleteAsync` replaces its chunks in one transaction, so chat retrieval
  (`PassageSearch`, which does not filter by status) keeps answering from the old chunks until then; a missing or
  unreadable file ends it `failed` with `fileUnavailable`, without chunks, and so does a re-index that fails in every
  attempt (e.g. `embeddingFailed`, #44). The quiz (`QuizPassages`) only uses ready
  documents, so it skips a document while it is re-indexed. `OutdatedDocumentsWarning` (hosted service after the migrator) logs a
  warning with the count at startup. A change of embedding dimension still needs a migration. API tests
  in `ReindexTests` run the app twice over one database and storage folder; `ApiFactory.Embeddings` can be
  replaced to change the model, and `ApiFactory.Logs` messages start with the log level. To hold a re-index job while
  the chat still embeds questions, set `FakeEmbeddingGenerator.Gate` with `Gated` matching only the document's texts.
  The admin page says how many were queued and the list refreshes while they are processing.
- Deleting (F2, L3): `DELETE /api/admin/documents/{id}` (`DeleteDocumentHandler`) deletes the row, which
  the database cascades to its chunks, topic links and processing job, then the stored and staged files
  (`IFileStorage.DeleteAsync`, a no-op for a missing file or folder). A document may be deleted while processing:
  `IProcessingJobs.CompleteAsync` locks the document's row (`FOR UPDATE`) and returns `DocumentDeleted` when it is
  gone, and the job then deletes the files it may have stored after the delete and finishes as `documentDeleted` (a
  re-index job only finishes so; the delete removed the file)
  (rows go before files on both sides, so nothing is left whatever the order). A missing document is a 404 problem
  with `code` `documentNotFound`, also from `GET /api/documents/{id}` and `/file`. Only the canonical file is ever
  served, once stored (`DocumentFiles.OpenServableAsync`): `/file` of a failed document, or of one whose upload
  processing has not stored it yet, is 409 `documentNotReady` (`GetDocumentFileHandler` → `DocumentFileResult`), so the
  staged original is never served; a document being re-indexed is `processing` but keeps its file, which its old chunks'
  citations open. The details (`DocumentDetailsResponse`) say so in `fileAvailable`; the frontend's `unavailableMessage`
  (`useDocument.ts`) gives `strings.viewer.deleted`, `processing` or `failed` on `DocumentPage` and in `CitationViewer`
  (which checks the document's details before loading the file). The admin page confirms in a Radix Dialog with
  `role="alertdialog"`. API tests check the stored files with `ApiFactory.StoredFiles()`; `DeleteDocumentTests` hold a
  job up with `FakeEmbeddingGenerator.Gate` or `GatedPdfConverter` (`converter.In(factory)`, before the file is stored)
  and wait for its `finished` log line. MSW's `stubDocument` makes a processing document's file available unless it is
  `uploadedDocument` (a re-index otherwise).
- Chat (F1, F4, F5): `POST /api/chat` validates the question (`AskQuestionHandler.Check`, 400 problem
  with a `code`), then streams SSE `delta`* → `citations` → `done`, or `error` (`providerError`) and
  nothing after. `AskQuestionHandler` embeds the question, takes `Retrieval:TopK` chunks from
  `IPassageSearch` (raw SQL `ORDER BY "Embedding" <=> …`, HNSW), builds the prompt with `PromptBuilder`
  (fixed system instructions; passages numbered `[1]…[n]` in escaped `<source>` tags) and passes the
  streamed answer through `CitationFilter`, which drops numbers that were not in the prompt from the
  text itself, so they never reach the client (ADR-0003). The OpenAPI document describes the stream
  with `AnswerStreamEvents` (one property per event type) so the frontend's types are generated; the
  frontend reads it with `fetch` in `features/chat/answerStream.ts` (EventSource cannot POST) and
  turns markers into chips with `remarkCitations`. An optional `topicId` limits retrieval to that
  topic's documents (`AskQuestionHandler.CheckAsync` rejects an unknown one as `unknownTopic`, 400);
  `PassageSearch` filters through `DocumentTopics` with `SET LOCAL hnsw.iterative_scan = strict_order`,
  so the HNSW scan still returns `TopK` chunks. Without a topic every document is searched, those with
  no topic included. The chat page picks it with `TopicSelect` (Radix Select; jsdom polyfills for it
  are in `src/test/setup.ts`). Never log question or answer text: provider failures log only the
  exception type.
- Follow-ups and history (F1, F8): the server stores no conversation. The request's `history` carries
  the earlier turns (oldest first, at most `AskQuestionHandler.MaxHistoryTurns`; an invalid one is
  `invalidHistory`, 400). `PromptBuilder` puts them in a `<conversation>` element of the user message,
  escaped and with their `[n]` markers removed (they pointed to earlier prompts' sources), never as chat
  messages of their own, since the browser can forge them. Retrieval embeds the last
  `RetrievalHistoryQuestions` earlier questions with the question (not the answers). The frontend keeps
  conversations in `localStorage` through `features/chat/conversationStorage.ts` (citations included,
  so a reopened chip still opens the viewer); `useConversation` sends the latest complete turns, and
  `ChatHistory` is the sidebar (new conversation, reopen, clear). At most `maxStoredConversations` (50)
  conversations are kept; saving a newer one drops the oldest. `src/test/setup.ts` clears
  `localStorage` after each test. The fake OpenRouter answers from the last `<question>`, falling back to
  every question of the conversation. `ChatTests` checks no question or answer text reaches any table
  or log. API tests fake the chat model with `FakeChatClient`
  (`ApiFactory.Chat`, records prompts) and capture all logs in `ApiFactory.Logs`.
- Question limit (F9): `POST /api/chat` takes a permit from `QuestionRateLimiter` (`Statnice.Api/RateLimiting`, a
  singleton partitioned limiter): a fixed window per client address (`QuestionRateLimit:PermitLimit`,
  `QuestionRateLimit:WindowMinutes`; 20 per 60 by default); the logged-in admin gets no limiter. The endpoint takes
  the permit only after `AskQuestionHandler.CheckAsync` accepted the question, so 400s and `dailyCapReached` do not
  use up the limit; that is why it is not the `UseRateLimiter` middleware, which runs before the endpoint
  (`QuestionRateLimitTests` pins this). `ClockedFixedWindowRateLimiter` replaces the built-in fixed window only
  because that one cannot read a `TimeProvider`. A rejection is 429 with code `rateLimited`, `retryAt` and
  `Retry-After`; the frontend reads any problem's `retryAt` into `AnswerRequestError.retryAt` (kept on the
  turn) and shows it with `askAgainAt`, so another limit can reuse it. API tests move `ApiFactory.Clock`
  (`FakeClock`, runs with real time plus an offset) and send `X-Forwarded-For` through `CreateBrowserClient`.
  Playwright runs ask from a random forwarded address (`playwright.config.ts`), so reruns stay under the limit.
- CAPTCHA (L2, ADR-0008): `GET /api/captcha/challenge` (public, `IssueChallengeHandler`, `no-store`) issues an ALTCHA
  challenge (`ProofOfWork`: salt `<hex>?expires=<unix>&`, SHA-256 challenge, HMAC-SHA256 signature with `Captcha:HmacKey`).
  `HumanVerification.PassesAsync(Requester)` passes `Requester.Admin` and checks a `Requester.Visitor`'s base64 solution
  (well-formed, signed, not expired by `TimeProvider`, solved, then marked used through `IUsedChallenges`, in memory in
  Infrastructure until it expires); endpoints build the requester with `HttpContext.Requester(captcha)` and answer a
  failure with `CaptchaProblems.Failed()` (403, code `captchaFailed`). `AiRequestGuard` (Application `Usage`) runs the
  CAPTCHA and then the daily cap in one place: the chat in `AskQuestionHandler.CheckAsync` after validation and the topic,
  the quiz in both handlers' `PrepareAsync(requester, …)` after validation and the passages
  (`QuizPreparation.Guarded`), and the rate-limit permit comes after it. The rejections the chat and the quiz share
  (`unknownTopic`, `dailyCapReached`) are built by `AiRequestProblems` in the API. Settings: `Captcha:HmacKey` (required, ≥ 32 characters; the build-time OpenAPI
  generator skips its start-up validation), `Captcha:MaxNumber` (default 100 000), `Captcha:ChallengeLifetimeMinutes`
  (default 10); Aspire generates the key and sets `MaxNumber` 10 000. API tests run with `ApiFactory.CaptchaHmacKey`
  and `MaxNumber` 1000 (`EasyCaptcha = false` for the defaults); every visitor's chat and quiz request in them sends
  `CaptchaApi.SolveAsync(client)`, which brute-forces a fetched challenge (`CaptchaTests`, `QuizCaptchaTests`). The frontend's `features/captcha` module
  (`createCaptcha`, `useCaptcha`) prepares a solution when the page opens and after each request, attaches it, and on
  `captchaFailed` retries once with a new one; a second refusal shows `strings.chat.errors.captchaFailed` (the quiz:
  `strings.quiz.errors.captchaFailed`). The chat (`useConversation`) and `QuizPage` send through `useCaptcha`; the admin
  sends none. `solveInWorkers` (altcha-lib's v1 worker via Vite's `?worker`) is mocked in `src/test/setup.ts` (jsdom has
  no workers); MSW stubs the challenge endpoint (`src/test/captchaHandlers.ts`, also through `stubAnswer` and
  `stubQuizQuestions`, which record each request's `captcha` apart from its body and can refuse the first ones). E2E specs and
  the stream smoke check that call the API directly solve challenges with `e2e/captcha.ts`.
- Viewer (F3, F4): `GET /api/documents/{id}` (public, `GetDocumentHandler`) gives the details; `/file`
  serves the PDF with range requests. The frontend's `PdfViewer` (`features/viewer`, `react-pdf`,
  loaded lazily through `LazyPdfViewer` because pdf.js is large) lays every page out at its own
  proportions before rendering, renders only pages near the visible part, and draws a citation's
  `regions` (PDF points from the page's top-left corner) as fractions of the page size
  (`highlightBoxes`), so they line up at every zoom. `/documents/:id?page=n` shows a document from the
  list; a chip in the chat opens `CitationViewer` (Radix Dialog) over the answer, scrolled to the first
  highlight. Component tests replace `react-pdf` with `src/test/reactPdfStub.tsx` (jsdom has no pdf.js);
  `e2e/citations.spec.ts` checks the highlight covers the rendered text in Chromium (portrait and
  landscape pages, several zoom levels, kept in view while zooming), against the fake OpenRouter in
  `e2e/fake-openrouter.ts`. E2E specs share the admin log-in and PDF upload from `e2e/admin.ts`.
- HTML documents (F2–F4): `.html`/`.htm` go through `IHtmlTextExtractor` (`AngleSharpHtmlTextExtractor`).
  `Sanitize` (processing an upload only) fails a file with NUL bytes as `invalidHtml` (not text); otherwise it
  decodes it (BOM or `<meta charset>`), cleans it with HtmlSanitizer (scripts, event handlers, `javascript:`
  URLs, iframes and objects removed; an uploaded `data-anchor` is dropped) and gives each block element
  (heading, paragraph, list item, cell, …) that holds text `data-anchor="a<n>"`. Only that UTF-8 file is
  stored (`Format` `Html`; whatever the upload's encoding, it is re-encoded as UTF-8) and served, with
  `Content-Security-Policy: sandbox` (set by the download endpoint when `DocumentFile.IsHtml`), so a file opened
  directly cannot run scripts either. `Extract` (through
  `DocumentIndexer.Extract`, so upload and re-index alike) walks the stored file: each block element's text is
  a `TextBlock` whose words carry its anchor (`PositionedWord.Anchor`). A file without text ends `Failed` (`noExtractableText`).
  `ChunkLocation.Anchors` (jsonb, empty for PDFs and older chunks, so no migration) lists a chunk's anchors;
  the `citations` event has `documentFormat` and `anchors`, and HTML citations have no page and show the
  section (`heading`) on the chip. The frontend's `HtmlViewer` fetches the file and shows it in an
  `<iframe sandbox="allow-same-origin" srcdoc>` (no `allow-scripts`; same-origin only so the app can reach in),
  and `highlightAnchors` marks the cited elements (`data-cited`, own style sheet) and scrolls to the first.
  jsdom does not render `srcdoc`, so `e2e/html.spec.ts` checks the highlight and that the file's scripts do not run.
- Upload form (F2, F6): the file input is `multiple`; `useUploadDocuments` (`useAdminDocuments.ts`) sends one
  `POST /api/admin/documents` per file, sequentially, with the same topics, and resolves with an `UploadOutcome` per file
  (a rejected file does not stop the rest; `UploadResult` lists the failures by file name). Topics are chosen with
  `TopicMultiSelect` (Radix `DropdownMenu` with `CheckboxItem`s, kept open while toggling; the trigger shows the count),
  also used by the document's topic editor. The upload form's selection is page state only: it survives uploads, and ids
  of topics deleted meanwhile are filtered out before sending. The frontend tests need Node 22 (`frontend/.nvmrc`): with
  Node 26 the multipart upload tests fail with "Premature close" in MSW.
- Exam topics (F6): `ExamTopic` (Domain) has a unique name, trimmed with white space collapsed and
  compared ignoring case by the use cases (`TopicNames`; a unique index on `Name` is the backstop).
  `GET /api/topics` is public; create/rename/delete are under `/api/admin/topics` (problem `code`s
  `emptyName`, `nameTooLong` 400 and `duplicateName` 409). Documents and topics are many-to-many through
  the `DocumentTopics` join table (`Document.Topics`, cascade on both sides, so deleting a topic only
  removes links). Topics are assigned at upload (repeated multipart field `topicIds`) and replaced with
  `PUT /api/admin/documents/{id}/topics`; an unknown topic is `unknownTopic` (400). `GET /api/documents?topicId=`
  filters the list; the frontend keeps the chosen topic in `/documents?topic=<id>`. Topics are ordered by
  the database, so handlers that change a document re-read it for the response. API tests use `TopicApi`.
- Production (issue #20, ADR-0004/0005): `deploy/docker-compose.yml` runs `frontend` (exposes port 80 to Coolify's proxy, no host port: `docker-compose.local.yml` publishes `FRONTEND_PORT` for runs without Coolify and for the smoke check; Coolify's base directory is `/deploy`, because it resolves the `../` build paths against it;
  `frontend/Dockerfile`, nginx from `frontend/nginx/default.conf.template`), `backend` (`backend/Dockerfile`),
  `postgres` and `gotenberg`; the last two are on a network without internet access. nginx serves the SPA with a
  history fallback, proxies `/api` (resolving `backend` per request through Docker's DNS) and has buffering off on
  `/api/chat`; the backend also sends `X-Accel-Buffering: no`. Migrations run at start (`DatabaseMigrator`). Every
  variable the Compose file reads is in `.env.example`; keep images in sync with `Statnice.AppHost` and the API tests.
  `deploy/smoke-check.sh` builds the stack with the slow-streaming fake OpenRouter (`docker-compose.smoke.yml`,
  `FAKE_OPENROUTER_CHUNK_DELAY_MS`) and runs `frontend/e2e/stream-smoke-check.ts` (`npm run smoke:stream`), which
  fails when the answer's `delta` events arrive in one buffered piece. Images build inside Docker, so a build
  behind a TLS-intercepting proxy needs its CA in the base images.
- Automatic deployment (L4, issue #47, ADR-0004): the same pipeline as the maintainer's guess-who repository
  (the user's decision; no container registry). `deploy/docker-compose.yml` has `build:` with local `image:` names
  (`statnice-backend`, `statnice-frontend`), so Coolify builds on the server; the backend's `BUILD_COMMIT` build
  argument is `${SOURCE_COMMIT:-unknown}` (Coolify sets `SOURCE_COMMIT` only when the resource includes the commit
  in the build; best effort). `ci.yml` runs on `pull_request` to `main` and `workflow_call` (group
  `ci-<PR number or SHA>`, only PR runs cancelled); its `CI result` job is the one required check. `deploy.yml` runs
  on push to `main` and `workflow_dispatch`, in `concurrency: deploy-production`: job `ci` reuses `ci.yml`, then
  job `deploy` (environment `production`: vars `COOLIFY_URL`, `COOLIFY_RESOURCE_UUID`, `APP_URL`, secret
  `COOLIFY_TOKEN`) checks the settings, calls `GET $COOLIFY_URL/api/v1/deploy?uuid=…&force=false`, polls
  `/api/v1/deployments/<uuid>` until `finished` (20 minutes) and smoke-tests `APP_URL` `/` and `/api/status`. Keep it in
  step with guess-who's. `GET /api/status` reports `commit` from `Build:Commit` (`BuildOptions`, `unknown` when unset),
  set by `backend/Dockerfile`'s `BUILD_COMMIT`. CI's `workflows` job runs `actionlint` (Docker image
  `rhysd/actionlint`, with shellcheck); run the same command locally after editing a workflow.
- Cost cap (F9): `DailyCostCap` (Application, scoped) records every AI call in the usage ledger (`IUsageLedger`,
  table `UsageEntries`: only `Kind`, `Cost`, `RecordedAt`; `UsageLedger` inserts with plain SQL so it never saves
  other pending changes) and sums the current day, midnight to midnight `Europe/Prague` from `TimeProvider`
  (23- and 25-hour days at DST). `AskQuestionHandler` records `QuestionEmbedding` and `Chat` costs (the answer's in a `finally`, with
  `CancellationToken.None`, so also when the provider fails mid-stream or the visitor leaves; then OpenRouter's
  final-chunk cost is unknown and it counts as 0, ADR-0001) and refuses with
  `QuestionRejection.DailyCapReached` (429, code `dailyCapReached`) in `CheckAsync`, before any AI call; the admin is
  not exempt. `DocumentIndexer` records `DocumentEmbedding` per batch, so upload and re-index both count.
  `CostCap:DailyLimit` (US dollars, > 0, default 1.00) is validated on start. Costs travel from the adapters in
  `AdditionalProperties["cost"]` (`ProviderCost`); the real adapters (`OpenRouterCostChatClient`,
  `OpenRouterEmbeddingGenerator`) read OpenRouter's `usage.cost` by serializing the SDK's usage object (ADR-0001). A call
  with no reported cost counts as 0 and logs a warning. API tests script costs with `FakeChatClient.Cost` and
  `FakeEmbeddingGenerator.CostPerCall`, move time with `ApiFactory.Clock` (`FakeClock.Set`/`Advance`), and test the real adapters
  against `FakeOpenRouterServer` (`ApiFactory.UseRealAiClients`). A question is checked against the cap before it takes a rate-limit permit. The frontend shows
  `dailyCapReached` beside `rateLimited` in `ChatPage`'s `describeError` (`strings.chat.errors`).
- Quiz (L1, spec #38): `POST /api/quiz/questions` and `POST /api/quiz/evaluations` (`Endpoints/Quiz`), plain JSON,
  no server state. Each handler has `PrepareAsync` (validation → passages → CAPTCHA (L2) → daily cap, no AI call; returns a `QuizPreparation`
  with a `QuizRejection` or the passages), then the endpoint takes a `QuestionRateLimiter` permit, then `GenerateAsync` /
  `EvaluateAsync` (`null` = `providerError`, 502). `GenerateQuizQuestionHandler` picks a random chunk of a ready document
  (`IQuizPassages.PickRandomAsync`, `ORDER BY random()` in `QuizPassages`; with the request's `topicId` only the topic's
  documents, an unknown one is `unknownTopic` 400; the request's `excludeChunkIds`, at most `MaxExcludedChunks` (50, more is
  `invalidQuiz`), sort last, so they are picked only when nothing else is left; none at all is `noPassages` 409) and up to `Quiz:PassagesPerQuestion` (1–10, default 3)
  consecutive chunks around it (`QuizPassageWindow.Around`, with the injected `Random`, `Random.Shared` in production; Application
  tests pass a fixed one); the response carries the `chunkIds`. `EvaluateQuizAnswerHandler` re-loads the chunks by id in the
  order given (`invalidQuiz` for missing/repeated/too many ids or an empty/too long question, `emptyAnswer`, `answerTooLong`
  over 2000 characters, `quizSourcesGone` 409 when a chunk is gone), asks for structured output (`ChatResponseFormat.ForJsonSchema`
  with `verdict` and `feedback`; anything else is `providerError`) and runs the feedback through `CitationFilter`, so citations
  have the chat's `CitationResponse` shape. Prompts are `PromptBuilder.BuildQuizQuestion`/`BuildQuizEvaluation`
  (`PromptBuilder.Quiz.cs`): same `<source>` fences, the browser's question and the answer in escaped `<question>`/`<answer>`.
  Costs are recorded as `QuizQuestion`/`QuizEvaluation` (in a `finally`, as for the chat). The frontend's `features/quiz`
  (`QuizPage`, `quizApi.ts` on the typed client; problems become `AnswerRequestError.fromProblem`) reuses `TopicSelect`, `Answer`
  for the feedback and `CitationViewer`; the score and the chunk ids used in this quiz (the latest 50 go as `excludeChunkIds`)
  are component state. `quizSourcesGone` returns the page to its start with a "new question" button. `FakeChatClient.GetResponseAsync` returns `Answer` in one piece
  and records `Options`; `FakeOpenRouterServer` and `e2e/fake-openrouter.ts` answer non-streamed calls (the latter tells the quiz
  prompts apart by their system message). MSW stubs are in `src/test/quizHandlers.ts`; the e2e spec is `e2e/quiz.spec.ts`.
- Running the stack without an OpenRouter key: point `OpenRouter:BaseUrl` at any
  OpenAI-compatible endpoint with `/embeddings` (1536-dimensional vectors) and streaming
  `/chat/completions`.
- Each `ApiFactory(postgres)` in the API tests gets a fresh database, so tests share no state.
- CI fails when the committed OpenAPI document or `frontend/src/api/schema.d.ts` is out of
  date with the backend.
- The frontend uses TypeScript 5.9 because `typescript-eslint` and `openapi-typescript` do not
  yet support TypeScript 6.1+/7.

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
