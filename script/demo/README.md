# NewsRoom walkthrough demo

A local, step-by-step live test of the newsroom with fictional data (Akhbar Al-Mahrousa and Mahrousa Sport): NewsRoom,
Organization, Shifts, Content, Elsa workflows with Elsa Studio, ContentDesigner, Storage with its file explorer,
Keywords, Impersonation and Taxonomies.

**For a guided tour, module by module and in business terms, read [WALKTHROUGH.md](WALKTHROUGH.md).** You sign in once
as `acme-admin` and travel between people with **Act as** (Impersonation). The walkthrough below is the shorter check
list of the workflow features.
**Development use only.** It switches on things that are off by default; see [Switches](#switches-this-demo-changes).

```powershell
powershell -ExecutionPolicy Bypass -File .\demo.ps1 start
```

| Command | What it does |
| --- | --- |
| `demo.ps1 start` | Starts the platform. The first run also builds, publishes Elsa Studio, installs the modules and seeds the data |
| `demo.ps1 shift` | Puts the team on duty again and retakes the demo lock. Run it on the day of a demo: a shift lasts at most 24 hours. The new shift ends where the desk's next planned one starts; when someone else's shift holds the desk's time now, the script says so and plans nothing |
| `demo.ps1 shift-scenarios` | Adds the shift testing cases on the Economy and Sport desks: a shift handed over (with an absence and a handover note), a running one (late, left early, still expected), one the clock closes about ten minutes later, and a draft for the next free night from a template. Run again, it checks out its older shifts that have started and adds a fresh set. See [WALKTHROUGH.md](WALKTHROUGH.md#shift-testing-on-the-economy-and-sport-desks) |
| `demo.ps1 unlock` | The tenant admin force-unlocks the seeded locked content, with a reason |
| `demo.ps1 switch-off` / `switch-on` | Turns Content's workflow switch of tenant `acme` off or on |
| `demo.ps1 stop` | Stops the platform. The data stays |
| `demo.ps1 reset -Force` | Deletes the demo data, so that the next `start` seeds from nothing |

`start` prints the accounts and writes `demo-links.html`.

## Requirements

- Windows, the .NET 10 SDK, Docker Desktop, and `GITHUB_PACKAGES_TOKEN` (a classic token with `read:packages`) for the
  module builds.
- `Platform` and these repositories side by side, each on its up-to-date default branch: `Module.Organization`,
  `Module.Shifts`, `Module.DynamicFields`, `Module.Content`, `Module.NewsRoom`, `Module.Storage`,
  `Module.ContentDesigner`, `Module.Site`, `Module.Elsa`, `Module.Keywords` (default branch `master`), `Module.Taxonomies`,
  `Module.Impersonation`. The modules build against the published platform packages; use `Platform` at its latest
  release tag (`v1.0.0-preview.16` when this was written) for the hosts. `-ReposRoot <folder>` names the folder that holds them; by
  default it is the folder that holds this repository.
- The ports of the platform's web client settings (identity 5090, gateway 5080 and 5081, client 5070) free.
- Data from an older demo cannot be upgraded by the script: run `demo.ps1 reset -Force` first. This version keeps its data
  in the Docker volume `newsroomdemo-full-data`; the older `newsroomdemo-data` volume is left alone (remove it yourself
  when you no longer need it).

## People

All sign in to organisation `acme`. `start` prints their passwords.

| Account (`@modular.local`) | Who | Main rights |
| --- | --- | --- |
| `reporter` | Rami Saleh | proposes stories |
| `moderator` | Mona Haddad | approves proposals and chooses the workflow; owns the draft posts |
| `writer` | Wafa Karim | shift role `writer`: writes contents |
| `desk` | Dina Farouk | shift role `desk`: publishes and returns |
| `editor` | Erin Edwards | shift role `editor`: reviews in the classic flow |
| `reviewer` | Rana Aziz | shift role `reviewer`: reviews in the workflows with decisions, and formats rich text on shift (`content.richtext.full`) |
| `manager` | Magdi Nasser | manages the Local News section and its processing time; shift lead |
| `sportlead` | Samir Nabil | manages the Sport desk; `workflow.*`, `newsroom.manage` and `content.return` (to see its posts) **for Mahrousa Sport only** |
| `member` | Maged Adel | nothing: use for "must not see" checks |
| `acme-admin` | Acme Admin | tenant admin; **Act as** any member above (Impersonation) |

The platform administrator `admin@modular.local` is also a tenant admin of `acme`, with the workflow and
ContentDesigner rights, so that one account can try the designers.

## Service clients

Each service signs in as its own client, with a secret that `demo.ps1` makes on this machine
(`.data/secrets.json`). The identity service registers the three connector clients from `Identity:ServiceClients`,
which needs a Platform that has that setting.

| Client | Used by | Rights (`service-grants.ps1`, tenant `acme`) |
| --- | --- | --- |
| `elsa-workflows` | the workflow engine only | `content.unit.assign`, `content.publish`, `shifts.view`, `newsroom.workflow`, `org.read`, `dynamicfields.read` |
| `organization-connector` | Organization's connector | no grants; it is the one entry of `Organization:ServiceClients` |
| `shifts-organization` | Shifts' first fill of its unit cache | no grants: listing the tenant's units needs a signed-in caller only |
| `contentdesigner-service` | ContentDesigner: public pages and the publish gate | `newsroom.projects`, `dynamicfields.read` |
| `webapi-impersonation` | Impersonation: acting tickets from the identity service | none (`Identity:ImpersonationClient`, its secret in `.data/secrets.json`) |

`start` on older demo data makes the missing secrets and adds the missing grants. It takes nothing away: there,
`elsa-workflows` keeps the `newsroom.projects` grant it was seeded with, until you remove it or `reset` the demo.

## What is seeded

| Where | Data |
| --- | --- |
| Presses | **Akhbar Al-Mahrousa** (categories Local, Economy) and **Mahrousa Sport** (Sport). Each category is a Taxonomies term, so the site has its section page (`/en/local`, `/ar/local`) |
| Processing times | Akhbar Al-Mahrousa 2 days, its Local News section 3 days; Mahrousa Sport 12 hours, its Sport desk **1 minute** (to get an overdue task) |
| Post workflows | every press: *Desk flow (classic)*, the default (`newsroom-post` 2). Akhbar Al-Mahrousa: *Newsroom post with decisions*, its default (`newsroom-run-post` 1). Mahrousa Sport: *Sport post with decisions*, its default (`sport-run-post` 1, a copy labelled for that press) |
| Public site | four published stories in English and Arabic, tagged with keywords |
| Keywords | twelve concepts in English and Arabic (places, organizations, a team, an event, topics), with alternate and hidden names (`keywords.json`) |
| ContentDesigner | the stories' designs, and two document templates: *Picture-led story* (default) and *Text-first brief* |
| Files (Storage) | `Files > Newsroom`: *Photo desk* (shared with the writer and the desk), *Press releases* (one file with two versions), *Brand kit*, *Archive > 2025*; *Published pictures* is public |
| Classic flow | five stories: published, scheduled, ready for desk, in review, being written |
| Waiting for moderation | two Akhbar Al-Mahrousa proposals and one Mahrousa Sport proposal |
| Runs with decisions | the four below |

| Run | Story | Where it stands |
| --- | --- | --- |
| `locked` | Old bakery becomes a community kitchen | the writer is writing and **holds the content's lock** |
| `decision` | Tram line extension gets a start date | **open task** for the moderator: *Hand in* |
| `approve` | Clinic opens a weekend vaccination desk | **ready to approve**: an open *Review* task for the reviewer |
| `overdue` | Swim team heads to the regional finals | Mahrousa Sport; its *Hand in* task is **past due** a minute after it is asked |

## Walkthrough

Run `demo.ps1 shift` first if the data is more than a few hours old.

1. **Choose a workflow at approval.** As `moderator`, open a proposal that waits for moderation (`/newsroom/queue`) and pick
   the post kind **Newsroom story**: the workflows are listed for that kind only. For a Local story the
   list offers the classic flow and the Akhbar Al-Mahrousa one, which is preselected. For the Sport proposal it offers the
   classic flow and the Mahrousa Sport one.
2. **Post workflows.** As `acme-admin`, open `/newsroom/admin/workflows`. As `sportlead`, open it again: only Mahrousa
   Sport's entry can be changed.
3. **A decision.** As `moderator`, open **My work** and the *Hand in* task of the tram story. Read what the answer will
   do, then answer. The run gives the post to the reviewer.
4. **Ready to approve.** As `reviewer`, open **My work** and the *Review* task of the clinic story. *Approve* goes on to a
   *Publish* task for the desk (`desk`): publish now, schedule or send back. *Send back* asks for the content again.
5. **Only the person asked may answer.** Copy a task's address and open it as `member`: nothing is shown.
6. **Overdue.** As `moderator`, **My work** shows the swim team's task past its due time. Nothing is reassigned or
   published because a task is late.
7. **Locks.** As `desk`, try to change the bakery story's content: it says who holds the lock and until when. There is
   no unlock button yet, so run `demo.ps1 unlock` (the tenant admin, with a reason; a unit's manager may do it too,
   through `POST /api/content/contents/{id}/lock/force`). `demo.ps1 shift` takes the lock again. Seeded locks last
   8 hours here (30 minutes by default).
8. **Processing times.** A project's page shows its end time: approval time plus the section's time, else the press's.
   There is no settings page yet; the routes are `/api/content/presses/{pressId}/processing-time` and
   `.../sections/{unitId}/processing-time`.
9. **Elsa Studio.** From `demo-links.html`, open the definitions and runs as `acme-admin`, in English and in Arabic
   (right to left; some texts stay English). The shipped workflows are read-only.
10. **The press filter.** Open Studio as `sportlead`: Mahrousa Sport's workflow and the shipped system workflows;
    nothing of Akhbar Al-Mahrousa. The runs list is empty for this account, by design: open a run from its post's
    **Workflow** panel (step 12).
11. **Public site and classic flow.** The links page lists the published stories in both languages, and the five
    classic projects at each stage.
12. **The Workflow panel.** Open a run's post in the ContentDesigner studio and its **Workflow** pane
    (the tram story is `/contentdesigner/studio/{post number from My work}`). Whoever may see the post gets the run's steps
    and due times; the project facts show only to people NewsRoom shows the project to. As `acme-admin`, **Diagram** opens
    Elsa's read-only viewer. As `sportlead`, on the swim team's post, the pane shows the steps and **Diagram** but no
    project facts, and the studio's other panes answer 403: this account has no ContentDesigner right.
13. **The switch (do this last).** `demo.ps1 switch-off` releases every lock and gives the runs' posts back to the
    manual rules; run workflows then wait. `demo.ps1 switch-on` turns it on again.

## Switches this demo changes

| Switch | Default | Here | Note |
| --- | --- | --- | --- |
| `Elsa:PerTenantDatabases` | off | on | each tenant's workflows are in the `elsa` schema of its own database (PostgreSQL only) |
| `Elsa:PressFilter` | off | **on** | to show press users. **Not approved for production:** whole-tenant holders also read more of runs, web request activities are removed, and Elsa does not check that a press user may see the post itself |
| Content's workflow switch (per tenant) | off | **on for `acme` only** | run workflows wait at their first step while it is off |
| `Content:Locks:Timeout` | 30 minutes | 8 hours | so the seeded lock lasts a demo |

## More

The longer tutorial, written before the workflows with decisions, is in the platform docs, **Tutorials > Walkthrough
Step by step a live test for Newsroom**
(`Platform/docs/astro-modular-blazor-docs/curved-chasm/src/content/docs/tutorials/newsroom-walkthrough.md`).
