# MediRoute Master Package Notes

This package contains the C#/.NET solution as the editable master project, plus an untouched copy of the original `MediRoute v3.rar` under `original-backup/` so the original archive is not lost.

Open the `MediRoute` folder containing `MediRoute.sln` in VS Code or Visual Studio. Do not open the `original-backup` archive as the working solution.

The working solution preserves the existing Engine, Services, Tests, Web, docs, tools, map data, local map assets, and project configuration. Additional documentation has been added under `MediRoute/docs/`.

The master package is not certified bug-free. The preparation environment did not contain the .NET SDK, so final restore/build/test and browser verification must be run on Windows using the included `verify.ps1` script. See `MediRoute/docs/FINAL_ACCEPTANCE_CHECKLIST.md` for the required checks and known deviations.
