# Milestone 0.17 — Settings, item sorting and live Recycle Bin

## Opening PennCraft and Settings

Opening the app again requests Settings in the running copy instead of showing a lock error. The workspace still has one exclusive file lease. A leftover instance.lock file after a crash does not prevent restarting. Real permission/disk failures show the settings path and diagnostic details. If an older running copy cannot accept the request, use its tray icon and exit it before launching the updated app.

Settings is shared by all containers. Open **Settings…** in any Pen/Folder Portal hamburger or background menu, the tray menu, or by double-clicking the tray icon. Reopening the executable also opens Settings. Activation is deferred during operations and other dialogs; it does not unhide Pens.

- **Start PennCraft when Windows starts** is off by default. Explicit Apply registers this copy for the current Windows account at sign-in, without administrator privileges. It uses only PennCraft's HKCU Run entry. Windows Startup Apps may disable it.
- **Desktop rectangle creation** uses the existing workspace preference and remains available in the tray.
- Appearance, folding, item size and sort order stay in each container's menu because those settings belong to that Pen.

Portable copies must stay in a permanent folder. After moving one, reopen Settings and Apply with startup enabled to update its path. Invalid/overlong executable paths and denied registry writes are reported. Uninstall removes startup only when its command points to the copy being uninstalled; it retains settings and managed files.

## Sorting

Choose **Sort by → Name, Type, Size or Date modified** in each container. The choice and direction survive restart. Name/Type initially ascend; Size starts largest first and Date modified newest first. **Descending** reverses the chosen key. **Original order** returns an ordinary Pen to membership order, or a Portal to its existing folder-name order.

Folders stay first in either direction. Size means file bytes, without recursive folder totals. Unknown size/time values (including Recycle Bin) follow known metadata within their group. Type uses the extension; ties use displayed name and path. Sorting changes only the view, preserving file locations, membership, selection and drag identities.

Metadata is read off the UI thread. Reads are coalesced and the view refreshes about every two seconds while idle; slow or unavailable providers can delay results. Stale snapshots are discarded after membership/sort changes or during drag/menu/file operations. New and externally modified items follow the selected order on refresh.

## Recycle Bin

A Pen containing Recycle Bin re-queries the current user's all-volume bin state about every two seconds while idle and requests Windows' standard empty/full system icon. The initial icon uses the same query. Query failures retain the last successful icon and are logged. No bin contents are changed; custom user-assigned Recycle Bin artwork is not mirrored.

## Verification

Automated tests cover duplicate leases/activation/startup races, stale lock files, startup quoting/relocation/disable/failure, metadata ordering and unavailable values, persistent per-container sorting, Pen/Portal view refresh, failed settings writes and menu integration. Packaged smoke tests include sorting and an isolated lease; disposable CI verifies installer startup cleanup and preservation of a portable copy's entry.

Manual Windows 11 acceptance:
- Exit the older app using its tray menu, launch the updated copy twice, and confirm one running instance and one Settings window.
- Open Settings from the tray and multiple Pens; Apply startup, sign out/in, then disable it and repeat. Check Windows Startup Apps if disabled there.
- Move a portable copy and update startup with Apply; test a denied startup write.
- Sort different Pens/Portals independently, add/rename/modify items, restart, and verify each choice and direction. Test dragging and context menus while refreshes occur.
- With Recycle Bin in a Pen, recycle a disposable file, then empty the bin through Windows; verify the icon changes after an idle refresh. Real recycle/empty operations are manual and were not performed against user data.

Tabs remain deferred. No release is published by this change.
