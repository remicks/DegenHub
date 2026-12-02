# Incremental beta publication

A change to Directory.Build.props on main triggers the unsigned beta workflow. Other source commits run validation without publishing. Manual workflow dispatch remains available. Each release uses a new explicit beta version; existing releases and assets are never overwritten.

The workflow audits locked dependencies, builds, runs isolated checks and announcement safeguards, builds self-contained portable and installer packages, and smoke-tests the packaged host. It uploads all four assets to a draft before making the prerelease public. Discord delivery follows successful publication and requires an acknowledgement. A failure stops publication or announcement at that stage.

Only main may publish. The publication job alone receives repository write permission. Workflow dependencies remain pinned to commit hashes. Push publication uses the same checks and secret handling as manual publication.
