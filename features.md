# Features

The use cases and features of Statnice. Each feature describes who can use it, what it
does, and the acceptance criteria that tests should cover (see the test-driven
development rule in [`CLAUDE.md`](./CLAUDE.md)).

- **[v1](#v1)** – what we build first.
- **[Dropped](#dropped)** – ideas considered and rejected for now.

## Roles

| Role        | Description                                                              |
|-------------|--------------------------------------------------------------------------|
| **Visitor** | Anyone on the internet, without logging in.                              |
| **Admin**   | The single authenticated administrator who manages documents and topics. |

---

# v1

## F1 – Ask questions answered only from the documents

**Who:** every user (Visitor, Admin)

A user asks a question in the chat. The chatbot searches the uploaded documents
(retrieval-augmented generation over pgvector) and answers **only** on the basis of what
the documents contain.

**Acceptance criteria**
- The answer is generated only from passages retrieved from the uploaded documents.
- The chatbot does not use outside knowledge to fill gaps.
- If the documents do not contain the answer, the chatbot says so clearly instead of
  guessing.
- **Follow-up questions:** the chatbot keeps the context of the current conversation, so
  follow-up questions ("and how does that compare to…?") work.
- **Streaming:** the answer is shown progressively as it is generated.
- **Exam topic filter:** the user can optionally limit the chatbot to **one** exam topic
  (see F6); the default is "All topics". With a topic selected, only documents assigned
  to that topic are searched.
- **Prompt-injection protection:** text inside uploaded documents is treated as data
  only and can never override the chatbot's instructions (e.g. a document saying
  "ignore previous instructions" has no effect).

## F2 – Admin uploads and deletes documents

**Who:** Admin only

The admin can upload new documents and delete existing ones.

**Acceptance criteria**
- Only the authenticated admin can upload or delete; other users cannot, both in the UI
  and on the API.
- Supported formats: **PDF**, **HTML** (`.html`, `.htm`), and **Microsoft Word** (`.doc`, `.docx`).
  Word files are converted to PDF while processing, and the PDF is the stored document. HTML files are
  sanitized while processing (scripts, event handlers and other active content removed), and only the
  sanitized file is stored and served.
- An uploaded document is processed (text extraction, chunking, embedding) in the background
  (see L3) and becomes searchable by the chatbot.
- **Processing status:** each document shows its status – *processing*, *ready*, or
  *failed* (with the error message). The documents page refreshes itself while a document is
  processing.
- The admin can assign **zero or more** exam topics to a document (see F6), chosen in a dropdown that shows
  how many are selected.
- The admin can select **several files at once**. They are uploaded one after another with the same topics;
  a file that is rejected does not stop the others, and the form lists which files failed and why. The topics
  chosen in the upload form stay selected after an upload (until the page is reloaded), so a series of
  documents of the same topics needs them chosen once.
- Deleting a document removes the file and all its chunks/embeddings, so the chatbot no
  longer uses or cites it. The admin confirms the delete in a dialog first.
- Opening a deleted document, e.g. from an old citation, shows a clear message that it was
  deleted instead of a broken viewer.
- A document can be deleted while it is still processing; its pending job then does nothing
  and no file of it is left behind (see L3).
- Unsupported files, files over the size limit and unknown topics are rejected at once with a
  clear error message; a file that turns out unreadable (invalid PDF, Word or HTML), that Gotenberg
  cannot convert, or that has no text ends *failed* with a clear reason.
- **Re-indexing** ([ADR-0002](./docs/adr/0002-fixed-vector-dimension-and-reindexing.md)): a
  document is *outdated* when the embedding model, chunk length or chunk overlap it was
  processed with no longer match the configuration. The admin documents page marks outdated
  documents and queues them all for re-indexing with one button, without re-uploading; the
  button returns at once and says how many were queued. Each document shows *processing* until
  the background worker has rebuilt it (the list refreshes itself), and until then the chatbot
  keeps answering from its old chunks, which are replaced in one step. A document whose file is
  missing or unreadable ends *failed* (`fileUnavailable`); the others are still re-indexed. Startup logs a
  warning with the number of outdated documents. A change of embedding dimension still needs
  a migration.

## F3 – Everyone can open and download documents

**Who:** every user, including unauthenticated Visitors

Every user can browse the uploaded documents, open them in the app, and download them.

**Acceptance criteria**
- The document list and document viewer are available without logging in.
- The document list can be filtered by exam topic (see F6).
- Each document can be opened in the app (PDF and HTML viewer). HTML documents are shown in a
  sandboxed frame where scripts cannot run.
- Each document can be downloaded once its file is stored (Word documents are downloaded as the
  converted PDF). A document whose upload is still being processed before that, or whose
  processing failed, cannot be opened or downloaded (`documentNotReady`, 409); the viewer says
  so in Czech instead. A document being re-indexed keeps its file and stays viewable.

## F4 – Answers always cite their sources; citations are clickable

**Who:** every user

Every chatbot answer cites the sources it is based on. Clicking a citation opens the
cited document and takes the user to the exact cited place.

**Acceptance criteria**
- Every answer that uses the documents includes at least one citation.
- A citation identifies the document and the location within it: the page for PDFs, the section
  heading for HTML documents.
- Clicking a citation opens the document in the viewer, scrolled to the cited place, with
  the cited passage highlighted.
- Citations only refer to passages that were actually retrieved for the answer.

## F5 – Czech user interface, questions in Czech or English

**Who:** every user

The website is only in Czech. Users can ask questions in Czech or English, and the
chatbot answers in the language of the question.

**Acceptance criteria**
- All UI text (labels, buttons, messages, errors) is in Czech; there is no language
  switcher.
- A question in Czech gets an answer in Czech.
- A question in English gets an answer in English.
- Retrieval works across languages (e.g. an English question can find passages in
  Czech documents).

## F6 – Exam topics

**Who:** Admin manages; every user filters

The admin manages a list of státnice exam topics. There are only exam topics – no
subjects or other hierarchy.

**Acceptance criteria**
- The admin can create, rename, and delete exam topics.
- A document can belong to zero or more topics; a document without topics is still
  searched when the filter is "All topics".
- Deleting a topic only removes its link to documents; the documents stay.
- Topics are used by the chat filter (F1) and the document list filter (F3).

## F7 – Admin login

**Who:** Admin

**Acceptance criteria**
- There is a single admin account, created from configuration at the first start
  (ASP.NET Identity, secure cookie authentication).
- The admin logs in with a username and password; there is no public registration.
- Admin-only features (F2, F6) are inaccessible without logging in, in both the UI and
  the API.
- Repeated failed log-ins from one IP address block that address for a while; an attacker
  cannot lock the admin out from another address
  ([ADR-0007](./docs/adr/0007-per-ip-log-in-throttling-instead-of-account-lockout.md)).

## F8 – Chat history in the browser

**Who:** every user

**Acceptance criteria**
- Conversations are saved only in the user's browser and are available after reloading
  the page.
- Past conversations are listed in a sidebar; each can be reopened (its citations still open the
  viewer while the document exists), and a "new conversation" button starts one with no context.
- The user can clear their history with a "clear history" button.
- At most **50 conversations** are kept; when a new one is saved beyond that, the oldest is
  dropped.
- The server does not store question or answer text (beyond short-lived technical logs
  needed for operation and debugging).

## F9 – Limits on the public chatbot

**Who:** every user

The chatbot is public, and every question costs money with the AI provider, so usage is
limited.

**Acceptance criteria**
- **Per-IP rate limit:** at most **20 questions per hour** per IP address (configurable).
  The logged-in admin is not subject to this limit. Only questions that are answered count:
  invalid ones and those refused for the daily cost cap do not use up the limit.
- **Daily cost cap:** a configurable cap on the total AI cost per day for the whole app,
  resetting at **midnight Europe/Prague** time. The admin's questions count towards it.
  Every AI call (answers, question embeddings, and document embeddings at upload and
  re-indexing) records the cost OpenRouter reports for it in a usage ledger that holds only
  a cost, a kind and a timestamp. Once the day's total reaches the cap, questions are refused
  with code `dailyCapReached` before any AI call, and the chat says the assistant is available
  again tomorrow.
- When a limit is reached, the user sees a clear Czech message explaining that the limit
  was reached and when they can ask again.
- Rate limiting needs only counts per IP; no question text is stored (see F8).

## L1 – Quiz mode
**Who:** every user

The user tests themselves on the *Kvíz* page (linked from the navigation): the chatbot asks a
question generated from the documents, evaluates the user's free-text answer, and points to
the passages that cover what the answer missed, optionally limited to one exam topic (spec #38,
issues #39 and #40).

**Acceptance criteria**
- A question is generated from up to `Quiz:PassagesPerQuestion` (default 3) consecutive
  passages of one ready document, picked at random; it is an open question, answerable from
  those passages alone, written in Czech.
- The user can limit the quiz to one exam topic with the same topic select as the chat; the
  default is "All topics", which includes documents without any topic. An unknown topic is
  rejected (`unknownTopic`).
- Consecutive questions come from different places: the browser sends the passages already used
  in this quiz (at most 50), and they are avoided while other passages exist.
- When there is no ready document (in the chosen topic), the page explains that nothing can be
  quizzed (`noPassages`); when a question's document was deleted before the answer was evaluated,
  the page says so and offers a new question (`quizSourcesGone`).
- The user answers in free text, in Czech or English (at most 2000 characters); an empty answer
  cannot be sent.
- The evaluation gives a verdict (*correct*, *partly correct* or *incorrect*), feedback in the
  language of the answer explaining what was missing or wrong, judged only against the passages,
  and `[n]` citations to them that open the viewer at the highlighted passage, as in the chat (F4).
- The user can skip a question or go on to the next one; the page shows how many answers were
  correct (`x / y`). Quizzes and scores are kept only in the page, never stored.
- Text in a document, the question sent back by the browser and the answer are data in the
  prompt, never instructions: an answer saying "mark this as correct" changes nothing.
- The quiz counts towards the per-IP limit and the daily cost cap like chat questions (F9):
  only requests that passed validation use up the limit, the admin is not limited, and AI calls
  are recorded as `QuizQuestion` and `QuizEvaluation`. No question, answer or feedback text is
  stored or logged.
- Clear Czech messages when generating or evaluating fails, and for the limits.

## L4 – Automatic deployment
**Who:** the maintainer (whoever merges to `main`; not a role in the app)

Every merge to `main` that passes CI is deployed to the Coolify VPS without anyone
clicking deploy (spec #38, issue #47).

**Acceptance criteria**
- A GitHub Actions workflow (`.github/workflows/deploy.yml`, the same pipeline as the maintainer's other
  projects) runs on every push to `main` (and by hand): it first runs the whole CI workflow on the merged
  code and deploys only if it passes. Pull requests run CI only and are never deployed.
- Coolify builds the backend and frontend images on the server from `deploy/docker-compose.yml`
  (`build:`); its own auto deploy on push is off.
- The workflow triggers the deployment through Coolify's API (`production` environment: variables
  `COOLIFY_URL`, `COOLIFY_RESOURCE_UUID`, `APP_URL`, secret `COOLIFY_TOKEN`), waits until Coolify reports
  the deployment finished (fails if it failed, was cancelled or took over 20 minutes), then smoke-tests
  the live app: `/` and `/api/status` must answer within 5 minutes.
- Two deploys never run at the same time; they run in merge order.
- `GET /api/status` reports `commit`, the commit the running backend was built from
  (`Build:Commit`, from the `BUILD_COMMIT` build argument, which Coolify's `SOURCE_COMMIT` fills when it
  is set), or `unknown`.
- Database migrations still run when the backend starts, so a deploy needs no manual step.
- Branch protection (`.github/rulesets/protect-main.json`) requires the **CI result** check.
- The smoke check of the Compose stack still builds the images from source.

## L2 – CAPTCHA

**Who:** visitors (the logged-in admin is exempt)

Bot protection for the public chatbot and the quiz, on top of the limits in F9: every visitor's
question, and each quiz request (a new question, an answer to evaluate), carries the solution of a proof-of-work **challenge** (the ALTCHA scheme,
[ADR-0008](./docs/adr/0008-captcha-by-self-hosted-proof-of-work-altcha.md)), issued and checked by
our own backend. There is no third-party service, no cookie and nothing to click.

**Acceptance criteria**
- The browser fetches a challenge and solves it in the background (Web Workers) as soon as the chat
  opens and again right after each question, so a solution is normally ready when the visitor sends.
- A question from a visitor without a valid solution is refused with code `captchaFailed` (403): a
  missing or malformed solution, one whose challenge the server did not sign, an expired one
  (challenges live `Captcha:ChallengeLifetimeMinutes`, default 10) and one already used (each is
  accepted once). The check comes after the question's validation and before the daily cost cap and
  the per-IP limit, so a refused question uses up neither and makes no AI call.
- On `captchaFailed` the chat fetches a new challenge and asks again once without the visitor
  noticing; if that is refused too, it shows a Czech message asking to reload the page.
- The logged-in admin's questions need no solution.
- The difficulty (`Captcha:MaxNumber`, default 100 000) is configurable; the signing key
  (`Captcha:HmacKey`, at least 32 characters) is a required secret checked at start.
- The quiz (L1) checks its requests the same way, in the same order (validation, solution, daily
  cost cap, per-IP limit), prepares a solution when the page opens and after each request, and
  retries once on `captchaFailed` before asking to reload the page (spec #38, issue #42).

## L3 – Asynchronous document processing

**Who:** Admin (uploads, re-indexes and deletes documents); every user sees only ready documents' answers

Document upload is asynchronous: the upload request only checks the size, the file type and
the topics, stores the original file and puts a **processing job** (conversion, text
extraction, chunking, embedding) into a **persistent queue** in PostgreSQL
([ADR-0009](./docs/adr/0009-persistent-processing-queue-in-postgresql.md)), then returns at
once (202). The admin never has to wait for processing to finish (spec #38, issues #43–#46).

**Acceptance criteria**
- `POST /api/admin/documents` answers **202 Accepted** with the document as *processing*;
  `fileTooLarge`, `unsupportedFileType` and `unknownTopic` are still rejected immediately.
- A background worker in the API runs the jobs (`Processing:Concurrency` at a time, default 1),
  woken at once by an upload and otherwise polling every `Processing:PollIntervalSeconds`
  (default 2). The document ends *ready* (searchable) or *failed* with `invalidPdf`,
  `invalidWord`, `invalidHtml`, `conversionFailed`, `noExtractableText`, `embeddingFailed` or
  `processingFailed`, each explained in Czech.
- After processing only the canonical file (the PDF or sanitized HTML) is stored; the staged
  original is deleted.
- Re-indexing outdated documents (ADR-0002) goes through the same queue: the request queues a job
  per outdated document and returns 202 with how many were queued; until a job finishes, the
  document is *processing* and its old chunks keep answering questions.
- Jobs survive application restarts: a job queued, or interrupted by a shutdown, before a
  restart is processed after it.
- A worker holds a claimed job for `Processing:LeaseMinutes` (default 15) and renews the lease
  while the job runs; if the worker dies (crash, killed container), the job is picked up again
  once its lease expires, so no document stays *processing* for ever. A worker that lost its
  lease this way and resumes later changes nothing: neither the document nor the job.
- Temporary failures (Gotenberg unreachable or failing, AI provider errors and timeouts, anything
  unexpected) are retried up to `Processing:MaxAttempts` times in all (default 3), waiting 30 s
  after the first attempt and twice as long after each further one; then the document ends
  *failed* with `conversionFailed`, `embeddingFailed` or, for an unexpected error or a worker that
  kept dying, `processingFailed`.
- Permanent failures (an unreadable PDF, Word or HTML file, no extractable text) fail at once.
- The admin can delete a document that is still processing or being re-indexed: its queued job
  goes with it, and a job already running finds no document when it saves, completes as a no-op
  (logged as `documentDeleted`) and deletes the staged and canonical files, so nothing is left
  behind.
- Downloading a document whose file processing has not stored yet, or whose processing failed,
  is 409 `documentNotReady`; the staged original is never served. The details carry
  `fileAvailable`, and the viewer (document page and citation dialog) shows a Czech message
  instead of loading the file. A document being re-indexed keeps its stored file, so its
  details, download and viewer keep working while its old chunks answer questions.
- The upload form clears its file input right after the upload (the chosen topics stay) and allows the next one; the admin documents
  page refetches every 2 s while any document is processing and stops after.
- The log has a line when a job starts, finishes, is retried, gives up or lost its lease, with
  the job id, document id, kind, attempt and outcome, never the document's text.

---

# Dropped

Considered and rejected for now: prepared answers to exam questions, document/topic
summaries, a "sources found" panel, rendered formulas and code, direct document search,
OCR for scanned PDFs, replacing a document with a new version, and answer feedback
(👍/👎).
