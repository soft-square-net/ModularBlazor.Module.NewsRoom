# NewsRoom walkthrough demo

A local, step-by-step live test of the newsroom with fictional data (Harbor City News). Development use only.

```powershell
powershell -ExecutionPolicy Bypass -File .\demo.ps1 start
```

| Command | What it does |
| --- | --- |
| `demo.ps1 start` | Starts the platform. The first run also builds, installs the modules and seeds the data |
| `demo.ps1 shift` | Puts the team on duty again. Run it on the day of a demo: a shift lasts at most 24 hours |
| `demo.ps1 stop` | Stops the platform. The data stays |
| `demo.ps1 reset -Force` | Deletes the demo data, so that the next `start` seeds from nothing |

`-ReposRoot <folder>` names the folder that holds `Platform` and the `Module.*` repositories side by side. By default
it is the folder that holds this repository. `start` prints the accounts and writes `demo-links.html`.

The requirements, the walkthrough and the known issues are in the platform docs, **Tutorials > Walkthrough Step by step
a live test for Newsroom** (`Platform/docs/astro-modular-blazor-docs/curved-chasm/src/content/docs/tutorials/newsroom-walkthrough.md`).
