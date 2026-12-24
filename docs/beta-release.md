# Client releases

The `GraveyardKeepelago release` workflow (in `beta-release.yml`) supports stable
`vX.Y.Z` and prerelease tags such as `vX.Y.Z-beta.N` and `vX.Y.Z-rc.N`. Builds start
locally because they require game assemblies. GitHub verifies the DLL and updates
the release **draft**. It never publishes it automatically.

Prerequisites: the .NET SDK from `global.json`, Windows PowerShell, Git, an
authenticated GitHub CLI (`gh auth login`), Python 3.10+ for formatting, and a local
Graveyard Keeper installation with BepInEx 5.x x64.

## Prepare a version

1. Update both the project `Version` and `PluginInfo.PLUGIN_VERSION` if the numeric
   version changes. `v0.0.2` and `v0.0.2-beta.1` both require numeric `0.0.2`.
2. Add `.github/release-notes/<tag>.json`, for example:

   ```json
   {
     "minimum_ap_version": "0.6.8",
     "features": ["A new feature players can use."],
     "fixes": ["A problem that no longer occurs."]
   }
   ```

   Keep bullets brief and player-facing: at most five per list, single-line,
   at most 240 characters each. Use `[]` or omit an empty list; its heading is
   omitted as well. A missing version file fails instead of reusing old notes.
   `minimum_ap_version` is this client's explicit Archipelago requirement.
   The data version is always read from the shared manifest, never this JSON.
3. Initialize shared data (`git submodule update --init`) and commit/push the
   release changes, including the workflow, notes and submodule pointer. The tree
   and submodule must be clean. The counterpart APWorld must support the same
   **data version**; a new APWorld release is not required for every client release.
4. Tag and push the intended commit, then promptly run the local preparation:

   ```powershell
   git tag -a v0.0.2-beta.1 -m "GraveyardKeepelago beta"
   git push origin v0.0.2-beta.1
   .\scripts\prepare-beta-release.ps1 -Tag v0.0.2-beta.1 -GameDirectory 'C:\Games\Graveyard Keeper'
   ```

   If `python` is not the desired interpreter, pass `-Python 'C:\path\to\python.exe'`.
   The tag must contain the release scripts and notes. Existing older tags are
   not moved or retrofitted. Put the workflow on the default branch to expose its
   manual-run button; manual runs accept an existing `tag` and always check it out.

The local script generates the approved description, runs Release tests, packages
one DLL and checks it against the installed game. Only then does it create a draft
and upload **only `GraveyardKeepelago.dll`**. The tag-triggered workflow waits up to
ten minutes for this upload; rerun it after the upload if it timed out.

## Generated notes and verification

A testing warning appears first for prereleases only. It restricts use to your
own test multiworlds or sessions where the host and all players agreed to test.
Then come Features and Fixes (each omitted when empty), Downloads and setup, and
Compatibility. The data version is displayed once; release version numbers may
be different as long as both components support the same data version. The title
is set only in GitHub's title field. There is no Validation section.

Stable tags produce no testing warning and no prerelease flag. Every release
still remains a draft until manually published. Reruns regenerate its description
from the version JSON, so keep intended edits there.

The hosted workflow checks the DLL's assembly version and **embedded Git commit**
against the tag, verifies merged dependencies and compares all embedded runtime
JSON bytes with the tagged shared data. These are consistency checks; it does not
repeat the local game-dependent tests. `build-info.json` stays local and in an
internal Actions artifact (14-day retention); it is never uploaded to the release.
Game and BepInEx binaries are not uploaded either. Existing releases/assets are
not overwritten; inspect a failed or partial upload before retrying.

Wait for checks, test the downloaded DLL with a compatible APWorld in a fresh seed,
then review and publish the draft. The scripts do not change item/location IDs,
slot data or shared-data versions.

## Regression tests

```powershell
python -m unittest discover -s .github/scripts -p test_release_notes.py
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/test-prepare-beta-release.ps1
```

The execution-policy option applies only to that PowerShell process. Formatter
and orchestration tests require no game or GitHub access. The formatter and its
Python tests are mirrored in the APWorld repository; keep them synchronized.
