# Pending

Approaches that are decided and not built yet. Each section says how
something will be done and why, so that whoever builds it does not have to
decide again. The types and assemblies named here do not exist until they
are built; the names are the ones the code is to use.

When a section is built, its reasoning moves to [`DESIGN.md`](DESIGN.md) in
the same change, and the section is deleted here. What is merely owed or
undecided is in [`TODO.md`](TODO.md), not here. The order things are to be
done in, and what waits for what, is in [`ROADMAP.md`](ROADMAP.md), which
names the sections here that hold each stage's detail.

## Text outside ASCII is not handled yet

`DESIGN.md`, *What emitted code looks like, and why*, has what is built: a
`CHARACTER` value is a run of single bytes, the bytes are taken to be
UTF-8, and a .NET `string` exists only where the runtime meets the
system. Left to do:

- **A character constant with a character outside ASCII is refused.** It
  is to be written as its UTF-8 bytes, as every other constant already
  is. Its length is then its bytes and not its characters, where the
  reference compiler counts whatever the encoding of its source file
  makes of it; that is a variance, to be written down when this is
  built.
- **Text the runtime stores to a field is cut where the field ends**, the
  command line and what else a context supplies from .NET strings:
  inside a character of several bytes as readily as between two. It is
  to be cut before such a character, with blanks after it, so that
  nothing broken is passed inward.

## A checked build stands in for the bounds checks

`DESIGN.md`, *What emitted code looks like, and why*, has why every
argument is an address and what follows from it. Not built:

A wrong index through a pointer corrupts memory silently, so a
translator fault would surface far from its cause. Most arrays in a
source do have declared dimensions, and in a checked build the translator
emits a test of each index against them that fails at the faulty
statement. The regression tests are to run against the checked build;
the published package is the unchecked one.

It is the same translation with tests added. The checked ways of reaching
memory under *The language written and the safety of what is written are
two choices* are another thing: they change how an argument is passed.

## Saved state is placed at translation and loaded at run time

Measured from the declarations of the main library: 327 of its 1,415 program
units keep state between calls, 100.9 MB in all. The 50 units that keep more
than 4 KB hold all but about 0.1 MB of it, the kernel pool alone 26 MB, and
only 0.7 MB belongs to variables a `DATA` statement initializes. A program
that converts times and nothing else should not pay for the rest, so state
is not all allocated with the instance.

Two decisions are kept apart, because the second cannot undo the first.
Of them the emitter so far has one placement, *Lazy*, and one loading, on
the first call; `DESIGN.md` describes it. The shared block, the choice
between placements and every choice at run time are still to be built.

**Placement, by the translator.** A unit's state is either part of one block
shared by all such units, which exists as long as the instance does and is
reached at a fixed offset with no test, or a block of its own behind a
pointer, which the unit's routines test on entry. An option of the
translator chooses:

- *Auto*, the default: shared below a size, 4 KB unless told otherwise, and
  separate from there up.
- *Eager*: all shared. No routine tests anything, and all the memory comes
  with the instance.
- *Lazy*: all separate.

The translator's project file can also name single units to place one way
or the other, whatever the mode.

**Loading, at run time.** A separate block is allocated on the first call
that needs it, or with the instance; the translated library carries its
default and the program that creates an instance may override it, for all
such blocks or for named ones. This reaches only what the translator placed
separately: a unit in the shared block cannot be deferred afterwards, which
is why placement is the translator's to decide and not the runtime's.

The values of `DATA` statements are written when the block they belong to
is created.

**Memory is zeroed unless asked otherwise.** FORTRAN leaves a saved variable
undefined until it is given a value, so a conforming program never reads
what the allocation left there, and memory that is not zeroed is faster to
get when blocks are reused, as they are when instances come and go. But the
reference build keeps saved variables in storage the system zeroes, so
nothing has ever shown that the sources do not lean on it. Unzeroed memory
is therefore an option and not the default, and it is to be offered only
after the regression tests give the same results with the memory filled
with zeros and with each of two other patterns; filling with a pattern stays
available as a third choice for that purpose. Local variables differ: the
reference build already leaves them unset on every call, so local arrays are
not zeroed.

Where the memory comes from is the context's, under *A context's native
memory comes from one heap*.

What an allocated and untouched block costs, and what the test on entry
costs, were to be measured before the defaults are fixed, and are for
Windows: *Measurements still to make*, *Saved state*, has the answers and
what is left.

## One caller at a time, and a pool of contexts

A context is not safe for two callers at once, since the routines of its
libraries share state. A managed layer over them is to detect it: each call
marks the context as in use with an interlocked exchange and fails if it
already was, at a cost of a few nanoseconds, with an option to turn the
check off. It is not
tied to a thread, because code that awaits may resume on another thread and
still be one caller. The translated layer below has no such check.

A context also holds the kernels loaded into its libraries, so making one
for each request of a server means loading them again each time. The
fitting pattern there is a factory that keeps a pool and lends from it, and
what it pools is contexts, each whole with its libraries, never a library
by itself: a library is nothing without the context it was made over, and
the libraries of one context belong together.

The factory is told once how a context is made and which kernels it is to
hold. What it hands out is a lease: the caller uses the context's libraries
through it and disposes it, which gives the context back, so a lease can be
registered with a dependency-injection container as a transient or a
per-request service and ends with the request. Before a context is lent
again its error state is reset. Open questions for when it is built: what
happens to a context whose borrower loaded or unloaded kernels or changed
the kernel pool, discarded or restored; how many contexts the pool keeps
and whether a caller waits or gets a new one when all are lent; and whether
a context with its kernels loaded can be copied, block for block, more
cheaply than a new one can load them.

The factory is not the toolkit's alone, since any translated program is
hosted the same way. It is to be a project of its own beside the runtime, a
hosting package, which also takes what spans contexts: settings read from
the host's configuration, memory shared between them, and registration with
the usual container. The translator and the runtime depend on none of it.

## A context's native memory comes from one heap

Two parts of the runtime take native memory today, each by itself:
`StateMemory` with `NativeMemory.AllocZeroed` for what units keep between
calls, and `BufferArena` with `NativeMemory.AlignedAlloc` for each copy of
the working buffers. They are to take it from one owner, the context's
`FortranHeapContext`, `context.Heap`, which takes its chunks from a
`FortranHeap` that contexts may share. *Input and output as a whole: what
is decided* has the rule the two names follow.

- **A block never moves.** Its address is held for as long as the context
  lives, without a `fixed`, and may be handed to native code later. So a
  block is native memory, or an array of the pinned object heap, which the
  collector never moves; never an ordinary array, which it may.
- **What a call asks for:** a size, an alignment, and whether the block is
  to be zero, which saved state needs and working buffers do not. Nothing
  is ever made larger: FORTRAN 77 allocates nothing as it runs, and every
  size is known when a library is made or a procedure first called.
- **What a block is for is counted:** saved state, working buffers, and
  later the buffers of input and output, so that a context says in one
  place how much it holds and of what, where `StateMemory.Allocated` and
  `BufferArena.Bytes` each say their own today.
- **Nothing is freed before the context is.** What a context holds lives
  as long as it does, so blocks are carved one after another from chunks of
  some tens of kilobytes, and a context takes a few chunks, not a block for
  every unit. That is an arena's way, a region freed whole, and
  `FortranHeapContext` is that region, beside `BufferArena`.
- **Where the chunks come from is the shared `FortranHeap`'s to choose**,
  among three:
  - *Native memory*, as now: given back the moment the context is
    disposed, and kept until the process ends if it never is.
  - *The pinned object heap*, `GC.AllocateArray<byte>(length, pinned:
    true)`: managed, so a context that is never disposed is collected with
    its memory, and counted with the rest of the managed heap. It comes
    back only when the collector next collects generation 2, aligns its
    data to 8 bytes, so a larger alignment is had by offsetting into it,
    and is zero unless `AllocateUninitializedArray` takes it. The chunk is
    held by the context as long as an address into it may be used.
  - *A pool of pinned chunks*, shared between contexts in a few sizes as
    `ArrayPool` buckets arrays: a context disposed gives its chunks back
    and the next takes them, so that contexts made and dropped per request,
    transient or scoped, cost no allocation once the pool is warm. A chunk
    taken again is cleared, where one new from the system often comes
    zero. Not `ArrayPool<byte>.Shared`, whose arrays are not pinned and
    would have to be pinned for a context's whole life, which fragments
    the heap they lie in. The summaries give each unit's state and each
    project's arena, so the sizes are chosen from what translations hold.
    It belongs to the hosting package, with the pool of contexts above,
    which spares a context its kernels where this spares it its memory.
- **Which is the default is measured**: a chunk taken and given back, and
  a context made, used and disposed, over each kind. A context serves one
  caller at a time, so its `FortranHeapContext` needs no lock; the
  `FortranHeap` it shares with others does.
- **A host may give the heap**, by the context's options, as it gives a
  `FortranIO`.
- **A block freed by itself is still to be designed.** What a file
  written in memory holds is large, ends before its heap does, and is the
  shared heap's and no context's; so is what a later standard's
  `ALLOCATE` takes. Whether one contract, a region with an address, a
  length, an owner and whether it may be written, serves these and a
  file's store alike is settled with them.
- **No call is on a computation path.** Memory is taken when a library is
  made, on a unit's first call and when a deeper copy of the arena opens,
  so a heap behind an interface costs nothing that can be measured; it is
  measured all the same, as `docs/rules/performance.md` asks. A profile of
  the toolkit's quick test families puts taking and freeing native memory
  under 1% of their time, each family a context of its own.

`StateMemory` and `BufferArena` keep their own members, so the code a
translation emits need not change, and this may come after the toolkit's
translation is committed. An earlier library for translated C, outside
this repository, had a heap of this kind and more besides: the allocators
of COM, a block made larger, a call when one is freed. What is above is the
part of it a FORTRAN 77 program needs, its pinned and pooled blocks among
it.

## A context's environment variables

`GETENV` reads the process's environment today, wherever the context is.
A context is to have environment variables of its own, as it has a command
line:

- **`FortranContextOptions.EnvironmentVariables`**, an
  `IReadOnlyDictionary<string, string>`. Left `null`, the context passes
  every name through to the process's environment as it is when asked, as
  it reaches the file system. Given, the context has exactly those, and
  nothing of the process's: a host that wants both copies the process's
  and adds its own.
- **A name is compared as the context's system compares it**: without
  regard to case where `IsOSPlatform("windows")`, with regard to it
  elsewhere.
- **`FortranContext.GetEnvironmentVariable(name)`** answers in either case,
  `null` for a name with no value, and is what `GETENV` calls. A plugin's
  code reads a library's parameters through it, so that a host sets them
  as it sets the variables.
- **Text, not objects.** `GETENV` gives text, so a value of any other type
  would be made text to reach it; a plugin that wants a number reads one.

## What the command does not do yet

`DESIGN.md`, *The command is `fortrania`, and its first word what to
do*, has what is built. Left to do:

- **A program that stands alone**, for a machine without .NET installed:
  the command published whole, one file for each system and processor
  it is built for, named `fortrania` as the tool is. It is attached to
  the release on the repository's host, where such files are looked for,
  by the pipeline that releases the packages, from the same commit.
  Other programs of this repository that are worth handing out go the
  same way.
- **More first words than `translate`.** The command's shape leaves room
  for them; none is planned. Fetching the sources, once thought of as a
  word of its own, is part of translating, by `--fetch`.
- **A word can have other names.** A word typed short is found today
  only where what was typed is its start, so `cs` is `csharp`, and `vb`
  would not be `visualbasic`. Each word is to carry the other names it is
  known by, and one of them typed whole stands for the word:
  - *Whole only.* A name of this kind is never shortened and takes no
    part where a start is looked for, so it makes no start ambiguous that
    was not.
  - *Looked for first*, before a start is, and after the word itself.
  - *The help names them* beside the word they stand for.
  - *For a person at a prompt*, as a start is: a script, a build file and
    a document write the word.
  - *Built with the second target*, since `csharp` has no other name to
    carry. Wanted so far: `msil` and `cil` for `il`, and `vb` for
    `visualbasic`.

## What a translation's settings do not do yet

`DESIGN.md`, *What is translated is set out in settings files, and the
project is its own*, has what is built: the settings, their rules, the
project they make, and the translator that translates one project or
several from them. Left to do:

- **How much header to write**: the one written now, only the
  `<auto-generated>` lines, or none. A setting with those three values.
- **A variant's own includes.** A variant's files look for an `INCLUDE`
  beside themselves and then in the source's `includes`, so one whose
  platform's copy of an include file differs from the base's finds the
  base's unless it lies beside it. A variant may want `includes` of its
  own, when a platform's package keeps them apart.
- **An architecture a host gives.** A context's architecture is the
  process's, so a variant for another is not run on this machine: it would
  run on this architecture all the same. Should a program need one tested
  here, the context would take an override as it takes `OSPlatform`.
- **How long a run of an array is done at once.** A loop that only
  copies or fills an array is given to the runtime from sixteen
  elements on, a number measured on one machine of 64 bits and written
  down twice, in the translator for a length it knows and in the
  runtime for the rest; `DESIGN.md` has it under *A loop that copies or
  fills an array is done at once where it is long*. A setting is to
  give another, for a platform where the two ways cross elsewhere, a
  processor of 32 bits say. The translator would then write the number
  into each test it emits and not leave it to the runtime's constant,
  so that a translation carries what it was tuned to. Not built until a
  platform is measured that wants another.
- **Whether a library's class and its methods are public or internal.**
  They are public.
- **The convention**, the shape procedures present to their callers. It
  is built as a type a caller of the translator can derive from,
  `EmitConvention`, with Fortrania's own as the default and that of `f2c`
  supplied, so that code written against that translator's output can
  call ours; it decides names, how a logical result comes back and where
  the length of a text argument goes. A settings file cannot name one
  yet. It is to decide one more thing: whether an argument the procedure
  never writes may be passed by value, which *Measurements still to make*
  has under *Arguments by value*. Under `f2c` every argument stays an
  address.
- **The diagnostics each emitted file switches off for itself**, which
  are fixed.
- **An interface over a library's public routines.**
- **Whether the source's comments are carried over.** They always are.
- **The placement of saved state**, under *Saved state is placed at
  translation and loaded at run time*.
- **The runtime as source**, under *The runtime can be handed out as
  source*.

## What a translation reports is written to a file, and later has codes

A run's errors and warnings are lines of text today, each a file, a line
and what is wrong, in the form compilers use, so that a build shows them
against the FORTRAN source. Two things are to be built with the text as
it is, and a third follows when it has been designed with care; none
waits for another.

**A run writes what it reported to a file**, in SARIF, the format the
tools around a build read: the C# compiler writes it, an editor shows it,
and a host of repositories shows its results on the lines of a pull
request. The command takes where to write it, as it takes where the
inventory goes. Each result has its level, the source file and line, and
the text. A format of our own would be smaller and easier to read by eye,
and was not taken: nothing would read it.

**The build package says them again where it does not translate.** A
project is translated only where something it was made from changed, and
on every other build nothing runs to report anything, so a warning is
seen once and then not again. The package is to read the file of the
last run and report what it holds, as warnings of the build.

**What a run finds beyond messages is in the file too:** the arguments a
call passes as one storage, the arguments passed as another type than
the procedure declares, and the variables that lie off their alignment,
which only the translator's caller can ask for today. Each is a result
of its own kind there, a note where it is no warning. How much stack
each procedure can take is a table and not a finding, and goes to a file
of its own if it is wanted.

**Each kind of message is to have a code, errors and warnings alike.**
Not before the set has been designed as a whole: a code is a promise,
and the grouping has to make sense to someone who meets one number of
it. Until then the text is all there is, in the lines and in the file,
which holds a result without a code as readily as with one.

- **The codes are Fortrania's own.** No standard gives FORTRAN's
  messages codes: the language's standards number only what a statement
  of input or output hands back as it runs, and leave those numbers to
  each compiler; the reference compiler names its warnings by the option
  that turns each on and gives its errors no name at all, and the codes
  of other compilers are their own.
- **`FTN` and digits**, for now; how many digits, and what the first of
  them says, is part of the design.
- **To be looked at first:** how the compilers and tools that have such
  sets grouped theirs, and where the grouping served and where it was
  outgrown; and every message Fortrania has, sorted by what a reader
  does about it, which is what a group is for.
- **What is settled of them:** a code never changes its meaning and is
  never given to another message; a document lists each with what it
  means and what to do about it; a message names its code as a build
  expects, `file.f(845): warning FTN0000: ...`, so that a build's own
  settings silence one or make it an error; and in the file the codes
  are the rules, each with the address of its entry in the document.
- **What a program does as it runs is not among them.** The status a
  statement hands back stays the reference compiler's, as `DESIGN.md`
  has it.

The file and the build package's part belong to `ROADMAP.md`, *A first
release*. The codes come when their design is done, before or after it.

## Translating as a step of the build

Built: `DESIGN.md`, *A project translates its FORTRAN as it builds*, has
the package. Left to do:

- **The translated library's repository committing what it writes.** It
  takes the package, with its settings files beside the project file of
  each project; what the build writes, each project's summary with it, is
  ignored there until the translation is committed.
- **Two settings files that name one download differently are refused**:
  the same variable naming the same folder with another address or hash.
  A run sees both and does not check yet; a build sees only the files of
  one project, so across projects this is a check of the repository's.
- **The runtime as source** can come the same way: the package adds the
  runtime's files to the compilation, as *The runtime can be handed out as
  source* describes.
- **An editor's build of a project's design** runs no translation, and a
  translation that lies outside the project's folder is not seen by the
  editor until a build has written its inventory.
- **Sources can be fetched**, as `DESIGN.md` describes under *A variable
  can say where to download the folder it names*. Still to come: the
  archive format of the toolkit's own packages, `.tar.Z`, which .NET does
  not read.

## Input and output still to build

`DESIGN.md` has what exists, and it is all the main library of the
reference sources uses: 256 statements in 69 program units. Left for the
rest of the reference sources and for other programs:

- `ENDFILE`, which no source of the reference sources uses.
- `END=` and `ERR=`, which are jumps and come with them: *Jumps: what
  FORTRAN 77 allows is what the target language allows*.
- A unit given otherwise than by an integer, and an `INQUIRE` that names
  both a file and a unit.
- Unformatted sequential access, and formatted direct access, which come
  with the calls of *Input and output as a whole: what is decided*;
  `BACKSPACE` is translated for formatted sequential access only.
- The other answers `INQUIRE` can give, and `BLANK` in `OPEN`.
- In formats: `G`, `T`, `TL` and `TR`, `H`, `BN` and `BZ`, `S`, `SP` and
  `SS`, and a scale factor with `F`. The runtime gives a format error for
  each.

**The screen and keyboard are to be files, asked for as any file is.**
Units 6, 0 and 5 are the one place where a statement reaches nothing a
provider gave: they write to and read from what a context's `Output`,
`Error` and `Input` say, which take text and not bytes, so nothing a host
writes can choose, wrap or see who wrote there. Decided, and not built:

- **Each of the three is a request**, made when the unit is first used,
  with no name and saying which of the three it is;
  `FortranFileRequest.StandardUnit` is there for it.
- **What answers is a file that cannot seek**, `FortranFile.CanSeek`: it
  takes bytes in the order they come, a line at each call, and the
  position it is given means nothing to it. The same shape serves a pipe
  and any stream that cannot seek.
- **A context starts with none**, as a process started by another may be
  given no console. Left alone, a request for one of the three is
  answered by a file that drops what is written and is at its end when
  read; the process's own console is a provider a host adds.
- **The three properties stay**, as the context's own that is asked
  before any provider, as a stream registered under a name is.
- **What the runtime has to change.** A read that gives fewer bytes than
  asked is the end of a file today, and at a keyboard only a read of
  none is. Nothing may be read ahead of the statement that wants it, or
  a prompt comes late. A sequential file is cut off after the last
  record written, which such a file is not to be asked. And bytes become
  characters across calls, by a decoder that keeps what one call left
  unfinished, in an encoding the console's provider is told: what is
  written there today is taken for UTF-8, and a byte past 127 of a
  program in another encoding shows as a mark for a character that is
  none.
- **Before it is built**, what a `CLOSE` of unit 6 followed by a `WRITE`
  does is fixed by a test, and a line written is measured against
  today's.

A further way wanted is to turn what the toolkit writes to its error
output into an exception, which interrupts where the original only
informed, and so depends on how the code being run uses that output.

A program translated to run on its own has the console, as the FORTRAN
did; a library leaves the screen and keyboard unset, and the managed
layer decides what it shows of what the program writes there, its error
messages above all. Five things about files are decided and not built:

- A program's contexts are to be configurable from the host's settings, the
  usual application settings among them. `FortranContextOptions` is what
  they are read into; which memory a program's libraries keep their
  variables in is to join it. Several named contexts are wanted, each its
  own program.
- A registered stream belongs to one context while it is registered. A
  stream has a single position, so it is not shared between contexts or
  read by the caller in the meantime.
- What a disk file costs per record, read and written with one system call
  each and no buffer, against a buffered or memory-mapped file, is for the
  benchmark project. A first measurement, of the toolkit's tests that
  handle many kernel files, found a record's read at some 15 µs and its
  write at 20 µs, on a slowed machine, and both small beside what opening
  files cost there, where a scanner looks at each file that was written
  when it is next opened; a buffer has yet to show it
  is worth what it complicates, which is a file open in two units or two
  programs at once.
- A buffer for a disk file is a provider's choice and not the runtime's.
  `DiskFileProvider` is to take a size for one, and then opens a file as
  a buffered stream in place of the bare handle; left at none it is as
  today, which stays what a program gets without asking. Which files get
  one is then a matter of which provider a request goes to. It suits a
  file written in sequence, a log say, and a file with one must not be
  open twice, since each opening has a buffer of its own. Measured when
  it is built: many short records written in sequence, with and without.
- A provider is extended by wrapping it, since those of the runtime are
  sealed. Two classes hand everything on to what they wrap,
  `DelegatingFortranFileProvider` and `DelegatingFortranFile`, and a
  host overrides what it wants done before or after: an `OPEN` logged, a
  name changed, the bytes of every record counted. A provider can also
  be added with a condition, a function of the request, for the common
  case of one that is to answer for some files only.

**A file read from memory, loaded or mapped.** The runtime reads every
file through `FortranFile`, which has a length and reads and writes at an
offset, both `long`. A file whose bytes a host gives, and one written in
memory, are built. Two more ways of having a file in memory are decided,
each a region of memory behind the same contract: an address, a length,
an owner that keeps the memory alive and is disposed with the file, and
whether it may be written.

- **Loading** takes a block the size of the file, aligned to a page, and
  reads the file into it once, unbuffered where the system allows it, so
  that a large file is not held in the system's file cache as well while
  it is read. After that nothing is read from disk and no page fault
  comes, which suits a program that uses most of a file and wants every
  call to take the same time.
- **Mapping** maps the file into memory, reads nothing at first and then
  only the pages used, and shares them with other processes; it is
  *Memory-mapped kernels*, below.

A program still copies each record it reads into its own variables; what
memory saves is the system call for each one. A pinned array holds at
most about 2^31 elements, so under 16 GB of `long`; native memory and a
mapping have no such limit.

**A file written in memory is to grow past 2 GB.** The provider that
keeps files in memory holds each in one array of bytes, so under 2 GB.
Kept in an array of `long` a file reaches 16 GB, with every record
starting on an 8-byte boundary; blocks from the shared heap, chained,
have no limit at all. To be chosen when a file that size is first wanted,
since the tests write nothing near it.

## Input and output as a whole: what is decided

Decided, and built in part. The aim is that a developer controls where each
file is and how it is reached, and that what they get without asking is
the fastest that is safe. `DESIGN.md` has what exists today, from *An
input or output statement is calls on the program's `FortranIOContext`*
on. Of the names below, `FortranIO` and `FortranIOContext` are in the
code, and the heap's two are the names it is to have.

**What changed the emitted calls came first, and is built.** The code a
translation emits calls the runtime by name, so a change to those calls
changes every translated file. A translation is made again by a build
and never edited, so a later change is a large diff and not a breakage,
and what was built first spares that diff: *What a translation emits is
as it is to stay*, below. The rest is behind calls a translation already
makes. In two profiles
of the toolkit's tests the runtime's input and output took about one
percent of the processor's time, with the files in memory; what it costs
with files on disk is still to be measured.

**Two names for each thing: what is shared, and what is a context's.**
`Fortran<Thing>` is a description, or a service a host sets up once and
may give to several contexts, safe for several threads.
`Fortran<Thing>Context` is that thing's state for one context: it changes
as the program runs, serves one caller at a time and takes no lock.

| Shared, set up by the host | A context's |
|---|---|
| `FortranIO`: what a file name is, the providers | `FortranIOContext`, `context.IO`: the units, the statement that is open, the buffers of a record and a line, the streams and bytes registered under a name |
| `FortranHeap`: chunks, blocks freed one by one, pooling | `FortranHeapContext`, `context.Heap`: the blocks a context holds for as long as it lives |

- **`FortranIOContext` is built, by a rename**: it is what the runtime
  called `FortranIO`, and a translated class declares its field by the
  new name and calls it as before. The shared service that takes the old
  name is built too: `DESIGN.md`, *A file name goes to the first
  provider that takes it, and a stream can be given a name*.
- **A unit number is one program's**, so two contexts each have a unit 10
  and the units are never shared. What is worth sharing is below them: a
  store is read at an offset, which is safe for several readers, so two
  contexts that open one kernel can read one copy of it.
- **Both of a context's are sealed classes with no interface.** A
  translation calls them for every value, and
  [`docs/rules/performance.md`](docs/rules/performance.md) keeps a call
  through an interface off that path. What a host writes is a provider or
  a store, called once for a file or a record.
- **A context given neither makes its own** and disposes them with
  itself. One a host gives is the host's to dispose.
- **A stream or bytes registered under a name stay the context's**, and
  are asked before any provider. A stream has one position and so is
  one context's, and what a host gives one program it need not give
  all. The screen and keyboard are to follow the same rule: the
  context's own first, then the shared providers.
- **The runtime decides nothing by who asked.** It is to serve any
  program. What it is told of a statement's origin it hands to the host's
  code and does not read.

**What a translation emits is as it is to stay.** What changed the calls
a translation makes is built, and `DESIGN.md` has each: *A statement that
names a unit or a file says which program unit it is in*, *The call that
begins a transfer is named for whether it has a format, and takes its
record by name*, and *An unformatted item says in what size its bytes
would be turned round*. What is left adds to those calls and changes
none:

- **Two of the four kinds of transfer are not built.** The translator
  refuses them as before, and each is a further form of a call that is
  there:

  | Statement | Call that begins it | |
  |---|---|---|
  | `READ (u, fmt)` | `ReadFormatted(unit, u, fmt)` | built |
  | `READ (u, fmt, REC=n)` | `ReadFormatted(unit, u, fmt, record: n)` | to build |
  | `READ (u)` | `ReadUnformatted(unit, u)` | to build |
  | `READ (u, REC=n)` | `ReadUnformatted(unit, u, record: n)` | built |

  `WRITE` has the same four.
- **`COMPLEX` gives half its size** as the size its bytes are turned
  round in, since its two parts are turned round each by itself. It is
  said when `COMPLEX` is translated.
- **The rest keeps its shape.**
  - `END=` and `ERR=` are tests of the status a statement already gives,
    each followed by a jump, and come with statement labels.
  - A format stays a character value passed as bytes, and a `FORMAT`
    statement becomes a constant passed the same way. Formats once read
    could later be kept for a program unit, behind its descriptor, with
    no call changing; that is not designed.
  - The values of `STATUS`, `ACCESS` and `FORM` stay bytes, since each
    may be a character variable. `IOSTAT` and `Require` stay as they are.
  - What *Input and output still to build* lists besides adds an argument
    or a behaviour and changes no call.

**An unformatted sequential record has its length before and after it.**
FORTRAN leaves the layout to the compiler. The reference compiler writes
a 4-byte signed count of the record's bytes, the record, and the count
again, in the machine's byte order; the compilers in use today write the
same, so files pass between them. The second count is what `BACKSPACE`
steps back by. An empty record is two zeros, and the end of a file is
where it ends.

- **The runtime puts the counts on and takes them off**, between the
  statement and the store. A store sees bytes at an offset as before, so
  every store serves sequential files, a host's own among them, and a
  record is written by one call when its statement ends.
- **It is checked against files the reference compiler writes** when it
  is built.
- **A record of two gigabytes or more** is written by the reference
  compiler in pieces, a negative count marking one that goes on or one
  that went before. It is built when a record that size is wanted.
- **No other width of the count is offered.**

**An unformatted file of the other byte order can be read and written.**
A file is in the machine's order unless something says otherwise, as in
FORTRAN, where the standard says nothing of it and each compiler has an
extension. Three places can say it, the first that speaks deciding:

1. *The provider's answer for a file*, which a host's code gives from
   anything the request holds: the name, what the `OPEN` said, the
   program unit. The reference compiler can be told from outside only by
   unit number.
2. *`CONVERT=` on the `OPEN`*, the extension the reference compiler and
   Intel's share, which the translator passes as one more argument given
   by name.
3. *A default*, the context's from its options, and where it has none
   the shared `FortranIO`'s.

All three end as one flag of the unit, set when the file is opened, and
it holds for every unformatted transfer of the unit, sequential or by
record, and for the counts around a sequential record. The order is the
reference compiler's own, what is said from outside before the statement
and the statement before the default, so that a host can put a program
right without translating it again. A unit without the flag pays one test
for an item, which is measured before it stays. The reference compiler's
environment variable for this is not read: a context's variables are for
what the program asks for, and the options say it with a type.

**An extension of a compiler is taken where two agree and nothing
changes.** `CONVERT=` is outside FORTRAN 77. One is taken where the
reference compiler and another compiler in wide use give it the same
meaning and it adds to a call without changing one, and then when a
program at hand needs it and not before.

**What a host's code sees, and what it does not.**

| Level | What the runtime does | What a host's code is called for |
|---|---|---|
| A statement that names a file: `OPEN`, `INQUIRE` by file, `CLOSE` that deletes | finds or makes the unit | the provider, with the name, what the statement said and the `FortranProgramUnit` |
| The call that begins a `READ` or a `WRITE` | finds the unit and the record's place | nothing |
| An item | copies or converts between a variable and the context's buffer | nothing |
| The store | reads or writes bytes at an offset | once for a record that is unformatted; once for a block read or a line written that is formatted |

- **Nothing a host writes is called for an item.** An item touches the
  context's own buffer and no object of the system's, so there is nothing
  outside the context to hand it to. An item may be when the store is
  called, the first of an unformatted record or one past the end of a
  block, and the read is still the open statement's.
- **A statement that names a file hands the provider one request:** the
  context that asks, the program unit, the file's name and what the
  statement said of it. It is a value passed by reference, so an `OPEN`
  allocates nothing for it. The program unit is the same for every
  context, so which program is running is the context's to say, and a
  context has a name, and what else a host gives it to be told apart
  by, from its options.
- **A `READ` and a `WRITE` hand over nothing.** The store is called with
  bytes and an offset, and learns more in one of two ways: it keeps what
  the request said when it was made, or it asks what statement is open.
- **A store can ask what statement is open:** its program unit, its unit
  number and its record number, `CurrentProgramUnit`, `CurrentUnit` and
  `CurrentRecord` of `FortranIOContext`. A host's trace then says which
  routine read which record of which file, and no call for a value
  carries more.
- **What a provider gives is one opening's own.** Bytes that two contexts
  share are behind two of these, each of which knows its context, so that
  who is asking always has an answer and what is shared stays the
  provider's business.
- **The provider answers with a store and what is true of it:** whether
  it may only be read, which FORTRAN 77's `OPEN` cannot say and the
  fastest stores need to know, and its byte order. The byte order is
  not built, and comes with the files of the other order.
- **A scratch file has no name**, so what tells two apart is the program
  unit that opened each. A failed `OPEN` with `IOSTAT` throws nothing and
  so has no stack, and the program unit is what a host's log has of it.
- **A program's routines are its own business.** The names a host sees
  are the translated library's, some of them private to it and changed
  from one version to the next. They are for a log and for the odd case,
  and a host that chooses a store by them is tied to that version.

**Whose memory a buffer and a file are.** The buffers of a record and a
line are small and end with the context, so they are its
`FortranHeapContext`'s. What a file written in memory holds is large, is
freed by itself, and outlives a context where two share the store, so it
is the shared `FortranHeap`'s, which the shared `FortranIO` is given.

**What of this is built** is in `DESIGN.md` from *A file name goes to the
first provider that takes it, and a stream can be given a name* on: the
shared `FortranIO` and its providers, the request, a context's name, one
opening's own file, and the unit and record a statement notes.

**Still to be built or settled.** None of it changes what a translation
emits:

- Wrapping a provider or a file, a provider added with a condition, a
  buffer for a disk file, and the screen and keyboard as files: *Input
  and output still to build*.
- A store whose bytes are in memory handing out a span over them in place
  of a copy, as an ability a store may or may not have.
- The heap: what a region is, to a file's store and to the heap alike,
  and the two kinds of block, *A context's native memory comes from one
  heap*. A file written in memory is to be one of its blocks, made
  longer where it is; what such a file holds is then guarded against two
  contexts on two threads, which it is not today.
- Settings read from a host's configuration, and how providers are set up
  where a host registers its services.

**What later standards add fits what is there**, and none of it is
planned. An encoding named on `OPEN` is a conversion in the context,
between characters and the bytes of a line, and a member of the request,
which has one already. A file reached as a stream of bytes is what a
`FortranFile` is. A `FLUSH` statement calls the `Flush` a file has. A
unit number the runtime chooses is negative, which the table of units
does not take yet. The larger work is the translator's: a second kind of
character changes how every character value is written.

## A setting for each variance from the reference compiler

The runtime follows the reference compiler wherever a program can tell the
difference, and [`VARIANCES.md`](VARIANCES.md) lists the places where it
does not. Each of
those was chosen for a library hosted in another program, and a FORTRAN
program translated to run on its own may count on what the compiler does.

So each entry of that list is to get a setting that turns the compiler's
behaviour back on, when a program is met that needs it and not before, with
the library's choice as the default. The settings belong with the rest of
what the runtime is told, *Settings for what differs by platform*, and a
program translated as an executable may want them all on at once, as one
choice of the translator's.

## An extended-precision variant

A translator option that maps `DOUBLE PRECISION` to a wider floating-point
type and generates the library a second time, for callers who want less
round-off inside long computations and accept the cost in speed.

What is known before starting: kernel files hold 64-bit values, so results
stay limited by their inputs; .NET has no built-in type wider than 64 bits,
so one has to be written or adopted; the toolkit's convergence tolerances
are tuned for 64 bits and need review; and the regression tests' expected
values no longer apply exactly.

## A variant with 16-bit characters

A translator option that makes the default `CHARACTER` kind a 16-bit unit
and generates the library a second time, so that a caller holding UTF-16
text, a .NET string, a COM string, or `wchar_t` on Windows, passes it
without converting. The two libraries can share one runtime and one
assembly. It is recorded and not planned: converting a short name to bytes
on the stack costs nanoseconds, and the price is a second library to test
and ship. What is known before starting:

- One library has one width throughout. Character values pass between
  units as bare addresses, so units cannot be mixed. The boundary is the
  runtime's input and output: text files are decoded and encoded, and an
  unformatted read or write turns each byte into one unit of the same value
  and back, since the fields of a binary file are of fixed width and some
  code reads characters as raw bytes.
- A kernel still holds bytes, so the variant stores no text a kernel could
  not hold before. File names outside ASCII need no variant: as UTF-8 they
  pass through the byte library untouched.
- Code that takes a character's code to lie below 256 has to be found and
  checked, and so has any `EQUIVALENCE` of character data with numbers.
- It is the default kind's width, and not every character's. Later
  standards have kinds a program declares, the reference compiler's
  32-bit one among them, and each of those would keep a width of its own.
- .NET's `char` is 16 bits on every platform, and `wchar_t` is 32 bits
  outside Windows, so this serves no `wchar_t` caller there.

## Memory-mapped kernels

An optional way of reading a kernel that is opened read-only, in place of a
positional read per record. It is to be added only if a benchmark shows it
is worth it, since a mapped file turns an input error into a fault and does
not suit a file that is being written.

## Conformance tests against a reference compiler

The reference sources do not use all of FORTRAN 77, so their regression
tests cannot show that the translator handles the rest. For that, and to pin
down behaviour the standard leaves to the compiler, the translator is to be
tested against gfortran, one small program at a time:

1. A FORTRAN program written for the test, exercising one construct and
   printing what it computes.
2. The output gfortran's build of it prints, committed beside it as the
   expected output.
3. A test that translates the program, compiles and runs the translation,
   and compares what it prints with the expected output.

The expected output is committed, so running the tests needs no FORTRAN
compiler; only writing a new program, or regenerating the outputs, does, and
then the compiler is found on the `PATH`. The programs are written for this
repository and are its own, unlike the reference sources, so they are
committed. Each construct in *FORTRAN 77 that Fortrania does not handle yet*
is added with its programs.

The same arrangement serves the runtime: how a number is formatted, what
list-directed output looks like and how an unformatted record is laid out
are each a program and its output.

It needs the emitter and enough of the runtime to print, which exist; it
is the last part of `ROADMAP.md`, *All of FORTRAN 77*. Until then the
compiler is used by hand to settle single questions, and what it settles
is recorded where the answer is used.

## Before Fortrania is published

Fortrania was begun beside the library it was written to translate, NASA's
SPICE Toolkit, and moved to this repository with its history. It holds
nothing of the toolkit's, so nothing stops it being published but its
readiness.

**Not before it has been tested on the toolkit, and made fast and clean.**
`ROADMAP.md`, *A first release*, has the order of what is left, and under
*Done* what is behind it: the toolkit's tests agreeing with the reference
compiler's build, the round for speed, and the command with its build
package. Two things of that order are decided here:

- **The cleanup round comes after the round for speed**, so that what it
  tidies is the code that stays. A published type is a promise, so what
  is `public` is decided type by type in it, the translation settings
  above all.
- **Which runtime a translation runs on** is built: one version number
  for the translator and the runtime, `DESIGN.md`, *A package's version
  is in the code, and the build says what kind it is*.

**Development packages come before all of that.** The translated library
is built in a repository of its own and takes the translator and the
runtime as packages, so packages of a development version are made from
the first pipeline on, long before a release. How they are numbered and
where they go is in `DESIGN.md`, *A package's version is in the code, and
the build says what kind it is*.

**It is the first repository with pipelines.** Those that build every pull
request and publish each merge are built; `DESIGN.md` has them under *A
package's version is in the code, and the build says what kind it is*.
Left:

- **A publishing pipeline, started by a tag and by nothing else.** It
  builds the commit the tag names, and publishes to nuget.org with trusted publishing, which trades
  a short-lived token for the pipeline's own identity, so that no API key
  is stored anywhere. nuget.org offers it to GitHub Actions; a publishing
  pipeline elsewhere, Azure DevOps say, would need a key, and that weighs
  in the choice `TODO.md` lists.
- **Its tests need nothing of NAIF's.** Fortrania's samples are its own,
  checked against the reference compiler by hand, so the pipelines need
  neither the toolkit's sources nor the compiler.
- **The reference compiler comes from the machine, not from a package.**
  No package of the .NET ecosystem carries gfortran, and one would weigh
  some hundreds of megabytes for each platform. Where a pipeline needs
  it, to check Fortrania's samples again, the pipeline installs it as a
  step of its own, as the Fortran community's setup action does on Linux,
  macOS and Windows runners. A test that needs it looks for it on the path
  and, where it is missing, says that it was skipped and why, and never
  passes in silence.

What is learnt setting these up, the steps, what failed and the rules
that came of it, is written down as it happens, to become rules and
templates of the agentics toolkit for every repository after this one.

## A tree between the analysis and the writers

The emitter once turned the analysed program into C# text in one step, so
that what it decided and what it wrote were mixed. The round for speed
put a tree in between, and is built on it:

    parse → analyse → lower to the program tree → passes → a writer

**The program tree is the program after lowering, with nothing of
FORTRAN's left in it.** Blocks, assignments, calls, loops and
conditionals; storage, as locals and saved state; typed
memory, as addresses and offsets; calls into the runtime, for text and
for input and output; and comments, as nodes of their own, so that they
pass through every stage. It is the translator's own, and so its shape is
ours, which is why the emitter writes text and not the C# compiler's
tree; see *Back ends beyond C# source*.

**A pass takes a tree and gives one.** Five exist: the layout of working
buffers, the character constants' block, equality of character values,
the loops over an array done at once, and the scalars kept in locals;
`DESIGN.md` has each.
Still to become passes:

- joining constants, which the emitter does as it builds the tree;
- the SPICE tool's platform rewrite, which becomes a pass the tool gives
  the translator rather than a second reading of its output; *Settings
  for what differs by platform* is the runtime's side of the same.

**A writer only writes.** Each is a walk over the tree, choosing no more
than spelling and layout, and the C# writer is the first.

**It is not the framework's CodeDOM, though it is the same idea.** CodeDOM
was one tree with a writer for each .NET language, and it has nothing for
what the translation is made of: no pointers, no `fixed`, no `stackalloc`
and no UTF-8 literals, each of which would be a snippet of C# text in the
tree. Nor does it change any more. Its neutrality was also only as wide as
what its languages shared, and so is this tree's: a writer for another
language needs a runtime in that language too.

**F# and Visual Basic are tried while the nodes are designed.** Not as
writers yet, but as a check that the tree is a common core with small
variations rather than C# in disguise. A few of the samples are written
by hand in each, to find what the core must not take for granted:

- **F#** has pointers, but a read or a write through one is a call of
  its native pointer functions rather than an operator. Its functions are expressions,
  with no `return`, `break` or `goto`, so an early exit is a flag or a
  restructured loop.
- **Visual Basic** has `GoTo`, `Exit` and `Return`, and no pointers at
  all; there, the managed-array shape under *Back ends beyond C# source*
  is the answer.

Each writer says which of these it has, pointers, jumps and early exits
among them, and a pass lowers what it lacks into what it has before the
writer sees the tree. Which differences the core holds and which a pass
removes is what the hand-written samples are to settle.

**How far it is.** The tree is built, and `DESIGN.md` has it under *An
expression is a tree before it is text* and *A program unit is a tree
before it is a file*: the emitter makes a tree of each program unit, and
the C# writer gives the same files, to the byte, that the emitter gave
before it, over the toolkit's 2,215, in no more time. What is left of
this section's plan:

- **Where a blank line goes among comments** is decided as the comments
  are added, from what stands before them, and is in the tree as a node.
  A pass that adds or takes away a statement beside a comment would
  leave the spacing as it was; the rule is to move to the writer when a
  pass first does that.
- **Types and parameters are text in the tree**: `double*`, `int n`, as
  C# spells them. A writer for another language needs them as nodes.
- **The part of a class that belongs to no program unit**, how an
  instance is made over its context, is still written as text.
- **The settings name no pass of a user's own**, and the tree is not
  public. Two settings switch a pass of the translator's off,
  `inlineTextConstants` and `plainArrayLoops`, and a third,
  `allowsArgumentAliasing`, the part of one that keeps arguments in
  locals.

**Opened to others last.** Once the tree has settled under the C# writer,
it is the published interface for tools of others: its types public in
the translator's package, so that a .NET tool takes and gives trees in
memory, and a JSON form over them for tools in other languages, with a
schema and a version in each file. Each published node is a promise, and
the reason this waits for the cleanup round.
After that, a translation's settings may name passes of a user's own, to
run before or after a stage.

## More that the translator can write more simply

What keeps the behaviour exactly is done without a setting, as
`DESIGN.md` has it under *Constants are joined when translating*; each of
these is known when translating, and each that is made for speed comes
with its measurement, as `docs/rules/performance.md` asks. A number is the
same only if it is the same bits the reference compiler gives, so a
rewrite of arithmetic is checked against that compiler and not argued.

- **A character value compared with another.** Done for equality,
  against a constant or a variable; `DESIGN.md` has it under *Equality
  of character values is tested as equality*. An ordering, `NAME .LT.
  'K'`, still goes through the runtime's comparison, and is rare.
- **A character value assigned.** One character to one is a store, and
  the runtime moves short values itself; `DESIGN.md` has it under *A
  short character value is assigned without the framework*. Left as
  calls: one character taken from a value whose length is not known when
  translating, and a blank assigned to a whole variable, which is a copy
  of one byte and a fill where a fill alone would do.
- **A whole array copied or cleared by a `DO` loop.** Done for the
  plainest loop; `DESIGN.md` has it under *A loop that copies or fills
  an array is done at once where it is long*. A loop over part of an
  array, one with a step, and one that copies character elements are
  left as they are.
- **A whole power of an integer known when translating.** A real raised
  to 2, 3 or 4 is done, in the runtime and not by a pass; `DESIGN.md`
  has it under *An integer power multiplies, in the reference compiler's
  order*. An integer raised to such a power still goes through the
  runtime's loop, and is rare in the reference sources.

The toolkit's translation is the measure of which are worth it: each is
counted there before it is built, as the joined constants were.

## Working buffers: what is not built

`DESIGN.md`, *Where a method keeps its working buffers is the context's to
say*, has what is built: a context chooses the stack or its arena, each
method with arrays or character variables takes them as one piece from
one or the other by a test on entry, each project has a region laid out
from its own calls, and a call through a procedure argument runs in a
copy of the arena of its own. Left to do:

- **A translation fixed to one mode**, stack only or arena only, a setting
  of the translator's that writes each procedure as one method with no
  test, no entry and no opener, and registers its project for that mode.
  The context already refuses a library translated for the other mode
  than it asks for; nothing yet makes such a library, the translator
  writing `BufferPlacement.Default` always. Since cores, a call inside a
  project makes one test, so what fixing saves is that test, under a
  nanosecond on a method that does nothing and nothing measured on one that
  works. Measured again since: a method that takes 64 bytes from the
  arena with no test takes 0.8 of what one that takes them from the stack
  with no test does, and the test costs a tenth on top of the stack's; a
  few nanoseconds a call, on methods that take buffers, and not tried on
  a whole run. Fixed to the stack, the gain is mostly code that is simpler to
  read and to set beside the FORTRAN: no region, the buffers taken one by
  one as before the pass. Fixed to the arena, a method would also have no
  `stackalloc`, and so no frame pointer or stack cookie, which measured
  fastest of all on a method that does nothing. The core against a method
  with no test is to be measured again before either is built.
- **A library's own default mode**, a setting of the translator's that
  makes a library prefer the arena where its context asks for neither,
  instead of the stack that is everyone's default now. To be settled
  first: which preference wins when a context holds libraries that
  prefer different modes. Not needed for speed so far: SPICE's quick test
  families, run three times in each mode turn about, summed to 520–541 s
  on the stack and 488–570 s in the arena, the same within their spread.
  The stack stays the default for the check .NET makes on it, which an
  overrun of a buffer in the arena does not have.
- **Arrays kept in a unit's block only for being too large for the
  stack**, over 4,096 bytes, are still there and not on the working side,
  so a unit's block holds more than its saved state; and a place for
  joining character values that would be longer is refused. On the
  working side both would take a place like any other buffer.
- **What a statement function takes** stays on the stack in both modes, a
  few bytes for a value on its way.
- **A procedure the host passes** reaches translated code through no
  forwarder, so the managed layer is to open and close a copy of the
  arena for it, `Push` and `Pop`, as a forwarder does.
- **The page that cannot be touched at each end of a copy of the arena**, and under
  the setting that clears or fills every local a known value after each
  method's buffers, checked when the method returns; `TODO.md` has both.
- **Guard bytes between regions** in a debug build of the runtime,
  checked as a copy is closed, against a mistake in the layout that would
  let one routine overwrite another's buffers with nothing to see.
- **The comparison to the last digit with the reference compiler's
  build**, which was not run again in the arena's mode.
- **A routine called again while it runs**, below.

**A routine called again while it runs is treated as the reference
compiler treats it.** FORTRAN 77 does not allow a procedure to call
itself by any way round, and leaves that to the program: a compiler need
not find it. The reference compiler does three things, tried with it, and
a translation is to do the same three.

- **A unit that calls itself is refused when translating.** A call in a
  unit to the unit's own procedure, or to another of its entry points, is
  an error that names the line, as the reference compiler's is; a build
  that translates fails with it. Built: the analysis finds it as it
  settles what each name of the unit stands for.
- **A unit reached again through others runs.** It sees what the first
  call stored in what the unit keeps, as it does in the reference
  compiler's build, where kept state is static. Built: `DESIGN.md`, *A
  kept scalar is in a local while its method runs*.
- **A setting has such a unit throw**, as the reference compiler's
  `-fcheck=recursion` has it stop, for finding such a call in a program
  thought to have none. Off unless asked for, since it refuses what the
  reference compiler's build runs. Not built.

What the setting writes: a flag of the instance for the unit, tested and
set where a method of the unit starts and cleared before every return.

- **Only where it can happen.** The translator already tells which units
  a call can come back into, for the locals: those on a chain of calls
  that returns to them, and those that can be running while a procedure
  passed as an argument is called. Only those carry the flag, so a
  project with neither is written the same with the setting as without.
- **A flag an exception left set matches nothing.** The boundary numbers
  each outermost call into a library, the flag holds that number and not
  a yes, and a method compares it with the number of the call it is in;
  so no method needs a `try` and a `finally` for it.

    if (_running_SEARCH == _context.CallNumber)
    {
        throw new FortranRecursionException("SEARCH");
    }

    _running_SEARCH = _context.CallNumber;

Not decided: whether a chain of calls the translator can prove returns to
a unit is also reported when translating, as a warning that names the
chain. It would cost a translation nothing as it runs, and is more than
the reference compiler can say, which sees one file at a time.

**Where the memory comes from** is under *A context's native memory comes
from one heap*, which takes the place of an earlier plan here, an
allocator in two layers. A block is asked for zeroed or not, what a unit
keeps zeroed and working buffers not; nothing is given back before the
context is disposed; and a pool shared between contexts belongs to the
hosting package. One thing of the earlier plan is kept for that pool: its
settings are one object that is never changed, only replaced whole, and
each taking and each giving back reads it once, so that changing them as
the program runs takes no lock, and a block taken under the old settings
is given back rightly under the new.

## Measurements still to make

[`docs/rules/performance.md`](docs/rules/performance.md) asks that a change
made for speed come with a benchmark, and `tools/benchmarks` is where one
is written. These are the questions it is to answer next, each a change
that is not to be made before it does. A question that is answered leaves
this list, for `DESIGN.md` where the answer shaped the code.

- **Arguments by value.** Analysis says which arguments a procedure never
  writes. A method now keeps a scalar argument in a local, `DESIGN.md`,
  *A scalar argument is kept in a local*, so the reading through an
  address is gone where it cost most; what is left to gain by passing
  such an argument as a value is the caller's side, a value in a register
  for a variable given an address, and is not known. It would change
  every such signature.
- **Whose arguments a call writes, more closely.** What a procedure does
  with an argument errs toward more: one passed down to a procedure that
  calls what it was passed counts as written. Calls are listed as
  breaking FORTRAN's rule on arguments for that alone, and their
  procedures left without locals. Counting what the reference sources
  list so, and what a closer answer would free, comes first. What is
  known without counting: the answer cannot be made close for a library.
  Which procedure a procedure argument stands for is settled by whoever
  calls, another project among them, so a library translated alone has
  to take such a call as writing what it is passed. A closer answer is
  for a program translated whole, which has every caller before it.
- **Saved state.** The two questions at the end of *Saved state is placed
  at translation and loaded at run time*, answered on Windows and for the
  reference sources. The six largest blocks of their main library, 89 MB
  together, zeroed as the runtime asks for them, took 3.6 ms to get and
  added nothing to the memory the process holds until written to, only to
  what it has reserved; written to on every page and then freed, 17 ms
  to free. The test on entry is a load and a branch, and shows in no
  profile. Left: the same on Linux and macOS, and what many contexts made
  and disposed one after another pay, which *A context's native memory
  comes from one heap* is about.
- **Records.** A record read by number is one system call, and one copy
  unless the item is the whole record. Kernel reading is made of these, so
  what a buffer of several records, or a mapped file, would save is the
  first thing to measure with the files on disk, as part of *Input and
  output as a whole: what is decided*.
- **Callbacks from native code.** What the two transitions cost when a C
  program passes one of the library's own exports as a callback, against
  the direct managed call, in a search that calls it per step.
- **Converting text at the managed boundary.** What turning a short .NET
  string into bytes costs per call, which is the whole case for *A variant
  with 16-bit characters*.
- **`MOD` of real values.** It is C#'s `%`, which the runtime does by a
  call to `fmod`, and SPICE reduces angles and times with it. `fmod` is
  exact, so only an exact form may take its place, or the results move;
  the question is whether one is faster.

The functions of the mathematical library are not among these. `SIN`,
`EXP`, `ATAN2` and a real exponent call the platform's C runtime, as the
reference compiler does, which is why the two agree bit for bit; a
faster form of our own, or `Math.FusedMultiplyAdd` where the reference
compiler multiplies and adds apart, would give that up. A form of our own
that gives the same results on every platform would be a variance to
offer, not a measurement to make.

## Messages in other languages

Not designed yet; what follows is the idea and what it has to answer. A
program's messages are character constants in its source. A translation
could give each one a number, write them all to a file beside the code,
and have the program ask the runtime for the text of that number in the
context's language, with the constant itself as the answer where there is
none. Languages are then made after the translation and apart from it,
as assemblies or files of their own.

**What makes it possible.** A character value is an address and a length
already, so a message of another length is passed as easily as the
constant; and constants are joined when translating, so a message
written across continuation lines is one text to translate.

**What it has to answer.**

- **Which constants are messages.** Most are not: a keyword compared
  with, a name looked up, a format, a file name. To translate one of
  those is to break the program. So the settings are to say where
  messages are, the argument of a procedure that takes one, the first of
  the reference sources' `SETMSG` say, and nothing is taken for a
  message that the settings do not name.
- **A number that lasts.** One that counts constants in order changes
  when a source does, and every translation made so far with it. A
  number worked out from the text, and from where it is used if the same
  text is to be told apart, stays with its message.
- **No cost where it is not used.** A translation without the setting
  writes the constant as now. With it, a context that has no language
  gives the constant back after one test; one that has a language looks
  the number up in a table, which is to be an index and not a search.
- **Bytes, not characters.** The runtime's text is UTF-8 bytes, and a
  FORTRAN program cuts, pads and wraps by the byte. A message in another
  script can be cut inside a character or wrapped at the wrong width,
  and a longer one is cut where it is stored in a variable of fixed
  length.
- **The language is the context's**, as its files and its console are,
  and not the thread's.

**Who decides what is a message, and when.** The decision is made while
the translator still has the FORTRAN expression and its names, and the
program tree carries the outcome: a node of its own for a message, with
its number and the constant, which a writer turns into the call that
asks. By the time an expression is tree, a constant is an address and a
length and nothing says what it was for.

- **A classifier first.** One question, put for each character constant
  with a small account of its use: its text, its program unit, and what
  it is there as, the argument of which procedure in which position, the
  value given to which variable, a format, one side of a comparison. The
  answer is whether it is a message. The one that comes with the
  translator goes by rules in the settings; another can be given in its
  place, and may know what no rule says.
- **Passes of a user's own later**, when the tree is public, as *A tree
  between the analysis and the writers* has it. A classifier shows a
  caller one small record; a pass shows the whole tree, and every node
  shown is a promise.
- **A message that goes by way of a variable** is not seen where it is
  passed: `MSG = '...'` and, lines later, `CALL SETMSG ( MSG )`. To be
  counted in the reference sources before anything is built for it. A
  rule for a constant assigned to a variable that the same unit then
  passes as a message may be enough, without following values about.
- **Every constant is listed**, in the file the numbers go to, with its
  use and whether it was taken for a message, so that what the rules
  missed can be found by reading.

**How a message is reached.** A constant that is not a message is at a
place in its library's text block, fixed when the program is translated.
A message cannot be: its bytes and its length differ by language. So a
message is reached by its number in a table of addresses and lengths
that the context fills for its language, the constants' own where it
has none. That is one load more than a constant costs, and only
messages pay it.

**A first trial is to take little.** Only what is passed whole to a
procedure that shows it or stores it as one message, an error message
above all, and nothing a program takes apart. Where a procedure wraps
what it shows, it wraps by the byte and at a width in bytes; for a
language whose characters are several bytes, or whose words are not
parted by blanks, the runtime would have to offer the wrapping, by
characters and at the boundaries of words, and the program be made to
use it. That is a change to a program's own routines and not to its
constants, and is not part of a first trial.

## Back ends beyond C# source

The emitter writes C# source text from a tree of its own, with no tree of
C# objects in between: the output's shape is fully ours, the
original comments have to pass through, and there are over a million lines
to write. That is the back end the translated library is built with, and the
only one that runs everywhere, since it needs nothing at run time. The tree
between, under *A tree between the analysis and the writers*, is the
translator's own and keeps all three; each back end below starts from it.

Analysis is to leave nothing in its result that only a C# emitter could use,
so that other back ends remain additions. Three are wanted, none before the
C# one works. All of them make FORTRAN loadable at run time, as a plug-in to
a .NET program, which the C# back end alone does not.

- **Compile the emitted C# in memory.** The same emitter, then the C#
  compiler as a library. It costs nearly nothing to build, and a large
  dependency and a compile at start-up to use. It needs a just-in-time
  compiler.
- **Emit intermediate language directly.** A second emitter and real work,
  wanted mainly for `GO TO`: a branch there can go anywhere, where C# cannot
  jump into a block. It also needs a just-in-time compiler.
  - *It is to be a target of the command as well,* named where `csharp`
    is today, `fortrania translate il`. What it writes is intermediate
    language as text, a file for each program unit as the C# target
    writes one, and a project of the SDK for such files,
    `Microsoft.NET.Sdk.IL`, which has the platform's assembler build
    them. So a translation is still source that a build compiles, a
    comment of the FORTRAN can still pass through, and translating as a
    step of a build works as it does. It needs no C# compiler and nothing
    at run time.
  - *What that project needs is to be found out first:* the SDK is a
    package that a project names with its version, it fetches an
    assembler for the system it builds on, and how far its makers
    support its use outside their own repositories is not known here.
  - *The word is `il`*, which is what the platform's own tools and
    documents say. `msil`, its older name, and `cil`, the standard's,
    stand for it where typed whole: *What the command does not do yet*.
- **Build expression trees.** `System.Linq.Expressions` has an interpreter,
  so this is the one that can run FORTRAN where no code can be generated,
  slowly. Its jumps can enter a block too.

What expression trees accept was measured on .NET 10 and shapes that back
end. A by-reference parameter works, as does passing an array element by
reference, compiled and interpreted. A pointer type is refused outright. A
`Span<T>` is refused as a local and through its indexer, and as a parameter
compiles to an invalid program. An address held as a native integer is an
ordinary value there: it can be a parameter, be moved by an offset and be
passed on, and the memory behind it is read and written by calling small
unsafe helper methods of the runtime, one to read and one to write. A helper
that returns a reference is no use, since a call cannot be assigned to.

So that back end has two possible shapes, to be chosen when it is built:

- Addresses as native integers, over the same unmoving memory as the C# back
  end. It shares the runtime and can call compiled translated code and be
  called by it, at the cost of a helper call for every element.
- Managed arrays with an offset, never a pointer or a span. Its code is
  verifiably safe where the C# back end's is not, and it shares nothing.

Neither shape is tied to expression trees; *The language written and the
safety of what is written are two choices*, below, has what each means for
a translation written out as source. The second, written out, is how a
language without pointers or spans, Visual Basic for one, could be a
target of the translator with every access checked: an array argument is
an array and a
starting index, a single value is passed by reference, and text is bytes
with an offset and a length. Three things about it are worth knowing ahead:

- FORTRAN 77 has no recursion, so a local array can be allocated once and
  kept by the library instance; after the first call nothing is allocated.
- Every array access is bounds-checked, and an array argument costs two
  values where a pointer costs one.
- A call that leans on arguments being passed by address has no direct
  form. A single value given where an array is expected needs a temporary
  array copied in and out, and storage read as another type, by such a call
  or by `EQUIVALENCE`, needs runtime helpers that copy or reinterpret bytes.

None of these is for the translated SPICE library, which ships as compiled
C# so that it runs where code cannot be generated at run time.

## The language written and the safety of what is written are two choices

Nothing here is built, and none of it comes before the first release. It
is written down so that the tree and the runtime are not shaped against
it. Two things a translation could be asked for are kept apart: which
language its source is in, and how much of what it does to memory is
checked. Neither decides the other.

**How memory is reached, from least checked to most.**

- **Addresses, unchecked.** What is built. Every value is behind an
  address, nothing checks a subscript, and the speed is what that buys.
  Its memory need not be native for this: with a context's chunks taken
  from the pinned object heap, under *A context's native memory comes
  from one heap*, all of it is the collector's, and still reached by
  address.
- **Checked, with spans and references.** A convention of its own: a
  single value is passed by reference, an array or a character value as a
  span, kept state lies in arrays, and a procedure argument is a
  delegate. A subscript outside its array is then an exception and no
  longer a store somewhere else. It is slower by the checks, and by how
  much is to be measured before it is built. Storage read as another
  type goes through the framework's reinterpreting of a span.
- **Checked, with arrays and offsets.** The second shape under *Back ends
  beyond C# source*, for a language that has neither pointers nor spans.

A translation's settings would name the convention, as they name the
target framework today. The first is the default and stays the one the
measurements are made on.

**Which language is written.** A writer decides spelling and nothing
else, so a language is a writer over a tree that holds only what the
language has. Two routes follow, and they differ by convention and not
by language.

- **Another .NET language over the unchecked convention, through the
  runtime's package.** The nearer route, and the one to try first. An
  address is a native integer in the language, and the runtime, which
  such a translation refers to as a package and cannot take as source,
  has small procedures written in line that read and store through one.
  The tree and its passes stay as they are; the writer spells a
  dereference as a call. What each language lacks is made up for in the
  tree before its writer runs:

  | In the tree today | Visual Basic | F# |
  |---|---|---|
  | a read or a store through an address | the runtime's procedure | its own native pointers, or the same |
  | buffers taken from the stack | not there: the arena only, which a context can already ask for | its own |
  | the address of a local | not there: such a local lies in the buffers | its own |
  | a call through the address of a procedure | the runtime's procedure for that many arguments | the same |
  | a character constant as bytes in the assembly | the library's block, loaded by the runtime | the same |

  Nearly every argument is an address or a whole number, so a procedure
  of the runtime for each count of arguments covers the calls through
  addresses. Integer arithmetic that wraps, division of whole numbers,
  and a real value cut to a whole number are spelled differently in each
  language, and are the writer's.
- **Any language over the checked convention with arrays and offsets.**
  A tree that is legal for the language with the least can be written by
  every writer, the C# one among them. It is the slowest of the three and
  shares nothing with compiled translations of the other conventions.

**Languages outside .NET.** The tree is not C#'s: Rust, Go and C each
have addresses, and a writer for one is the smaller part of the work. The
larger part is the runtime again in that language: formatted input and
output, the character procedures, a context and its memory. C would add
what its compilers differ in, which is settled there by conditional
compilation and is a reason against it. None is planned.

**What has to hold for any of this,** and is checked when the tree is
finished, under *A tree between the analysis and the writers*:

- Every statement is a node; none is text a writer passes through.
- A pass that works on meaning (a scalar argument in a local, a loop
  done at once, equality tested as equality) runs before a convention is
  chosen and serves all of them. A pass that works on where memory lies
  (the working buffers, a library's block of constants) belongs to the
  convention it is for.
- The checked conventions need the tree one step higher than it is: an
  element of an array, a part of a character value and an argument
  passed by reference are still to be seen as that, where today they
  are already an address and arithmetic on it. Lowering from that to
  addresses is then one pass, and to spans another.

## The runtime can be handed out as source

Translated code needs the Fortrania runtime. `DESIGN.md`, *A project file
is written only when asked*, has the ways that are built: its package in
the translator's own version, which is the default for a library and a
program alike, or a project. One more is decided and not built: the
runtime's own source files written out beside the translated ones, so
that everything compiles into one assembly with no second file to ship.
It suits a program, a plugin, a trimmed or ahead-of-time compiled
program, and anyone who has to vet each dependency. Its cost is that a
fix to the runtime reaches such a user only when the files are written
out again, so it is asked for and never the default.

The runtime is its own project and assembly, never part of the
translator, and translated code references nothing else of Fortrania. Its
source files are to be embedded in the translator as resources, the very
files the runtime assembly is compiled from, so that there is no second
copy to drift, and a setting is to choose them. A package that delivers
the same files as source, for use without the tool, can follow.

For the files to compile in a project that is not ours, the runtime keeps
to these rules, all of which hold today:

- It depends on nothing but the base class library.
- Each file stands alone: it states its own `using` directives and nullable
  setting, and relies on nothing the repository's build configuration
  supplies.
- Its types are public in the runtime assembly and internal when compiled
  into another, decided by one conditional compilation symbol, so that they
  do not become part of that assembly's own surface.
- Its namespace is fixed, and the emitter writes the same code for either
  way.
- Each file carries the licence header, since the file then travels alone.

The project that receives the files has to allow unsafe code, as the
translated code needs in any case.

## A library translated with Fortrania says so

A library translated with Fortrania is published under a name of its own,
by what it is and not by what made it. Its package has its own terms, its
own version and its own support, and a name beneath Fortrania's would say
of each what is not so: `DESIGN.md`, *A translation keeps the terms of
its sources*. What makes such libraries one family is what each package
says of itself. Not built, and to be before the first release, so that
the first library another packs has it.

- **The build package tags the package.** A project that translates as it
  builds, and is packed, gets `fortrania` among its package's tags, so
  that a search for the tag lists the family. A property of the project
  turns it off.
- **A scaffold writes the package's page.** Where `--scaffold` writes a
  project file it writes a page for the package beside it, where there is
  none, and the project file packs it. The page says the library was
  translated with Fortrania and where that is, and has a place for each
  thing its owner is to say: what the library is, what it does not do,
  its terms and where to ask.
- **Fortrania's `README.md` lists them**, a line each, by hand.

Open:

- **Whether the tag is added unless turned off, or only when asked for.**
- **What the page says of the terms.** The translator cannot know them,
  and a page that guessed would be wrong where it matters most. The page
  is to leave them for its owner and say that it has.

## A managed layer made from a description

An idea, not decided. A translated library takes addresses and lengths,
as the FORTRAN did, and whoever publishes one writes a second layer over
it for a .NET caller: one that takes strings, spans and ordinary types,
pins what it is given, sizes the buffers for what comes back, checks the
library's own error state and throws. Most of that follows, routine by
routine, from the arguments and a few facts the source does not state.
The translator could write the layer from a description that states
them.

- **What the translator already knows:** each routine's arguments, their
  types and dimensions, and what the routine reads and writes through
  each, which the analysis works out across the program.
- **What a description would add:** which results have a length to be
  sized and by what, which arguments belong together, the names a caller
  is to see, which routines are left out, and how an error of the library
  is found and what it becomes.
- **Where it would be made:** as files beside the translation, by the
  same run, so that a library and its layer cannot come apart; a routine
  the description does not cover is written by hand in the same partial
  class.

It is to be looked at when the first such layer is wanted, which is the
translated toolkit's, before that one is written by hand. Open:

- **Whether a description is less work than the layer.** A library whose
  routines follow a few shapes gains; one where each is its own case does
  not, and the hand-written file is then the honest form.
- **Whether it is the translator's or a plugin's**, given the tree a
  plugin can reach.
- **Under whose terms what is made stands.** It is made from a
  description that is its owner's and from the translator's knowledge of
  the sources' arguments, and not from the sources' text.
- **What it costs a call**, measured in the benchmarks here, against the
  same layer written by hand.

## FORTRAN 77 that Fortrania does not handle yet

The translator is meant to cover the whole language in the end. What the
reference sources do not use is left until the rest works, and until then
each of these is reported as unsupported and never translated by guess:

- `GO TO` in every form, the arithmetic `IF`, statement labels as branch
  targets, and alternate returns. The reference sources carry no statement
  label at all. *Jumps: what FORTRAN 77 allows is what the target
  language allows*, below, has how each is to be written.
- `COMMON` and `BLOCK DATA`. The reference sources share nothing between
  units but by arguments and by the entry points of one unit.
- The `COMPLEX` type: a variable of it, and its arithmetic.
- A function of the language passed as an argument.
- `IMPLICIT` in any form but `IMPLICIT NONE`, `ASSIGN` and the `GO TO`
  that goes with it, and `PAUSE`.
- A `DO` that ends at a labelled statement. Every loop in the reference
  sources ends with `END DO`.
- `FORMAT` statements. The reference sources give every format as a
  character constant.
- Hollerith constants.
- Complex constants, and with them complex constant expressions.
- An intrinsic function in a constant expression, which later standards
  allow and FORTRAN 77 does not. The reference sources have none.
- An include file that holds an executable statement or an `ENTRY`. Every
  include file of the reference sources holds declarations alone.
- A name starting with `E` or `D` directly after a length, as in
  `REAL*8 E1`, which the lexer reads as a number.
- Tab-form source.
- Smaller forms of what is otherwise translated: `STOP` with a character
  constant; a `DATA` subscript or count that is not plain integer
  arithmetic; a character function whose length the unit that calls it
  does not fix; a concatenation of assumed length assigned to part of
  itself; and a statement function that passes a procedure on, or calls
  one its unit was passed.
- The bit functions `BTEST`, `IBCLR`, `IBITS`, `IBSET` and `ISHFTC`,
  which are not FORTRAN 77's but compilers of its time have. The
  translator knows the names and refuses the calls.
- A jump from the statements of one entry point into those of another,
  which comes with `GO TO`. A method per entry point cannot hold it; such a
  unit needs the form `f2c` writes, one body with every entry's arguments
  and a selector that says where to start, and a thin method per entry.

## Jumps: what FORTRAN 77 allows is what the target language allows

Not built, and the first part of `ROADMAP.md`, *All of FORTRAN 77*. What
follows is the ground it starts from. It is written from the language's
standard and from what is known of the libraries, and nothing of it has
been counted yet; the count is its first step.

**Most of it is a jump in the target language too.** FORTRAN 77 does not
let control pass into the range of a `DO` loop or into a block `IF` from
outside it: a jump stays in its block or leaves for one that encloses it.
C# has the same rule for `goto` and a label. A `goto` is a branch in the
compiled code, and the just-in-time compiler finds loops from where
control goes and not from how the source spells them, so a jump written
as a jump costs nothing. No rewriting into loops is needed for the code to
be right or fast.

**The forms are few, and each has one way to be written.**

| FORTRAN 77 | Written as |
|---|---|
| `GO TO 10` | `goto L10;` |
| computed, `GO TO (10, 20, 30), I` | a `switch` on `I` whose cases jump; no case for a value outside the list, which goes on to the next statement |
| arithmetic `IF (X) 10, 20, 30` | a test of the sign and three jumps |
| assigned, `ASSIGN 10 TO K` and `GO TO K` | `K` holds a number the translator gives the label, and the jump is a `switch` over the labels the unit assigns |
| `DO 10 I = 1, N` ... `10 CONTINUE` | a loop; a jump to `10` from inside it is the loop's `continue` |
| `ERR=10`, `END=10` on a statement of input or output | a test of what the statement handed back, and a jump |
| an alternate return, `CALL X(*10, *20)` with `RETURN 2` | the method gives back a number, and the caller switches on it |

**Where a jump lands decides whether more is needed.** Crossed with the
forms above, these are all the cases there are:

| The label is | Needs |
|---|---|
| in the same block, or one that encloses the jump | nothing more |
| the last statement of the loop the jump is in | `continue`, or a label at the loop's end |
| the last statement of several nested loops at once, `DO 10` twice over one `10 CONTINUE` | a label for each loop's end, and the jump given the one of the loop it stands in |
| among another entry point's statements | one body for the unit with a selector that says where to start, and a thin method for each entry, as *FORTRAN 77 that Fortrania does not handle yet* has it |
| inside a block the jump is outside of | see below |

**A jump into a block is not FORTRAN 77, and is met in older code.**
FORTRAN 66 let control leave a `DO` loop and come back into it, and
compilers have let more through. The target language refuses it. Such a
unit can always be written as one loop around a `switch` on a variable
that says which piece runs next; that is slower and reads badly, so it is
for the units that need it and no others, and the translator says which
those are. Whether to take such code at all, or refuse it and name the
line, is decided when the count says how much of it there is.

**What else has to hold.**

- **The passes take a jump.** A scalar kept in a local is stored and read
  around calls and returns, which a jump does not change. A loop that is
  rewritten whole, a copy, a fill, a search, is one that no jump enters
  or leaves but by its own statements, and is to be checked for that.
- **A label nothing jumps to is not written**, and one that only a `DO`
  names is the loop's end and no label at all.
- **A label is followed by a statement** in the target language, an
  empty one where the FORTRAN has `CONTINUE`.
- **Output that reads as loops** where a jump is plainly one, the last
  statement of a loop jumping to its first, is an option for later.
  Decompilers and compilers to stack machines have published ways of
  doing it; none is needed for the translation to be right.

**First, a count.** Once the parser takes labels, a run over a few
libraries that says how often each form occurs with each kind of
landing, and names every unit with a jump into a block. It decides the
order of the work and whether the last row above is built. It is a tool
of this repository's and writes a table, nothing more.

**What to translate and check against.** Each has tests of its own or
values to compare; what is listed is from memory, and each one's terms
are to be read before a translation of it is kept or handed out.

| Sources | What they are | Why |
|---|---|---|
| NIST's FORTRAN 77 validation suite | some two hundred programs, each testing part of the language and saying whether it passed | every form of jump, among everything else; it is the language's own test |
| BLAS and LAPACK | linear algebra | large test suites of their own |
| MINPACK | least squares and systems of equations | small, dense with jumps, with programs that test it |
| QUADPACK | integration | dense with jumps |
| ODEPACK | differential equations | computed jumps throughout |
| FFTPACK, EISPACK, LINPACK, SLATEC | transforms, eigenvalues, linear systems, and a collection | older styles, the arithmetic `IF` among them |
| the IAU's SOFA, in FORTRAN 77 | the standards of fundamental astronomy | a test program with the values expected; its terms say how what is derived from it may be named |

FORTRAN 77 has no `DO WHILE`, no `EXIT` and no `CYCLE`, so a loop that
does not count, a loop left early and a turn skipped are each a jump in
code that keeps to the standard: nearly every library of the time is full
of them. The reference sources are the exception, by extensions their
compilers all took and a rule of their authors' own.

## Storage of two gigabytes or more in a program unit

Refused today, with an error that names the line: "kept variables of two
gigabytes or more in one program unit". The limit is the translator's
own and not the language's or the machine's, and is to go. The reference
sources come nowhere near it; their largest unit keeps 28 MB.

**What the language allows.** Each subscript is an `INTEGER`, 32 bits, so
no one dimension has more than 2,147,483,647 elements. An array of several
dimensions may have more elements than that in all, and one of a single
dimension more bytes: 16 GB of `DOUBLE PRECISION`. Where an element lies is
then past what 32 bits count, and is worked out in 64 on a machine whose
addresses are that wide.

**What the reference compiler does**, tried with `DOUBLE PRECISION
A(20000,20000)`, 3.2 GB. It keeps a large local array in the program's
static data. On Windows the program does not link, with or without
`-mcmodel=medium`: an executable there holds under 2 GB of such data. On
64-bit Linux that option is what lifts the same limit; this was not
tried here. So its switch chooses how the machine code addresses static
data, which a translation has none of: a unit's block is taken from the
heap as the program runs. No setting is needed for the same reason, and
the same translation serves every system.

**What is to change.**

- **The size of a block and the places in it** are 64 bits wide: what the
  runtime is asked for, and what a unit adds to its block's address.
- **Where an element lies is worked out in 64 bits where 32 may not hold
  it**, and in 32 as today everywhere else. The translator knows the size
  of every array that is not an argument, so it chooses for each.
  - *A character array* needs it sooner than a numeric one: the place of
    an element is its number times its length in bytes, where a numeric
    element's number is multiplied by the machine as the address is
    formed.
  - *An array that is an argument* has no size the procedure can see,
    `A(LDA,*)`. Inside a project the translator sees every call and what
    is passed; for a procedure called from outside, a setting says that
    its subscripts are to be worked out in 64 bits.
- **A block the system cannot give is the runtime's
  `OutOfMemoryException`**, raised where the unit is first called. The
  translator checks no size against a machine it does not know.
- **Tests** that translate, compile and run an array past each of the
  bounds: 2 GB in bytes, and 2,147,483,647 elements. They need the memory
  and are to be marked so that a pipeline may leave them out.

**Not settled:** whether such an array should lie in the unit's block at
all where the program did not ask for it to be kept. The block is held
until the context is disposed, as the reference compiler holds static
data until the program ends; on the working side, under *Working buffers:
what is not built*, a place could be shared by procedures that are never
active together.

A later standard's arrays that are allocated as the program runs come to
the same arithmetic, with the sizes known only then.

## Settings for what differs by platform

Where the reference toolkit differs by platform in a value and not in logic,
the longest file name and the most files open at once, the value is to come
from a settings class the runtime is given, with the larger of the
reference's values as the default, in place of a constant in translated
code. `docs/rules/portability.md`, *Where a program differs by platform*,
has the kinds of difference and how each is answered.

## A variable off its alignment is read as unaligned

`docs/rules/portability.md`, *Alignment*, has why: 32-bit ARM needs a
floating-point value, and a 64-bit integer loaded as a pair of words, at a
multiple of 4. Every type the translator handles is 4 or 8 bytes, so only
an `EQUIVALENCE` that shares a `CHARACTER` variable with a number can put
one elsewhere, and its offsets are all known when translating. The
toolkit has none such.

- **Each such variable is read and written through `Unsafe.ReadUnaligned`
  and `Unsafe.WriteUnaligned`**, at that place alone, and everything else is
  written as it is now. There is no setting for it: on x64 and ARM64 the
  just-in-time compiler is expected to turn the two into the plain load and
  store, so the code runs as fast everywhere and correctly on 32-bit ARM
  besides. The benchmark project is to confirm that from the code it
  generates.
- **Passing one as an argument copies it.** The procedure called reads its
  argument with plain loads, so the caller passes an aligned copy and
  copies it back after the call when the argument can be written.

Not built until a program needs it. A type of fewer than 4 bytes, should
`INTEGER*2`, `LOGICAL*1` or `BYTE` ever be read, would be a second source.

## .NET 10 first, and .NET 11 beside it

The libraries target .NET 10, the release supported for longest, until
November 2028, and what is built for .NET 10 runs on .NET 11 as well.
Where .NET 11 has an API worth using, its new helpers of the vector types
among them, a project targets both, `net10.0;net11.0`, so that its package
holds a build for each, and the code that uses the API is under `#if
NET11_0_OR_GREATER`, the symbol the SDK defines. Whether the processor has
an instruction set is asked when the code runs, `Avx2.IsSupported` or
`Vector256.IsHardwareAccelerated`, never by a symbol. Translated code is the
same for both; only hand-written code carries the condition. Building both
needs the .NET 11 SDK.

.NET 11 does not start on an x64 processor below x86-64-v2, which adds
SSE4.2 and POPCNT among others; Windows 11 asks the same, and so does every
processor Windows 10 supports. That is no reason here to stay on .NET 10,
which is chosen for its support, not for older hardware.
