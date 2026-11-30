# Statnice

A study tool for the final master's exam (*státnice*): the admin uploads coursework, and a chatbot answers students' questions only from it, citing the passages it used.

## Language

### Documents

**Document**:
A piece of coursework the admin uploaded (PDF, HTML or Word), stored as one canonical file and split into searchable chunks; it is processing until it ends ready or failed.
_Avoid_: File, upload, source

**Processing job**:
A unit of work in the persistent processing queue that turns one **document**'s file into searchable chunks in the background, either after its upload or to re-index it; a worker claims it under a lease, and it leaves the queue once done.
_Avoid_: Task, background job, queue item
