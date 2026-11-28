# CLAUDE.md

Guidance for Claude Code (and other AI assistants) working in this repository.

## Project overview

**Statnice** is a study tool for preparing for a final master's degree exam (státnice).
It is a single-page web application with an AI chatbot that answers questions **only on
the basis of uploaded school coursework**, using Retrieval-Augmented Generation (RAG).

> Status: the repository is currently initialized with documentation and AI tooling only.
> No application code exists yet.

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

| Layer      | Technology                                   |
|------------|----------------------------------------------|
| Frontend   | React single-page application (TypeScript)   |
| Backend    | ASP.NET (.NET 10) Web API                    |
| Database   | PostgreSQL                                   |
| Vectors    | `pgvector` extension in the same PostgreSQL  |
| AI         | LLM + embedding model, RAG pipeline          |

### RAG pipeline (target design)
1. **Upload** – file is validated (type, size); Word files are converted to PDF.
2. **Extract** – text is extracted from PDF/HTML, keeping page/section metadata.
3. **Chunk** – text is split into overlapping chunks with source metadata
   (document id, page, heading).
4. **Embed** – chunks are embedded and stored in PostgreSQL in a `vector` column (pgvector).
5. **Retrieve** – user question is embedded; top-k similar chunks are fetched
   (cosine distance, with an appropriate pgvector index such as HNSW).
6. **Generate** – the LLM answers using only retrieved chunks and returns citations.

## Conventions
- Keep frontend and backend in separate top-level folders once created
  (e.g. `frontend/` and `backend/`). Update this file when the structure exists.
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
2. **If the change involves the UI, include screenshots in the pull request.**
   Run the app, capture screenshots of the affected screens/states (before/after when
   relevant, e.g. with Playwright), and embed them in the PR description.
3. Before larger features or architectural decisions, consider using the
   `/grilling` (or `/grill-me`) skill to clarify and stress-test the plan with the user.

## Available project skills
Vendored unchanged from [mattpocock/skills](https://github.com/mattpocock/skills)
(MIT License, © 2026 Matt Pocock), commit `bbadaa6`. Skills marked *(user-invoked)* only
run when the user types the slash command.

**Setup**
- `/setup-matt-pocock-skills` *(user-invoked)* – run once to configure the issue tracker,
  triage labels and domain docs (`docs/agents/`) that the engineering skills read.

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

**Building**
- `/implement` *(user-invoked)* – implements a spec or tickets using `tdd`, then reviews
  the result with `code-review`.
- `/implement-spec` *(user-invoked)* – implements a whole spec and its ticket graph on an
  integration branch, using parallel subagents.
- `/tdd` – test-driven development reference: seams, good tests, mocking, the red → green
  loop.
- `/codebase-design` – shared vocabulary for designing deep modules (module, interface,
  seam, adapter, depth, leverage, locality); consulted by `tdd` when deciding seams.

**Reviewing and shipping**
- `/code-review` – two-axis review of a diff: repo standards and the originating spec.
  This project skill shares its name with Claude Code's built-in `/code-review`.
- `/pr` – template for writing PR bodies (summary visual, before/after evidence, merge
  danger). Screenshots for UI changes still follow the workflow rules above.

## Agent skills

### Issue tracker

Issues and specs are tracked in GitHub Issues on `xnovak1/statnice`. See `docs/agents/issue-tracker.md`.

### Domain docs

Single-context: one `GLOSSARY.md` and `docs/adr/` at the repo root, created only when needed. See `docs/agents/domain.md`.
