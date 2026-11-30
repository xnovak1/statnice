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
