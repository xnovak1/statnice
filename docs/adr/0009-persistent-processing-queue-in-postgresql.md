# Persistent processing queue in PostgreSQL

Uploaded documents are converted, extracted, chunked and embedded in the background (L3), so the work must survive restarts and crashes. We keep the queue in the database we already run: a `ProcessingJobs` table (job id, document id, kind, attempts, available-at, lease-until, last failure), behind the `IProcessingJobs` port, worked by a hosted `BackgroundService` inside the API, rather than adding RabbitMQ, Redis or Hangfire. One small API instance processes a handful of documents a day, so a table is plenty, adds no container or backup to run, and lets the upload save the document and its job in one transaction, so a document is never processing without a job. A worker claims a job with `UPDATE … WHERE "Id" = (SELECT … FOR UPDATE SKIP LOCKED) RETURNING *`, so concurrent workers never take the same job, and then holds it by a **lease** (`LeaseUntil`) instead of keeping the transaction open for minutes of conversion and embedding; a job whose worker died becomes claimable again once its lease runs out, and a worker that is stopping gives its job back at once. An upload wakes the in-process worker immediately; otherwise it polls every `Processing:PollIntervalSeconds`, which is also how jobs queued by another process would be found.

## Consequences

- Running several API instances would work for claiming, but the in-process wake-up only reaches the instance that took the upload; the others find jobs by polling.
- Running a job must be safe to repeat: the job handler indexes the stored canonical file when the staged original is already gone, and leaves a document that is no longer processing alone.
- Deleting a document cascades to its jobs in the database.
- A running job renews its lease (past half of `Processing:LeaseMinutes`), so the lease only has to outlast a
  worker's death, not the longest job. A worker that hangs without dying keeps renewing, and its job is not taken over.
- A worker whose lease ran out anyway (its renewal failed, or it stalled longer than the lease) may resume after another
  worker claimed the job again. A claim is identified by the job id and its attempt count, which every claim raises, so
  the stale worker's renewal, retry, release and completion match no row and change nothing. Completing a job saves the
  document's result and its chunks and deletes the job in one transaction that first locks the document's row and the
  job's row at the claim's attempt (`FOR UPDATE`), so a stale worker can never overwrite the new owner's document state,
  and a claim by another worker skips the job while it is being completed.
- Every claim counts an attempt, also one whose worker died, so a file that crashes the process each time ends
  failed (`processingFailed`) after `Processing:MaxAttempts` instead of crashing it for ever. Failed attempts wait
  with exponential back-off in `AvailableAt`; a job's last failure is kept in `LastFailure` and becomes the
  document's failure when no attempts are left.
