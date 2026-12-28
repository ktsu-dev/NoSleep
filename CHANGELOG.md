## v1.2.8-pre.1 (prerelease)

Changes since v1.2.7:

- Bump ktsu.Sdk and 9 others (dependabot[bot])
- Bump Polyfill from 12.1.0 to 12.2.0 (dependabot[bot])

## v1.2.7 (patch)

Changes since v1.2.6:

- Keep Main's blocker and controller creation as they were (Claude)
- Test the Keep display row's wording on and off Linux (Claude)
- Cover the Keep display row and the interface's default display support (Claude)
- Stop claiming the display is kept awake where it cannot be [patch] (Claude)
- Merge main into fix/49-system-only-gnome-session (Claude)
- Ask gnome-session for idle only when the display is wanted [patch] (Claude)

## v1.2.7-pre.1 (prerelease)

Changes since v1.2.6:

- Bump the ktsu group with 9 updates (dependabot[bot])

## v1.2.6 (patch)

Changes since v1.2.5:

- Keep a remembered "Keep awake: off" off at launch [patch] (Claude)
- Keep the logind lock when only the GNOME display hold fails [patch] (Claude)

## v1.2.6-pre.1 (prerelease)

Changes since v1.2.5:

- Bump Polyfill from 12.0.0 to 12.1.0 (dependabot[bot])

## v1.2.5 (patch)

Changes since v1.2.4:

- Report the systemd-inhibit failure when the gnome-session-inhibit fallback fails too [patch] (Claude)

## v1.2.4 (patch)

Changes since v1.2.3:

- [patch] Use systemd-inhibit only where logind runs, and fall back when it fails (Claude)

## v1.2.3 (patch)

Changes since v1.2.2:

- ci: call the shared Update SDKs workflow instead of the inline script (#58) (matt-edmondson)

## v1.2.3-pre.2 (prerelease)

Changes since v1.2.3-pre.1:

- Bump Polyfill from 11.4.5 to 12.0.0 (dependabot[bot])

## v1.2.3-pre.1 (prerelease)

Changes since v1.2.2:

- Bump the ktsu group with 10 updates (dependabot[bot])

## v1.2.2 (patch)

Changes since v1.2.1:

- Run cat under gnome-session-inhibit so the display hold ends with NoSleep (#53) (matt-edmondson)
- Start the Linux inhibitor helper in its own session so a handled Ctrl+C keeps the lock [patch] (#55) (matt-edmondson)

## v1.2.2-pre.2 (prerelease)

Changes since v1.2.2-pre.1:

- Bump MSTest.Sdk from 4.5.2 to 4.5.3 (dependabot[bot])

## v1.2.2-pre.1 (prerelease)

Changes since v1.2.1:

- Bump the ktsu group with 10 updates (dependabot[bot])

## v1.2.1 (patch)

Changes since v1.2.0:

- Bound the stderr drain when an inhibitor helper exits at startup [patch] (#45) (matt-edmondson)
- Ask access(X_OK) whether this process may run a PATH match [patch] (#46) (matt-edmondson)

## v1.2.0 (minor)

Changes since v1.1.0:

- Go inactive when the platform refuses a replacement inhibitor (#48) (matt-edmondson)
- Skip a non-executable PATH match when looking up a helper [patch] (#35) (matt-edmondson)
- Refuse an Acquire that was queued behind Dispose [patch] (#36) (matt-edmondson)
- Read and replace the request under one lock in SetKeepDisplayAwake [minor] (#42) (matt-edmondson)
- Include an inhibitor helper's stderr when it exits immediately [patch] (#40) (matt-edmondson)
- Add CompatibilitySuppressions.xml for the Polyfill 11.4.5 shim drift [patch] (#38) (matt-edmondson)
- Run the concurrent Toggle test with an odd and an even thread count (Claude)
- Decide and apply a Toggle under one lock, so concurrent toggles each flip once [patch] (Claude)

## v1.1.1-pre.3 (prerelease)

Changes since v1.1.1-pre.2:

- Bump Polyfill from 11.4.3 to 11.4.4 (dependabot[bot])
- Bump the ktsu group with 5 updates (dependabot[bot])

## v1.1.1-pre.2 (prerelease)

Changes since v1.1.1-pre.1:

- Bump MSTest.Sdk from 4.4.1 to 4.5.1 (dependabot[bot])
- Bump the ktsu group with 4 updates (dependabot[bot])

## v1.1.1-pre.1 (prerelease)

Changes since v1.1.0:

- Bump Polyfill from 11.4.1 to 11.4.3 (dependabot[bot])
- Bump the ktsu group with 5 updates (dependabot[bot])

## v1.1.0 (major)

- Make every source header match the copyright template (Claude)
- Adopt ktsu.TrayApp and delete what it now owns (Claude)
- [patch] Correct the CLAUDE.md note about the test helper processes (matt-edmondson)
- [patch] Fix ChildProcessHoldTests on macOS: /bin/false is Linux-only (matt-edmondson)
- [minor] Add NoSleep, a cross-platform keep-awake tool with a system tray icon (matt-edmondson)
- Initial commit (matt-edmondson)

