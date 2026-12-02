# Milestone 0.16 — Monitor profiles and display recovery

Tabs remain deferred. Profiles link an existing named saved layout to an exact monitor setup.

## Link a profile

1. Arrange your Pens and Folder Portals, including hidden/folded state and item sizes.
2. Choose **Layout → Save current layout…** and give it a name, such as Laptop or Docked.
3. Open **Layout → Monitor profiles…** (also available in the tray).
4. Select a saved layout for the current setup and choose **Link selected layout to this setup**.

One link is stored per setup. Linking another layout replaces that setup's association; other profiles remain unchanged. The manager can remove any link, including links to deleted layouts. Removing a link does not delete the saved layout or containers. Renaming a layout keeps its association through its stable ID.

## Connecting and disconnecting displays

PennCraft samples display information once per second and waits for two matching samples. It defers changes during item operations, drag/resize, layout transactions and dialogs. A pending stable change is processed when those operations finish.

On startup or a settled setup change:
- Containers with inaccessible headers are moved onto a connected monitor. Oversized windows are reduced to fit where possible, retaining manual minimum sizes.
- Hidden containers remain hidden; folded state, item size, contents and folder connections are preserved.
- If a linked layout exists and the current presentation differs, PennCraft asks before restoring it. No is the default.
- A matching presentation needs no prompt. A declined offer is not repeated until the setup leaves and returns, or the app restarts.

**Recover Pens to screen** in Layout/tray menus retries accessibility recovery on demand. Recovery uses the presentation journal and clears obsolete layout Undo. Confirmed profile restoration uses the existing saved-layout transaction and its session Undo.

Saved arrangements are never overwritten automatically. To update a profile, save a new layout and link it. Newly created containers remain outside an older saved layout; deleted ones are skipped. An orphaned link is reported in status/the manager, not used to recreate containers.

## Matching and limits

A setup includes Windows display device names, positions, resolutions, work areas and DPI scaling. This retains the existing saved-layout fingerprint. Different ports, device numbering or taskbar/work-area changes may need a separate link; hardware/EDID identity and automatic profile switching are future work.

Recovery considers the draggable header/menu, so intentionally tall windows with reachable headers stay in place. Folded containers retain expanded height. On a work area smaller than the supported minimum, recovery anchors the minimum-sized window at the top-left as a best effort; some edges may remain outside the work area. Windows can overlap after recovery.

Profiles live in %LOCALAPPDATA%/PennCraft/monitor-profiles.json. Malformed or unreadable records are retained and reported. Accessibility recovery runs before profile catalog loading, so an invalid profile catalog does not suppress a recovery attempt. A failed transaction can require restart recovery. Windows display-query failures are retried; no Explorer settings or file memberships are changed.

## Validation

Automated tests cover exact fingerprint compatibility, DPI/work-area changes, debounce and busy deferral, binding replacement/persistence, corrupt and locked stores, negative coordinates, disconnected/oversized/tiny screens, hidden/folded state, and real Pen/Portal recovery and manager actions. Published-app smoke checks include a temporary profile and recovery.

Manual Windows 11 checks:
- Link layouts for laptop-only and docked setups; disconnect/reconnect and accept/decline the offer.
- Keep a hidden and folded Pen on a disappearing monitor; confirm it remains hidden and is reachable when shown.
- Change resolution, scaling and taskbar/work area; check recovery and exact profile matching.
- Change displays during a drag, file move and open dialog; confirm deferred processing and stale-selection rejection.
- Restart each setup, rename/delete linked layouts, and try explicit recovery.
- Verify Win+D, application-window ordering, Explorer restarts and actual mixed-DPI monitors. Synthetic tests do not emulate physical hot-plugging.
