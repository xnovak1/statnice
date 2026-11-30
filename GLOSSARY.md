# Statnice

A study tool for the final master's exam (*státnice*): a chatbot and a quiz that answer and examine only
from the uploaded coursework.

## Language

### Quiz

**Quiz question**:
An open question in Czech, generated from a few consecutive **passages** of one ready document, that the
user answers in free text. It travels with the ids of its passages' chunks; the server stores no quiz.
_Avoid_: Exam question (that is the official *státnice* topic), task, prompt

**Evaluation**:
The judgement of the user's answer to a **quiz question** against its **passages**: a **verdict** and
feedback with `[n]` citations to the passages that cover what the answer missed.
_Avoid_: Grade, score, assessment

**Verdict**:
How well an answer covers what its **passages** say: *correct*, *partial* (partly correct) or *incorrect*.
_Avoid_: Result, mark

**Passage**:
A chunk of a document as it is numbered `[1]…[n]` in a prompt, for an answer or a **quiz question**.
_Avoid_: Snippet, source text

### Bot protection

**Challenge**:
A proof-of-work puzzle the server issues to a visitor before a question: find the secret number whose
SHA-256 with the challenge's salt is the given hash. It is signed by the server, expires after a few
minutes, and its **solution** is accepted only once.
_Avoid_: captcha token, puzzle, nonce

**Solution**:
The answer to a **challenge** that the browser sends with a question (the `captcha` field): the number it
found, with the challenge's hash, salt and signature. A missing, invalid, expired or already used one is
refused with `captchaFailed`.
_Avoid_: captcha response, payload, proof

### Documents

**Document**:
A piece of coursework the admin uploaded (PDF, HTML or Word), stored as one canonical file and split into searchable chunks; it is processing until it ends ready or failed.
_Avoid_: File, upload, source

**Processing job**:
A unit of work in the persistent processing queue that turns one **document**'s file into searchable chunks in the background, either after its upload or to re-index it; a worker claims it under a lease, and it leaves the queue once done.
_Avoid_: Task, background job, queue item
