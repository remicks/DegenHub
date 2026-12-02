# Partial installer download resume

Version 0.2.9-beta.1 adds in-operation resume for transiently interrupted app installer transfers. It uses the same three-attempt limit, 20-minute overall deadline, curated release identity, redirect allowlist and expected size/SHA-256 as full transfers. This is not cross-session resume, a persistent package cache or native installer replay.

## Partial reuse

The staging file stays open with FileShare.None across attempts and cancellable backoff. An interrupted full response can supply a bounded strong ETag. Weak/missing validators or explicit Accept-Ranges none cause a restart from zero. A retry always starts at the original curated URL, sends Range for the held prefix length and If-Range for that strong tag, and revalidates all redirects.

Appending requires a single-part 206 response with the identical strong ETag, byte range starting at the exact held length, ending at the expected final byte, and complete length equal to curated release metadata. Content-Length, if provided, must equal the remainder. Unknown units, missing/mismatched validators, wrong endpoints/lengths, multipart or encoded representations and unsolicited partial responses stop the operation. Requests explicitly prefer identity encoding.

A full 200 response replaces the partial file from zero. A 416 response discards partial state and permits a full retry only within the remaining attempt budget. Temporary errors can retain the same exclusively held prefix; permanent/integrity failures stop. If interruption occurs after all bytes arrived, the next attempt starts over rather than requesting beyond the file.

Before appending, the held prefix is read into a new SHA-256 hash; the final digest therefore covers the entire assembled installer. A matching ETag does not replace the final size/hash check or authenticate the publisher. Individual native setup confirmation and the adapter's held-file rehash remain required. Speed measures only newly transferred bytes, excluding the retained prefix.

## Lifetime and validation

Only the current operation holds resume metadata in memory. A new operation never adopts an old partial file. Normal cancellation/failure removes its staging file where permissions permit. A process crash can leave an orphan file, as before, but startup never resumes or executes it. Existing unfinished-operation history still requires review.

Version 0.2.10 further limits cleanup to files successfully created by the current operation. If exclusive file creation fails, existing files and directory contents are preserved. An empty staging directory can remain after a pre-ownership failure; safety takes priority over deleting a path whose contents the operation did not create.

Deterministic tests cover matching validators, held-file exclusion, multiple interruptions, approved redirects, missing/weak/changed validators, bad ranges and representations, 200/416 fallbacks, retry exhaustion, cancellation, new-operation isolation and full-file hash failure. No actual installer or user setting is changed. Live network and native VM testing remain outstanding.

Protocol reference: [RFC 9110 sections 13.1.5, 14.4 and 15.3.7](https://www.rfc-editor.org/rfc/rfc9110.html). This implementation deliberately accepts a narrow single-range case and requires the response validator again before combining bytes.
