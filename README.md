# ModularBlazor.Module.NewsRoom

English | [العربية](README.ar.md)

NewsRoom is a runtime module of the [ModularBlazor](https://github.com/soft-square-net/ModularBlazor.Platform) platform:
members propose stories, moderators of their organization unit decide on them, and an approved proposal becomes post
projects. It is built on platform **1.0.0-preview.8**, in [Ardalis Clean Architecture](https://github.com/ardalis/CleanArchitecture)
layers, for PostgreSQL, SQL Server, MySQL and Oracle, in English and Arabic.

**What is here now:** proposals up to the moderator's return or cancel. Approval with post projects, workflow bindings
and routing, and the full client come in later pull requests.

## Proposals

A proposal belongs to an Organization unit. Its form is the DynamicFields field `proposal.default` (see
[The proposal form](#the-proposal-form)); next to the form values it keeps suggested Content category ids (at most 20;
they are not checked against Content yet).

```
Draft ──submit──► Submitted ──► Approved    (the aggregate only: no endpoint until post projects exist)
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
| `GET /proposals/{id}` | `newsroom.propose` or `newsroom.moderate` | One proposal with its values |
| `POST /proposals` `{ unitId, values, suggestedCategories }` | `newsroom.propose` | A new draft: 201 |
| `PUT /proposals/{id}` `{ version, unitId, values, suggestedCategories }` | `newsroom.propose` | The author's edit |
| `DELETE /proposals/{id}?version=` | `newsroom.propose` | The author deletes a draft |
| `POST /proposals/{id}/submit` `{ version }` | `newsroom.propose` | Check against the form, then submit |
| `POST /proposals/{id}/return` `{ version, note }` | `newsroom.moderate` | Back to the author; the note is required |
| `POST /proposals/{id}/cancel` `{ version, note }` | `newsroom.moderate` | Refused for good; the note is optional |

A draft may be incomplete. **Submit** can answer:

| Status | When |
| --- | --- |
| 422, with `problems: [{ path, message }]` | The values do not match `proposal.default`, or there is no `title` (NewsRoom always needs one) |
| 409 | The tenant has no published `proposal.default`, or the proposal is not `Draft` or `Returned` |
| 503 | DynamicFields cannot be reached, refuses the call or does not answer properly. **Nothing is submitted unchecked** |

Creating a proposal, or moving it to another unit, reads the unit from Organization: **400** for a unit the tenant does
not have, **503** when Organization cannot answer.

## Permissions

| Permission | For |
| --- | --- |
| `newsroom.propose` | Writing and submitting proposals |
| `newsroom.moderate` | Returning and cancelling submitted proposals |
| `newsroom.projects` | Following post projects (not used yet) |
| `newsroom.manage` | Workflow bindings and routing rules (not used yet) |

A grant is tenant-wide or on a unit scope (`unit:{id}`), which covers the unit and every unit below it. The endpoints
require the permission in some scope; the use cases check it on the proposal's unit. When Organization moves a unit
(`org.unit-moved.v1`), the stored unit paths follow.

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
| `NewsRoom:ApiBaseUrl` | The gateway's address, for DynamicFields (`/api/dynamicfields`) and Organization (`/api/organization/local/units`). Empty by default: creating and submitting answer 503 |
| `NewsRoom:MaxPageSize` | The largest page a list returns (default 100) |

Both calls carry the caller's access token and tenant, so **authors also need `dynamicfields.read`**. Organization's
local unit API needs only a signed-in user of the tenant. Change settings on the Host Modules page.

## Events

Written to the module's outbox **in the same save** as the change, so a change that is rolled back publishes nothing.
The subject is `proposal:{id}` and the envelope's unit path is the proposal's unit. The records are in the package
`soft.square.net.NewsRoom.Contracts` ([src/NewsRoom.Contracts](src/NewsRoom.Contracts/ProposalEvents.cs)). The form
values are not in the events.

| Type | When | Data |
| --- | --- | --- |
| `newsroom.proposal-submitted.v1` | Submitted, the first time or again | `proposalId`, `version`, `title`, `authorId`, `unitId`, `unitPath`, `suggestedCategories`, `formVersion`, `resubmitted`, `submittedAt` |
| `newsroom.proposal-decided.v1` | Approved, cancelled or returned | `proposalId`, `version`, `decision` (`approved`, `cancelled`, `returned`), `title`, `authorId`, `unitId`, `unitPath`, `suggestedCategories`, `decidedBy`, `note`, `decidedAt` |

NewsRoom subscribes to `org.unit-moved.v1`.

## Client

The **NewsRoom** menu opens **My proposals** (`/newsroom`): the caller's proposals with their state, in English or
Arabic. Writing, submitting and the moderation queue have no pages yet; use the API.

## Layout

```
src/NewsRoom.Contracts/                       the public contract: the newsroom.* event records (a NuGet package)
src/WebApi.Modules.NewsRoom.Core/             the Proposal aggregate, its domain events and specifications
src/WebApi.Modules.NewsRoom.UseCases/         commands, queries and handlers; permissions, settings, the outbox and inbox handlers
src/WebApi.Modules.NewsRoom.Infrastructure/   NewsRoomDbContext, migrations per engine, the DynamicFields and Organization clients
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

The playground does **not** include DynamicFields or Organization. Install both on it to create and submit proposals.

## Branches

Trunk-based: `main` always builds an installable module; changes arrive by pull request; a release is a tag.
