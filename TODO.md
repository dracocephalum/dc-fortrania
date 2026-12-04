# TODO

Open items for this repository that are not a ticket yet: steps
initialization could not finish, decisions deferred, manual actions still
owed. Each entry says what would close it, so it can be picked up cold. When
an item becomes real work, open a ticket and remove it from here; when it is
done, remove it. An agent that leaves something unfinished, blocked, or
undecided adds it here rather than mentioning it once in a conversation.

## Decisions pending

- [ ] **The translator's tunables lie loose among its settings.** What
      changes the code a translation writes, and not what is translated or
      where, sits at the root of the settings beside the paths and the
      projects: `inlineTextConstants`, `plainArrayLoops` and
      `allowsArgumentAliasing` today, and
      those the plan has to come, the run length a copy is done at once
      from, a translation fixed to one place for working buffers, the
      setting that clears or fills every local, and the warnings
      silenced. Most are about speed, and each was added on its own, with
      a name of its own making. Close by: one group in the settings for
      them, the ones for speed together, with one way of naming them,
      each saying what it costs and what it gives, and settled before the
      settings are public in the cleanup round.
- [ ] **The plan still speaks in the reference sources' words.**
      `PENDING.md` was written beside the library Fortrania was made to
      translate, and says kernels, the kernel pool and the toolkit where a
      reader of this repository would say files, saved state and the
      reference sources. The rules have been reworded, and `DESIGN.md` for
      the most part. Close by: each section reworded as it is next
      touched, or moved to `DESIGN.md` when it is built.
- [ ] **Whether a chain of calls that returns to a unit is reported when
      translating.** What a routine called again while it runs meets is
      decided, `PENDING.md`, *Working buffers: what is not built*, and
      all but the setting that has it throw is built. Left open there is
      a warning for a chain the translator can prove. Close by: choosing,
      when the setting is built.
- [ ] **The plan says some things in more than one place:** what a
      record costs to read, under input and output, under the
      measurements and under mapped files; the page that cannot be
      touched around the arena and the setting that clears every local,
      which are here too; and the tunables of the first entry above,
      which the plan lists under its settings. Close by: each said once
      and pointed at, as its stage of `ROADMAP.md` is taken up.
- [ ] **Where the publishing pipeline runs.** `PENDING.md`, *Before
      Fortrania is published*, has what weighs in it. Close by: choosing,
      before the first release.
- [ ] **The release pipeline is not written.** Decided: pushing a tag
      starts it, `v` and the version for everything that follows the
      root `Version.props`, the component's folder name before it
      (`build/v0.3.1`) for a component with a file of its own; it builds
      that commit as a release and publishes to nuget.org, and nothing
      else ever publishes there. It refuses a tag that is not the version
      in the code, a commit that is not on the default branch, and a
      version nuget.org already has. It also makes the release on the
      repository's host and attaches the command to it as a program that
      stands alone, `PENDING.md`, *What the command does not do yet*.
      Close by: the workflow, and trusted publishing set up on the
      nuget.org account, before the first release.
- [ ] **Nothing stops a version that was released from being built
      again.** `Version.props` holds the next release's number and is
      raised by hand after a release; a ci build made before it is raised
      sorts below the release it follows. Close by: a step of the ci
      pipeline that fails when the version in the code is already on
      nuget.org, once there is a release to compare with.
- [ ] **A build on a developer's machine has no feed.** It is numbered
      `-dev` and packed to whatever folder is named; nothing reads it
      from there. Close by: a folder feed named by an environment
      variable, if testing a change in the repository that uses the
      packages turns out to need one.
- [ ] **Nothing makes a translation clear what it takes from the stack.**
      It is left as the stack had it, as FORTRAN leaves it, and a program
      that reads a local it never set shows that only by a wrong answer.
      Wanted: a setting of the translator's that has every local cleared,
      or filled with a value that stands out, for finding such a program.
      Close by: the setting, and what it writes in place of the class's
      `[SkipLocalsInit]`.
- [ ] **The benchmarks measure code compiled once, without a profile.**
      `tools/benchmarks` turns the runtime's tiered compilation off so that
      a short run measures one thing, and so measures none of what a
      long-running program gains from its own profile, a call compiled
      into its caller above all. Close by: a job that runs with tiering on
      and warms up until the code has settled, in a process of its own,
      for the figures of a change that turns on a call's cost.
- [ ] **A paired figure moves with where the compiled code lies**, as
      `tools/benchmarks/README.md` says. Close by: each
      comparison measured in several processes of its own, the order of
      compiling varied, and the range of their ratios reported in place
      of one.

- [ ] **The arena of working buffers has nothing around it.** The runtime
      has the arena, `BufferArena`, with its regions and its copies, and
      translated code keeps its buffers there where a context says. A
      page that cannot be touched at each end of a copy is decided and
      not built: it needs the operating
      system's own calls to protect memory, one way on Windows and
      another elsewhere, which the runtime has none of so far. Close by:
      the two pages, with a platform that has neither call left as it is
      now, and `docs/rules/portability.md` saying so.
- [ ] **A call through an argument takes a whole copy of the arena.**
      Each such call opens a copy as large as the first, every region in
      it,
      113,528 bytes for the reference sources with their test program,
      though the procedure called and what it reaches mostly need a
      small part. Ways to take less, each with more code behind it: a
      copy sized by what the procedure called can reach, which the
      translator knows for one of its own; copies that share one piece
      of memory and start where the chain that led to the call ends,
      which needs that end known when the call is made; or a copy's
      memory given back when the outermost call returns. Close by: the
      bytes a copy really uses measured over the reference sources'
      tests, and one of these taken if they are far below a whole one.
- [ ] **What of input and output is safe on several threads is to be gone
      through as a whole**, once the rest of it is built. A `FortranIO`
      and its providers may now serve several contexts at once, each on
      a thread of its own, and each piece was made safe or marked as it
      was built: the list of providers, the names a `MemoryFileProvider`
      holds, a buffered disk file that must not be open twice, a
      console's file that several contexts write to. Close by: one pass
      over every type a context can share, saying for each what may be
      done at once and what may not, with a test for each promise and
      the promise in its `<remarks>`. What is promised is written down,
      `DESIGN.md`, *What several threads may do at once is one boundary*,
      and files kept in memory are held to it by tests; the pass is every
      other row of that section's table, and anything shared that the
      table does not have.
- [ ] **How the runtime's objects come by one another is to be gone
      through as a whole**, once input and output is built, with the pass
      over threads above. A `FortranContext` makes some of what it holds
      and is given the rest: its options, the shared `FortranIO` and
      `FortranHeap`, its own `FortranIOContext` and `FortranHeapContext`,
      its `StateMemory` and `BufferArena`, and a `FortranIO` its
      providers. Each was settled as it was built: what is passed to a
      constructor and what is made inside, who disposes what was given
      and what was made, what may be replaced after construction, and
      which of them a translated library reaches through the context.
      Close by: one pass that says for each type what it is given, what
      it makes and what it disposes; whether the shared ones and a
      context fit a host's service container as they are, a shared
      service registered once and a context for each scope; and what is
      changed, before the cleanup round decides what is `public`. For
      input and output it is decided, `PENDING.md`, *One policy for a
      `FortranIO`, over providers that only give bytes*; a context, its
      heap and what it holds are still to be gone through, and whether
      `Register` on a context stays beside a provider of streams.
- [ ] **A file's count of units is kept until a host lists the files.**
      Where `Share` is said or the files are synchronized, a `FortranIO`
      counts the units on each file in a table, and takes a file's
      count out only when a host lists `FileEntries` and finds no unit
      on it. A program that opens many files of many names keeps a count
      of some 150 bytes for each, sequence and all, for as long as the
      `FortranIO` lives. Close by: the count taken out when the last unit
      on the file is closed, measured against making it again at the
      next `OPEN` of a file opened over and over.
- [ ] **A file synchronized has one sequence, whatever is written of it.**
      A write to any record has a read of another, at once, made again;
      with another context writing a file in memory without a pause, a
      record of 64 bytes took 466 to 536 ns to read where it took 146
      to 223 not synchronized. A sequence for each part of a file, of
      some kilobytes, which a read looks at only where it reads, would
      keep a read of one record from a write of another. Close by: such
      parts measured against one sequence, alone and while written.
- [ ] **The screen and the keyboard are found outside the rules.** A
      unit a program starts with is the context's own writer or reader,
      or the console's provider the options name, or the one named
      `ConsoleFileProvider`, and nothing otherwise; no rule takes it,
      and where nothing gives it a file it is `FortranFile.NullConsole`.
      A rule that takes the units a program starts with, by which of
      the three each is and by the context's tag, would make the console
      one more thing the policy says. Close by: how a rule says the
      screen or the keyboard, what is left of `ConsoleProvider` and of a
      context's own writers, and the default kept as it is.
- [ ] **A path pattern splits the name at every match.**
      `FortranFilePathPattern.IsMatch` makes an array of a name's
      segments each time it is asked, some 150 bytes an `OPEN` for each
      rule with a `Path` the name is asked of; a context's own
      `FortranIO` that leaves a file to the shared one pays it for every
      such rule of its. Close by: a match over the name as a span, with
      nothing made, measured against what is there.
- [ ] **A heap is a service as a `FortranIO` is.** `FortranHeap` is
      made from a `FortranHeapOptions` a host's settings bind to, as
      `FortranIO` is from `FortranIOOptions`, and a context is given its
      heap to its constructor, between its options and its `FortranIO`,
      in place of `FortranContextOptions.Heap`. Close by: the options,
      the constructor of each, and the context's order of parameters
      `(options, heap, io)`.
- [ ] **The constructors of the shared services and the context take
      no defaults, once the hosting package registers them.** Decided:
      every parameter of `FortranIO`'s constructor is required, with
      nothing left to a default, so that what a host gives is always
      what it said, whether in its own code or through the hosting
      package's calls; the heap's and the context's are looked at the
      same way. The program a translation emits makes its `FortranIO`
      with none given today, and then names a disk provider, a heap and
      options of its own, or takes them from the runtime, so that it
      needs no package of hosting. Close by: the constructors with no
      defaults, the emitted program and the hosting package's
      registrations changed together, with the interfaces below in
      view.
- [ ] **The shared services are given interfaces once what they offer
      has settled**, `IFortranIO` and `IFortranHeap`, so that a host can
      put a stand-in in their place in its own tests and register them
      as a container expects. Not before: an interface fixes what it
      offers, and both are still changing with the plan in `PENDING.md`.
      Close by: both interfaces, the classes implementing them, and the
      runtime taking the interface wherever it is given one.
- [ ] **A snapshot of a disk's file opens the file twice.** Whether one
      that is kept is still the file's is asked of a handle of its own,
      when the file was last written and how long it is, and the
      snapshot is then read through the file the provider gives, which
      says nothing of its handle. Every other provider's file is opened
      once for both, `FortranIO.OpenSnapshot`. A file the provider gives
      saying its handle, where it has one, would let the disk's be opened
      once too; that is a member of `FortranFile`, so it waits for a
      second reason to have one. Close by: the handle said by the disk's
      file, and the snapshot taking the time and length from it.
- [ ] **What a program unit's first use costs is looked at again for a
      library of thousands of units.** A program unit's class makes its
      one instance when a statement of the unit is first reached, which
      took 0.2 to 0.3 ms a unit where it was measured, and 40 bytes of
      heap. For the 141 units of the reference sources that read or
      write that is nothing that shows. `DESIGN.md`, *A class that holds
      its own instance was taken from nine ways to hold what a unit is*,
      has the ways it was taken from, of which an empty class passed by
      its type costs nothing at first use, and the type as the type
      argument of a method written into its caller is then checked by
      the compiler as the instance is. Close by: counting the units that
      name a unit or a file in the first such library to be translated,
      a numerical library say, measuring a run of it, and changing what
      is passed if the first uses show. How it was measured: a script
      wrote a program of so many units in each form; each form was built
      by itself, beside one with none; and each was run in a process of
      its own several times, for the time and the memory of first use,
      the size of the file, and what a statement costs once compiled.
- [ ] **A method too large for the just-in-time compiler to optimize
      takes a large frame, whatever the setting for working buffers.**
      Eight methods of the reference sources' test program are past the
      size at which that compiler stops optimizing, which leaves them
      slow code and frames of up to 25 KB; the library itself has none
      such. There were nine, with frames of up to 130 KB, before a
      library kept its character constants in one block. Not done
      either: a method reaches another library of its program through a
      property at each call, which is a call where the compiler's
      allowance for writing in line is used up. Close by: parting a
      method past a size into several, and the library taken once into
      a local.
