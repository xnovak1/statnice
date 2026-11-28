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
┌──────────────────┐   HTTPS/JSON   ┌───────────────────────┐   SQL   ┌────────────────────────┐
│  React SPA       │ ─────────────▶ │  ASP.NET (.NET 10)    │ ──────▶ │ PostgreSQL + pgvector  │
│  (chat, upload)  │ ◀───────────── │  Web API + RAG        │ ◀────── │ documents, chunks,     │
└──────────────────┘                │                       │         │ embeddings             │
                                    │   ──▶ LLM / embeddings│         └────────────────────────┘
                                    └───────────────────────┘
```

| Layer    | Technology                          |
|----------|-------------------------------------|
| Frontend | React (single-page application)     |
| Backend  | ASP.NET, .NET 10                    |
| Database | PostgreSQL                          |
| Vectors  | pgvector                            |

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
- [`.claude/skills/grilling`](./.claude/skills/grilling/SKILL.md) — `/grilling`:
  Claude grills you about a plan or idea in rounds of questions until you reach a
  shared understanding.
- [`.claude/skills/grill-me`](./.claude/skills/grill-me/SKILL.md) — `/grill-me`:
  shortcut that invokes `grilling`.

Both skills are taken from [mattpocock/skills](https://github.com/mattpocock/skills)
(MIT License, © 2026 Matt Pocock).
