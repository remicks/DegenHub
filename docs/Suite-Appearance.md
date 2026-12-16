# Shared appearance catalog

The application compiles the unmodified shared suite catalog in
`src/DegenHub.Core/SuiteAppearanceCatalog.cs` (SHA-256
`09e9c48b52a3affaa767064c2df84495f9cce3e3fef4bef55c55b7f63db57875`).
The verified suite asset bundle SHA-256 was
`18eebe3363293d14ae415076dbc54daa0c0236353afd0edcd0371463bd4594e6`.

The first 14 bundled families and their notices are unchanged. Five display
families and the four botanical JPGs use the original SimpLoaderVI assets.
The static Inter Regular/Bold resources and OFL notice are from the upstream
[Inter 4.1 release](https://github.com/rsms/inter/releases/tag/v4.1).
Windows font choices use installed system fonts with Segoe UI fallback;
no Windows fonts are redistributed. Setup still uses only its two existing
fixed typefaces.

Appearance preferences accept the previous `Degenerates Gold` label as
`Studio Gold`, with the same visual palette and defaults. The window
previews drafts as you change controls. Save applies the appearance preferences;
Discard restores them without modifying other scopes. Theme art is embedded,
never supplied by a profile, and suppressed when Windows high contrast is active.
