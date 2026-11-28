# ModularBlazor.Module.NewsRoom

English | [العربية](README.ar.md)

NewsRoom is a runtime module of the [ModularBlazor](https://github.com/soft-square-net/ModularBlazor.Platform) platform:
members propose stories, moderators of their organization unit decide on them, and an approved proposal becomes post
projects. It is built on platform **1.0.0-preview.8**, in [Ardalis Clean Architecture](https://github.com/ardalis/CleanArchitecture)
layers, for PostgreSQL, SQL Server, MySQL and Oracle, in English and Arabic.

**What is here now:** proposals, the moderator's decision, and post projects up to publication, with the API the
workflow service uses. Workflow bindings and routing, and the full client, come in later pull requests.

## Proposals

A proposal belongs to an Organization unit. Its form is the DynamicFields field `proposal.default` (see
[The proposal form](#the-proposal-form)); next to the form values it keeps suggested Content category ids (at most 20;
they are not checked against Content yet).

```
Draft ──submit──► Submitted ──► Approved    (moderator, final: one or more post projects)
                      │  ├────► Cancelled   (moderator, final)
                      │  └────► Returned    (moderator, with a note)
                      ◄──────submit─────── Returned
```

- The **author** edits and submits while the proposal is `Draft` or `Returned`, and may delete a `Draft`. An author
  cannot withdraw a submitted proposal.
- Only a **moderator** moves a proposal out of `Submitted`.
- A draft is visible to its author only. A proposal the caller may not see answers **404**.
- Every change carries the `version` the caller read: **409** when it changed since.

| Method and route (under `/api/newsroom`) | Permission | What it does |
| --- | --- | --- |
| `GET /proposals/mine?state=&page=&pageSize=` | `newsroom.propose` | The caller's proposals, newest first |
| `GET /proposals/queue?state=&unitId=&page=&pageSize=` | `newsroom.moderate` | The queue of the units the caller moderates (default `Submitted`), oldest first |
| `GET /proposals/{id}` | `newsroom.propose`, `newsroom.moderate` or `newsroom.workflow` | One proposal with its values |
| `POST /proposals` `{ unitId, values, suggestedCategories }` | `newsroom.propose` | A new draft: 201 |
| `PUT /proposals/{id}` `{ version, unitId, values, suggestedCategories }` | `newsroom.propose` | The author's edit |
| `DELETE /proposals/{id}?version=` | `newsroom.propose` | The author deletes a draft |
| `POST /proposals/{id}/submit` `{ version }` | `newsroom.propose` | Check against the form, then submit |
| `POST /proposals/{id}/return` `{ version, note }` | `newsroom.moderate` | Back to the author; the note is required |
| `POST /proposals/{id}/cancel` `{ version, note }` | `newsroom.moderate` | Refused for good; the note is optional |
| `POST /proposals/{id}/approve` `{ version, note, projects }` | `newsroom.moderate` | Approve into [post projects](#post-projects) |

A draft may be incomplete. **Submit** can answer:

| Status | When |
| --- | --- |
| 422, with `problems: [{ path, message }]` | The values do not match `proposal.default`, or there is no `title` (NewsRoom always needs one) |
| 409 | The tenant has no published `proposal.default`, or the proposal is not `Draft` or `Returned` |
| 503 | DynamicFields cannot be reached, refuses the call or does not answer properly. **Nothing is submitted unchecked** |

Creating a proposal, or moving it to another unit, reads the unit from Organization: **400** for a unit the tenant does
not have, **503** when Organization cannot answer.

## Post projects

Approving makes one **post project** for each post the story becomes:
`projects: [{ postKind, sectionId, categories }]`, 1 to `NewsRoom:MaxProjectsPerApproval` lines. `postKind` is a
published DynamicFields root post field (such as `post.news`), `sectionId` an Organization unit of type `section`, and
`categories` Content category ids of one press, the primary one first (left out: the proposal's suggested categories). A
bad choice answers **400** naming the field, and a service that cannot answer **503**; nothing is saved either way.
Whether the Section serves the categories is not checked here: the workflow checks it.

The approved proposal, its projects and their events are **one save**. Each draft post is made in Content right after.
The answer is `{ proposal, projects }`.

### The draft post

Content makes the post as the **moderator**, who therefore needs Content's author permission in those categories. It
gets the kind, the categories and the proposal's title (also as the kind's `headline`). The proposal's `image` and `body`
are copied where the kind has a value of the same key and type; a body the kind cannot hold goes to Content's plain body
text, without its HTML. NewsRoom **never sets the post's unit**: the workflow service does.

A draft that cannot be made does not undo the approval. The project stays `Approved` without a post, `draftError` says
why, and a moderator repeats it with `POST /projects/{id}/draft`. Repeating is safe:

- the request is saved on the project before Content is called, so two requests do not run together
  (`NewsRoom:DraftLeaseSeconds`);
- Content's create call takes no idempotency key, so when an answer was lost (`draftPending`), the same moderator's
  retry first looks among their drafts for a post of the same kind, title and categories made since then that no
  project has, and takes it over;
- another moderator cannot see those drafts. They can go ahead only with `abandonEarlier: true`, after checking in
  Content that no post was made.

Two limits: a draft the same moderator made by hand in that time, identical in all of these, would be taken over; and a
Content call still running after the lease could make a second post.

### States

```
Approved        -> InProduction (needs the draft post) | NeedsModeration | Killed
InProduction    -> ReadyForDesk | NeedsModeration | Killed
ReadyForDesk    -> InProduction | Scheduled | Published | NeedsModeration | Killed
Scheduled       -> Published | NeedsModeration | Killed
NeedsModeration -> Approved (the moderator's fix) | Killed
Published, Killed: final
```

- The **workflow service** reports `InProduction`, `NeedsModeration` (with a reason), `ReadyForDesk`, `Scheduled` and
  `Published`. Each report names the `approvalNumber` it is about, so a late one about an earlier approval answers 409.
  Reporting the current state again answers 200 and changes nothing.
- A **moderator** (`newsroom.moderate` on the proposal's unit) fixes the categories, Section or kind in
  `NeedsModeration`, which approves the project again with the next `approvalNumber`. A project without its draft post
  can be corrected too. The kind cannot change once the post exists. New categories are first set on the post in
  Content; Content refuses them while the post's unit does not serve them, so the workflow clears the unit when it asks
  for moderation.
- A moderator **kills** a project, with a reason, any time before it is published. The post stays in Content. Killing a
  `Scheduled` project does **not** cancel Content's schedule (Content has no call for that): unschedule or unpublish it
  there.
- NewsRoom follows Content: a published post makes its project `Published`, a scheduled one `Scheduled` (from
  `InProduction` or `ReadyForDesk`), and changed categories are copied to the project without changing its state.

A project is read by the moderators of its proposal's unit, the workflow, holders of `newsroom.projects` on its Section
or proposal unit, and the proposal's author. For anyone else it answers **404**.

| Method and route (under `/api/newsroom`) | Permission | What it does |
| --- | --- | --- |
| `GET /projects?state=&proposalId=&postId=&unitId=&page=&pageSize=` | any signed-in user | The projects the caller may see, newest first |
| `GET /projects/{id}` | any signed-in user who may see it | One project |
| `GET /projects/{id}/proposal` | any signed-in user who may see it | The proposal it came from, with its values |
| `POST /projects/{id}/state` `{ state, approvalNumber, reason }` | `newsroom.workflow` | The workflow's report |
| `POST /projects/{id}/fix` `{ version, postKind, sectionId, categories, note }` | `newsroom.moderate` | Correct it; what is left out stays |
| `POST /projects/{id}/kill` `{ version, reason }` | `newsroom.moderate` | Stop it for good |
| `POST /projects/{id}/draft` `{ version, abandonEarlier }` | `newsroom.moderate` | Make the missing draft post (200 if it exists) |

## Permissions

| Permission | For |
| --- | --- |
| `newsroom.propose` | Writing and submitting proposals |
| `newsroom.moderate` | Approving, returning and cancelling proposals; fixing and killing projects |
| `newsroom.projects` | Following post projects |
| `newsroom.workflow` | The workflow service: reading projects and their proposals (never drafts), reporting project states |
| `newsroom.manage` | Workflow bindings and routing rules (not used yet) |

A grant is tenant-wide or on a unit scope (`unit:{id}`), which covers the unit and every unit below it. The endpoints
require the permission in some scope (the project reads need only a signed-in user); the use cases check it on the
proposal's or the project's unit. Grant the workflow's service account `newsroom.workflow` tenant-wide. When
Organization moves a unit (`org.unit-moved.v1`), the stored unit paths follow.

## The proposal form

DynamicFields has no built-in `proposal.default` field (its starter fields are the `block.*` and `post.*` ones), so
**each tenant creates it once**. Until then, submitting answers 409.

[docs/proposal.default.json](docs/proposal.default.json) is the recommended definition: `title` (text, required),
`image` (asset, images) and `body` (rich text). Create it in the DynamicFields field builder, or send the file as the
body of `POST /api/dynamicfields/fields`, then publish version 1
(`POST /api/dynamicfields/fields/proposal.default/publish` with `{ "version": 1 }`). Both need `dynamicfields.manage`.

- Keep it a **non-root** field. A root field is a kind of post.
- Add any values you need. Keep the key `title`: NewsRoom copies it for lists and events.
- A submission is checked against the **newest published** version, and the proposal records which one (`formVersion`).

## Calls to other modules

| Setting | Meaning |
| --- | --- |
| `NewsRoom:ApiBaseUrl` | The gateway's address, for DynamicFields (`/api/dynamicfields`), Organization (`/api/organization/local/units`) and Content (`/api/content`). Empty by default: creating, submitting and approving answer 503 |
| `NewsRoom:MaxPageSize` | The largest page a list returns (default 100) |
| `NewsRoom:MaxProjectsPerApproval` | The most posts one approval makes (default 10) |
| `NewsRoom:SectionTypeKey` | The Organization unit type a project's unit must have (default `section`; empty: any unit) |
| `NewsRoom:DraftLeaseSeconds` | How long a request for a draft post counts as under way (default 90; keep it above the 30 seconds a call to Content may take) |

The calls carry the caller's access token and tenant, so **authors also need `dynamicfields.read`**, and **moderators
need `dynamicfields.read` and Content's author permission** in the categories they approve. Organization's local unit API
needs only a signed-in user of the tenant. Change settings on the Host Modules page.

## Events

Written to the module's outbox **in the same save** as the change, so a change that is rolled back publishes nothing.
A proposal's events have the subject `proposal:{id}` and the proposal's unit path; a project's have `project:{id}`
(work items: `newsroom:project:{id}`) and its Section's path. The records are in the package
`soft.square.net.NewsRoom.Contracts` ([src/NewsRoom.Contracts](src/NewsRoom.Contracts/ProposalEvents.cs)). The form
values are not in the events. Delivery is at least once, in no promised order.

| Type | When | Data |
| --- | --- | --- |
| `newsroom.proposal-submitted.v1` | Submitted, the first time or again | `ProposalSubmitted` |
| `newsroom.proposal-decided.v1` | Approved, cancelled or returned | `ProposalDecided` |
| `newsroom.project-approved.v1` | Once per project, when it is approved **and has its draft post**: a workflow starts from it | `ProjectApproved` |
| `newsroom.project-reapproved.v1` | A moderator approved it again after `NeedsModeration` | `ProjectApproved` |
| `newsroom.project-state-changed.v1` | Every change of state, the creation included | `ProjectStateChanged` |
| `newsroom.work-item-assigned.v1` | A project got its Section, or another one | the platform's `WorkItemAssigned` |
| `newsroom.work-item-state-changed.v1` | A project's state changed (not at creation) | the platform's `WorkItemStateChanged` |

A project's work item is `WorkItemRef("newsroom", "project", id)`, assigned to its Section.

NewsRoom subscribes to `org.unit-moved.v1`, `content.post-state-changed.v1` and `content.post-categories-changed.v1`.

## Client

The **NewsRoom** menu opens **My proposals** (`/newsroom`): the caller's proposals with their state, in English or
Arabic. Writing, submitting, the moderation queue and the projects have no pages yet; use the API.

## Layout

```
src/NewsRoom.Contracts/                       the public contract: the newsroom.* event records (a NuGet package)
src/WebApi.Modules.NewsRoom.Core/             the Proposal and PostProject aggregates, their domain events and specifications
src/WebApi.Modules.NewsRoom.UseCases/         commands, queries and handlers; permissions, settings, the outbox and inbox handlers
src/WebApi.Modules.NewsRoom.Infrastructure/   NewsRoomDbContext, migrations per engine, the DynamicFields, Organization and Content clients
src/WebApi.Modules.NewsRoom.Web/              entry assembly: manifest, route table, one endpoint class per route
src/openapi/newsroom.json                     the OpenAPI document, exported from Web
src/WebApi.Modules.NewsRoom.Client/           typed API client generated by NSwag: a hidden client module
src/Module.NewsRoom/                          Blazor client module (pages, i18n/ar.json)
tests/         UnitTests, IntegrationTests (SQLite, fake gateway), MigrationTests (the four engines in Docker), Module.NewsRoom.Tests
playground/    Aspire AppHost: the platform (from a Platform checkout) with this module
docs/          clean-architecture.md, proposal.default.json
```

The module id, route prefix and database schema are `newsroom`.

## Building

```powershell
dotnet build ModularBlazor.Module.NewsRoom.slnx -c Release
```

```powershell
dotnet test ModularBlazor.Module.NewsRoom.slnx -c Release
```

The platform and service packages come from the soft-square-net GitHub Packages feed, which needs a token even for
public packages: a personal access token (classic) with `read:packages`, in the environment as `GITHUB_PACKAGES_TOKEN`
(`NuGet.Config` reads it). The platform version is pinned in `global.json` and `tests/Directory.Build.props`. The
migration tests need Docker; without it they are skipped.

In CI the workflow's token must be allowed to read each package, or the repository needs a `PACKAGES_TOKEN` secret.

From a checkout of ModularBlazor.Platform, add a migration for every engine after a model change:

```powershell
./src/WebApi/scripts/Add-Migration.ps1 -Project <this repo>/src/WebApi.Modules.NewsRoom.Infrastructure -Name <Name> -MigrationsDir Data/Migrations -Namespace soft.square.net.WebApi.Modules.NewsRoom.Infrastructure.Data.Migrations
```

After an endpoint change, export the OpenAPI document again; the next build of the API client regenerates it. Commit both:

```powershell
./src/WebApi/scripts/Export-ModuleOpenApi.ps1 -Project <this repo>/src/WebApi.Modules.NewsRoom.Web -ModuleId newsroom -Output <this repo>/src/openapi/newsroom.json
```

`NewsRoom.Contracts` has its own version, in its project file. A tag `v<that version>` publishes the package
(`.github/workflows/packages.yml`).

## Installing

Zip the build output of `WebApi.Modules.NewsRoom.Web` (`bin/<Configuration>/net10.0`), upload it on the Host Modules
page as a platform admin, activate it, and set `NewsRoom:ApiBaseUrl`. Then upload the client parts on the Client
Modules page, the API client first: `soft.square.net.WebApi.Modules.NewsRoom.Client.dll`, then
`soft.square.net.Module.NewsRoom.dll`.

## Developing

`playground/` is an Aspire AppHost: PostgreSQL, the identity service, one WebApi and the Blazor client, with this
module in it. It builds the platform from source, from a ModularBlazor.Platform checkout next to this repo (another
location: `--property:PlatformRoot=<path>/`). It uses the platform lab's ports (identity 5090, API 5080, client 5070),
so stop the lab and any other playground first.

```powershell
dotnet run --project playground --launch-profile dev
```

The `dev` profile loads the module from its build output; `install` starts without it, so you can upload
`playground/out/newsroom.zip` and `playground/out/client/` as in production. The playground grants `newsroom.*` to
`acme-admin@modular.local` and `newsroom.propose` to `editor@modular.local` in tenant `acme`, and points
`NewsRoom:ApiBaseUrl` at its WebApi.

The playground does **not** include DynamicFields, Organization or Content. Install the first two to create and submit
proposals, and Content as well to approve them.

## Branches

Trunk-based: `main` always builds an installable module; changes arrive by pull request; a release is a tag.
