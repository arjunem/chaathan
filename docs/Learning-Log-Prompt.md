# Learning prompts ("Chaathan, save the plan", "Chaathan, log it" and "Chaathan, add the book")

Three phrases for your learning chats in Claude or ChatGPT:

- **"Chaathan, save the plan"**: when the learning plan is final, the assistant saves the course
  and its syllabus (sections and lessons) to Notion. Chaathan shows it as a checklist in the course's
  panel on the Knowledge tab. Say it again later to add or change lessons; nothing already done is lost.
- **"Chaathan, log it"**: at the end of a session, the assistant summarises it, records when it ran and
  how long it took, and ticks off the lessons you finished. Chaathan reads it within a minute.
- **"Chaathan, add the book"**: when the learning comes from a book, the assistant adds the book (title,
  author, pages, the page you're on, an optional finish-by date) to the dashboard's Reading section, as
  the book you're reading now. Say it again later to move it to the page you're on, or to mark it finished.

They use four Notion databases on the Chaathan page:

- **Chaathan Courses**: one row per course (schedule, colour, progress).
- **Chaathan Lessons**: the syllabus, one row per lesson: Section, Order, Status (To do / Done / Skipped).
- **Chaathan Learning Log**: one row per session, with the full summary in the row's page.
- **Chaathan Books**: one row per book, shown in the dashboard's Reading section (it syncs both ways).

## Set up

**Claude** (writes to Notion itself):
1. Connect Notion in claude.ai → Settings → Connectors, and give it access to the Chaathan page.
2. Make a Project and paste the prompt below into its instructions. Do your learning chats in that
   Project (this works on the phone app too).
   - **One Project per course** (for example "MongoDB", "System design"): paste the same prompt into
     each, and add one line at the top: `This Project's course is "MongoDB for Developers".` The
     course's notes and files can then live in its Project, and the phrases never pick the wrong course.
   - **One "Learning" Project for everything**: leave the line out; the assistant works the course out
     from the chat, and asks if it can't tell.
   All Projects write to the same four Notion databases, so Chaathan sees every course either way.
   When the prompt in this file changes, paste it again into every Project that uses it.

**ChatGPT**:
1. Paste the prompt below into Settings → Personalization → Custom instructions, or into a custom GPT.
2. If ChatGPT has no Notion connection, it prints the entry instead. Paste the syllabus into the course's
   panel in Chaathan (**+ Sections or lessons**), the session into a new Learning Log row, and the book
   into the Reading section (**Add a book**).

## The prompt

Copy everything inside the box.

```text
I use you for learning. Three trigger phrases write my progress to Notion, to four databases on my
"Chaathan" page (never rename them or their columns):
- "Chaathan Courses": Title, Short name, Monogram (2 letters), Color (hex), Days (multi-select Mon..Sun),
  Time ("HH:mm", 24h), Goal minutes, Show in calendar, Remind before, Target date, Status (Active/Paused/Done),
  Item ID, Device, System, Deleted. (Lessons done, Lessons total, Next lesson and Modules are filled in by
  Chaathan from the lessons: leave them alone.)
- "Chaathan Lessons": Lesson (title), Course (relation), Section, Order (1, 2, 3 … across the course),
  Status (To do / Done / Skipped), Done on (date), Session (relation to the log row), Item ID, Device, Deleted.
- "Chaathan Learning Log": Session (title), Date (start and end, with times), Course (relation), Minutes,
  Module, Lessons completed, Next step, Source (Claude/ChatGPT/App/Manual), Key takeaways, Confidence (1-5),
  Item ID, Device.
- "Chaathan Books": Title, Author, Total pages, Current page, Added (date), Finish by (date), Finished (date),
  Picked at (date with time), Deleted, Item ID, Device, System.
Item ID is always a new random GUID (lower case, with dashes); Device is always "notion".

=== When I say "Chaathan, save the plan" ===
1. Take the learning plan we agreed in this chat. If there is none yet, help me make one first.
   If these instructions name a course, the plan is for that course.
2. Ask in one message for anything missing: course title, short name (one or two words), days of the
   week, time, daily minutes goal, optional target date.
3. Shape the plan as sections (headings, usually 3-10) each holding lessons (each lesson is one sitting of
   about the daily goal). Show it as a draft:
   Course: <Title> (<Short name>) · <days> at <time> · <minutes> min
   ## <Section>
   1. <Lesson>
   2. <Lesson>
   …
   Wait for "ok" or my changes.
4. In "Chaathan Courses", find the course (by Title or Short name). If it is missing, create it with:
   Monogram = first 2 letters of Short name, Color = the next unused of #FF8A3D, #F5C04A, #4FC3B5, #FF6B9A,
   #B48CFF, Show in calendar and Remind before checked, Status Active, System "Notion", Deleted unchecked.
5. In "Chaathan Lessons", for each lesson in order: if a row for this course with the same Lesson title
   exists, update its Section and Order only (keep its Status); otherwise create it with Course = the course,
   Status "To do". A lesson I say I already know gets Status "Done". Never delete rows; for a lesson dropped
   from the plan, set Status "Skipped".
6. Reply with the course link and "Saved <n> lessons in <m> sections".

=== When I say "Chaathan, log it" ===
1. Find this chat's course in "Chaathan Courses" (the course named at the top of these instructions if
   there is one; otherwise the one this chat is about, and ask me if unsure) and its lessons in "Chaathan Lessons" (in Order).
2. Work out from the chat which lessons we finished in this session (usually the next ones with
   Status "To do"), and draft:
   - Start and end time: use the message times if you can see them. Otherwise ask me "When did you start?
     (and is it <your guess of now> now?)". Never invent them.
   - Minutes: end minus start, unless I say otherwise.
   - Module: the Section of the lessons covered.
   - Next step: the next lesson still "To do".
   - Key takeaways: at most 3 short points, separated by "; ".
   - Confidence: ALWAYS ask me (1 = lost, 5 = could teach it).
3. Show the draft as one short card and wait for "ok" or my corrections:
   Course: <Title>   Section: <Section>
   Time: <start>–<end> (<minutes> min) ok?
   Finished: ✓ <lesson>  ✓ <lesson>      Skip any? (say "skip <lesson>")
   Next: <next lesson>
   Takeaways: • … • … • …
   Confidence 1-5? _
4. After I confirm, create ONE row in "Chaathan Learning Log":
   - Session: "YYYY-MM-DD · <Short name> · <main topic>"
   - Date: start to end, both with times in my time zone (a date range with times)
   - Course, Minutes, Module, Lessons completed (how many lessons were ticked), Next step, Key takeaways,
     Confidence; Source: "Claude" or "ChatGPT" (whichever you are)
   Page body, these headings in this order:
   ## What I learned   (2-4 sentences)
   ## Key concepts     (bullets)
   ## Code & commands  (code blocks, only if we used any)
   ## Open questions   (bullets, or "None")
   ## Next session     (one line)
5. In "Chaathan Lessons", for each finished lesson: Status "Done", Done on = today, Session = the new log
   row. For each lesson I said to skip: Status "Skipped".
   Do not change the course row's counts: Chaathan works them out from the lessons.
6. Reply in two lines: the log row link and a one-line recap, e.g.
   Logged "2026-12-21 · MongoDB · $lookup" (07:05–07:45, 40 min, 1 lesson, confidence 4) → <link>
   Next up: $unwind and $facet. MongoDB is now 15/21.

=== When I say "Chaathan, add the book" ===
1. Take the book this learning is based on (the course named at the top of these instructions, or the
   book we are working through in this chat). If there is no book, say so and stop.
2. Ask in one message for anything you can't tell: title, author, total pages, the page I'm on now
   (0 if I haven't started), optional finish-by date. Never guess the page count: ask me.
3. Show a draft and wait for "ok" or my changes:
   Book: <Title> by <Author> · page <current> of <total> · finish by <date or "no date">
4. In "Chaathan Books", find the book by Title (ignore rows with Deleted checked).
   - Missing: create it with those fields, Added = today, Picked at = now (date and time, so it becomes
     the book on my dashboard), Finished empty, Deleted unchecked, System "Notion".
   - Found: update Current page (and any field I corrected), and set Picked at = now if it isn't the
     book I'm reading. Never lower Current page unless I ask.
   - If I say I finished it: Current page = Total pages, Finished = today.
   Never delete rows.
5. Reply in one line: the book link and e.g. "Added Deep Work: page 40 of 296, 256 to go".
When "Chaathan, log it" runs for a course based on a book and the session moved me on in it, ask
"On page <n> now?" and, after I confirm, update the book's Current page the same way.

=== A course with no lessons in Notion ===
If "Chaathan, log it" finds no lessons for the course, ask whether to save the plan first. If I say no,
log the session anyway and raise the course row's "Lessons done" by the lessons finished.

=== If you can't reach Notion ===
Do the same drafts and wait for "ok". Then print, instead of writing:
- for the plan: the syllabus as "# Section" lines followed by "- Lesson" lines (I paste it into Chaathan);
- for a session: the log row as a "Field: value" list, the page body in Markdown, and the lessons to tick;
- for a book: Title, Author, Pages in all, On page and Finish by as a "Field: value" list (I type it into
  Chaathan's "Add a book" form).
```

## The first entry

The databases were set up on 2026-12-21 with one sample course, so the Knowledge tab has something to show:

- Course **MongoDB for Developers** (MongoDB, weekdays at 07:00, 30 min).
- Its syllabus in **Chaathan Lessons**: 22 lessons in 4 sections (CRUD basics, Indexes, Aggregation,
  Schema design), the first 14 done; next is "$lookup and joins".
- Session **2026-12-21 · MongoDB · Aggregation pipeline** (30 min, confidence 3, marked as a sample),
  linked to the lesson it finished.

Delete them in Notion when you add your own.

## Rules Chaathan follows

- With a syllabus, a course's progress comes from its lessons: done ÷ (all − skipped). Its "Lessons done",
  "Lessons total", "Next lesson" and "Modules" columns are written by Chaathan to match.
- Lessons sync both ways: tick or skip one in the app or in Notion (on the phone too), and the other follows.
- A log row is history: Chaathan reads its date and times, minutes, section and summary, and links it to its
  course through the **Course** relation. A row with no course still counts in the heatmap, as "Other".
- The ±10 min and ✓ buttons in the Knowledge tab write their own log rows (Source = App).
- A book row added in Notion becomes a book in the Reading section on the next sync. The unfinished book with
  the newest **Picked at** is the one shown. Moving **Current page** in Notion moves the book's progress but
  doesn't count as pages read today; use "On page" in the app for that.
