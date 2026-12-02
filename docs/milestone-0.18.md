# Milestone 0.18 — Update checking and assisted installation

Open **Settings → Updates** from any Pen or the tray. Automatic checking defaults on; beta builds include beta releases by default. Apply saves both choices. Check now works even when automatic checking is off.

## Behavior

- The first background check can run after 30 seconds, when the workspace is idle and no dialog is open. Further attempts occur at most once per day, including failures, with the attempt time persisted across restarts. Manual checks bypass that interval.
- Only published releases from sandeepksharma15/PennCraft are considered. Drafts, source tags without releases, CI artifacts and nonmatching versions are excluded. The first 100 release records are searched for the highest compatible stable/beta.N/rc.N version. A beta build does not downgrade to an older stable build when beta releases are disabled.
- A notification offers Settings; Windows notification preferences may suppress it. Release notes are plain text with a link to the full release. Remind me later postpones automatic reminders for one day; Skip this version suppresses that version's reminders. Manual checks can still find it.
- Download update requires a click. The source URL, exact package name, published size and SHA-256 digest are validated. HTTPS redirects are restricted to GitHub asset hosts. Responses, redirect counts and operation time are bounded. Failed/cancelled downloads remove their own partial file and never start installation. Download again permits retrying a missing or altered cached package.
- An installed copy is recognized by its exact folder in PennCraft's current-user uninstall registration. It downloads the installer. Install update asks for confirmation, rechecks the file under a read lease, rejects busy operations and flushes all Pen/workspace settings. PennCraft then closes normally and releases its instance/installer locks before launching interactive setup. Setup offers to launch the updated app; cancellation leaves the previous installation available.
- Portable/development copies download the ZIP. Open download folder verifies it again. Exit PennCraft and extract into a fresh permanent folder. Re-enable startup from the new copy to update its path if needed. No automatic portable replacement is performed.
- Closing Settings does not cancel an explicit download; Cancel does. Exiting the app cancels requests. No update is executed automatically or on a later restart.

## Storage and limits

Update preferences live in %LOCALAPPDATA%/PennCraft/updates.json. Invalid/unreadable settings are retained and the updater is disabled with an explanation; other app features remain available. Restore a known-good settings backup or use the official release page to update manually.

Verified packages are retained in GUID subfolders of %LOCALAPPDATA%/PennCraft/Updates. This is a download cache and can be removed with the app closed. It is separate from the desktop's .PennCraft storage containing real user files.

Checks send standard unauthenticated HTTPS requests to GitHub, including the app version. Workspace data and file paths are not uploaded. Rate limits, offline access, proxies and unavailable assets can prevent a check/download; failures appear in Settings and logs without repeated modal errors.

Packages remain unsigned for this beta. SHA-256 confirms agreement with the published GitHub asset metadata; it is not an independent publisher signature. Code signing, silent installation, automatic ZIP replacement, rollback/downgrade and additional architectures are deferred. No forced process termination or shell settings changes are used.

## Verification

Automated coverage includes numeric prerelease ordering, channels/drafts/downgrades, official package identity/digests, bounded and corrupt downloads, host restrictions, cancellation, lease/tamper checks, daily scheduling/restarts, clock rollback, reminders/skips, corrupt/locked preferences, UI actions and busy/failed-save rejection. Published/portable/installed smoke checks verify updater preferences and package-kind detection in temporary workspaces.

Manual acceptance:
1. Upgrade beta.1 manually to beta.2; beta.1 has no updater. Exit the older process through its tray before installing.
2. Open Settings, Apply automatic/beta choices and Check now. Beta.2 should report up to date until a newer compatible release is published. All releases opens the public release list.
3. With a later published release, check notification/remind/skip behavior and explicit download/cancel/retry. Test offline or denied cache writes.
4. For an installed copy, confirm setup is offered only after download, busy/file-save failures retain the app, setup cancellation preserves the existing installation, and completed installation retains workspace/items.
5. For a portable copy, verify ZIP selection, folder opening and fresh-folder replacement. Check startup points to the chosen new folder.

Full interactive upgrade to a newer published version requires that newer release; fixture tests do not substitute for that acceptance. Tabs remain deferred.
