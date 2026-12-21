# Quiet update compatibility manifest design (HUB-4)

Design only. It is not an alternate trust path. This change does not publish a
compatibility list, fetch one, or change the existing reviewed-version policy.

## Acceptance contract

Use a versioned, bounded data-only document and separate detached publisher
signature. Standard maintained signing/verification libraries only, with a
dedicated DegenHub publisher trust purpose and fixed canonical origin. Verify
the exact received manifest bytes before interpreting entries. Do not accept a
key from the fetched document. Enforce the intended schema, release channel,
publisher, monotonic sequence, stable timestamps, and an exclusive finite
expiry. Enforce a signed freshness window and checkpoint against downgrade or
rollback. Expiry, unavailable content, malformed or ambiguous fields, unknown
schema, unknown key and failed signature disable manifest-backed quiet mode:
show a reason and keep interactive update available. No redirect to an
unapproved origin, wildcard, nearest-version match, implicit predecessor, or
fallback list when manifest-backed mode is active.

Proposed schema 1 fields: schema number, signing purpose, issued/expiry UTC,
sequence, and exact approvals. Each approval contains the managed app ID, fixed
owner/repository identity, stable from/to versions, installer family, install
scope/architecture, signed Setup asset basename and digest, and fixed reviewed
transition protocol ID. No URLs, filesystem destinations, executable paths,
free-form arguments, installer switches, patterns, code, or “latest” tokens.
Reject duplicate tuples and any source with ambiguous targets. Unknown
protocols and app/repository mismatches cannot qualify.

Keep the current local installation checks authoritative: fresh registered
identity, path/scope and product or family checks, versions and stopped-process
checks, reviewed stable transition, and the supported fixed command protocol.
The manifest cannot override them. Each official Setup must independently
pass the managed app's publisher signature and asset checks. Snapshot the exact
manifest and plan during consent and recheck expiry, policy, installer identity
and inventory immediately before starting a native process. Checkpoint state
belongs to the verified publisher and manifest channel, not an arbitrary URL.
Retain existing operation lease and journal; uncertainty halts the batch.

## Promotion gate

For each exact predecessor/target pair, rehearse two clean upgrades with the
actual signed Setup and representative existing settings and saves, then test
busy app and installer, altered registration, declined elevation, cancellation,
restart, and mismatching or unsigned artifacts. Confirm application data,
registry identity, expected result and journal. Negative fixtures: expiry,
rollback, unsupported schema, duplicate/ambiguous approvals, wrong
publisher/repository, different digest, unsupported scope, malformed input,
and removed approval. Publish only after release maintainer approval and
recording reproducible test evidence. No new runtime integration until these
fixtures and a live signed-out rehearsal pass.
