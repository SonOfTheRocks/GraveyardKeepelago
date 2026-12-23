# Beta release v0.0.1-beta.1

The client needs proprietary game assemblies to build and to run its tests. The
release starts locally with an installed game and BepInEx 5.x x64. No game DLLs
or BepInEx binaries are uploaded. GitHub Actions verifies the resulting single
DLL and prepares a **draft pre-release**; publication remains manual.

Prerequisites: the .NET SDK from `global.json`, Windows PowerShell, Git, an
authenticated GitHub CLI (`gh auth login`), and the game with BepInEx installed.

1. Commit and push the release workflow, script and all intended client changes.
   Include the workflow on the default branch so the Actions manual-run button
   is available. The release tag must include these files as well.
2. Initialize shared data (`git submodule update --init`) and ensure its commit
   matches the APWorld release. The working tree and submodule must be clean.
3. Tag the intended commit and push it:

   ```powershell
   git tag -a v0.0.1-beta.1 -m "GraveyardKeepelago beta 1"
   git push origin v0.0.1-beta.1
   ```

4. With HEAD still on the tagged commit, run from the repository root:

   ```powershell
   .\scripts\prepare-beta-release.ps1 -GameDirectory 'C:\Games\Graveyard Keeper'
   ```

   Run this promptly after pushing the tag: the tag-triggered workflow waits up
   to ten minutes for the draft assets. This runs the client tests in Release configuration, builds and merges the
   DLL using `package-client.ps1`, and runs `verify-single-dll.ps1` against the
   installed game. Only after these checks pass does it create a GitHub draft,
   upload `GraveyardKeepelago.dll` and `build-info.json`. The tag push already starts the workflow.
   It does not publish the release or overwrite assets. If an upload fails,
   inspect the draft and complete the missing upload manually; do not use a
   different build under the same published tag.
5. Wait for `GraveyardKeepelago beta release` to pass in Actions. It always checks
   out the existing tag, checks the recorded source/data commits and DLL hash,
   verifies assembly metadata and merged dependencies, and compares embedded JSON
   bytes to the tagged shared data. These are consistency checks; the hosted
   workflow does not independently repeat the local game-dependent tests.
6. Compare `shared_data_commit` and `data_version` in both release build-info files.
   Smoke-test both downloaded assets with a fresh seed. Add tested DLC combinations,
   known issues and save/seed compatibility notes, then publish both drafts with
   **Set as a pre-release** enabled.

If the tag-triggered workflow timed out before the upload finished, rerun it
from Actions after uploading both assets. Running the workflow without both assets or
against an already published release fails. Re-running it updates the draft
notes, so add final editorial changes after verification.

The tag is `v0.0.1-beta.1`; project and BepInEx plugin versions remain numeric
`0.0.1`, consistent with APWorld metadata. Later betas need new tags and updated
workflows. The script refuses to reuse an existing release draft automatically.

Run the isolated orchestration regression tests without a game or GitHub access:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/test-prepare-beta-release.ps1
```

The execution-policy option applies only to that process. The workflow runs
these tests as well. They cover operation ordering, dirty trees, mismatched tags,
failing tests/packaging/smoke checks and refusal to overwrite an existing release.
