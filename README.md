# Statnice

An AI study assistant for preparing for the final master's degree exam (*státnice*).
Upload your school coursework and chat with an assistant that answers **based only on
your documents**, using Retrieval-Augmented Generation (RAG).

> 🚧 **Status:** early setup. The repository currently contains documentation and AI
> tooling configuration only; application code will follow.

## Features (planned)
See [`features.md`](./features.md) for the detailed list of use cases and features.

- 📄 Upload coursework documents:
  - **PDF**
  - **HTML**
  - **Microsoft Word** (`.doc`, `.docx`) — automatically converted to PDF on upload
- 💬 Chat with an AI assistant grounded in the uploaded materials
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
1. Upload → validate → (Word → PDF conversion)
2. Extract text (with page/section metadata)
3. Split into chunks
4. Embed chunks and store them in pgvector
5. On a question: embed it, retrieve the most similar chunks
6. Generate an answer from the retrieved context, with citations

## Getting started
Setup instructions will be added once the frontend and backend projects are created.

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
