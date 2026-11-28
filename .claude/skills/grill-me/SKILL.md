---
name: grill-me
description: Interview the user relentlessly about a plan, feature, or design until reaching a shared, unambiguous understanding. Use when the user says "grill me", wants their idea stress-tested through questions, or before starting a non-trivial feature whose requirements are unclear.
---

# Grill me

Interview the user relentlessly about every aspect of their plan until you both reach a
shared understanding. Walk down each branch of the design tree, resolving dependencies
between decisions one by one.

## How to run the session

1. **Restate the goal** in one or two sentences and ask the user to confirm or correct it.
2. **Map the decision tree.** Silently list the open decisions (scope, users, data model,
   UX flows, edge cases, error handling, security, performance, testing, rollout).
   Order them so that decisions others depend on come first.
3. **Ask one question at a time.** Each question should be concrete and, where possible,
   offer your recommended answer with a short rationale, so the user can just say "yes".
4. **Explore the codebase instead of asking** when a question can be answered by reading
   the repository (existing patterns, libraries, schema). Only ask the user about intent,
   preferences, and trade-offs.
5. **Push back.** If an answer is vague, contradictory, or risky, say so and dig deeper.
   Do not accept "it depends" — ask what it depends on.
6. **Track resolved decisions.** Periodically summarize what has been decided and what is
   still open.
7. **Stop when** every branch is resolved or explicitly deferred. Then produce a concise
   summary: goal, decisions made, open questions/deferred items, and suggested next steps.

## Project-specific prompts (Statnice RAG chatbot)
Consider grilling on: document ingestion limits and formats (PDF, HTML, Word→PDF),
chunking strategy, embedding model choice and dimensions, citation format, behaviour
when documents lack an answer, multi-document/course scoping, auth (single user?),
storage of original files, re-indexing, cost limits, and UI states (upload progress,
errors, empty states).
