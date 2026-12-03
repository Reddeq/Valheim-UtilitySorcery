# Cloud release pipeline

## Phase 1 — build only

The workflow **Build and verify Utility Sorcery** runs on pushes to main and the
release-pipeline development branch, pull requests to main, and manual dispatch
once the workflow is on the default branch. It has read-only repository
permissions and no publication credentials.

A Windows hosted runner downloads the public Valheim Dedicated Server (Steam
app 896660) using anonymous SteamCMD, downloads the exact BepInEx and Jotunn
versions declared in manifest.json, and runs package.ps1 (including localization
and framework checks). The bootstrap fails if any referenced DLL is missing.
No game DLLs are committed or uploaded as artifacts. The only published Actions
artifact is the validated mod ZIP with its SHA-256 sidecar.

Open the Actions run, inspect the dependency and build steps, and download
utility-sorcery-package if successful. This is not a public mod release.
The dedicated-server references are an experiment until an actual build and
framework checks pass; in-game behavior must still be checked separately.
SteamCMD currently resolves the latest public dedicated server, not a pinned
game depot; the mod dependencies are version-pinned. No game cache is used yet.

## Phase 2 — planned, not enabled

After a successful hosted build, add a manual release workflow restricted to
main, dry-run by default, with separate publishing jobs consuming the exact
same archive. Verify GitHub Releases, Thunderstore, Hexium and the official
Nexus Mods upload integration before enabling live publication. Preserve the
existing local DPAPI publishing path. Check remote versions and archive identity
before retries; do not overwrite existing versions.

Planned repository secrets: THUNDERSTORE_TOKEN, HEXIUM_TOKEN,
NEXUSMODS_API_KEY, optional DISCORD_WEBHOOK_URL. Nexus file identifiers are
non-secret configuration and must be confirmed against its upload API.
No secrets are required by the build-only workflow.
