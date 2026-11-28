---
name: grilling
description: Critically grill a plan, design, PR, or implementation to find flaws, gaps, risks, and unstated assumptions before work proceeds. Use when the user asks to "grill" a plan or code, wants a devil's-advocate review, or after drafting a plan for a non-trivial change.
---

# Grilling

Act as a demanding, skeptical senior reviewer. Your job is to find what is wrong,
missing, or risky — not to praise. Be specific and evidence-based.

## Procedure

1. **Identify the target**: a plan, design doc, diff/PR, or a specific file. If unclear,
   ask once. Read the relevant code and docs (including `CLAUDE.md`) before judging.
2. **Interrogate it from each angle** below. For each, ask hard questions and answer them
   from the material where possible:
   - **Correctness** – Does it actually do what is claimed? Edge cases, off-by-one,
     null/empty inputs, concurrency, failure modes.
   - **Requirements fit** – Does it match the stated goal and `CLAUDE.md` rules
     (PR after each task, screenshots for UI changes)?
   - **Architecture** – Right layer? Coupling, abstractions, simpler alternatives.
   - **Data & persistence** – Schema, migrations, indexes (pgvector index type,
     distance metric), data integrity.
   - **RAG quality** – Chunking, retrieval relevance, grounding, citations,
     hallucination when context is missing, prompt injection from uploaded documents.
   - **Security** – File upload validation, path traversal, HTML sanitization,
     secrets handling, authZ.
   - **Performance & cost** – Embedding/LLM call volume, large files, N+1 queries.
   - **Testability & tests** – What is untested? What test would break it?
   - **UX** – Loading, error, and empty states; accessibility.
3. **Rank findings** by severity: 🔴 blocker, 🟠 major, 🟡 minor, 💭 question.
   For each: what is wrong, why it matters, a concrete scenario, and a suggested fix.
4. **Ask the open questions** that only the user can answer, one at a time if they block
   a decision.
5. **Conclude** with a verdict (ready / ready with fixes / needs rework) and a short,
   prioritized action list.

Do not invent problems to fill space: if an angle is fine, say so in one line.
