# reset-check

Offline check of Settings, "Reset to default", and the starter modules a brand-new install
gets (FORK-NOTES.md, "Reset to default and starter modules"). It works on a scratch data folder
in the temp folder, never on `%APPDATA%\VRCFaceTracking`, and it installs nothing.

```
dotnet run --project tools/reset-check -c Release
dotnet run --project tools/reset-check -c Release -- --online
```

It runs four parts and exits with 0 when every check passes:

1. **A reset on a data folder with every kind of module.** One from the registry, one stuck on
   "Please Restart VRCFT", one added from a file, a bare dll, a broken folder and a dependency
   folder. Checked:
   - The dialog's list of modules to install again.
   - That everything moves into a dated backup folder, with a note saying how to go back.
   - That the data folder holds only the install queue afterwards, and the request is gone.
2. **The hard cases:**
   - A module dll in use stays put, but loses its `module.json`.
   - Old backups are pruned to the newest three.
   - Upstream's old `reset` marker counts as a request.
   - A reset that can't make its backup folder fails without throwing and is dropped.
3. **The first start of a new install.** The starter modules are queued only with no settings
   file and no module installed, and only once.
4. **Installing the queue** (`ModuleSetup`) against a fake registry:
   - The normal case: everything installs.
   - The registry can't be reached: the queue stays for the next start.
   - A module that fails, or throws, stays queued.
   - A module the registry no longer has is dropped.
   - A module that's already installed isn't installed again.
   - After a reset, the banner names the backup and what came back.

`--online` also asks the Module Registry whether both starter module ids (Virtual Desktop and
SteamLink VRCFT Module) are still listed.
