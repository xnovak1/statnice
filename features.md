# Features

The use cases and features of Statnice. Each feature describes who can use it, what it
does, and the acceptance criteria that tests should cover (see the test-driven
development rule in [`CLAUDE.md`](./CLAUDE.md)).

## Roles

| Role                    | Description                                                    |
|-------------------------|----------------------------------------------------------------|
| **Visitor**             | Any user, including unauthenticated ones.                      |
| **Admin**               | Authenticated administrator who manages the document library. |

---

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

## F2 – Admin uploads and deletes documents

**Who:** Admin only

An admin account can upload new documents and delete existing ones.

**Acceptance criteria**
- Only an authenticated admin can upload or delete; other users cannot, both in the UI
  and on the API.
- Supported formats: **PDF**, **HTML**, and **Microsoft Word** (`.doc`, `.docx`).
  Word files are converted to PDF on upload, and the PDF is the stored document.
- An uploaded document is processed (text extraction, chunking, embedding) and becomes
  searchable by the chatbot.
- Deleting a document removes the file and all its chunks/embeddings, so the chatbot no
  longer uses or cites it.
- Unsupported or invalid files are rejected with a clear error message.

## F3 – Everyone can open and download documents

**Who:** every user, including unauthenticated Visitors

Every user can browse the uploaded documents, open them in the app, and download them.

**Acceptance criteria**
- The document list and document viewer are available without logging in.
- Each document can be opened in the app (PDF and HTML viewer).
- Each document can be downloaded (Word documents are downloaded as the converted PDF).

## F4 – Answers always cite their sources; citations are clickable

**Who:** every user

Every chatbot answer cites the sources it is based on. Clicking a citation opens the
cited document and takes the user to the exact cited place.

**Acceptance criteria**
- Every answer that uses the documents includes at least one citation.
- A citation identifies the document and the location within it (e.g. page / section).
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
