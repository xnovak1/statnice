# Statnice

**Live demo: <https://statnice.michalnovak.dev/>**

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

![Architecture diagram](./docs/architecture.png)

| Layer          | Technology                                                       |
|----------------|------------------------------------------------------------------|
| Frontend       | Vite + React + TypeScript, Tailwind CSS, TanStack Query, React Router, `react-pdf` viewer, served by nginx |
| Backend        | ASP.NET Minimal APIs on .NET 10, .NET Aspire for local development |
| Database       | PostgreSQL + pgvector (HNSW index, cosine distance), EF Core migrations |
| AI             | OpenRouter (configurable chat and embedding models) via Microsoft.Extensions.AI |
| Documents      | PdfPig, AngleSharp + HtmlSanitizer, Gotenberg for Word → PDF       |
| Background jobs| Persistent queue in PostgreSQL, run by a hosted worker             |
| Hosting        | VPS with Coolify, Docker Compose                                   |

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
- An [OpenRouter](https://openrouter.ai/) API key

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

## License

[MIT](./LICENSE)
