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

## Phase 2 — manual publication

The workflow **Publish Utility Sorcery** reuses the tested build workflow,
downloads its single validated ZIP and verifies its SHA-256 independently in
every destination job. Version-specific notes are read from the archive itself.
The development branch has an automatic dry run on changes to the release
workflow or its validation scripts; there is no publication on push.

### Configuration (repository level)

Secrets: THUNDERSTORE_TOKEN, HEXIUM_TOKEN, NEXUSMODS_API_KEY, and
DISCORD_WEBHOOK_URL (needed if Discord is selected).

Variables: NEXUSMODS_MOD_ID (Valheim page ID 5088, or the corresponding global
API v3 ID) and NEXUSMODS_FILE_ID (the API v3 mod file ID, not an individual
file version ID). The workflow resolves the global mod ID and verifies that the
file belongs to the correct page via the read-only v3 API. No additional
GitHub token is required.

### Run

1. Merge the reviewed release pipeline into main. Bump all three version
   declarations, add a matching changelog section, and test the mod in game.
2. In Actions, open **Publish Utility Sorcery**, choose main and Run workflow.
3. Leave Dry run checked for a test: build, package, checksum, release notes,
   read-only Thunderstore and Nexus checks, Hexium category lookup and secret
   presence check, and local Discord URL format validation. No ZIP is sent to
   the stores, no GitHub release is created, and no Discord message is posted.
4. For a live release, uncheck Dry run, enter the exact manifest version in
   confirm_version, select destinations and start. Real publication is allowed
   only via manual dispatch from main. The Hexium authentication preflight
   uses its existing validation-only empty request (expected HTTP 400).
   GitHub Releases, Thunderstore, Hexium and Nexus publish independently.
   Discord runs only when every selected destination succeeds or Hexium has
   explicitly accepted the archive pending manual validation. The embed always
   links to the Hexium mod page when Hexium is selected; moderation status
   remains internal to logs and receipts. Validate the version manually in
   Hexium. A pending receipt is not a public download verification.
5. The Nexus action is pinned to commit
   63b8e77630af2d367f4c5bb27a5f5f926485d427, with the current mod file as main
   and primary for mod managers. Prior file versions are deliberately not
   archived automatically. Nexus security scanning can delay public availability.
   Hexium may repack the ZIP; the existing publisher compares its entries and
   permits only the known BepInEx dependency normalization.

### Failures and retries

Publishing across separate services cannot be atomic. Never rerun all jobs
blindly or rebuild a partially published version. Inspect the failed job and
the corresponding website first. For Thunderstore/Hexium, the existing
publisher records receipts, verifies the remote archive, and refuses uncertain
submissions; receipts are saved per destination and attempt. An accepted but
hidden/unreadable Hexium version records pending_validation and never uploads
again when that receipt is restored. A later readable version is verified
against the original ZIP. A failed-job
rerun restores the earlier receipt and uses the original package artifact.
Missing receipts cause a conservative stop. Nexus's official Action creates
the file and changelog in separate requests, so it blocks blind reruns and
existing versions; resolve partial uploads/changelogs manually. GitHub does
not overwrite existing releases. Discord reruns are blocked to prevent
duplicate announcements. If recovery requires a different ZIP, use a new
version or manually recover with the original downloaded artifact.

Dry-run validation does not prove that the stores accept the actual uploaded
file or that a Discord message can be sent. Live upload verification is
deferred until the first explicitly authorized new release. Local DPAPI
publishing remains unchanged unless -UseEnvironmentCredentials is passed.
