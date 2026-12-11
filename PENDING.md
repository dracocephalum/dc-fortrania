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

## A library and its context: what is open

`DESIGN.md`, *A library is given the libraries it calls into, and asks
its context for none* and *A procedure is passed as its address and what
it belongs to*, has what is built. Left open:

- **How the local buffers are pushed and popped for a host's method**
  that calls back into a library. It does so itself today, on a context
  it knows.
- **Whether a library can be disposed.** Each program unit's saved state
  is a block of its own, so a library could give its blocks back, and
  the test a routine already makes on first use could refuse a library
  that was disposed, at no cost to a call. But the files it opened stay
  the context's, open until that ends, and what it shares is not its to
  free; so it would give back memory and nothing else. Not planned
  until a host is seen to need it.
- **An interface for the context.** A context is where a library runs
  and no longer where it finds the others, which is what an interface of
  it would have to be of. To be looked at with the group of contexts
  that `ROADMAP.md` has under coarrays.
- **Sharing by choice is the group's**: contexts that share what they
  are told to, `COMMON` or a coarray, and nothing else. It is to be
  designed when the next standard is, since coarrays, a pool of contexts
  and two libraries of a class that want files of their own want the
  same thing of it.
- **Procedures of the form another translator writes**, static and with
  no context, a procedure passed as an address alone: a layer of
  forwarders over a translated library, with a context of its own. Not
  planned until something written against such a translation is to call
  ours.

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

The heap is built for native memory, `DESIGN.md`, *A context's memory
comes from one heap*: `FortranHeapContext`, which `StateMemory` and
`BufferArena` take their memory from, and the shared `FortranHeap` behind
it. Left of what was decided:

- **Two more places for a heap to take memory from**, each a class
  derived from `FortranHeap`:
  - *The pinned object heap*, `GC.AllocateArray<byte>(length, pinned:
    true)`: managed, so a context that is never disposed is collected with
    its memory, and counted with the rest of the managed heap. It comes
    back only when the collector next collects generation 2, aligns its
    data to 8 bytes, so a larger alignment is had by offsetting into it,
    and is zero unless `AllocateUninitializedArray` takes it. The heap
    holds the array for as long as an address into it may be used.
  - *A pool of chunks*, shared between contexts in a few sizes as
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

  So where memory comes from and whether it is pooled are two questions,
  native or pinned, pooled or not. The pool is a heap put around another,
  `new PooledHeap(FortranHeap.Native)`, derived from
  `DelegatingFortranHeap` as `CopyOnWrite` is put over any provider, and
  not a class for each place. Pooling pays most over pinned
  memory, where each new array is the collector's work and a piece of the
  pinned heap; over native memory it spares the clearing and the system's
  calls. A pinned heap gives an array back by its address, so it keeps a
  table from the one to the other, which a pool keyed by size has anyway.
- **A heap with a budget**, put around another as the pool is, which a
  host can write today on `DelegatingFortranHeap`: it counts
  what it hands out and refuses what would go past a number of bytes. A
  context given one has that much and no more; several given the same one
  share it, a tenant's, and each given its own has its own. A budget is
  kept by a wrapper and not by a policy of the heap's, by the context's tag
  say, because no memory is shared between contexts: there is no file two
  contexts meet at, which is what makes `FortranIO` a policy, and a count
  kept by tag would be a table the heap holds and has to know when to
  forget. A tag still chooses, where a context is made: the hosting
  package's factory gives each the wrapper its tag says.
  - *What a refusal throws.* `OutOfMemoryException` stays what the system
    throws when it has none. A budget throws
    `InsufficientMemoryException`, which is derived from it and is what
    `MemoryFailPoint` throws when a check before taking memory fails:
    nothing was taken and the process is whole. Code that catches the one
    catches the other, and a host tells them apart. It is sealed, so a
    refusal that carries the budget's numbers, asked, allowed and held, is
    an exception of the runtime's own derived from `OutOfMemoryException`,
    made only if a host needs them.
  - *What a refusal leaves.* FORTRAN 77 asks for no memory itself: it is
    taken at a unit's first use and for a copy of the arena, and a refusal
    there throws to the host, which is the error termination a FORTRAN
    program would have. A unit whose state was being carved when it came is
    left half made, so the context is taken as finished and is disposed.
    Which of its state a refusal can leave half made is settled when the
    wrapper is built.
- **Which memory each use takes**, said by `FortranHeapOptions` and fixed
  when the heap is made: the state units keep from pinned memory, say, and
  the arena's copies from native. What it needs of the heap's calls is
  built: a heap is told the use with every block, a context keeps a run
  of chunks for each use, and the runtime asks a heap through
  `IFortranHeap`, `DESIGN.md`, *A context's memory comes from one heap*.
  Left: the options, and a heap that chooses by them.
- **Which is the default is measured** when there is more than one: a
  chunk taken and given back, and a context made, used and disposed, over
  each kind.
- **The buffers of input and output** are managed arrays of the context's
  still, a record's, a line's and what is read ahead for a unit. They are
  to be the heap's, and counted as a third use, when a store hands out
  its bytes in place of a copy and there is something to gain by it.
- **What a later standard's `ALLOCATE` takes** is memory that lives by
  itself and is made longer, a `FortranHeapBlock` and its `Resize`,
  which are built. A failure follows the standard from Fortran 90 on:
  with `STAT=` the status is stored and the program goes on, with
  `ERRMSG=`, from Fortran 2003, a message beside it; without it the
  program ends in error. A translated `ALLOCATE` with `STAT=` catches what
  the heap throws, a budget's refusal among it, as `IOSTAT=` catches a
  failed statement, and one without it lets it go to the host. The
  reference compiler gives 5020, *Insufficient virtual memory*, for memory
  it could not have; 5014, *Attempt to allocate an allocated object*; and
  1 for a `DEALLOCATE` of what is not allocated, and ends with a status of
  1 without `STAT=`. What is made on entry, an array sized when the
  program runs, and what an assignment makes larger, from Fortran 2003,
  take no `STAT=`, and a failure there always ends the program.
- **A block of address space kept, and filled as it is needed**, for a
  file in one block that is to be very large: the operating system is
  asked for the addresses of the largest the file may become and for
  memory only as the file grows into them. Such a block never moves, so
  nothing is copied and nothing is kept for a reader. It needs the
  system's own calls for memory, one way on Windows and another
  elsewhere, as the pages that cannot be touched around the arena do,
  `TODO.md`.
- **Pieces that are not there until they are written**, for a file
  written far from its start, a record by a large number first: today a
  write takes every piece before the one it lands in. A piece never
  written would read as zeros and take nothing.
- **What a program's speed makes of state that lies together.** A unit's
  state is carved beside its neighbours' where each was a block of the
  system's wherever that put it. It is to be measured on the reference
  sources' tests when they next run against a package with it.

An earlier library for translated C, outside this repository, had a heap
of this kind and more besides: the allocators of COM, a block made
larger, a call when one is freed. What is built is the part of it a
FORTRAN 77 program needs. Taken from it: a block that knows its heap and
gives itself back, and that it may be cleared when it does. Left behind:
every block looked up by its address in a table of the heap's, which a
block that carries its heap has no need of, and where the memory comes
from chosen call by call, which is here the heap's own to say.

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

## Common blocks: what is left

`DESIGN.md`, *A common block is storage of the context, declared by each
library and taken on its first use*, has what is built: `COMMON` for the
libraries of one project. Left, in the order it is to be built:

1. **The library that holds a block's `BLOCK DATA` is made with those
   that name the block.** `BLOCK DATA` is built, `DESIGN.md` has it,
   and a library's own blocks have their first values from its own
   block data. Where the block data is in another library of the
   project, that library has to be made before the block is used, and
   nothing makes it: a library is made on those it calls into, and
   nothing calls a block data subprogram. A linker leaves one out the
   same way unless it is told to take it. A library that names a block
   is to be made on the library that holds its block data, which wants
   the blocks a unit names in its summary, as the next step does. A
   `DATA` statement for a variable of a block in any other unit, which
   the language forbids and compilers take, stays refused until a
   source has one.
2. **A block across projects.** A project that references another and
   names a block that one names is to share it, as a main program
   shares the blocks of the library it is built on: the name of a block
   is then found as the name of a procedure is, in the project and in
   those it references. The sizes are in each project's summary, and a
   library is given the block with the largest of them. Where a project
   references two that each have a block of one name and do not
   reference each other, and names the block itself, the three are one
   block in FORTRAN and the translator cannot know that it is meant:
   refused, until the settings say.
3. **A group, said by the settings or by the host.** Which libraries
   share the block of a name is to be something that can be said:
   libraries A and B one block and C and D another of the same name,
   under a program that uses all four; a block shared by every library
   of the context, as FORTRAN has it; a block kept to one library. A
   library declares a block under its project and the context says
   which block that is, so a policy there needs no library translated
   again. The same lookup is what a coarray needs, an image's own copy
   of a name and another image's by its number: `ROADMAP.md` has
   coarrays, and the class that holds the blocks is named for both,
   `FortranSharedMemoryContext`, with a counterpart shared by a group of
   contexts to come then.
4. **A host that reads and sets a block**, as libraries configured
   through `COMMON` want: the block by its name as a span of bytes, and
   a size reserved for it before the libraries are made, which also
   settles an order of making that would otherwise be refused.

To be measured before it is decided:

- **Whether a block's variables are put on multiples of their sizes.**
  The language puts each straight after the one before, and that is
  what is built. The reference compiler puts a number on a multiple of
  its size unless told not to, and warns; what the second compiler does
  by default is to be looked at too. Three things decide it: how many
  blocks of the libraries translated have a variable off its alignment,
  which the translation already reports; what reading one costs on x64
  and on ARM64, by a benchmark; and which sources lay one block out two
  ways, since those need the language's places. Whichever is the
  default, the other is to be a setting of the source: `VARIANCES.md`
  has the row.

Not planned until something needs it:

- **A block that grows where it lies**, by address space reserved for
  it beforehand and taken a page at a time, which would take away the
  refusal of a library that comes late and takes more. It costs a page
  or more for each block and code for each platform below the heap.
- **A variable of a block kept in a local while a method runs**, as a
  kept scalar is, where the calls of the program show that nothing the
  method calls reaches the block. To be measured first.

## What a translation's settings do not do yet

`DESIGN.md`, *What is translated is set out in settings files, and the
project is its own*, has what is built: the settings, their rules, the
project they make, and the translator that translates one project or
several from them. A setting to come under `emit` is named as those
there are, its answers words and never `true` or `false`, the first the
one a file that gives none gets. Left to do:

- **A routine that a referenced library already has.** The collections
  that bundle other libraries carry copies of them, frozen at the
  bundle's date and sometimes changed, and there is to be one version
  of a library among the translations, not one in each bundle. A
  project already calls into the libraries it references, and is told
  of a routine no source defines. To come: where a source defines a
  routine that a referenced library defines too, the translation says
  so, and says whether the two are the same text or differ. By default
  the referenced one is used and the bundle's copy left out; a copy
  that differs is a person's to judge, a fix the library lacks or a
  change the bundle leans on. A setting keeps the bundle's own copies
  for whoever wants the bundle as it was frozen, and they are then its
  assembly's alone, so that they meet no other.

- **Which Fortran a source is written in, and how much beyond it is
  taken.** Today every source is read one way: as FORTRAN 77, with the
  small forms of later Fortran and the extensions every compiler has.
  Three settings of a source are to say it instead, each optional, and
  a source that gives none is read as widely as the translator can, as
  now:
  - **`standard`**, the language the source is written in, which
    decides whatever two standards read differently. With `f77`, a
    name that is a later function and a procedure of the translation
    both is asked about, as `DESIGN.md`, *Small forms of later Fortran
    are taken where they are simple and change nothing*, has it; with
    a later standard it is the function. FORTRAN 66 is where this
    setting would matter most, a `DO` loop that runs once whatever its
    bounds and text kept in numbers among its differences, and it is
    far off: no source of that language is supported or planned.
  - **`accept`**, the latest standard whose forms are taken on top.
    `standard` and `accept` both `f77` is that language and nothing
    else, which is of use to check that a source is portable. A
    standard named here is taken as far as the translator has it, and
    what it has not is refused as it is now.
  - **`extensions`**, the forms no standard has, by group and not one
    by one: lengths after a type, `REAL*8`; the bit functions; the
    names of the functions of double precision complex; the comment
    and loop forms compilers took before a standard did.
  The file's extension says whether a source is in fixed or free form
  and nothing of its standard, so it does not choose a default here.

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
request. The command takes where to write it, `--diagnostics`, as it takes
where the inventory goes. Each result has its level, the source file and
line, and the text. Built: `DESIGN.md`, *The command is `fortrania`, and
its first word what to do*.

**The build package says them again where it does not translate.** A
project is translated only where something it was made from changed, and
on every other build nothing runs to report anything, so a warning is
seen once and then not again. The package has the command say the file
of the last run again, as warnings of the build. Built: `DESIGN.md`, *A
build that does not translate says the last run's warnings again*.

**What a run finds beyond messages is in the file too:** the arguments a
call passes as one storage, the arguments passed as another type than
the procedure declares, and the variables that lie off their alignment,
which only the translator's caller can ask for today. Each is a result
of its own kind there, a note where it is no warning. How much stack
each procedure can take is a table and not a finding, and goes to a file
of its own if it is wanted. Built, each under a rule named for what it
is, which a code takes the place of when the codes below are designed.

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
- **FORTRAN files as items of a project, beside its C#.** A project
  translates what a settings file names, and the translation is a
  library of its own that the project holds. Wanted beside it: a file
  of FORTRAN, `.f` and in time `.f90`, named in a C# project as a file
  of C# is, translated when the project is built into the folder the
  build keeps what it makes in, and compiled with the project's own
  code into its one assembly, as a file that describes messages is
  turned into code by the package for those. No settings file for the
  common case, and nothing translated is kept among the sources.
  To be settled when it is taken up: what such files are one library
  of, and its class and namespace; how a file says what a settings
  file says now, its dialect and its conventions; whether projects in
  another language of the platform can take them, which wants the
  translation written in that language or the files compiled apart;
  and what an editor sees of procedures that exist only after a build.

## Input and output still to build

`DESIGN.md` has what exists, and it is all the main library of the
reference sources uses: 256 statements in 69 program units. Left for the
rest of the reference sources and for other programs:

- `END=` and `ERR=`, which are jumps and come with them: *Jumps: what
  FORTRAN 77 allows is what the target language allows*.
- A unit given otherwise than by an integer, and an `INQUIRE` that names
  both a file and a unit.
- In formats: `G0` and the other descriptors of later Fortran, among
  them those for the rounding and for a decimal comma. The runtime
  gives a format error for each.
- **The cases set against three**: the reference compiler, the second
  compiler and the runtime, side by side for every case, and far more
  cases, numbers next to every limit among them. Where the two
  compilers differ a third opinion is in the source of another
  compiler's runtime, which is read and not run. What two of three
  agree on, against the reference compiler, is a candidate for the
  default, with the reference compiler's behaviour as a setting.
- **A number written as its value asks, where the reference compiler's
  library does not.** `G` at one of its limits and `EN` within a bit of
  a power of ten are written as that library writes them, which is not
  always the number rounded: `DESIGN.md` has both. It was measured on
  2026-12-10 over 27,931 cases, numbers on each limit and two bits to
  either side, against the rule of the standard followed in exact
  arithmetic on the number's exact value:
  - **The runtime writes what the reference compiler writes in every
    case.**
  - **`EN`, 13,144 cases**: the reference compiler departs from the
    rule in 30 that are no tie, and the second compiler in none.
  - **`G`, 14,787 cases**: the reference compiler departs in 68 that
    are no tie, each a number within a bit of a limit. The second
    compiler departs in 430, and not by accident: it takes the limits
    of FORTRAN 77, which have no half unit of the last digit taken off
    them, so a number that rounds up to the next power of ten is
    written with a digit more, `100.` where the later rule has
    `.10E+03`.
  - **A third compiler's library**, read and not run, rounds the exact
    value to the digits and takes the form from where the point then
    falls, for `G` and for `EN`: the rule itself, which is also what
    this runtime did for each before it was set against the cases.
  - **At a tie**, 168 cases, the second compiler rounds some away from
    zero where the rule as followed here rounds to the even digit.

  So the rule in exact arithmetic is what two of the three other than
  the reference compiler do for `EN`, and one for `G`, and it is what
  the runtime does now: the count above is of the runtime as it was,
  following the reference compiler. Following the rule it writes what
  the rule gives in every one of the cases, the ties among them, and
  differs from the reference compiler in 101.
- **The reference compiler's `G` and `EN` as a setting.** What that
  compiler writes for a number within a bit of a limit was built and
  then taken out: the limits of `G` worked out in the number's own
  precision, and for `EN` the count of digits settled from an estimate
  before the number is rounded. Both are in the history of the
  repository, in the changes that brought `G` and `EN`. To come back as
  a setting with the others for variances, for a host that is held to
  that compiler bit for bit.
- **A comma that ends a field read as a number before its width is
  used up**, which the reference compiler takes: the number is what
  stands before the comma, and the next field begins after it. A comma
  in such a field is a field that holds no number here.
- **What the reference compiler refuses around `ENDFILE` and is taken
  here**: a `WRITE` after it with no `BACKSPACE` or `REWIND` between,
  which writes on from the end, and a second `ENDFILE` on a unit that
  is after its end, which does nothing.
- **More of the formats checked by cases that are made**, as `DESIGN.md`,
  *Formats are set against the reference compiler by cases that are
  made*, has it for `G`, `ES` and a scale factor with `F`. To come: the
  program that makes a file of cases from its lists, which is kept
  outside the repository so far, as a tool here; cases that read; and
  lists for the letters built before there were any, `I`, `F`, `E`, `D`,
  `L` and `A`, fields too narrow and formats that are wrong among them.
  Each new edit descriptor comes with its lists.

**The screen and keyboard are files**, built, `DESIGN.md`, *The screen and
the keyboard are units 6, 0 and 5 until a file is opened on them, and are
asked for as any file is*. Left of it:

- **A `WRITE` to unit 6 after it was closed** fails here, and opens a file
  named for the unit under the reference compiler. To be made the same
  when a program is met that does it, under *A setting for each variance
  from the reference compiler* if it is to stay a choice.
- **The first column of a line written to a printer** was once an
  instruction to it, a blank for a new line, `1` for a new page. The
  reference compiler writes the character as it is, and so does this
  runtime; a file put around the screen's could carry it out for a host
  that wants it.

A further way wanted is to turn what the toolkit writes to its error
output into an exception, which interrupts where the original only
informed, and so depends on how the code being run uses that output.

A program translated to run on its own has the console, as the FORTRAN
did; a library leaves the screen and keyboard unset, and the managed
layer decides what it shows of what the program writes there, its error
messages above all. Three things about files are decided and not built:

- A program's contexts are to be configurable from the host's settings, the
  usual application settings among them. `FortranContextOptions` is what
  they are read into; which memory a program's libraries keep their
  variables in is to join it. Several named contexts are wanted, each its
  own program.
- A stream a host mounts is not read or written by the host while it is
  mounted. Built: `DESIGN.md`, *A stream a host mounts is the host's
  too*.
- What a disk file costs per record, read and written with one system call
  each and no buffer, against a buffered or memory-mapped file, is for the
  benchmark project. A first measurement, of the toolkit's tests that
  handle many kernel files, found a record's read at some 15 µs and its
  write at 20 µs, on a slowed machine, and both small beside what opening
  files cost there, where a scanner looks at each file that was written
  when it is next opened. A buffer has since been built as a provider's
  setting and measured, `DESIGN.md`, *A disk file may be given a buffer,
  and is given none unless asked*: a record read from disk costs several
  microseconds and one from a buffer a quarter of one, which is what the
  two ways of having a file in memory, built since, are for.

**A file read from memory, as a snapshot or mapped**, is built:
`DESIGN.md`, *A file on disk may be held in memory while it is read, as
a snapshot or mapped*,
with the contract of a region of memory taken for a file,
`MemoryRegionFile`. Left of it:

- **A snapshot taken without the system's file cache**, unbuffered
  where the system allows it, so that a large file is not held twice
  while it is read. It needs the block and each read cut to the disk's sector, and a
  flag the platform's own file calls do not offer by name; to be
  measured on a file of a gigabyte or more before it is built.
- **What opening costs**, a whole read against nothing, and what a
  mapping costs for the first touch of each page, are to be measured on a
  large file, with the reference sources' own files when their
  repository takes the package.
- **A store handing out its bytes in place of a copy.** A program still
  copies each record it reads into its own variables, and a record taken
  apart into several items is copied twice, into the context's buffer and
  out of it. A file whose bytes are in memory could hand the context a
  span over them and save the first copy; it is an ability a file may or
  may not have, to be measured before it is built.

**What a write does to a file on disk is a setting of its own**, and is
built, all three answers of it for every way of holding a file:
`DESIGN.md`, *What a program may do to a file on disk is a setting of
its own* and *Under `CopyOnWrite` a program reads and writes, and
nothing it does reaches the disk*. Left of it:

- **A file read from the disk and written once is copied whole** under
  `CopyOnWrite` where the provider holds nothing in memory: a snapshot
  is taken at the first write. A host that would have a page copied in
  place of the file says `Mapped`.
- **What a `FortranIO` is told to keep it keeps until it is let go**,
  one file at a time, `FileEntries.Release`, or all at once,
  `FileEntries.Clear`. Nothing lets go of those not opened for a time.
- **A context does not show its own files.** Each keeps a list of its
  units for the `FortranIO`'s `FileEntries`, so a view of one context's,
  which files it has open and under which unit numbers, costs little:
  as `context.IO.FileEntries`, the same entries for this context alone,
  or as each entry of the `FortranIO`'s saying which contexts have the
  file. It is for a host that wants to know what a program had open,
  when it failed say.
- **What a name stands for is worked out again at every `OPEN`**: the
  path made full, its case folded where the file system has none, and
  hashed to find the file's count. An operating system keeps such
  answers, a cache of names beside the files they stand for, and a
  context could keep the last few of its own, so that a program that
  opens one file again and again pays once. What it costs is to be
  measured before it is built, and a full path depends on the working
  directory, which may change between two `OPEN`s. What .NET's
  concurrent dictionary does already is what such a cache is built on
  in a kernel: a lookup takes no lock, and what it may still be reading
  is not given back under it, the collector seeing to that.
- **A rule is found by asking each in turn**, at every `OPEN`. A
  provider of many rules for single files would want them found by
  name.
- **What lies behind a file is in memory until the last unit is
  closed**, though it is on the disk from the first flush. A program
  that appends for a long time holds all it appended. A mapped file is
  to be mapped again at its new length when it is flushed, and what was
  behind it let go; that changes the memory a write goes to while other
  units write, which is why it was left.
- **A snapshot written back is written in megabytes that were written
  to**, and what lies behind it whole at every flush.
- **What writing a file back costs**, and what a file costs to read once
  part of it lies behind, were not measured.

**A file written in memory may be of any length**, and is built:
`DESIGN.md`, *A file kept in memory is pieces of the heap, and is never
moved*. Nothing of two gigabytes or more was written in a test, on a
machine that may not have them.

## One policy for a `FortranIO`, over providers that only give bytes

Decided in the main, and not built. It is the answer to how the runtime's
objects come by one another as far as input and output goes, which
`TODO.md` asks, and it takes apart what `DiskFileProvider` became.

**How a file is treated is the shared `FortranIO`'s to say, and where its
bytes come from is a provider's.** `DiskFileProvider` is two things
today: a source of bytes, a path on a disk, and a policy, how a file is
read, what may be done to it, how long it is kept, by which rules, with
one copy for every unit and a table of what is kept. The policy has
nothing of a disk in it. It was built there because the disk came first,
and `OverlayFileProvider` and `MemoryFileProvider` each have a part of
it again: three providers list, give out and let go of files they keep,
by three sets of the same three methods, each with a heap of its own.
What is shared between contexts is a `FortranIO`, so the policy is the
`FortranIO`'s, one for all its files:

| A `FortranIO` has | |
|---|---|
| providers, by name | each gives bytes for a name and no more |
| rules, and what holds where none takes a file | a condition, and how the files it takes are treated |
| the table of files | one entry for a file as it is treated, while a unit is connected to it or it is kept |
| a heap | where the memory of every file held comes from |

- **A provider is a source of bytes.** It says whether a file is there
  and what makes it one file, opens it and deletes it. One a host writes
  for an archive or a store elsewhere has snapshots, files changed in
  memory alone, rules and one copy for every unit without writing any of
  it.
- **A file is one file across providers**, by the provider's name and
  what the provider says makes it one, so that no two of them keep the
  same file twice.
- **A file treated in two ways is two entries.** Two rules may take the
  same file, one as a snapshot and one mapped say, and each is held as
  its rule has it, by the units that came by that rule. A file changed
  in memory alone is its rule's: two rules that take a file so have a
  copy each, and one rule has one copy for every context it takes.
  Built: `DESIGN.md`, *A file is held for the rule that took it*.
- **What two entries of one file do to it is the system's to order.**
  Nothing is refused and nothing looked for: a snapshot written back
  over what a mapped unit wrote is the last write holding, as it is for
  two streams on one file in any program. What is kept whatever is done
  is that nothing is unsafe. A host that wants no such thing gives each
  group a `FortranIO` of its own, which share nothing.
- **What is fast stays as it is.** A file with nothing held in memory
  that is read and written is the provider's own file handed to the
  unit, with nothing put around it; one held in memory is read by what
  reads it today. The policy is asked when a file is opened and when it
  is closed.

**What there is becomes this:**

| Today | Becomes |
|---|---|
| `DiskFileProvider` | a provider of a disk's files: a handle opened, a file found, deleted, told from another |
| its `MemoryMode`, `Access`, `MemoryRetention`, `Rules`, the files it shares and keeps | the policy of a `FortranIO` |
| `OverlayFileProvider` | nothing: it is `CopyOnWrite` over any provider. Built |
| `MemoryFileProvider` | a provider of memory, as the disk's is of a disk; a `FortranIO` with no provider behind its files is `CopyOnWrite` over `NullFileProvider`. Built |
| `GetNames`, `TryOpenRead`, `Clear`, three times | twice: the `FortranIO`'s `FileEntries` for what it holds, and the memory provider's own for what is on it, as a disk is listed by itself |
| a heap for each provider | the `FortranIO`'s for what it holds, and the memory provider's for its files |
| `ConsoleFileProvider` | a provider still; the units a program starts with are its by a rule that is always there |

**A provider is a medium, and what is on it at the start is the
medium's.** A disk, memory, streams: each provider says where bytes
lie, and the `FortranIO` what is done with them. Built: `DESIGN.md`, *A
`FortranIO` can have no files but those its programs make*.

- **What is there before a program runs is put there by whoever made
  the provider.** A disk's files are there already. Memory and streams
  are filled by the host in code, `Mount` on the provider, when it starts
  or while programs run; where a provider is made from settings, a
  folder or an archive named there, that is the hosting package's, which
  makes a provider from a section of a host's settings by a name of its
  type. Nothing that fills a medium is the `FortranIO`'s.
- **The policy says whether what is there is the file or where it
  starts.** Under `ReadWrite` a program writes the medium, where it can
  be written; under `CopyOnWrite` what is there is where each
  `FortranIO` starts, and the host's bytes are never changed; under
  `Read` they are as they were.
- **Memory a host has, mounted where it lies.** A host's
  `ReadOnlyMemory<byte>` is a file only read, and its `Memory<byte>` a
  file of a fixed size that is full past it; a program changes which
  files there are of neither, and a call that copied bytes in went,
  since a file to start from is mounted and copied on write. Built:
  `DESIGN.md`, *A file a host mounts is the host's*. An array of numbers
  or native memory would be mounted through a `MemoryManager` that reads
  it as bytes, built when a host wants it.
- **A provider that refuses every file**, for a rule that keeps a
  program from some files, `{ "Path": "secrets/**", "Provider": ... }`,
  and for a host's tests of what fails. Four calls, built when a host
  wants either.

**A provider has a name, and a rule names the provider it means.** The
name is the provider's type's unless the provider says another, and is
one of a kind in a `FortranIO`, which is refused where two have the
same. One provider may be the default, the one the options name, and
takes every file no rule gives to another; which was given first says
nothing.
Nothing asks each provider in turn whether a file is its own. Built:
`DESIGN.md`, *A file name goes to the provider a rule names*.

**What a `FortranIO` is told is one object that a host's settings can
fill.** `FortranIOOptions` holds nothing but text, numbers and names of
values, so that it binds from a settings file as it stands:

    "FortranIO": {
      "DefaultProvider": "DiskFileProvider",
      "IsSynchronized": false,
      "Rules": [
        { "Path": "data/**", "MemoryMode": "Mapped", "Access": "CopyOnWrite", "MemoryRetention": "UntilCleared" },
        { "Status": "Scratch", "Provider": "MemoryFileProvider" },
        { "Condition": "LoaderOnly", "MemoryMode": "Snapshot", "Access": "Read" },
        { "Tags": [ "sandbox" ], "Path": "work/**", "Access": "CopyOnWrite" },
        { "Path": "ledger.dat", "Share": "None" }
      ]
    }

- **A rule says which files by what can be written down**: a pattern of
  the path, the status, the program unit's name, the unit number, the
  access and the form. Each is left out or has to hold. A pattern has
  `*` and `**`, matched by a few lines of the runtime's own, which
  refers to no package.
- **A context has a tag, and a rule may say which tags it is for.**
  `FortranContextOptions.Tag` is text a host gives a context when it
  makes it, and a rule's `Tags` the tags of the contexts it takes; a
  rule with none takes every context. It groups contexts over one
  `FortranIO`, which still holds a large file once for all of them. The
  tag is given once, so the rules a tag leaves are found once for each
  tag and an `OPEN` goes through those alone. A request and a file's
  closing say the tag, for a condition or a handler to use. Built:
  `DESIGN.md`, *A context has a tag, and a rule may say which tags it is
  for*.
- **What cannot be written down has a name too.** A rule's `Condition`
  names a function a host gives in code under that name, as a rule's
  `Provider` names a provider. So nothing a function can decide today is
  lost, and a settings file still holds every rule.
- **A rule then says how its files are treated**: the provider, where it
  is not the default, how a file is read, what may be done to it, how
  long it is kept, a buffer and a byte order.
- **And who else may have the file meanwhile**, `Share`: anyone, which
  is what holds unless said, only who reads, or nobody. It is asked of
  the table when a file is opened, and handed to the operating system
  for a file read from the disk with nothing held, where it holds
  against other programs too. FORTRAN 77 has a file connected to one
  unit at a time; `None` is that. Built: `DESIGN.md`, *Who else may have
  a file is a setting, `Share`*.
- **What does not fit is refused when the `FortranIO` is made**, and not
  at the first `OPEN` hours into a run: a name of a provider or a
  condition that is not there, and a file to be mapped from a provider
  that cannot map.

**The settings are no longer the disk's, and are named for a file.**
`FortranFileMemoryMode`, `FortranFileAccess` and
`FortranFileMemoryRetention` are so named already, `DESIGN.md`, *What a
file's settings are called*, and a rule is a `FortranFileRule`, which
takes files by what FORTRAN's `ACCESS=` says as its `AccessMethod`, and
who else may have a file is a `FortranFileShare`, beside
`FortranFileAccess` as the platform's `FileShare` is beside its
`FileAccess`.

**It has one constructor**, which is what a host's container of
services wants, with the options first and the services after them:

    public FortranIO(
        FortranIOOptions options,
        FortranHeap heap,
        IEnumerable<IFortranFileProvider> providers,
        IReadOnlyDictionary<string, FortranFileRequestPredicate>? ruleConditions = null)

A context's is in the same order, `FortranContext(options, heap, io)`.
Neither leaves anything to a default but the conditions, which are code
and no settings hold: `DESIGN.md`, *A constructor of theirs leaves
nothing to a default*. Built.
The runtime refers to no package, the platform's for settings
and for services among them, so the options are a plain object; what
binds them from a host's settings and registers the rest is the hosting
package's, which is where the pool of contexts is to be.

**A `FortranIO` is safe for several threads as it is, and
`IsSynchronized` is for the one thing that is not exact.** `DESIGN.md`,
*What several threads may do at once is one boundary*, has what holds
without it: nothing is unsafe, and a read is exact while nobody writes
that file. With it a read while another context writes the file gives
the file as some write left it, and two writes to the same bytes come
one after the other. That is said of one entry of the table, a file as
one rule treats it: a file two rules treat in two ways is opened with
it as without, and what the two do to the file is still the system's
to order. For a file held in memory that is a count beside
the file, which a reader looks at before and after and reads again where
it changed; a file read from the disk is the operating system's to
order. It is off unless set, and what it costs a read is measured before
it is built. Built, for every file of the `FortranIO` and not only those
held in memory, and of one file whatever rule took it: `DESIGN.md`, *A
`FortranIO` that is synchronized makes the third rule exact*.

- **`AddFortranIO`** registers a `FortranIO` as its options say, and
  **`AddSharedFortranIO`** does the same with `IsSynchronized` set,
  which is what its name promises. A host that wants another lifetime
  registers the type itself.
- **A context is never shared**, and is a host's to register for a
  scope or for each use.
- **`FortranIO` is disposed**, since it holds the memory of what it
  keeps: a container that disposes what it made gives that memory back,
  where a finalizer does today.

**Streams a host has are a provider's, by name.** `StreamFileProvider`
holds names and, for each, a stream or what makes one, and a rule sends
files to it as to any provider. Built: `DESIGN.md`, *A stream a host
mounts is the host's too*.

    var streams = new StreamFileProvider();
    streams.Mount("kernels/planets.bsp", () => OpenFromTheStore());
    var io = new FortranIO(options, FortranHeap.Native, [new DiskFileProvider(), streams]);

- **Its files are the host's**, as a mounted file is: a program reads
  and writes a stream where it can be, and makes, replaces and deletes
  none. What it holds may change while contexts run: a `FortranIO` is
  fixed in its rules and in which providers it has, and what a provider
  holds is the provider's. A name unmounted is not found at the next
  `OPEN`; a file that is open keeps its stream.
- **It keeps to the boundary of threads.** Its names are looked up with
  no lock. What makes a stream gives each `OPEN` one of its own. One
  stream given as it is has one position, so each read and write of it
  is a move and a transfer under that stream's lock: exact, and slow
  where several contexts want it, which a rule that holds it as a
  snapshot ends. One that cannot seek has a lock for each way, so that
  a read that waits on a socket holds up no write.
- **A stream that cannot be moved in is given as it is**, a file that
  takes bytes in order, as the console's is, and read whole where a rule
  holds it as a snapshot.
- **Whether the provider disposes a stream** is said when it is mounted.
- **A name that says where to connect**, `tcp://host:port`, is a
  provider of its own and a change to how rules read a name, since a
  pattern takes `/` for a folder's: the platform's `Uri` reads such a
  name as it stands, a scheme, a host and a port. Built when a host
  wants it.

**A context may have a `FortranIO` of its own, asked before the shared
one.** It is a plain property of the context's input and output, none
unless set, which a host sets and sets back between calls into a
program:

    var streams = new StreamFileProvider();
    context.IO.Local = new FortranIO(options, FortranHeap.Native, [streams]);
    streams.Mount("input.txt", stream);

- **It is asked first, and takes what its rules give a provider.** One
  with no default provider leaves the rest to the shared `FortranIO`,
  and one with a default takes every file; a rule with a condition that
  asks whether a stream is mounted takes what is mounted. Built:
  `DESIGN.md`, *A context may have a `FortranIO` of its own, asked
  before the shared one*.
- **A unit keeps the `FortranIO` that opened its file**, as it keeps the
  provider, so a unit opened from the context's own is read, written,
  closed and deleted through it after the property is set to another or
  to none, and keeps it from the collector until then. Setting it says
  where the next `OPEN` goes, and nothing more.
- **Whoever sets it owns it**, and the context never disposes it. One
  disposed under a unit that still has a file of it fails that unit's
  statements with a status, and never reads memory that is gone.
- **Two files of one name** can then be open at once, one from each;
  that is said, not refused.
- **It is what `Register` became.** Everything a context's `Register`
  did, a provider of streams or of memory in a context's own `FortranIO`
  does too, with snapshots, `CopyOnWrite`, `Share` and `FileClosing`
  besides, so `Register` is gone. Built.

**Three things follow, and are meant:**

- **A `FortranIO` is as it was made.** Its providers and its rules are
  given once, where today both lists can be changed while contexts run.
  It is then safe for several threads with nothing to guard, and what
  does not fit can be refused at the start. A host that wants other
  rules makes another.
- **A provider is not asked whether it can take a file.** The rules say
  which provider a file is from, so `CanProvide` is gone, and a provider
  a host writes is four calls. The units a program starts with are the
  one provider's the options name for the console, which no rule takes.
- **Mapping is the one thing not every provider can do.** A snapshot is
  taken of any provider's file by reading it, and written back by
  writing it. A mapping wants a file of the operating system's, so a
  provider that has one says so, `IFortranFileHandleProvider`, and the
  disk's does. Built: `DESIGN.md`, *What is held of a file is the
  `FortranIO`'s, whatever provider the file is from*.

**Open, with what is leaned to:**

- *Whether a file to be mapped from a provider that cannot map is
  refused or held as a snapshot.* Refused, when the `FortranIO` is made:
  a host that asked for a mapping wanted what a mapping is.
- *Whether what a context is given by `Register` stays once there is a
  provider of streams.* It does not: a context's own `FortranIO` names a
  stream or bytes for it, and `Register` is gone.
- *Whether what a `FortranIO` keeps is kept until its last unit is
  closed for every file*, where a file made in memory with no provider
  behind it has nowhere else to be. Decided: as the settings say, for
  that file as for any, and a host that wants it kept says so. Built.
- *What the things are called*: a provider or a source; the options or
  the settings.

**In this order**, each a change that leaves everything working:

1. The policy moved from `DiskFileProvider` to `FortranIO`, in three
   parts:
   1. Built: the options, the rules that can be written down, providers
      and conditions by name, and the one constructor, over providers
      as they are, with `CanProvide` gone; `DiskFileProvider` does what
      the `FortranIO` worked out for each file.
   2. Built: what is held and kept, the table of files and the heap,
      moved to `FortranIO`, which is then disposed; `DiskFileProvider`
      is what gives a disk's files, and says that it can map.
   3. Built: `Share`, and the `FortranIO`'s `FileEntries` over the table of
      every file open, `DESIGN.md`, *A `FortranIO` knows every file a
      unit has open through it*.
   4. Built: tags, and a file held for the rule that took it, so that a
      file kept from changes is its rule's.
2. Built: `NullFileProvider`, `OverlayFileProvider` gone into
   `CopyOnWrite`, and `MemoryFileProvider` kept as a provider of memory.
3. Built: `StreamFileProvider`, and a context's own `FortranIO`.
4. Built: `IsSynchronized`, measured.
5. The hosting package's two calls, when that package is begun.

The repository of the reference sources was moved to the package as it
was before the first of these, and found a block to be zero written
over where the system gives it zero, which is mended.

## Input and output as a whole: what is decided

Decided, and built in part. The aim is that a developer controls where each
file is and how it is reached, and that what they get without asking is
the fastest that is safe. `DESIGN.md` has what exists today, from *An
input or output statement is calls on the program's `FortranIOContext`*
on. All four of the names below are in the code.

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
| `FortranHeap`: where memory comes from, a block at a time | `FortranHeapContext`, `context.Heap`: what a context holds, carved from chunks or a block by itself, and counted |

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
- **A context is given its `FortranIO`**, and makes none of its own:
  the host that made one disposes it, after the contexts. Built.
- **A stream or bytes for one context are mounted in a `FortranIO` of
  its own**, asked before the shared one. A stream has one position and
  so is one context's, and what a host gives one program it need not
  give all. The screen and keyboard are to follow the same rule: the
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

- **All four kinds of transfer are built**, each a form of one of two
  calls:

  | Statement | Call that begins it | |
  |---|---|---|
  | `READ (u, fmt)` | `ReadFormatted(unit, u, fmt)` | built |
  | `READ (u, fmt, REC=n)` | `ReadFormatted(unit, u, fmt, record: n)` | built |
  | `READ (u)` | `ReadUnformatted(unit, u)` | built |
  | `READ (u, REC=n)` | `ReadUnformatted(unit, u, record: n)` | built |

  `WRITE` has the same four.
- **`COMPLEX` gives half its size** as the size its bytes are turned
  round in, since its two parts are turned round each by itself. Built.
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

**An unformatted sequential record has its length before and after it**,
and is built: `DESIGN.md`, *A record in sequence has its length before it
and after it*. Left of it:

- **A record of two gigabytes or more** is written by the reference
  compiler in pieces, a negative count marking one that goes on or one
  that went before. The runtime refuses to write one and to read one, and
  it is built when a record that size is wanted.
- **The count and the record are two calls to the file** when a record is
  read. One call that takes the count and what is likely the record with
  it, by the length of the record before, would halve what a small record
  costs from a disk file with no buffer, some 6 to 8 µs a call. A disk
  file given a buffer has both from memory already. To be measured when a
  program with such files is at hand.
- **A long record is held whole in memory** until its statement ends,
  written or read in parts, and a machine may not have that much to give.
  It is to go through a buffer of a fixed size instead: written, what
  the buffer holds goes to the file each time it fills, and the count
  before the record is put right when the statement ends, which every
  such file allows, since none is opened that cannot seek; read, the
  buffer holds the part of the record the items are at. An item that is
  the whole record is read straight to where it goes already. What it
  costs is that a statement that fails has then written part of its
  record. It comes with records in pieces, which need it, and the size
  from which a record is passed through is to be a setting.
- **No other width of the count is offered.**

**An unformatted file of the other byte order can be read and written**,
and is built: `DESIGN.md`, *An unformatted file of the other byte order
is read and written*. Left of it:

- **`CONVERT=` in `INQUIRE`**, which the reference compiler answers.

- **What a unit in the machine's order pays for the test** is to be
  measured when the benchmark tool can set one build against another.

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
  fastest stores need to know, and its byte order, which is built.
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
is the heap's of the provider that keeps it, and no context's.

**What of this is built** is in `DESIGN.md` from *A file name goes to the
first provider that takes it, and a stream can be given a name* on: the
shared `FortranIO` and its providers, the request, a context's name, one
opening's own file, wrapping, conditions, a buffer for a disk file, the
screen and keyboard as files, and the unit and record a statement notes.

**Still to be built or settled.** None of it changes what a translation
emits:

- A store whose bytes are in memory handing out a span over them in place
  of a copy, as an ability a store may or may not have: *Input and output
  still to build*.

- Settings read from a host's configuration, and how providers are set up
  where a host registers its services.

**What later standards add fits what is there**, and none of it is
planned. An encoding named on `OPEN` is a conversion in the context,
between characters and the bytes of a line, and a member of the request,
which has one already. A file reached as a stream of bytes is what a
`FortranFile` is. A `FLUSH` statement calls the `Flush` a file has, as the call of that
name from a compiler's library does already. A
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

**A second compiler says which of them a program may count on.** Where
Intel's compiler does what the reference compiler does, a program written
for either may rely on it, and the setting is worth having; where the two
differ, no program that runs under both can, and what the reference
compiler does there is as likely an accident of its library.
`VARIANCES.md`, *Set against a second compiler*, has what was seen for
the rows of input and output measured so far. The rest of the rows are to
be measured the same way before any gets its setting.

**The other kind of row wants a setting too.** `VARIANCES.md`, *Where a
result is one of several*, lists what differs between right
implementations and not from the reference compiler: which library
answers for a function, whether a product and a sum are one step, how a
hypotenuse is worked out. There the reference compiler's digits are the
default, and a setting would choose the more exact way or the faster
one. Each is a setting of its own and is added when a caller asks for
it, with what it costs or gains measured; a caller who turns one on has
left the digits of the reference compiler, and the comparison with it no
longer holds for that translation.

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

**Characters outside ASCII in a constant, in the ordinary variant**, are
refused today, in a character constant and in a Hollerith one. A thought
and no plan: text is written into a translation as bytes of UTF-8
already, so a constant could hold any character. What is not settled is
the count. The count of a Hollerith constant, and the length of a
character one, are of characters as written, and what a number or a
variable holds is bytes; with such a character the two differ, and a
constant cut to the size of a number may be cut inside a character. It
would be cut by bytes, the warning would say so, and the comment beside
it would give the bytes that are left.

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

**The validation suite of the language's own time prints what the
reference compiler's builds print.** It is 192 programs that test a
compiler of FORTRAN 77 statement by statement and say of each test
whether it passed. On 2026-12-10 all of them were translated as one
library, 271 program units, and each run as a program on its own beside
the reference compiler's build of it, with the data the suite gives nine
of them on the keyboard: every one printed the same, 10,464 lines, and
ended with the same status. Four of the suite's tests fail under the
reference compiler, in three programs, and the same four fail here.

- **It is run by a tool, by hand**: `tools/conformance`, whose `suite`
  command is given the suite as a folder, builds both sides and
  compares. The suite is not committed. Not by the pipeline that
  builds every change, which is to stay quick: the tool needs the
  reference compiler and takes minutes. Left of it:
  - **The suite fetched by the tool**, from an address and with a hash
    it holds, as a translation's settings fetch sources. The copy at
    hand is a `.tar.bz2` from a server of files, neither of which the
    fetcher takes; an address that serves it as one of the archives it
    does take is to be found.
  - **The institute's own copy of the suite is kept with the tool**,
    under `Suites/fcvs21` in its project, with a README that has where
    it is from, the institute's statement on its use and what was
    altered: two lines taken off 40 of its programs, which no compiler
    takes as they were archived. Left: **the tool fetching the archive
    it came from and showing that the copy kept is that archive and
    the one alteration**, which wants the format of the archive read,
    `.tar.Z`, as the fetcher of sources is to read it for the
    toolkit's own packages.
  - **A workflow started by hand**, for the systems other than the one
    it was run on, and not one that runs for every change.
  - **The cases of formats made by the tool**: a second command, for
    what scripts outside the repository do now, from lists kept in the
    tool's project, with the second compiler beside the first.
  - **The libraries' own test programs** run the same way.
- **It is not the whole of the language.** The suite tests what a
  compiler must take, one feature at a time, and little of what
  programs do with several at once. The libraries are the other half:
  what each still needs is to be counted again, with what the second
  stage of a translation refuses and not the first alone.

## What the libraries still need, counted

Eight libraries of the language's time stand for what a translator of
FORTRAN 77 is for, beside the reference sources. On 2026-12-11 each was
translated, the files refused set aside, and the rest translated again,
until nothing was refused: so that what the second stage of a
translation refuses is counted with what the first does. An earlier
count stopped at the first.

| Library | Files | Refused | For what |
|---|---|---|---|
| BLAS | 147 | 0 | |
| LINPACK | 176 | 0 | |
| EISPACK | 75 | 0 | |
| FFTPACK | 50 | 0 | |
| MINPACK | 23 | 0 | |
| QUADPACK | 70 | 0 | |
| ODEPACK | 3 and 3, of 96 units each | 0 | |
| LAPACK | 2,038 | 78 | Fortran 90: `RECURSIVE` in 36, `::` in a declaration in 14, an array constructor in 10, a section of an array in 8, `MAXLOC` in 6, a local array sized by an argument in 4 |

- **QUADPACK was refused 18 files** when first counted, 17 for a
  Hollerith constant passed to its error routine and one for a carriage
  return on its own inside a comment. Both are read now: `DESIGN.md`,
  *A Hollerith constant is a character constant that a number may take*
  and *How a file ends its lines is told from the file*.
- **ODEPACK is two libraries in one folder**, of single and of double
  precision, three files each, and the helpers of the one are in the
  other under the same names, twelve of them. Each set is translated
  whole. Given together they are refused, each name said with both
  files. Still open: whether a procedure two files define word for
  word is taken once, with a warning, so that the folder is given as it
  is published. *A routine that a referenced library already has*,
  under the settings, is the same matter between libraries.
- **A setting that says how a file's lines end**, a line feed only or a
  carriage return too, for a file the count reads wrongly. None was
  met; the warning says when one is.
- **Of the next language**: everything LAPACK is refused for. The
  largest library was kept in FORTRAN 77 for most of its life, and its
  newer routines are not.
- **Translating is not running.** BLAS and LINPACK were run against the
  reference compiler's builds and agreed; the others translate, and are
  to be run by the tool that runs the validation suite, each with the
  test programs it comes with.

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
  `textConstantPooling` and `arrayLoopOptimization`, and a third,
  `argumentAliasing`, the part of one that keeps arguments in
  locals; all three are in the settings' `emit`.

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

## Local buffers: what is not built

`DESIGN.md`, *Where a method keeps its local buffers is the context's to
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
  writing `LocalBufferPlacement.Balanced` always. Since cores, a call inside a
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
- **The three modes for where a unit's local buffers lie are built**,
  as the context's setting: `DESIGN.md`, *Where a method keeps its
  local buffers is the context's to say*. Left of it:
  - **Whether 4,096 bytes is the line to draw** between what is small
    and what is too large for the stack, and whether a translation is
    to be told another.
  - **A call through a procedure argument where nothing is in the
    arena** still opens and closes a copy, some 20 ns, since a
    translation serves every mode; the item above, *A translation fixed
    to one mode*, would leave it out.
  - **An arena that grows**, one address moved on entry and put back on
    return, in place of fixed places and copies: a call through a
    procedure argument would then cost nothing more, every call a
    little, and an exception would have something to undo. Later
    standards want it, for a procedure that calls itself and for a
    size known only when running; whether FORTRAN 77 is to have it too
    is to be measured then.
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
keeps zeroed and local buffers not; nothing is given back before the
context is disposed; and a pool shared between contexts belongs to the
hosting package. One thing of the earlier plan is kept for that pool: its
settings are one object that is never changed, only replaced whole, and
each taking and each giving back reads it once, so that changing them as
the program runs takes no lock, and a block taken under the old settings
is given back rightly under the new.

## Numbers as text, without a string for each

A number written or read as text is made of strings today: the
platform gives the digits of the value as one, the runtime rounds them
as the reference compiler does and builds the field from pieces, each a
string of its own, and the field is then copied to the record. It is
right to the character and it is slow: several short-lived objects for
every number. The reference sources write little text, which is why it
has not shown; a program that writes a table of a million numbers would
be held up by it.

**To be built for speed**, with the benchmark `docs/rules/performance.md`
asks for and no change to a character of what is written:

- **Digits straight into the record.** The platform can write a number's
  digits into bytes the caller gives it. The runtime rounds there and
  lays the field out in place, on the stack or in the record's own
  buffer, and makes no string.
- **The same for reading**: a field's bytes parsed where they lie.
- **The common cases first**: `F`, `E`, `D`, `G` and `I` with the widths
  programs use, and list-directed output. The rarest case, a value that
  looks exactly half way and needs its whole expansion, can stay as it
  is.
- **Every existing test of a field's characters is the check**, and the
  comparison of whole files with the reference compiler's.

## Arrays of the next language: what was talked through

Not designed yet, and not of this stage. What follows is where a
discussion of 2026-12-11 came out, to start the design from.

- **What is fixed and what is not.** An array of Fortran 90 always has
  its type and its number of dimensions known when it is translated.
  What may be known only as it runs is its bounds, how far apart its
  elements lie where it is a section of another, and whether it is
  allocated at all.
- **A descriptor for each number of dimensions**, one to seven, generic
  in the type of the element: the address of the data, and for each
  dimension a lower bound, an extent and a stride. It is passed by its
  address, as everything is. The data is not after it: a section is a
  descriptor of its own over memory another owns, and nothing is copied
  to make one.
- **The arrays of FORTRAN 77 stay bare addresses**, as they are, with
  nothing of what is written for them changed. The two meet at a call:
  an old array passed where a descriptor is taken has one made for it
  where the call is, and a descriptor passed where an old array is
  taken gives its address where its data lies together, and is copied
  in and out where it does not.
- **An expression of whole arrays is written as loops** by the
  translator, and needs no object of the runtime. A temporary is made
  only where the two sides of an assignment overlap, and for what a
  function gives.
- **Every array that owns memory is one block**, of any size the
  machine gives. A view may be over elements that do not lie together;
  nothing else is.
- **Memory taken as a routine runs is given back as it leaves**: an
  array sized by an argument, a temporary, an allocatable that is not
  kept. The routine is written with a block that gives them back
  however it is left, `STOP` too, and only a routine that has such
  arrays. An allocatable that is kept, and one of a module, lives as
  long as its context. What a pointer was allocated is the program's
  to give back, and the context gives back what is left.
- **The heap stays the native one** unless a host gives another. A heap
  of the collector's own arrays, pinned, with everything inside the
  managed world, is to be tried and measured, not assumed.
- **Sizes of two gigabytes and more.** The heap takes them. A span does
  not hold more than two thousand million elements, so what is built on
  spans works through a larger array in parts, or by addresses. To be
  shown by a test that allocates past four gigabytes and reads both
  ends, run by hand.
- **The platform's routines over whole arrays are used where they are
  faster**, in parts for a large array, and what they give is set
  against exact results:
  - **Element by element**, sums, products, quotients, roots of single
    elements: the same bits as a loop.
  - **Over all elements**, a sum or a product of an array: not the same
    bits, since the order of the additions changes; usually nearer the
    exact result. The reference compiler keeps the order unless asked
    not to. So a setting chooses, and a translation with the order kept
    is what is set against the reference compiler bit for bit.
  - **Exponentials, logarithms and the like** may differ in the last
    bit from the ones used for single numbers.
- **An exact referee** for those comparisons, in the conformance tool:
  whole-number arithmetic of any size gives sums, products and dot
  products exactly, each rounded once; quotients and roots with a
  rounding step; and the rest wants a library of arbitrary precision,
  which the tool may refer to and the runtime may not.
- **Alignment.** A large array may ask the heap for the alignment the
  widest registers want. A number in a common block may lie off its
  own, which the layout of the language requires.

Free form is the least of the next language, a matter of how lines are
read. The order proposed: the small forms the largest library counted
is refused for, `RECURSIVE`, `::`, a local array sized by an argument,
as extensions first; then free form, which opens the test programs of
others; then modules; then arrays, designed before they are built.

## The translator's own speed and shape, looked at as a round

The translator has grown by a feature at a time, `COMPLEX`, formats,
the forms of later Fortran, `IMPLICIT`, `COMMON`, and nothing has
measured it since it translated the reference sources alone. A round
is to be given to it, with no feature in it:

- **How long a translation takes, and where the time goes**: the
  reference toolkit, the largest of the libraries and the validation
  suite, each from reading to the last file written, by stage. The
  benchmark project measures what is translated and not the
  translating; a measure of the second belongs there.
- **What has grown past its shape.** The emitter of a unit is one class
  in a dozen files that share its fields, and each feature added to
  them; the statement parser and the symbol table builder likewise.
  What is to be split, and what a tree between the analysis and the
  writers, which has a section here, would take over, is to be decided
  with the measurements beside it.
- **Nothing that changes what is written**: the reference toolkit's
  translation is to be the same file for file before and after, which
  is the check a refactoring of this size needs.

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
  (the local buffers, a library's block of constants) belongs to the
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
- **The library's repository has the topic `fortrania`** on its host,
  beside the topics of what the library is, so that the topic lists the
  family there as the tag does among packages. Its owner sets it, since
  it is a setting of the repository and no file; the scaffold's page says
  to. Such a repository is named for the library, with no prefix of
  Fortrania's, and each library has a repository of its own: its terms,
  its versions and its issues are its own.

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

- A subroutine with alternate returns passed as an argument, or called
  through a dummy argument. `GO TO` in its three forms, the arithmetic
  `IF`, `ASSIGN`, `ERR=` and `END=`, alternate returns and the labels
  they go to are translated: `DESIGN.md`, *A jump is written as a jump,
  and a label as a label*.

- **The clock as one of what a context is made with.** A context takes
  its clock from its options, `Clock`, a `TimeProvider`, and the
  system's where the options give none. It is a service the context is
  given, as its heap and its input and output are, and belongs with
  them in the constructor, after the options, and under the name the
  platform has for it: `TimeProvider`. The time zone comes with it, so
  nothing else is needed for a program that is to see another zone.
- **`CALL SYSTEM` that asks before it runs a command.** A command is
  run where the context's `AllowsCommands` is set and refused where it
  is not, for every command alike. The context is to tell whoever
  listens, as it does at a `PAUSE`: the command, the program unit and
  the library that asks, and the answer whether it is run. With nobody
  told, the setting decides as now.
- **Who a statement is of, for those that do not say.** `STOP`, `PAUSE`
  and `CALL EXIT` give the library and the program unit; a statement on
  a unit or a file gives the program unit alone, which is what a rule
  for files takes them by; the other procedures of the compiler's
  library, the command line, the environment and the clock, give
  neither. To be given where a host is seen to need it.
- `LEN` and `INDEX` passed as arguments. Any other function of the
  language that may be passed is: `DESIGN.md`, *A function of the
  language passed as an argument is a method of the runtime*. These two
  take character values, whose lengths a convention places.

- A Hollerith constant compared with a number, or as an operand of
  arithmetic, which the reference compiler refuses too; and one after a
  sign. Elsewhere they are translated: `DESIGN.md`, *A Hollerith
  constant is a character constant that a number may take*.
- Arithmetic on complex values in a constant expression: `PARAMETER ( Z
  = (1.0, 0.0) * 2 )` is said to be no constant expression. A complex
  constant alone, with or without a sign, is one. The arithmetic is the
  runtime's, which the translator would have to hold a second copy of.
- An intrinsic function in a constant expression, which later standards
  allow and FORTRAN 77 does not. The reference sources have none.
- An include file that holds an executable statement or an `ENTRY`. Every
  include file of the reference sources holds declarations alone.
- A type of a size other than `INTEGER*4`, `LOGICAL*4`, `REAL*4`,
  `REAL*8`, `COMPLEX*8` and `COMPLEX*16`. The number of bytes after a
  type is no part of FORTRAN 77 and is in nearly every library; those
  six name a type the translator has and are taken as it, and any other
  is refused with its line. To come, for completeness and after what the libraries need:
  every size the platform has a type for, `INTEGER*1`, `*2` and `*8` and
  `LOGICAL*1`, `*2` and `*8`, each a second integer type through the
  arithmetic, the functions of the language, input and output and the
  check of arguments. A size the platform has none for, `REAL*16` or
  `COMPLEX*32`, stays refused. Of the eight libraries, the tests of the
  largest and the validation suite, none declares any of these: the
  one size any of them names is `COMPLEX*16`.
- **More of the small forms of Fortran 90**, taken as `DESIGN.md`,
  *Small forms of later Fortran are taken where they are simple and
  change nothing*, says. Not taken, because they are not simple, and
  left to the stage of that language: `RECURSIVE`, in 36 files of the
  largest library; `INTENT` and `::` in declarations; a
  section of an array, `IWORK(1:4) = 0`; `MAXLOC`, `TRANSFER` and array
  constructors; and lines for the C preprocessor.
- Tab-form source.
- Smaller forms of what is otherwise translated: a `DATA` subscript or count that is not plain integer
  arithmetic; a character function whose length the unit that calls it
  does not fix; a concatenation of assumed length assigned to part of
  itself; and a statement function that passes a procedure on, or calls
  one its unit was passed.
- The bit functions `BTEST`, `IBCLR`, `IBITS`, `IBSET` and `ISHFTC`,
  which are not FORTRAN 77's but compilers of its time have. The
  translator knows the names and refuses the calls.
- The other functions compilers add to the language's own. To be
  surveyed in one round: which names the common compilers take, the
  error function `ERF` and `ERFC`, the bit functions above, the specific
  names for the complex type of double precision, the clock and the
  calls into the system, and which of them the libraries use. The
  platform has no error function, so that one is written here; where a
  compiler hands such a function to its C library, the digits are that
  library's and the row goes to `VARIANCES.md`, *Where a result is one
  of several*.
- A jump from the statements of one entry point into those of another,
  which comes with `GO TO`. A method per entry point cannot hold it; such a
  unit needs the form `f2c` writes, one body with every entry's arguments
  and a selector that says where to start, and a thin method per entry.
  It is refused with its line, and not built until a source has it: none
  of the eight libraries counted has an `ENTRY` at all, and the four
  units of the validation suite that have one have no jump.

## Jumps: what FORTRAN 77 allows is what the target language allows

Begun, and the first part of `ROADMAP.md`, *All of FORTRAN 77*. `GO TO`
in its three forms, the arithmetic `IF`, `ASSIGN`, the labels they go to
and a `DO` that ends at a labelled statement are built:
`DESIGN.md`, *A jump is written as a jump, and a label as a label*. What
follows is the ground the rest starts from, written from the language's
standard, and below it what a count of nine bodies of source found.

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
| computed, `GO TO (10, 20, 30), I` | `I` worked out once and tested against each place in turn, each test a jump; a value outside the list goes on to the next statement |
| arithmetic `IF (X) 10, 20, 30` | a test of the sign and three jumps |
| assigned, `ASSIGN 10 TO K` and `GO TO K` | `K` holds the label's number, and the jump tests it against each label the statement lists or the unit assigns to `K` |
| `DO 10 I = 1, N` ... `10 CONTINUE` | a loop; a jump to `10` from inside it is the loop's `continue` |
| `ERR=10`, `END=10` on a statement of input or output | a test of what the statement handed back, and a jump |
| an alternate return, `CALL X(*10, *20)` with `RETURN 2` | the method gives back a number, and the caller tests it against each label's place |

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
- **A computed `GO TO` as a `switch`**, where a measurement shows it is
  worth it. It is a chain of tests today, which costs a comparison for
  each label before the one taken; a `switch` over the places would let
  the compiler jump by a table. Whether the just-in-time compiler already
  makes one of such a chain is not known, so the first step is a
  benchmark of a long list both ways, by the rule for a change made for
  speed. Built, it is a node of the program tree of its own, and every
  pass that walks statements, the one that keeps scalars in locals above
  all, has to read its selector and its cases, or what it holds in a
  local is read from memory there.
- **Output that reads as loops** where a jump is plainly one, the last
  statement of a loop jumping to its first, is an option for later.
  Decompilers and compilers to stack machines have published ways of
  doing it; none is needed for the translation to be right.

**What a count found.** Eight libraries, some 2,770 program units, and
the validation suite of the language, 318 more, were read for each form
of jump and for where it lands. It was a script over the text and not the
parser, tried on a file made to hold each case, so its figures are near
and not exact.

| Sources | `DO` at a label | `GO TO` | computed | arithmetic `IF` | assigned | `ERR=`, `END=`, alternate return | into a block |
|---|--:|--:|--:|--:|--:|--:|--:|
| MINPACK | 161 | 178 | 0 | 0 | 0 | 0 | 0 |
| QUADPACK | 210 | 444 | 6 | 0 | 0 | 0 | 0 |
| BLAS | 1,726 | 0 | 0 | 0 | 0 | 0 | 0 |
| LAPACK | 8,658 | 2,797 | 27 | 0 | 0 | 0 | 0 |
| EISPACK | 647 | 850 | 8 | some 7 | 0 | 0 | 0 |
| LINPACK | 886 | 2,024 | 12 | 0 | 0 | 0 | 0 |
| FFTPACK | 272 | 128 | 0 | some 16 | 0 | 0 | 0 |
| ODEPACK | 1,186 | 3,662 | 112 | some 10 | 2 | 0 | 0 |
| the validation suite | 206 | 4,922 | 41 | some 8,000 | 14 | 76 | 0 |

- **No jump goes into a block**, in any of them, the oldest among them.
  So a unit written as one loop around a `switch` is not built, and such
  a jump is refused where it stands.
- **A loop that ends at a label is in all of them**, and nothing
  translates without it; it came first, with the unconditional `GO TO`.
- **Loop ends that several loops share, and loop ends that are not
  `CONTINUE`**, are in the older three by the hundred, and are built.
- **The order of the rest**: the computed `GO TO`, which five of the
  libraries have, the arithmetic `IF`, and the assigned `GO TO` with
  `ASSIGN`, all built, and `ERR=` and `END=`, which only the validation
  suite has, with alternate returns. A jump between entry points is
  left, and nothing counted has one: the libraries have no `ENTRY`, and
  the suite's units that have one do not jump. It stays refused.
- **What stopped the other libraries was no jump.** `COMPLEX` in BLAS,
  LINPACK and one routine of FFTPACK, and in QUADPACK a Hollerith
  constant passed to its error routine, each a part of *All of FORTRAN
  77* of its own, and each built since.
- **The count is not kept as a tool.** It decided the order, and the
  parser now reads what it read.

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

## `COMPLEX`: two reals side by side, and the reference compiler's arithmetic

The five steps below are built: `DESIGN.md`, *A complex value is one of
two types of the runtime's*. What is left is a check, an idea to be
measured, and one smaller form.

**Checked near the largest and the smallest numbers**, on Windows, and
nothing is left of it there: `DESIGN.md`, *A complex value is one of
two types of the runtime's*, has what the check changed, and
`VARIANCES.md`, *Where a result is one of several*, the counts.

- **Checked on two libraries, by hand.** BLAS and LINPACK translate
  whole, 321 program units, with the eight routines of BLAS that are
  Fortran 90 written again in FORTRAN 77 for the purpose. A program
  that calls some 50 of their routines on complex matrices, in both
  precisions and through all three levels of BLAS, the factorizations
  and the singular values, printed 432 lines, each the reference
  compiler's to the last digit. It found one fault no test had: local
  arrays of complex values of double precision were laid out as if an
  element took eight bytes. The program is not in the repository; the
  libraries' own test programs are to take its place, and need `FORMAT`
  statements first.
- **Still to be measured: Linux and FreeBSD.** There the functions of a
  real value are other libraries', and so is the reference compiler's
  library for complex values, which need not work as Windows' does. The
  same comparison says what differs.
- **Still to be measured: a power whose exponent is no integer**, near
  those numbers. It is made of `EXP` and `LOG`, which are checked; the
  product between them is not.
- **Results better than the reference compiler's are the aim after its
  digits.** The check found places where its library is not the best
  answer: e to a real number too large for the type gets an infinite
  imaginary part, and e to a value whose cosine would bring it back
  into range is infinite all the same. This gives what it gives. A
  setting that chooses the better answer belongs with *A setting for
  each variance from the reference compiler*, and with the comparison
  against its optimized builds, where no bit can be promised anyway.

**Not built**: arithmetic on complex values in a constant expression,
above.

**A complex value is a type of the runtime's, one for each precision.**
`FortranComplex` is two `float`s and `FortranDoubleComplex` two `double`s,
the real part first, and nothing else: the language has a complex value
take the storage of two reals (ANSI X3.9-1978, 17.1.1), and the libraries
lean on it, a complex array passed where a real one of twice the length
is expected. Each has the operators, written to be inlined, so that the
two parts are kept in registers and no call is made.

- **Not the platform's `Complex`.** It has the double precision alone,
  and plain `COMPLEX` is as common in the libraries as `COMPLEX*16`. Its
  `Abs` also gives other last digits than the reference compiler's
  program does, below.
- **The arithmetic is the reference compiler's, to the bit.** It works
  multiplication out as the four products and two sums, and division by
  scaling with the larger part of the divisor first, both in line and
  with no call. The same in C# gave its bits for 4,000 pairs of operands
  spread over forty binary orders of magnitude, in both precisions, with
  and without optimization.
- **`ABS` is what its C library gives**, which on Windows is the square
  root of the sum of the squares, for single precision worked out in
  double and rounded: none of the 4,000 differed. A scaled and correctly
  rounded hypotenuse, which the platform has, is the better answer and
  differed in 361; `VARIANCES.md`, *Where a result is one of several*,
  has it. Where a square would overflow, or be too small to keep its
  bits, the library still gives the same: the parts scaled by a power of
  two, the root taken, and the result scaled back gave its bits for
  6,000 values over the whole range. Not measured: any system but
  Windows.

**In this order**, each with a program of its own set against the
reference compiler's:

1. **The types, complex constants, and the four operations**, with
   assignment and comparison for equality, which is all a complex value
   may be compared for. Built: `DESIGN.md`, *A complex value is one of
   two types of the runtime's*.
2. **What makes one and takes one apart**: `CMPLX` and `DCMPLX`, `REAL`
   and `DBLE`, `AIMAG` and `DIMAG`, `CONJG` and `DCONJG`, and `ABS`, with
   the specific names `CABS`, `CDABS` and `ZABS`. They are nearly all the
   libraries use. Built, with `DREAL` and `INT` of a complex value:
   `DESIGN.md`, *A complex value is one of two types of the runtime's*.
3. **A complex value with a real or an integer one** in one expression,
   and a complex value raised to an integer power. Built.
4. **The functions**, `SQRT`, `EXP`, `LOG`, `SIN` and `COS` of a complex
   value, which the libraries have in a handful of places. The reference
   compiler calls its C library for each and the platform has no door to
   that, so these are written from the real functions. Built, with a
   power whose exponent is no integer. They were expected to differ in
   the last digit and on Windows do not: `DESIGN.md`, *A complex value
   is one of two types of the runtime's*, and `VARIANCES.md`, *Where a
   result is one of several*. Not measured: values near the largest and
   the smallest numbers, where the C library takes care these formulas
   do not, and any other system.
5. **Input and output of a complex value**, two numbers to a value, and
   `DATA` and `EQUIVALENCE` with one. Built.

**To be measured before it is changed**: a complex value of double
precision kept as one vector of two, where addition is one instruction
and multiplication a few, and a complex expression written out by the
translator as its real and imaginary parts. Each should give the same
bits; neither is worth its weight until a benchmark says so.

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
data until the program ends; on the working side, under *Local buffers:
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
