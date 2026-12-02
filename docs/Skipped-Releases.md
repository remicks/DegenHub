# Per-version update skipping

An installed app's details expose Skip this update version when a checked release is newer than its detected version. Skip stores one canonical semantic version for that app. Its latest-version metadata stays visible, while the exact skipped version is excluded from update recommendations, the Updates page and the shared update count used by the tray.

Newer versions remain eligible. Metadata checks continue, including saved scheduled checks, so a skipped release does not hide future releases. Stable/beta choices are unchanged; prerelease identifiers remain distinct. Selecting another version to skip replaces that app's previous skip. Clear skipped version removes the preference and restores normal recommendations.

Skip and Clear save their specific preference immediately. They persist the last saved settings plus that change, preserving unsaved appearance, channel and scheduling previews. The hub serializes explicit settings writes and skip writes to avoid losing either change within one running instance. A failed save leaves the previous skip active and reports a recoverable error. Reset appearance and Discard preserve a separately saved skip.

Preferences accept only curated app IDs and canonical versions, with the same bounded strict JSON/atomic storage policy as other preferences. Paths, URLs, unknown app IDs and noncanonical versions cannot become skip records. No installer command, download URL or execution authority is stored.

Skipping changes recommendations only. Repair remains exact-version native repair, and native execution still requires a new validated plan and confirmation. This feature does not add automatic downloads, installation or desktop-notification permissions. Deduplicated notification state remains a following increment.

Automated checks cover persistence/reload, update filters/counts, newer releases, clearing, write failure, preservation of preview settings, concurrent settings/skip writes and rendered details controls. These tests use fixtures and do not change actual installed apps or user settings.
