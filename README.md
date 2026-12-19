# ModularBlazor.Module.NewsRoom

English | [العربية](README.ar.md)

NewsRoom is a runtime module of the [ModularBlazor](https://github.com/soft-square-net/ModularBlazor.Platform) platform:
members propose stories, moderators of their organization unit decide on them, and an approved proposal becomes post
projects. It is built on platform **1.0.0-preview.34**, in [Ardalis Clean Architecture](https://github.com/ardalis/CleanArchitecture)
layers, for PostgreSQL, SQL Server, MySQL and Oracle, in English and Arabic.

**What is here now:** proposals, the moderator's decision, post projects up to publication, the [workflows chosen for
posts](#post-workflows), workflow bindings, routing rules, the workload read model, live topics, the API the workflow service uses, the [client pages](#client) with
a moderation board and a project board, and what the platform's [My work](#my-work) needs to know about a project.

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
| `GET /proposals/mine?state=&page=&pageSize=` | `newsroom.propose` | The caller's proposals, newest first, with the moderator's note |
| `GET /proposals/queue?state=&unitId=&page=&pageSize=&recentFirst=` | `newsroom.moderate` | The queue of the units the caller moderates (default `Submitted`), oldest first; with `recentFirst=true`, last changed first |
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
`projects: [{ postKind, sectionId, categories, workflowId }]` (the [workflow](#post-workflows) may be left out), 1 to `NewsRoom:MaxProjectsPerApproval` lines. `postKind` is a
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

- a post is the draft of **one project only** (the database refuses a second one), because its workflow run is bound to
  it once;
- the request is saved on the project before Content is called, and no other one starts while it may be running
  (`NewsRoom:DraftLeaseSeconds`);
- it carries Content's `idempotencyKey`, so when an answer was lost (`draftPending`), the same moderator's retry gets the
  post made the first time, if there is one. The key is
  `newsroom:project:{project id}:{approvalNumber}:{SHA-256 of the moderator's user id}`: a new approval, or another
  moderator, asks for a new post;
- Content gives a post only to the moderator who asked for it. Another one can go ahead only with
  `abandonEarlier: true`, after checking in Content that no post was made;
- the earlier request is forgotten only when Content certainly made nothing. On a retry that means Content answering
  400, 409 or 422; after any other refusal (such as 401, 403 or 404, which may not come from Content's own checks) the
  project stays `draftPending`.

This needs a Content that takes `idempotencyKey` on `POST /posts` (Module.Content `166bba3` or later). An older one
ignores it, and a retry after a lost answer then makes a second post: **upgrade Content first**.

A request left without a known outcome by an earlier version of this module had no key. Its retry first looks among the
moderator's drafts for a post of the same kind, title and categories made since then that no project has, and takes it
over; only when there is none does it send the keyed request. Such a search also takes over a draft the same moderator
made by hand in that time, identical in all of these.

### States

```
Approved        -> InProduction (needs the draft post) | NeedsModeration | Killed
InProduction    -> ReadyForDesk | NeedsModeration | Killed
ReadyForDesk    -> InProduction | Scheduled | Published | NeedsModeration | Killed
Scheduled       -> Published | NeedsModeration | Killed
NeedsModeration -> Approved (the moderator's fix) | Killed
Published, Killed: final for these moves (a take down in Content reopens a Published project)
```

These are the moves of the workflow and the moderator. The post's state in Content moves a project too (see below).

- The **workflow service** reports `InProduction`, `NeedsModeration` (with a reason), `ReadyForDesk`, `Scheduled` and
  `Published`. Each report names the `approvalNumber` it is about, so a late one about an earlier approval answers 409.
  Reporting the current state again answers 200 and changes nothing.
- A **moderator** (`newsroom.moderate` on the proposal's unit) fixes the categories, Section or kind in
  `NeedsModeration`, which approves the project again with the next `approvalNumber`. A project without its draft post
  can be corrected too. The kind cannot change once the post exists. New categories are first set on the post in
  Content; Content refuses them while the post's unit does not serve them, so the workflow clears the unit when it asks
  for moderation.
- A moderator **kills** a project, with a reason, any time before it is published. The post stays in Content, and
  NewsRoom itself changes nothing there. For a post that is scheduled, the workflow service
  ([Module.Elsa](https://github.com/soft-square-net/ModularBlazor.Module.Elsa), with `content.publish`) asks Content to
  cancel the schedule when it hears of the kill. That is **not guaranteed**: without the workflow service, if Content
  stays unavailable, or if the post falls due first, it is still published. Check the post in Content.
- NewsRoom follows Content, whatever order the news arrives in:
  - A **published** post makes its project `Published`.
  - A **scheduled** post makes its project `Scheduled`, from `Approved`, `InProduction` or `ReadyForDesk`. A project is
    therefore never open for work while its post is scheduled, whether or not its workflow has started or reported
    (ContentDesigner publishes a design only while the project is `InProduction`, `ReadyForDesk` or `Published`).
    A project in `NeedsModeration` stays there, and goes on to `Scheduled` when the moderator's fix approves it while
    the post is still scheduled. A workflow report of `InProduction` or `ReadyForDesk` for a `Scheduled` project answers
    409, as for any state it cannot follow.
  - A post **taken off the schedule** (unscheduled, or edited by the desk) moves its `Scheduled` project to
    `ReadyForDesk`; a **returned** post moves a `Scheduled` or `ReadyForDesk` project to `InProduction`. This also applies to a project that never had a workflow.
    Such a project gets none then: `project-binding-available` is sent only for `Approved` projects. NewsRoom changes
    nothing in Content here; a workflow that waits on the post decides for itself what to do next.
  - A post **taken down** or unpublished (`content.post-unpublished.v1`) moves its `Published` project back to
    `ReadyForDesk`: readers get nothing until the desk publishes it again. It is open work again, and a moderator may
    kill it. Editing a published post does not move the project, because its live version stays.
  - Changed **categories** are copied to the project without changing its state.

A project is read by the moderators of its proposal's unit, the workflow, holders of `newsroom.projects` on its Section
or proposal unit, and the proposal's author. For anyone else it answers **404**.

| Method and route (under `/api/newsroom`) | Permission | What it does |
| --- | --- | --- |
| `GET /projects?state=&proposalId=&postId=&unitId=&page=&pageSize=&recentFirst=` | any signed-in user | The projects the caller may see, newest first; with `recentFirst=true`, last changed first |
| `GET /projects/{id}` | any signed-in user who may see it | One project |
| `GET /projects/{id}/proposal` | any signed-in user who may see it | The proposal it came from, with its values |
| `POST /projects/{id}/state` `{ state, approvalNumber, reason }` | `newsroom.workflow` | The workflow's report |
| `POST /projects/{id}/fix` `{ version, postKind, sectionId, categories, note, workflowId }` | `newsroom.moderate` | Correct it; what is left out stays |
| `POST /projects/{id}/workflow/choose` `{ version, workflowId }` | `newsroom.moderate` | Choose the workflow of a project that has none |
| `POST /projects/{id}/kill` `{ version, reason }` | `newsroom.moderate` | Stop it for good |
| `POST /projects/{id}/draft` `{ version, abandonEarlier }` | `newsroom.moderate` | Make the missing draft post (200 if it exists) |

## Post workflows

The moderator who approves a post chooses its main workflow from a list kept per **post kind**, either for **every
press** (the system's list) or for **one press**. An entry names a workflow definition and the **exact version** that
runs, with a name in English and, optionally, Arabic. Each list has at most one **default**.

The post kind `*` (**Any type** on the page) is the fallback for every kind. For a post the moderator is offered the
entries of its press and the system's, those of its kind and those for any type. The preselected one is the first default
of: its kind for its press, its kind for every press, any type for its press, any type for every press. Without a default
they have to pick one. NewsRoom does not check that a definition exists, is published or carries a press label:
**the workflow service checks all three when it starts** it, and starts nothing that is unpublished or labelled for
another press. A refused start leaves the project `Approved`.

> **Warning: run workflows need Content's workflow switch.** A run workflow (one with run activities, such as the
> default `newsroom-run-post`) waits while Content's per-tenant
> [workflow switch](https://github.com/soft-square-net/ModularBlazor.Module.Content/blob/main/docs/workflow-runs.md#the-switch)
> is off. Content refuses its commands, so its first step, **File the post**, keeps retrying: the workflow starts, but
> the project stays `Approved` and its page says that no workflow has reported. The switch stays off until every part of
> the content-type workflows plan is installed. **Until then, do not list a run workflow for a real tenant.** Workflows
> without run activities do not need the switch.

| Who | May |
| --- | --- |
| `newsroom.manage` tenant-wide | Everything, including the system's entries and default |
| `newsroom.manage` on `press:{id}` | Add, change and remove that press's entries and default; read the system's entries |
| `newsroom.manage` on a unit only | Nothing here (404) |

**What a project stores.** At approval it records the post's **press** (that of its categories), the chosen definition
and version with the entry's names, and the **end time**: the approval time plus Content's processing time for the press
and Section (`GET /api/content/processing-times/resolve`, so the moderator needs a Content permission on posts or
reviews, and Content must serve it; if it does not answer, nothing is approved: 503). The workflow service gets all of it
from `GET /projects/{id}/workflow`, and no task is due after the end time. The stored copy does not change when the list
does.

**No switching.** A project's workflow cannot be replaced: kill the project with a reason and propose the story again.
Two exceptions come before anything can run: a correction that changes the kind or press of a project **without its
draft post** chooses again; and a project approved while nothing was listed (`needsWorkflow`) gets one with
`POST /projects/{id}/workflow/choose`, which tells the workflow service when the draft exists. A correction never moves
the end time.

**Asking again** (below) needs `newsroom.manage` over the list the workflow came from: tenant-wide for a system entry,
else on the press or tenant-wide.

| Method and route (under `/api/newsroom`) | Permission | What it does |
| --- | --- | --- |
| `GET /post-workflows?postKind=` | `newsroom.manage` tenant-wide or on a press | The entries the caller may read, and which they may change |
| `POST /post-workflows` `{ postKind, pressId, definitionId, definitionVersion, name, nameAr, isDefault }` | as above, for the list | Add: 201. Without `pressId`, for every press |
| `PUT /post-workflows/{id}` `{ version, definitionId, definitionVersion, name, nameAr, isDefault }` | as above | Change; the kind and press stay |
| `DELETE /post-workflows/{id}?version=` | as above | Remove; projects that chose it keep it |
| `GET /post-workflows/choices?postKind=&pressId=` | `newsroom.moderate` or `newsroom.manage` | What a post of that kind and press may run, and the default |

### Upgrading to post workflows

Upgrade in this order: **Content** (one that serves processing times), then **Module.Elsa** (an older one ignores the
end time and the press of a chosen workflow), then NewsRoom. Leave Content's per-tenant workflow switch off, and so list
no run workflow yet (see the warning under [Post workflows](#post-workflows)).

**Drain first.** For each tenant:

1. Tell moderators to stop approving proposals (there is no switch: withhold `newsroom.moderate` if you need one).
2. Finish or kill the projects whose workflow is running. Check that no project is left in `Approved`, `InProduction`,
   `ReadyForDesk`, `Scheduled` or `NeedsModeration` that you expect a workflow to carry on.
3. Check the dead letters of the workflow module, and replay or discard them.
4. Upgrade, in the order above.

**What the upgrade does** (migration `PostWorkflows`):

- Projects approved before it keep working as before: their unit's **binding** says what runs, and no press, version or
  end time is stored for them.
- Each project is recorded as the owner of its draft post. Should two projects already name one post, the older keeps it.
- Each distinct **post kind binding** (kind, definition, version) becomes a system entry marked **Needs a check**. Such
  an entry cannot be chosen and is not a default. The bindings themselves stay.

**Then a tenant admin must**, before approvals are resumed (until then new projects are approved **without a workflow**):

1. Open **Post workflows** and take each converted entry: check the definition in the Workflows module, give the exact
   **published** version (an entry converted from a binding without a version has none), name it, and save it.
2. Check its press label there. A definition labelled for one press does not start for another: remove the system entry
   and add it under that press.
3. Set a default for each post kind, or leave moderators to pick.
4. Check what was bound on **units**: a unit's own binding no longer decides what new posts run. If two units ran
   different workflows for one kind, both are now listed for every press, and the moderator picks.

Content kind bindings (sub-workflows) are unchanged. The workflow module's dry run still reads post bindings.

## Workflow bindings and routing

A **binding** says which workflow definition (an id, and optionally a version; without one the latest published) runs
for a **content kind** (its sub-workflow) on a unit, and, for projects approved before [post workflows](#post-workflows)
only, for a **post kind** (the main workflow). What follows about a project's binding is about those older projects. Units below inherit it until
one has its own. A kind is a DynamicFields field key, matched exactly; there is no binding for "every kind". NewsRoom
does not check that the definition exists.

A project whose post kind has no binding on its Section or above is a **setup error**: `setupError` on the project says
so (worked out on every read, never for a final project), and `GET /projects/{id}/workflow` answers 409. When such an
approved project with a draft post gains a binding (one is created, or its unit moves under one), NewsRoom publishes
`newsroom.project-binding-available.v1`, so the workflow can still start.

**When the workflow did not start.** `project-approved` is published once. The platform delivers an event a few times
(by default 5, 5 seconds apart) and then keeps it as a **dead letter**. So a workflow service that was set up wrongly at
the time (for Module.Elsa: no identity or platform address) never hears of the project again, even after it is repaired.
NewsRoom cannot tell: the binding exists, so there is no setup error, and the project just stays `Approved`. The project
page then offers **Ask for the workflow again** (`POST /projects/{id}/workflow/ask`), which publishes
`project-binding-available` for that one project. It is for holders of `newsroom.manage` on the unit of the binding that
applies (they could get the same by removing the binding and adding it again) who may also read the project. Asking
twice is safe: Module.Elsa starts one workflow per tenant and project, under a lock, and leaves a project that has one
alone. If the settings are still wrong, the event is given up on again and nothing changes. A platform administrator can
instead replay the workflow module's dead letters (`POST /api/admin/integration/dead-letters/elsa/replay`) while the
broker still has them.

A **routing rule** says which unit makes a content kind (`*`: any kind): a specific unit, or a unit with a tag. The
kind's own rules are tried before the `*` ones, each group by `order`, then by id. A tag rule takes the first tagged unit,
by path, that serves one of the content's categories. Linked tenants are not supported yet. Routing rules are the
tenant's as a whole.

**Section suggestions** help a moderator approve: the Sections that serve some of the categories, those listing the most
first, a Section holding `*` after those that list one. With `sectionId`, that Section is listed too (last, when it
serves none of them), so a client can check any chosen Section for a workflow.

A Section **serves** a Content category when its categories list the category's id or the **Taxonomies term** the
category points to (Content's `CategoryDto.termId`; Organization's Sections pick terms), or `*`. NewsRoom reads Content's
categories for that (`GET /api/content/categories`); when Content cannot answer, categories are matched by id only. A
category made before categories pointed to terms has no term and matches by its id, as before.

| Method and route (under `/api/newsroom`) | Permission | What it does |
| --- | --- | --- |
| `GET /bindings?kindType=&kind=&unitId=` | `newsroom.manage` | The bindings of the units the caller manages |
| `POST /bindings` `{ kindType, kind, unitId, definitionId, definitionVersion }` | `newsroom.manage` on the unit | Bind: 201 |
| `PUT /bindings/{id}` `{ version, definitionId, definitionVersion }` | `newsroom.manage` on the unit | Change what runs |
| `DELETE /bindings/{id}?version=` | `newsroom.manage` on the unit | Unbind |
| `GET /bindings/resolve?kindType=&kind=&unitId=` | `newsroom.workflow` or `newsroom.manage` | What applies on a unit; 409 when nothing |
| `GET /projects/{id}/workflow` | any signed-in user who may see the project | Its main workflow: the chosen one (with `pressId` and `endsAt`), or an older project's binding; 409 when none |
| `POST /projects/{id}/workflow/ask` | `newsroom.manage` on the unit of the binding that applies, for a project the caller may see | Ask again for the workflow of an `Approved` project with a draft; 409 otherwise |
| `GET /routing-rules`, `POST /routing-rules`, `PUT /routing-rules/{id}`, `DELETE /routing-rules/{id}?version=` | `newsroom.manage` tenant-wide | Manage the rules `{ contentKind, unitId or unitTag, order }` |
| `POST /routing/route` `{ contentKind, categories }` | `newsroom.workflow` or `newsroom.manage` | `{ unitId, unitPath, ruleId }`, all null when no rule leads to a unit |
| `GET /sections/suggestions?categories=&postKind=&sectionId=` | `newsroom.moderate` | The Sections that could produce it |

## Workload

NewsRoom keeps a **read model** of who is checked in (from `shifts.*` events) and how many items each person has open
(from every module's work-item events). An item is open when a person is its assignee, it has not been removed (a
`work-item-removed.v1` event, or a deleted or archived content), its type is work at all, and its state is closed neither
by its own module nor by the setting:

- **Not work.** `NewsRoom:NotWorkItemTypes` lists `module:type` values that never count, whatever their state (default
  `impersonation:notice`: the "someone acted as you" notice, which My Work lists until it is read but which takes no
  work). Empty it to count every type.

- **By its module.** Each module declares the closed states of its work-item types in its manifest (the same list "My
  work" uses). NewsRoom reads them from the host's work-item type catalog on every query, per module and type, so an
  answered Elsa decision or a done Media reminder stops counting without any setting.
- **By the setting.** `NewsRoom:ClosedWorkItemStates` adds `module:state` values on top: a tenant pipeline's own final
  stages, a module that declares none, or one that runs only in another pool (the catalog lists only the modules of the
  pool NewsRoom runs in). If the catalog cannot be read, the setting is used alone.

Every open item counts as one, whatever its size or due time. A post's review counts for its reviewer while the post is
in review (Content's `content:post-review:{postId}`).

These events have no versions and may arrive late, twice or in any order, so each change is applied with the time it
happened: the newest snapshot of a shift wins, the latest check-in and check-out are both kept, a work item keeps its
newest state, and an ended or cancelled shift stays closed. A shift whose end never arrives stops counting
`NewsRoom:StaleAttendanceHours` after its planned end. The model trails its owners by the delivery delay.

**Reconcile** (`POST /workload/reconcile`) reads Shifts (shifts from 2 days ago to 1 day ahead) and Content (the
contents assigned to each person it knows of) again, as the caller. Use it after installing NewsRoom into a running
deployment, or when events were lost. By default it only adds and corrects. With `prune=true` it also closes shifts and
removes content assignments that are no longer listed. Use that **only as a user who can see every shift and content**:
what the caller may not see looks the same as what is gone. Work items of other modules cannot be rebuilt: they return
with their next event.

| Method and route (under `/api/newsroom`) | Permission | What it does |
| --- | --- | --- |
| `POST /workload/query` `{ userIds }` | `newsroom.workflow` or `newsroom.manage` | Open items of up to 200 people |
| `GET /workload?unitId=` | `newsroom.workflow`, `newsroom.manage` or `newsroom.moderate` on the unit | Who is checked in to its shifts, least loaded first |
| `POST /workload/reconcile?prune=` | `newsroom.manage` tenant-wide | Rebuild from Shifts and Content |

## Live updates

Boards are told that something changed, without any content: `newsroom.proposal.changed` and
`newsroom.project.changed`, with `{ id, state, version, unitId }`. Each goes to `newsroom:board:{32-digit unit id}` for the
unit and every unit above it, and to the platform's `unit:{id}` topics of the same units (a project: its Section and its
proposal's unit). Drafts send nothing. A board is open to `newsroom.moderate`, `newsroom.projects`, `newsroom.workflow`
or `newsroom.manage` on its unit or above. A board with nothing stored under its unit yet opens only to a grant on that
unit itself (or tenant-wide). The names are in `NewsRoomLive` in the contracts package. Delivery is best effort: a client
reloads through the API.

## Lookups

The module declares two lookups (`Web/Lookups/NewsRoomLookups.cs`), served at `/api/newsroom/lookups/{name}`:

| Key | Key / text | Filters (picked from) | Permission |
| --- | --- | --- | --- |
| `newsroom.projects` | project id / working title, newest first; search on the title and the post's public id | `State` (`newsroom.project-states`), `ProposalUnitId` and `SectionId` (`organization.units`), `PostKind` (`dynamicfields.post-kinds`) | `newsroom.projects` |
| `newsroom.project-states` | state name (`Approved` ... `Killed`) / its name in Arabic or English | none | none (a fixed list) |

`newsroom.projects` lists the projects the caller may see, the same ones as `GET /projects`: those of the units they
follow, moderate or run the workflow for, and those of their own proposals. A project has no translations, so its text
is the title in the language it was proposed in. Projects are never deleted, so every key keeps resolving.

## Permissions

| Permission | For |
| --- | --- |
| `newsroom.propose` | Writing and submitting proposals |
| `newsroom.moderate` | Approving, returning and cancelling proposals; fixing and killing projects |
| `newsroom.projects` | Following post projects |
| `newsroom.workflow` | The workflow service: reading projects and their proposals (never drafts), reporting project states, asking for bindings, routing and workload |
| `newsroom.manage` | Workflow bindings on its units; on a press, that press's [post workflows](#post-workflows); tenant-wide, all of these, routing rules and reconciling the workload |

A grant is tenant-wide or on a unit scope (`unit:{id}`), which covers the unit and every unit below it; for post
workflows it can also be on a press scope (`press:{id}`). The endpoints
require the permission in some scope (the project reads need only a signed-in user); the use cases check it on the
proposal's or the project's unit. `GET /access/mine` (any NewsRoom permission) answers the caller's user id and, per
permission they hold, whether it is tenant-wide or on which units (and, for `newsroom.manage`, which presses); the pages use it to offer only what will be accepted.
Grant the workflow's service account `newsroom.workflow` tenant-wide. When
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
| `NewsRoom:ApiBaseUrl` | The gateway's address, for DynamicFields (`/api/dynamicfields`), Organization (`/api/organization/local/units`), Content (`/api/content`) and Shifts (`/api/shifts`, reconciliation only). Empty by default: creating, submitting and approving answer 503 |
| `NewsRoom:MaxPageSize` | The largest page a list returns (default 100) |
| `NewsRoom:MaxProjectsPerApproval` | The most posts one approval makes (default 10) |
| `NewsRoom:SectionTypeKey` | The Organization unit type a project's unit must have (default `section`; empty: any unit) |
| `NewsRoom:DraftLeaseSeconds` | How long a request for a draft post counts as under way (default 90; keep it above the 30 seconds a call to Content may take) |
| `NewsRoom:ClosedWorkItemStates` | Extra `module:state` values that are no longer open work, on top of what each module declares closed (default `content:accepted,newsroom:Published,newsroom:Killed`). Add a tenant pipeline's own final stages |
| `NewsRoom:NotWorkItemTypes` | `module:type` values that never count as work, whatever their state (default `impersonation:notice`); empty: every type counts |
| `NewsRoom:StaleAttendanceHours` | How long after its planned end a shift still counts as running when nothing said it ended (default 12) |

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
| `newsroom.project-binding-available.v1` | An approved project with a draft that had no workflow binding has one now: start its workflow as on `project-approved` | `ProjectApproved` |
| `newsroom.project-details-changed.v1` | Its kind, Section or categories changed while its state did not | `ProjectDetailsChanged` |
| `newsroom.work-item-assigned.v1` | A project got its Section, or another one | the platform's `WorkItemAssigned` |
| `newsroom.work-item-state-changed.v1` | A project's state changed (not at creation) | the platform's `WorkItemStateChanged` |

A project's work item is `WorkItemRef("newsroom", "project", id)`, assigned to its Section. Each of its work-item events
carries the project's version as the item's `Sequence`.

### My work

The manifest tells the platform's **My work** about the type `project`:

- its page is `newsroom/projects/{id}`;
- its closed states are `Published` and `Killed`. A `Published` project opens again when its post is taken down. A
  `Scheduled` project stays open: it can be unscheduled back to the desk, or sent back to the moderator.

NewsRoom never deletes a project (a killed one stays, as a closed item), so it publishes no
`newsroom.work-item-removed.v1`. Only a draft proposal can be deleted, and a draft has no project.

A project is assigned to its Section, a unit. The platform's preview.9 lists unit items in nobody's My work; showing
them to the unit's members is the platform's job and needs no change here. There is no backfill: My work lists a project
from the first event it hears after both run.

My work builds one address per type, the same for everyone, and a unit item is listed for every member of the unit,
whatever their permissions. A project's page therefore tells a reader who may not read the project (the desk or a
reviewer without a NewsRoom permission) where their work is, with a link to Contents, instead of only refusing. It shows
nothing of the project and does not read the post: Contents lists what that reader's own rights cover. It cannot link
to the post itself, because that would mean showing something of a project the reader may not read. `ReadyForDesk` says
that the contents are accepted; the post may still be a draft that its owner has to submit and a reviewer to approve.

NewsRoom subscribes to `org.unit-moved.v1`, `content.post-state-changed.v1`, `content.post-categories-changed.v1`,
`content.content-deleted.v1`, `content.content-archived.v1`, `shifts.published/updated/cancelled/checked-in/checked-out/ended/section-moved.v1`,
every module's `work-item-assigned.v1`, `work-item-state-changed.v1` and `work-item-removed.v1`, and its own events (for
the live boards).

## Client

The Blazor module has these pages, in English and Arabic (right to left), in the light and dark themes. The **NewsRoom**
menu shows the entries the caller's permissions allow, and a page offers only the actions the API will accept.

| Page (under `/newsroom`) | What it does |
| --- | --- |
| `/newsroom`, `/newsroom/proposals` | **My proposals**: states and the moderator's note. In the menu only for holders of `newsroom.propose` |
| `/newsroom/proposals/new`, `/newsroom/proposals/{id}` | The proposal form (the tenant's `proposal.default`), suggested categories, save draft, submit, delete a draft; problems by field. A moderator approves (1 to 10 posts), returns with a note, or cancels |
| `/newsroom/queue` | **Moderation queue**, by state and unit |
| `/newsroom/queue/{id}` | The same proposal page as its moderator reads it: the menu marks the queue, and the page links back there only. A link to `/newsroom/proposals/{id}` brings the moderator of someone else's proposal here |
| `/newsroom/projects`, `/newsroom/projects/{id}` | **Post projects**: state, setup error, draft retry (or giving up on an unanswered request, after checking Content), correction, kill, the link to the post |
| `/newsroom/moderation-board` | **Moderation board** (`newsroom.moderate`): see [Boards](#boards) |
| `/newsroom/project-board` | **Project board**: see [Boards](#boards) |
| `/newsroom/admin/workflows` | [Post workflows](#post-workflows) (`newsroom.manage` tenant-wide or on a press) |
| `/newsroom/admin/bindings` | Workflow bindings (`newsroom.manage`) |
| `/newsroom/admin/routing` | Routing rules (`newsroom.manage` tenant-wide) |
| `/newsroom/admin/workload` | A unit's workload; reconcile (pruning is off unless ticked) |

### Boards

Both boards show one column per state, can be narrowed to a unit and the units below it, and reload when a unit's live
board says something changed. They only read: a card links to the proposal's or the project's page, where the actions
are, so a board gives no right of its own. Nothing is dragged.

| Board | Columns | A card shows |
| --- | --- | --- |
| Moderation board | Submitted (oldest first), Returned, Approved, Cancelled (each last changed first). Drafts are only their author's: no column | title, unit, author, suggested categories, when it was submitted (or last changed), the moderator's note |
| Project board | Approved, In production, Needs moderation, Ready for desk, Scheduled (each newest first), Published, Killed (last changed first) | title, Section, post kind, the proposal's author, who approved it, when it changed, the reason, setup and draft errors |

Each column reads the same list API as the queue or the project list, with its state as the filter, so it holds exactly
what that list would show the reader. It shows 20 cards at a time, with the state's total and **Show more**. Neither a
proposal nor a project has a deadline, so no card shows one.

The boards name people through the platform's `IUserNameService`, which names the tenant's members; anyone it does not
name shows as "Unknown user", never as an id. A unit or category that cannot be named shows as unknown too (categories
are left out when Content's list cannot be read).

With the keyboard, Tab goes through the cards' links and each column's **Show more**; when the last page removes that
button, the focus moves to the first new card. A live reload keeps the focus on a card that stays in its column. Columns
scroll sideways when they do not fit, and stand one under another on a narrow screen.

### In the ContentDesigner studio

NewsRoom adds a **Workflow status** pane to the studio of
[Module.ContentDesigner](https://github.com/soft-square-net/ModularBlazor.Module.ContentDesigner) (a dock panel for
`contentdesigner` and `content.post`; neither module references the other). For the open post it shows the project's
state and reason, the setup error and any draft error, the project's workflow (chosen, with its due time, or bound), and
a link to the project. It
reloads when the project's live board says something changed, and every 30 seconds besides, for whoever may not follow
that board. It shows what was chosen, or the binding that applies now, **not** the progress of a running workflow. It lists only a project
the caller may see, and holders of any of `newsroom.moderate`, `newsroom.projects`, `newsroom.workflow` and
`newsroom.propose` get the pane. A studio layout saved before the pane existed does not show it: use the studio's **Reset
layout** button.

The queue, the projects, the boards, a proposal, a project and the workload reload when a unit's live board says something
changed. Apart from the boards' people (above), the pages read names from Organization (units; people, as members of units the caller may read with `org.read`), Content
(categories, presses) and DynamicFields (post kinds and the proposal form). When one of these cannot be read, the page
says so and shows ids, which can also be typed. Without a published `proposal.default` the form has only the title and
the body: drafts can be saved, not submitted.

## Layout

```
src/NewsRoom.Contracts/                       the public contract: the newsroom.* event records (a NuGet package)
src/WebApi.Modules.NewsRoom.Core/             Proposal, PostProject, WorkflowBinding, RoutingRule and the workload records
src/WebApi.Modules.NewsRoom.UseCases/         commands, queries and handlers; permissions, settings, the outbox and inbox handlers
src/WebApi.Modules.NewsRoom.Infrastructure/   NewsRoomDbContext, migrations per engine, the DynamicFields, Organization, Content and Shifts clients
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

The module needs a platform on **1.0.0-preview.9** or later (its WebApi, Blazor client and identity service), for the
work-item types and user names: see the platform's "Upgrading a module to preview.9". Migration `PostWorkflows` changes
the tenants' databases: read [Upgrading to post workflows](#upgrading-to-post-workflows) before you install it.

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

The playground does **not** include DynamicFields, Organization, Content or Shifts. Install the first two to create and submit
proposals, and Content as well to approve them.

## Branches

Trunk-based: `main` always builds an installable module; changes arrive by pull request; a release is a tag.
