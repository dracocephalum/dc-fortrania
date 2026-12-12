# Roadmap

Where Fortrania is going. The stages are in the order they are to be
reached, each named for what it ends with. Each stage
says what it is for, what it needs first and roughly what it takes, and
names where the detail is. It is the least exact of the root documents on
purpose: a stage far off is a paragraph, and is worked out when it comes
near.

| For | Read |
|---|---|
| what a stage's parts are and how each is to be built | [`PENDING.md`](PENDING.md), the sections a stage names |
| what is owed or undecided now | [`TODO.md`](TODO.md) |
| what is built, and why it is shaped as it is | [`DESIGN.md`](DESIGN.md) |

A stage is done when its parts are built and their reasoning is in
`DESIGN.md`; it is then cut down here to a line under *Done*. A stage that
changes is changed here first, and `PENDING.md` follows.

## Done

- **The reference sources translate, and agree with the reference
  compiler's build.** NASA's SPICE Toolkit, its main library, its support
  library and its test program: every test family but one whose failing
  cases compare run times, and the values compared to the last bit. The
  check is the translated library's and lives in its repository.
- **A round for speed.** On the reference sources' test program the
  translation takes less processor time than the reference compiler's
  build at `-O2`. `DESIGN.md` has each change with its measurement.
- **The command and the build package**, `fortrania translate csharp` and
  translating as a step of a build, with development packages from every
  merge.
- **`COMPLEX`**, of single and of double precision: its constants, its
  arithmetic, its functions, and its place in `DATA`, `EQUIVALENCE`
  and input and output. On Windows every result measured is the
  reference compiler's to the bit.
- **Input and output as a whole.** What a file name stands for is one
  policy of a `FortranIO`'s over providers that only give bytes, shared
  by as many contexts as a host gives it to; what several threads may do
  with it, and how the runtime's objects come by one another, are
  written down and held by tests. `DESIGN.md` has each.

## All of FORTRAN 77

Fortrania began as a translator of the FORTRAN 77 that its reference
sources use. This stage makes it a translator for the language, which is
what the libraries written in it need: most of the numerical libraries
of that time lean on jumps and common blocks, which the reference
sources happen never to use. Much of it is built, and each line below
says of itself whether it is.

- **Jumps are built**: `GO TO` in its three forms, the arithmetic `IF`,
  `ASSIGN`, `ERR=` and `END=`, alternate returns, statement labels and a
  `DO` that ends at a label, which is more than the jumps of the
  libraries counted. Two kinds are refused and not built, since no
  source counted has either: a jump into a block, and a jump from one
  entry point's statements into another's. `DESIGN.md`, *A jump is
  written as a jump, and a label as a label*, and `PENDING.md`, *Jumps:
  what is left*.
- **Common blocks across projects.** `COMMON` and `BLOCK DATA` are built
  for the libraries of one project: `DESIGN.md`, *A common block is
  storage of the context, declared by each library and taken on its
  first use*. `PENDING.md`, *Common blocks: what is left*, has the rest.
- **`COMPLEX`, measured on Linux and FreeBSD.** On Windows it is the
  reference compiler's to the bit, near the largest and the smallest
  numbers too. `PENDING.md`, *`COMPLEX`: what is left*.
- **Input and output is built**, statements and formats, and what a
  format writes and reads is set against the reference compiler by
  cases that are made: `DESIGN.md`, *Formats are set against the
  reference compiler by cases that are made*.
- **Hollerith constants outside a format are translated**, in `DATA`,
  in an assignment and as an argument, and with them every library of
  FORTRAN 77 that was counted is translated whole.
- **Tab-form source**, and the smaller refusals the translator lists.
- **A setting that has a unit reached again throw**, as the reference
  compiler has one. A unit that calls itself is refused already.
- **Storage of two gigabytes or more in a program unit.**
- **The functions compilers add to the language's own**, surveyed and
  ported in one round, and with them the sizes of integer and logical
  the platform has a type for. After what the libraries need.
- **The language is covered by tests of its own**, and not by one
  library's: the validation suite of the language's own time, 192
  programs, is kept with a tool that runs it, and prints what the
  reference compiler's builds print. `DESIGN.md`, *The validation suite
  of the language prints what the reference compiler's builds print*.

**Where the libraries stand**, each counted through both stages of a
translation: seven of the eight translate whole, and the eighth wants
what is of the next language. `PENDING.md`, *What the libraries still
need, counted*, has the table.

It needs: nothing of the stages here, and the first release waits for
it. `PENDING.md`, *FORTRAN 77 that Fortrania does not handle yet*,
*Jumps: what is left*, *Storage of two gigabytes or more in a program
unit*, *Conformance against a reference compiler: what is left* and *A
tree between the analysis and the writers*.

## A first release

What stands between a translator of all of FORTRAN 77 and packages on
nuget.org with no label after their version: the first release is of
the whole language and not of what one library uses. A release with a
label may come before it, where a translated library needs a released
package to refer to. The
cleanup round against the C# rules is done, and with it the file of what
a run reported and one way of naming the settings under `emit`. Left, in
this order, since each changes what the next looks at:

1. **A translated library says what made it:** the build package tags
   the package of a project it translates, and a scaffold writes that
   package's page. `PENDING.md`, *A library translated with Fortrania
   says so*.
2. **The release pipeline**, which publishes the packages and attaches
   the command, as a program that stands alone, to the release on the
   repository's host; and the check that a released version is not built
   again. `TODO.md` has each, and `PENDING.md`, *What the command does
   not do yet*, the program.

It needs: *All of FORTRAN 77*, and the translated library's repository
to have committed a translation made with the packages, which is the
proof that they serve.
`PENDING.md`, *Before Fortrania is published*, has what is settled of the
pipelines.

## FORTRAN before 77

FORTRAN 66 and the dialects around it are for the most part what *All of
FORTRAN 77* already covers. What differs is a short list, each a setting of a
translation:

- **A `DO` loop runs at least once**, where FORTRAN 77's may run not at
  all.
- **Text is kept in numbers**, by Hollerith constants in `DATA` and in
  calls, since the language has no `CHARACTER` type. Built already:
  `DESIGN.md`, *A Hollerith constant is a character constant that a
  number may take*.
- **The extensions of the compilers of the time** that a program at hand
  turns out to need, each added when one does.

It needs: *All of FORTRAN 77*. It is small beside it.

## Fortran 90 and 95

A few small forms of it are taken already, where they are simple and
change nothing for FORTRAN 77: `DESIGN.md`, *Small forms of later Fortran
are taken where they are simple and change nothing*.

The largest stage, several times what FORTRAN 77 has taken, since three
things the translator rests on stop holding:

- **Every argument is an address.** An array of assumed shape brings its
  bounds with it, so a call passes a description of the array and not
  only where it starts.
- **No procedure calls itself.** Kept state, the layout of working
  buffers, and a large local array kept in its unit's block all rest on
  that; a `RECURSIVE` procedure has none of it.
- **Every size is known when translating.** An allocatable array and a
  pointer are sized as the program runs.

And the language itself is much larger: free-form source, which is a
second reader of source; modules; derived types; kinds; expressions and
assignments of whole arrays and of sections of them; internal procedures;
optional and keyword arguments; generic interfaces and defined operators;
and some seventy more procedures of the language. Fortran 95 adds little
to that: `FORALL`, and procedures declared `PURE` or `ELEMENTAL`.

Arrays came first of it, and their first step is built. Free form and
what the largest library counted wants of modules are next, and then the
second step of the arrays. `PENDING.md` has the designs: *Arrays of the
next language: the design to build from* and *Free form and modules: the
design to build from*.

It needs: *All of FORTRAN 77*, and the tree one step higher than it is, with an
element of an array and an argument passed by reference still seen as
that. `PENDING.md`, *The language written and the safety of what is
written are two choices*, has that step, which the checked ways of
reaching memory need as well.

## Fortran 2003 and after

Not planned in any detail.

- **Fortran 2003:** types that extend one another and procedures bound
  to them, which the target language has close counterparts for; working
  with C; procedure pointers; stream input and output.
- **Fortran 2008 and 2018:** submodules, `BLOCK`, `DO CONCURRENT`, and
  more of working with C. Coarrays make one program of several images
  running side by side. An image is close to what a context is already,
  a copy of a program's state, so they are seen as a group of contexts,
  of a number fixed when it is made, that reach one another's memory,
  each on a thread of its own. *Fortran 90 and 95* is designed with that
  group in mind, and it is built when something needs it.

It needs: *Fortran 90 and 95*.

## Beside the stages

These follow no stage. Each can be taken when it is wanted, and says what
it needs.

**What a translation is written as.**

- **Another .NET language**, Visual Basic or F#, through the runtime's
  package, and **ways of reaching memory that are checked**, chosen by a
  setting and not by the language. They need the tree finished, and the
  checked ways need it one step higher. `PENDING.md`, *The language
  written and the safety of what is written are two choices*.
- **Back ends beyond source text:** compiling in memory, writing
  intermediate language, and expression trees, each of which makes
  FORTRAN loadable as a program runs. `PENDING.md`, *Back ends beyond C#
  source*.
- **A language outside .NET.** Possible, since the tree is not C#'s; the
  runtime written again in that language is the larger part. Not
  planned.
- **Passes of a user's own**, once the tree is public.
- **A managed layer over a translated library, made from a description**
  of its routines and not written by hand. An idea, to be looked at when
  the first such layer is wanted. `PENDING.md`, *A managed layer made
  from a description*.

**What the runtime offers.**

- **Pinned and pooled memory for a context's heap**, and
  **a context's environment variables.** `PENDING.md`, *A context's
  native memory comes from one heap* and *A context's environment
  variables*.
- **Input and output a host shares between contexts and chooses stores
  for.** `PENDING.md`, *What a `FortranIO` and its providers do not do
  yet*.
- **A pool of contexts** for a host that serves many callers.
  `PENDING.md`, *One caller at a time, and a pool of contexts*.
- **The runtime handed out as source.** `PENDING.md`, *The runtime can
  be handed out as source*.
- **Numbers written and read as text without a string for each**, for
  speed. `PENDING.md`, *Numbers as text, without a string for each*.
- **Numbers that are not FORTRAN's alone, in a library of their own.**
  The complex types, the error function when it is written, a floating
  point number of 128 bits if one is: each is of use to a program that
  has nothing to do with FORTRAN. They are to move to a base library,
  `Dracocephalum.Numerics`, which the runtime then stands on. Long
  term, and until then they are the runtime's. To be settled when it
  comes: the runtime depends on nothing today and can be handed out as
  source, and both would then hold for that library too.

**What a translation reports.**

- **A code for each kind of message**, once the set has been designed as
  a whole. It waits for nothing and nothing waits for it. `PENDING.md`,
  *What a translation reports is written to a file, and later has
  codes*.

**Variants of a translation.**

- **Extended precision**, **characters of 16 bits**, and **messages in
  other languages.** `PENDING.md` has a section for each.
- **A setting for each variance from the reference compiler.**

**The platform.** .NET 10 first, and .NET 11 beside it when it is
released; `PENDING.md` has it under that name.
