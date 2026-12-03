<p align="center"><img src="design/daybook.png" alt="Daybook icon" width="128"></p>

# Daybook

A small Windows desktop companion for the work day: one place to see what's on your plate today.

Five tabs:

- **Today**: your tasks for the day (doing, planned, done), with a short morning check-up.
- **Standup**: who has spoken, who is next, how long each person talked, and your own standup notes.
- **Retro**: subjects to bring up at the next retro, noted as they happen.
- **1:1**: progress on your objectives, plus issues and asks, for your next 1:1; progress is kept for the semester review.
- **Timesheet**: time spent per item this week and last week, in tenths of a day, ready to paste in the company timesheet.

## Features

**Today**
- Type a task and press **Enter**: it lands in **Planned**. **▶ Start** moves it to **Doing**, the checkbox marks it **Done**.
- **📣** flags a task as worth sharing; flagged tasks show up in **My standup notes** on the Standup tab.
  New tasks are flagged by default: click 📣 to keep a task private.
- A gentle hint appears when more than 3 tasks are in progress.
- Click a task to rename it; hover and click **✕** to delete (with undo).
- **Morning check-up**: on a new day a banner offers a 1-minute review in three steps: clear yesterday's done
  tasks, decide what happened to tasks in progress, keep or drop planned ones. Defaults are right if you just press
  **Continue**. **Later** leaves everything as it is.

**Time tracking**
- Put the ticket number from the bug tracker in the task title: `fix login #12345`. It shows as a pill; click the
  pill (or **+ ticket**) to edit it in the title.
- **▶ Start** puts the clock on that task. One clock at a time: starting another task moves it. Other tasks stay in
  **Doing**; click **○ Track** on one of them to move the clock there, or click **● 1h05** to pause.
- The clock is always visible at the right of the tabs. Click it to switch to a task in Doing, to
  **Meeting / non work**, or to stop.
- The clock stops when its task leaves Doing (Stop, Done, deleted). Stopping it by hand keeps it stopped.
- **Work hours** (9:00–12:00 and 14:00–18:00 by default, Mon–Fri): the clock pauses when a block ends and picks the
  same task up when the next one starts, the next morning too. Closing Daybook pauses it the same way: it starts
  again with work hours next time Daybook runs.
- **Screen locked**: the clock pauses. Back within 5 min, the time counts as worked. Longer, or the PC slept: that
  time is not counted, and Daybook asks: **Count as meeting**, count it on the task, or **Not counted**. Time outside
  work hours never counts.
- **No keyboard or mouse for 15 min**: same, the clock pauses from your last input and asks when you're back
  (the main button counts it on the task: reading, thinking).
- **Every hour on the same thing**, a popup asks **Still on #319550?**: **Yes**, switch to another task in Doing or to
  Meeting, **New task…**, or **Stop**. Ignored, it means yes. An hour of work time without tracking: **Not tracking since
  14:00. What are you on?** Your pick takes the clock and the untracked time since then (only the gaps, with an undo);
  ✕ counts nothing.
- **New task…** in either popup opens Daybook on Today with the add box ready (hint *What are you on?*): the task you
  add goes to Doing and takes the clock (and, from *What are you on?*, the untracked time). Esc, or leaving the box empty, adds normally again.
- **End of the work day**: a popup shows today's numbers (`0,6 #319550 · 0,4 meeting`) with **Open timesheet**.
- Popups appear bottom-right, never take the focus from what you're typing, and wait while you present or run
  something full screen. Questions in Daybook's own toast when its window is in front.
- **Catch-up**: a banner on Today asks about untracked time, one question at a time:
  - a working day this week or last with nothing tracked: **Day off**, or count it (whole work hours);
  - today's work time before Daybook started (30 min or more): count it, or **Not worked**.

  The main button counts it on the best guess (what the clock was last on); **Other…** offers tasks in Doing,
  **Meeting / non work** and items tracked lately; **Later** asks again next time Daybook starts.
- Started without a ticket? Add `#12345` to the title later: the time already tracked on that task goes to it.

**Timesheet**
- One row per item, one column per day (Mon–Fri), this week and last week. **Tracked** is the time on the clock,
  **Reported** is what goes in the timesheet: tracked time split proportionally so that each day adds up to exactly
  **1.0** (1h, 30 min, 30 min, 3h → 0.2, 0.1, 0.1, 0.6). Rounding uses the largest remainder, so the day never ends
  up at 0.9 or 1.1. An item with too little time to earn a tenth shows a faded **<0.1**.
- **Work hours** show at the top right. **⚙ Settings** changes them, e.g. `9-12, 14-18` or `8h30-12h, 13h30-17h`,
  and the ticket link (below).
- Click a day's type to switch between **Full day** (1.0), **Half day** (0.5) and **Off** (0).
- Click a number to change it, hover a cell and click **−** / **+**, or press **↑** / **↓** in it: steps of 0.1,
  saved at once. The day then keeps your numbers instead of following tracked time; **↺ Reset**
  goes back. A day that doesn't add up turns amber: fix it, or click **OK as is** to say it's on purpose.
- Hover a ticket id to see the tasks tracked on it lately. Set **Ticket link** in **⚙ Settings** to your bug tracker's
  address with `{0}` for the id (e.g. `https://jira.example.com/browse/{0}`): ticket ids then open their ticket.
- **+ Add item** adds a row for an item you forgot to track, to type its tenths in.
- **Copy** puts the week on the clipboard: one row per item, one column per day, tab-separated, numbers in your
  Windows format (`0,3` in French). **No ticket** stands out until those tasks get a `#12345`.
- Data older than 5 weeks is removed automatically.

**Tray**
- Closing the window keeps Daybook running in the tray, for the clock and its reminders (said once per session).
  Click the tray icon to open it; right-click for **Timesheet**, **Stop tracking** and **Quit Daybook**.
- One Daybook at a time: starting it again brings the running one to the front.

**Standup**
- Click a name to give them the floor; the previous speaker is marked done automatically.
- **Next ▶** or the **Space** key moves to the next person.
- Each person gets an equal share of the meeting. Their bar shrinks green → amber, and turns red when they go over.
- Meeting clock shows the time left, then the time over.
- Right-click a name to mark them **away today**, or **off until** tomorrow, end of week, end of next week, or a
  date you pick (vacation, sick leave… no reason asked). Off people skip standups automatically and come back the
  next working day after their last day off; click them in the **Away** list to bring them back early.
- Right-click someone done to let them **talk again**.
- **My standup notes** lists your 📣 tasks: done yesterday, and doing or planned today.
- Order is shuffled by default. Every action can be undone from the toast at the bottom; there are no confirmation dialogs.

**Retro**
- Three columns: **Went well**, **Didn't go well**, **Ideas**. Type in the column it belongs to and press **Enter**.
- Each subject shows the day it was noted. Click to rename, hover and click **✕** to delete (with undo).
- During the retro, tick a subject once it's discussed. **Clear N discussed** removes those and keeps the rest for
  next time (with undo).

**1:1**
- Two modes, like Standup: **prep** before the meeting, **call** during it.
- **Prep** lists **Issues & asks**, then **My objectives** for the semester, each with a count. Groups with something
  in them are open, empty ones stay folded; click a title to fold or open it. Click a line to edit it, hover and click
  **✕** to delete (with undo). An objective you haven't talked about in 3 or more 1:1s shows
  **Not mentioned in last N 1:1s**.
- The add box at the bottom: on its left, pick where it goes (**⚑ objective ▾** opens the list, or **! Issue**), type
  and press **Enter**. The choice sticks, so adding several things to the same place is just typing.
- A win that fits no objective goes under **Outside objectives**, always last: it is kept for the review like the rest.
- On **Today**, hover a task and click **→ 1:1** to send it to an objective, **Outside objectives** or **Issues & asks** (the task stays as it is).
- **Start 1:1 ▶** opens the **call** view, made for screen share: big text, read-only, issues first, then only the
  objectives with something to share (no reminders). Tick what you covered; the add box takes new issues only.
  Closing the app keeps you in the call. **← Back to prep** leaves without recording anything.
- **Done with 1:1** moves ticked subjects to **Semester review**, removes ticked issues, keeps the rest for next time
  and goes back to prep (with undo). An issue still open after a 1:1 shows **Raised N×**.
- **Semester review**: everything shared, grouped by objective, all editable. Click a date to change it, add an
  outcome (what your manager said), or send a subject back with **Not discussed**. A forgotten win goes in through the
  same add box at the bottom (objectives only), counted as shared today. **Copy** puts it all on the clipboard as
  plain text.
- A semester has no fixed dates: you start the next one with **Start new semester** after your review. Objectives
  carry over (edit them with **Edit**), and past semesters stay readable from **Semester review**. From mid-June and
  mid-December, a hint reminds you the review is coming.

**Edit team**
- Type a name and press **Enter** to add it. Paste a multi-line list to add several at once.
- Click a name to rename it, drag **⋮⋮** to reorder, hover and click **✕** to remove (with undo).
- An **Off until Fri 31 ✕** tag shows who is off; click its ✕ to end it early.
- No Save button: changes are stored immediately.

## Requirements

- Windows 10 or 11
- To run: [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)
- To build: [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)

## Getting started

Run from source:

```bash
dotnet run --project src/Daybook.App
```

Publish a single-file exe (needs the .NET 10 Desktop Runtime on the target machine):

```bash
dotnet publish src/Daybook.App -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

Then run `publish\Daybook.App.exe`.

## Data

Everything is saved automatically under `%AppData%\Daybook\`:

- `team.json`: team, meeting length and "off until" dates.
- `tasks.json`: your tasks, and the date of the last morning check-up.
- `time.json`: tracked time, work hours, ticket link, and the day types and numbers typed in the timesheet.

Delete a file to start that part over.
The standup itself (who has spoken, timings, "away today") lives in memory only and starts fresh on each launch.

## Project structure

```
Daybook/
├── design/
│   ├── daybook.ico        App icon (16, 24, 32, 48, 64, 128, 256 px)
│   └── icon-sheet.png     Designer's icon sheet, source for the .ico
├── src/Daybook.App/       WPF app (MVVM with CommunityToolkit.Mvvm)
│   ├── Models/            Team, Teammate, DayTask, TaskList, WorkDays
│   ├── Services/          TeamStore, TaskStore: JSON load/save
│   ├── ViewModels/        Today, Checkup, Standup, StandupNotes, EditTeam, Toast (undo), Main (tabs)
│   └── Views/             TodayView, StandupView, EditTeamView
└── tools/IconGen/         Builds daybook.ico from icon-sheet.png
```

Dependencies: [CommunityToolkit.Mvvm](https://www.nuget.org/packages/CommunityToolkit.Mvvm) and
[gong-wpf-dragdrop](https://www.nuget.org/packages/gong-wpf-dragdrop).

## Updating the icon

If the designer sends a new sheet as `.webp`, convert it to PNG first: Windows' WebP decoder drops transparency.

```bash
ffmpeg -i new-sheet.webp -pix_fmt rgba design/icon-sheet.png
dotnet run --project tools/IconGen -- design/icon-sheet.png design/daybook.ico
```

The tool removes the sheet background and shadows, cuts out each icon (the designer drew the small ones separately, so they stay crisp), and writes every size into the `.ico`. It expects the sheet's seven icons: 256, 128, 64, 48, 32, 24 and 16 px.

## Design principles

The UI follows Steve Krug's *Don't Make Me Think*:

- **Obvious what's clickable.** People waiting are buttons; people done are plain text.
- **One primary action** per screen (**Next ▶**, **Add**).
- **Undo instead of "Are you sure?"**
- **Few words, sensible defaults**, editing kept out of the run screen.

## License

[MIT](LICENSE)
