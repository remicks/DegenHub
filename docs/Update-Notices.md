# In-app update notices

Checked newer versions for detected applications appear in one in-app banner. Manual and saved opt-in scheduled checks share the same state. No extra requests, package downloads, desktop notifications or permissions are introduced. Only successful per-app metadata results can supply a notice. Skipped releases and apps no longer detected are excluded.

Review updates opens the Updates page and clears search/filter restrictions. It does not dismiss anything or run an installer. Dismiss notice saves the exact displayed versions; those updates remain available in the catalog and tray count. Repeated checks and a later hub session suppress the dismissed versions after fresh metadata is checked. A different version produces a new notice. The same version across stable/beta channels shares dismissal state.

Dismissal stores at most one canonical version per curated app using the bounded atomic preferences store. No release text, URL or executable instructions are stored. It saves only this change to the last saved settings; appearance/channel/scheduling previews remain unsaved. Settings, skip and dismissal writes share a gate. A write failure leaves notices unread. A version arriving while dismissal is being saved remains unread.

These are in-app notices; the hub does not ask Windows to display a toast or wake a hidden window. Existing optional tray counts still show available updates independently of dismissal. Automated fixture and rendered UI checks cover behavior without changing real installed apps or user settings.
