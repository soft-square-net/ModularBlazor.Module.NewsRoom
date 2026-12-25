# Guided walkthrough: the newsroom platform, module by module

A hands-on tour for newsroom managers and editors. It uses the fictional **Akhbar Al-Mahrousa** and **Mahrousa Sport** that
`demo.ps1 start` seeds (see [README.md](README.md) for starting the demo). Allow about an hour for the whole tour, or
pick the modules you need.

**Development use only:** the accounts and passwords are made on your machine by `demo.ps1`; use them nowhere else.

## Before you start

1. `demo.ps1 start` (the first run takes a while: it builds, installs and seeds). On the day of a demo, also run
   `demo.ps1 shift` so the team is on duty.
2. Open `demo-links.html` (next to `demo.ps1`). It links every page below.
3. Sign in **once**, as `acme-admin@modular.local`, organisation `acme`. `start` prints the password.

### Travelling between people: Act as

You never sign out to see the newsroom through someone else's eyes. As `acme-admin`:

1. Open **Act as…** (`/impersonation`; also in the account menu under your avatar).
2. Choose the person, write a reason (for example "Demo: moderation step") and keep the 30 minutes.
3. An amber banner at the bottom says who you are acting as and for how long. The menu, **My work** and every right are
   now that person's.
4. **Return to me** in the banner brings you back. Then act as the next person.

Everything you change while acting is recorded as *that person, acted by Acme Admin*, and the person gets a notice in
their **My work**. Who can be acted as is decided by rights: the admin must hold every right the person holds, and
nobody can act as another administrator. While acting you cannot start another session or open the audit.

| Person (`@modular.local`) | Name | What they do in the tour |
| --- | --- | --- |
| `reporter` | Rami Saleh | proposes stories |
| `moderator` | Mona Haddad | approves proposals, chooses the workflow, hands in posts |
| `writer` | Wafa Karim | writes the contents (shift role *writer*) |
| `reviewer` | Rana Aziz | reviews posts in the workflows with decisions |
| `desk` | Dina Farouk | publishes, schedules or sends back |
| `editor` | Erin Edwards | reviews in the classic flow |
| `manager` | Magdi Nasser | runs the Local News section and its shifts |
| `sportlead` | Samir Nabil | runs the Sport desk; sees only Mahrousa Sport |
| `member` | Maged Adel | no rights, so Act as does not offer them (only people who hold rights are listed) |

**Arabic / right to left.** Every module has an Arabic interface. Switch the language from the account menu under your avatar
(English / العربية): the whole layout mirrors. The public stories also exist in Arabic (`?lang=ar`). Try at least one step of each
module in Arabic.

---

## 1. Organization: the newsroom's structure

*Why it matters:* one place defines who belongs where. Presses, sections, shifts, approvals and rights all follow it.

As **acme-admin**, open **Organization** (`/organization`).

1. The tree: *Akhbar Al-Mahrousa* → *Editorial* (sector) → *Newsdesk* (department) → the sections **Local News**,
   **Economy** and **Sport**.
2. Open **Local News**: its people and their positions. Magdi Nasser is its *Manager*; Mona Haddad sits on the
   Newsdesk as *Planning moderator*.
3. Open **Positions**: a position carries rights (the planning moderator may moderate the newsroom). Give a person a
   position and they get its rights in that unit only, no IT ticket needed.
4. In Arabic, the unit names are the Arabic ones (قسم المحليات, ديسك الأخبار).

## 2. Shifts: who is on duty

*Why it matters:* work goes to whoever is on shift; when a shift ends, their working rights end with it.

1. As **acme-admin**, open **Shifts** (`/shifts`): today's Local News shift with its rota (manager, writer, editor, desk,
   reviewer), all checked in.
2. **Act as `manager`**: open the shift; a section manager plans and publishes the rota for their own section.
3. **Act as `writer`**: **My shifts** shows the writer checked in, with the role *Writer*. The right to write
   (`content.author`) comes from that role, for this shift only.

### Shift testing on the Economy and Sport desks

*Why it matters:* the newsroom runs around the clock; the record must show who came, who was late, who left, what the
outgoing lead handed over, and that rights end when a shift does, without anyone pressing a button.

Run `demo.ps1 shift-scenarios` (about two minutes: it waits for the shift clock to mark an absence). It prints the
four shifts and their pages. The shifts of one desk may not overlap, so the closing one is on the Sport desk. As
**acme-admin**, open **Shifts** (`/shifts`) and pick the Economy desk (Sport for case 3):

| Case | What to look at |
| --- | --- |
| 1. Handed over | Started six hours ago. The desk and the lead (Erin) came **late**, the writer is **absent** (marked by the clock an hour after the start). Erin wrote the **handover note** and checked the whole shift out: the two who came show *left early*, and their rights from it ended then |
| 2. Running | Started a few minutes ago. The lead (Rami) is **late** (Economy counts late after 5 minutes, see below), he **checked the desk in** himself, the writer checked in and **left early**, the editor is still **expected** and will be marked absent an hour after the start |
| 3. Closing | On the Sport desk, led by its head (Samir). Ends five minutes after the script planned it. Nobody checks out: about five minutes later the **clock checks both out automatically** and ends the shift. Refresh the page to see it change (it also reloads live) |
| 4. Planned | The 22:00 shift of the next night that is free (tonight's, unless the running shift reaches into it), cloned from the **Night desk** template as a **draft**. The script prints the clone's warnings: one desk of two and no writer (and, since the demo's units have no time zone, that the times are UTC). Fill the rota and publish it, or leave it |

1. Open **Attendance** (`/shifts/attendance`) for Economy: it overrides the module's thresholds (late after 5 minutes,
   check-out grace 5 minutes). Sport overrides the grace only, and Local News keeps the defaults (10 and 15 minutes).
2. Open **Templates** (`/shifts/templates`) for Economy: *Morning desk* 06:00, *Evening desk* 14:00 and *Night desk*
   22:00, eight hours each, so they follow one another with no gap. Clone one into another day and read its warnings.
3. **Act as `writer`**: **My shifts** shows the running shift as *left early* and the Local News shift as checked in: the
   right to write Economy contents ended at the check-out; the Local News one goes on.
4. **Act as `editor`**: on the running shift, *Check in*. The editor is now *late*, and the shift page shows it at once.
5. As **acme-admin**, open **NewsRoom → Workload** (`/newsroom/admin/workload`) and pick Economy: the people checked in
   to its running shifts now, the least loaded first. This is whom work goes to. Pick Sport too: after case 3 closes,
   its two people drop off that list.

What the automated tests cover: the Shifts module's `Scenarios` tests play a whole desk day (a morning that hands over to
an evening, and three templates round the clock), checking statuses, events and who may publish at every step. NewsRoom's
`ShiftDayWorkloadTests` feed the same day's events to the workload, also shuffled and twice.

## 3. NewsRoom: from idea to published story

*Why it matters:* every story has an owner, a stage and a deadline; nobody has to ask "where is that piece?"

1. **Act as `reporter`**: **NewsRoom → Proposals**, *New proposal*. Fill the form (title, summary) for the Local
   section and submit. The proposal waits for moderation.
2. **Act as `moderator`**: open **Moderation queue** (`/newsroom/queue`). Three seeded proposals are waiting, plus yours.
   Open one, choose the post kind **Newsroom story** and approve. The workflow list shows only those allowed for that
   kind and press: for a Local story, *Desk flow (classic)* and the Akhbar Al-Mahrousa workflow (preselected).
3. Still as moderator, open **Projects** (`/newsroom/projects`): each approved story is a project with its stage
   (*In production*, *Ready for desk*, *Scheduled*, *Published*) and its end time (approval + the section's processing
   time: Local News 3 days).
4. **Act as `manager`**: open **Post workflows** (`/newsroom/admin/workflows`) to see what each press may choose.
   **Act as `sportlead`** on the same page: only Mahrousa Sport's entry can be changed.

## 4. Contents: writing, review and locks

*Why it matters:* writers write, editors review, the desk publishes, and the record shows who did what.

1. **Act as `writer`**, open **Contents** (`/contents`) or **My work**: the contents assigned to the writer, by stage.
2. Open *Old bakery becomes a community kitchen*: the writer **holds its lock** (8 hours in this demo). Edit and save.
3. **Return**, then **act as `desk`** and open the same story: a banner says who holds the lock and until when, and
   the desk cannot edit. A section manager or the tenant admin can force the lock open with a reason (`demo.ps1 unlock`
   does it as the admin).
4. Open a published post: its history lists every step, with who did it (and *acted by* when it was done through
   Act as).

## 5. Elsa workflows: decisions, deadlines and accountability

*Why it matters:* the process is drawn, not hard-coded. People get a clear question with consequences; the rest runs
by itself; every step is traceable.

1. **Act as `moderator`**, open **My work** (`/my-work`). The *Hand in* task of *Tram line extension gets a start date*
   explains what each answer will do. Answer **Hand in**: the run gives the post to the reviewer.
2. **Act as `reviewer`**, **My work**: the *Review* task of *Clinic opens a weekend vaccination desk*. **Approve**: the
   next task, *Publish*, goes to the desk.
3. **Act as `desk`**, **My work**: *Publish now*, *Schedule* or *Send back* with a reason.
4. **Act as `desk`** and paste the address of a task waiting for the moderator: "This question is not waiting for
   you". Only the person asked may answer.
5. **Act as `moderator`**: the *Swim team heads to the regional finals* task is **overdue** (the Sport desk's processing
   time is one minute in this demo). Late work is flagged, never auto-published.
6. As **acme-admin** (returned), open Elsa Studio from the links page: the workflow definitions (the shipped ones are
   read-only; copy one to change it) and the runs, in English and Arabic.
7. **Act as `sportlead`** and open Studio: only Mahrousa Sport's workflow and the shared ones, nothing of Akhbar Al-Mahrousa.

## 6. ContentDesigner: one story, four layouts

*Why it matters:* editors lay out a story for mobile, desktop, AMP and apps without a developer, with checks that
keep pages valid and fast.

1. As **acme-admin**, open the studio for *Corniche festival returns this weekend* (link on the links page).
2. The canvas shows the post's parts (picture, summary, byline, date, text). Drag to reorder, change width and tone in
   **Properties**, switch views (mobile, desktop, AMP).
3. **Explorer → Templates**: *Picture-led story* (the default for new news posts) and *Text-first brief*, both saved
   from seeded stories. Apply one to another post.
4. The **Workflow** pane of a run's post (open the tram story from My work) shows the run's steps and due times;
   **Diagram** opens the read-only workflow drawing.
5. Open the public page of the story (links page) in English and in Arabic.

## 7. Storage: the newsroom's shared files

*Why it matters:* pictures, press releases and the brand kit live in one place, with versions, sharing and Windows-like
permissions, and published pictures are served straight to the website.

1. As **acme-admin**, open **Files** (`/files`): the Explorer. Open **Files → Newsroom**: *Photo desk*, *Press
   releases*, *Brand kit*, *Archive*.
2. *Press releases → ferry-timetable.txt* → **Properties → Versions**: two versions (the timetable was corrected).
   Restore the first if you like; nothing is lost.
3. *Photo desk* → **Share**: shared with the writer (can edit) and the desk (can view). **Act as `writer`** → **Files →
   Shared with me**: the photo desk is there.
4. *Published pictures* is a **public** folder: the website's story pictures come from it.
5. Drag a file from your desktop into a folder to upload; delete one and restore it from the **Recycle bin**.

## 8. Keywords: one vocabulary for every story

*Why it matters:* consistent tags in two languages feed search engines (schema.org) and related-story lists, and stop
"Iskandariya" / "Alexandria" duplicates.

1. As **acme-admin**, open **Keywords** (`/keywords`): twelve concepts — places (*Alexandria*, *Cairo*, *Eastern Harbour*),
   organizations (*Corniche Ferries*, *Raml Public Library*), a team, an event, and topics.
2. Search `Iskandariya` (the Arabic name in Latin letters) or `الإسكندرية`: the same concept is found, because alternate and hidden names
   count.
3. Open *Alexandria*: English and Arabic names, alternate and hidden names, and its type (*City*) for
   search-engine markup.
4. Open a published story in **Contents** → *Edit values* → *Search and sharing*: its keywords are these concepts,
   picked with the same dialog.

## 9. Impersonation: support and audit

*Why it matters:* support staff can see exactly what a colleague sees, while every action stays accountable.

1. As **acme-admin** (returned), open **Impersonation → Sessions** (`/impersonation/sessions`): every session of this
   tour, with its reason, length and number of changes.
2. **Audit log** (`/impersonation/audit`): each change made while acting, with both names; **Export CSV**.
3. **Act as `writer`**, then open **My work**: the notices *Acme Admin acted as you*. Return.
4. Look for `admin@modular.local` or another tenant administrator in **Act as**: they are not offered.

## Known gaps (found while verifying this tour)

- Service clients (`elsa-workflows`, `contentdesigner-service`) appear in **Act as** as *Unknown user*.
- Keywords are stored on the post but not yet written into the public page's markup.
- Keyword type names stay in English in the Arabic interface.

## Resetting the story

- `demo.ps1 shift` puts the team on duty again and retakes the demo lock.
- `demo.ps1 reset -Force` then `demo.ps1 start` gives a fresh demo.
