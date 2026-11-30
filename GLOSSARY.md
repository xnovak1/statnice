# Statnice

A study tool for the final master's exam (*státnice*): visitors ask a chatbot that answers only from the
uploaded coursework, and the admin manages the documents and exam topics.

## Bot protection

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
