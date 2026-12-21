# DegenHub organization migration gates (HUB-3)

Do not transfer DegenHub in this pass. Its self-update verifier and curated
managed-app catalog still expect the existing repository identities. GitHub
redirects alone do not preserve signature and asset identity checks.

## Rehearse in this order

1. Migrate the approved managed-app repositories before changing DegenHub.
   Confirm intended public consumer download access separately from maintainer
   access. Preserve installer identity, installed and portable data, the
   publisher-key trust chain, release format, and backwards-compatible Setup.
2. In a signed-out disposable Windows client, begin on the exact currently
   published signed release. Rehearse legacy stable and opted-in beta
   discovery, with the destination feed absent, incomplete, and ready. A
   missing or invalid feed must leave the installed app usable, report the
   check accurately, and never start a download or executable.
3. Rehearse one explicitly approved official manual cutover with correctly signed
   new-owner metadata. Verify exact release/version/channel, expected asset
   names, byte lengths and digests and known publisher identity before handing off.
   Exercise install-over and portable fixtures with data and startup sentinels;
   rehearse an official direct install-over for users who miss the bridge.
4. Prove one subsequent normal signed update on the destination feed. Exercise
   a wrong-owner release, mismatched asset and invalid signature, stale/replayed
   sequence, cancellation, and missing metadata. Keep current authentication
   and checkpoint protections; never embed GitHub credentials or bypass signing.
5. Only then stage DegenHub's own cutover and retest detected installed apps,
   ordinary and exact quiet updater eligibility, runtime proof, and DegenHub
   self-update even when the old GitHub link redirects. Require recorded signed
   feed checks and explicit publishing approval before switching any production URL.

Status for this pass: release authentication fixture checks are not an actual
signed-out Windows migration. Neither the production feed, the curated catalog,
nor a repository has moved.
