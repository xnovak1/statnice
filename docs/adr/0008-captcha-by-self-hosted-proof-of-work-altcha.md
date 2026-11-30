# CAPTCHA by self-hosted proof-of-work (ALTCHA)

The public chatbot's CAPTCHA (L2) is a proof-of-work challenge in the ALTCHA scheme, issued and verified by our own backend, instead of a third-party service (Turnstile, reCAPTCHA, hCaptcha). Those services load scripts and set cookies from another company's domain, which needs a consent banner and leaks visitors to a tracker, and they make the chat depend on an outside service; a proof of work needs none of that and nothing to click, and it still makes every question cost a bot CPU time, which is what matters on top of the per-IP limit and the daily cost cap (F9). The trade-off is that it only raises the price of abuse: a determined bot with CPUs to spare gets through at `Captcha:MaxNumber` hashes per question, so the difficulty is configurable and the F9 limits stay the backstop.

The backend issues a challenge: a random salt carrying its expiry (`…?expires=<unix seconds>&`), a secret number in `0…Captcha:MaxNumber`, the challenge `SHA-256(salt + number)` and the signature `HMAC-SHA256(Captcha:HmacKey, challenge)`, all hex. The browser finds the number by brute force in Web Workers with the official solver (`altcha-lib`, its v1 scheme) and sends `{ algorithm, challenge, number, salt, signature }` base64-encoded as `captcha`. `HumanVerification` (Application) checks the signature, the expiry against `TimeProvider`, the hash, and that the challenge has not been used before; then it remembers the challenge until it expires. Verification happens after request validation and before the daily cap and the rate-limit permit, so a failed check uses up nothing; the logged-in admin is exempt. Any endpoint a bot could abuse reuses it by passing a `Requester` (the quiz endpoints of L1 will).

## Considered options

- **A .NET ALTCHA library** (`Ixnas.AltchaNet` 1.2.1): it reads the system clock, so expiry could not follow the app's `TimeProvider` (and `ApiFactory.Clock` in tests), it requires a 64-byte key, and it brings its own store abstraction. The scheme is a few lines of BCL hashing (`ProofOfWork`), so it is implemented directly, compatible with `altcha-lib`'s v1 solver.
- **`altcha-lib`'s v2 scheme** (key-derivation functions such as PBKDF2/scrypt): stronger against GPUs, but heavier for phones and with no .NET verifier to match; SHA-256 at a configurable difficulty is enough for this app's threat.

## Consequences

- Used challenges are kept in memory (`InMemoryUsedChallenges` behind the `IUsedChallenges` port). There is one backend instance; a restart lets a solution be replayed only within the rest of its lifetime (default 10 minutes). Several instances would need a shared store behind the same port.
- `Captcha:HmacKey` is a required secret of at least 32 characters, checked at start. Changing it invalidates outstanding challenges; the browser retries once with a new one.
- The default difficulty (`Captcha:MaxNumber` 100 000) costs a browser about 50 000 hashes on average; it is solved in the background while the visitor types. Raise it if bots get through, lower it if phones are too slow.
