# Download progress and temporary failures

Application installer downloads show bytes transferred, measured average throughput for the current attempt and estimated time remaining. The estimate begins after enough time and data exist; it is not a promise of completion time. Each retry resets its bytes, timer and hash. Existing Downloads progress and the active-operation status use the same metrics.

A download has at most three attempts within the existing 20-minute overall deadline. HTTP 408, 429, 500, 502, 503 and 504, transient connection/name-resolution failures, request timeouts and interrupted network bodies can retry. The waits normally increase from one to two seconds. A Retry-After duration or HTTP date up to 30 seconds is honored when longer than the normal delay; a longer rate-limit window ends the operation for a later explicit attempt. Cancellation interrupts waiting and prevents another request.

Each attempt starts from the original curated release URL, rechecks every redirect, creates a fresh partial file and calculates a new SHA-256 hash. Previous bytes and redirects are not reused. Full expected size and checksum verification are still required before individual native setup confirmation. Failed attempts remove staging files. There is no Range header, partial-file resume, automatic installer retry or replay of a native operation.

TLS failures, permanent HTTP errors, unsafe redirects and size/checksum mismatches stop without retry. Disk write/flush failures also stop; only network-stream read failures are classified as interrupted bodies. The existing host allowlist, unsigned-beta warnings, native process/inventory checks and operation journal remain in force.

Deterministic fixtures cover metrics, temporary HTTP statuses, attempt limits/backoff, connection/timeouts, mid-body interruption, cancellation, Retry-After forms, redirect revalidation, integrity failures and staging cleanup. No live installer or user setting is changed. Real network speed and native installer/VM validation remain separate outstanding work.
