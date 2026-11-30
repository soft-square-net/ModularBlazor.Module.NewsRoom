# NewsRoom demo, on site (offline)

**Development only.** This runs the whole walkthrough demo (Akhbar Al-Mahrousa) on our own laptop at the customer's
site, with no network: Docker Desktop is the only thing it needs there. The demo accounts and secrets are made for the
bundle; use them nowhere else, and do not hand the bundle to anyone.

## What is in the bundle

| Item | What it is |
| --- | --- |
| `images.tar` | The identity service, the core API host, the gateway (which also serves the Blazor client and Elsa Studio), PostgreSQL and RabbitMQ |
| `snapshot/` | The seeded data: databases, installed modules, stored files, the identity service's development certificates |
| `compose.yaml`, `.env` | The services, and this bundle's passwords and service secrets |
| `scripts/` | The demo scripts that put the team on duty (`shift`) and unlock the seeded story (`unlock`) |
| `demo-links.html` | Every link of the walkthrough ([WALKTHROUGH.md](../WALKTHROUGH.md)) |

All services share one network namespace, so `http://localhost:<port>` is the same for the browser and the hosts, as
in the Aspire demo: client `5070`, gateway `5080`, identity `5090`. The ports are bound to `127.0.0.1` only.

## Make it (build machine, with the network)

Stop the Aspire demo first (`..\demo.ps1 stop`): both use the same ports. Then:

```powershell
.\make-bundle.ps1                       # writes ..\.data\onsite-bundle
.\make-bundle.ps1 -Out D:\NewsroomOnsite
```

It publishes the hosts, builds the images, starts them empty, installs the modules (`install.ps1`), seeds the demo
(`seed.ps1`), then saves the data snapshot and the images. It takes about fifteen minutes; the bundle is about
0.6 GB. After a failure late in the run, `-Reuse` keeps the images and module builds of the earlier run.

## Run it (on site)

```powershell
powershell -ExecutionPolicy Bypass -File D:\NewsroomOnsite\onsite.ps1 start
```

The first start loads the images and the seeded data (a few minutes), then starts the demo and puts the team on duty.
It ends by printing the demo accounts; open `demo-links.html` and sign in at `http://localhost:5070/login`
(organisation **acme**). Use **Act as** to move between people.

| Command | Does |
| --- | --- |
| `onsite.ps1 start` | Starts the demo and puts the team on duty (a shift lasts at most 24 hours) |
| `onsite.ps1 shift` | Puts the team on duty again |
| `onsite.ps1 unlock` | The tenant admin force-unlocks the seeded locked story |
| `onsite.ps1 stop` | Stops the demo; what was done in it is kept |
| `onsite.ps1 reset -Force` | Throws away what was done and goes back to the seeded data |
| `onsite.ps1 logs` | The last lines each service wrote |

Rehearse once with the network off the day before: `onsite.ps1 reset -Force`, then walk the demo.

## Keep it in step

`compose.yaml` repeats the settings of [AppHost.cs](../AppHost.cs) (environment, connectors' secrets, development
grants, the extra people) and `gateway/appsettings.json` its YARP routes. When AppHost.cs changes, change them too.
