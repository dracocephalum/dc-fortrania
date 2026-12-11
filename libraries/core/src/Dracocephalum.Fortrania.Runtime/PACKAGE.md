# Dracocephalum.Fortrania.Runtime

The library that C# translated from FORTRAN 77 by Fortrania calls as it
runs. A translation refers to it; there is little reason to refer to it
otherwise.

## What it is

It supplies what a FORTRAN program takes from its language and its
compiler's library:

- **Character values**: assignment, comparison and concatenation with
  the padding the language defines.
- **Input and output**: units, formatted, list-directed and unformatted
  records, direct and sequential access, internal files, over files on
  disk, files in memory or streams a host gives.
- **A context**, `FortranContext`, which holds everything one running
  program keeps: its libraries, what their routines keep between calls,
  its open files. Two contexts share nothing but what their host gives
  both, so two programs, or two copies of one, run side by side in a
  process.

A translated library is reached through a context, which is given where
its memory comes from and what decides what a file name stands for, here
the system's own memory and files on disk:

    var options = new FortranIOOptions { DefaultProvider = nameof(DiskFileProvider) };
    using var io = new FortranIO(options, FortranHeap.Native, [new DiskFileProvider()]);
    using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, io);
    var core = context.GetOrCreate<Example.Library.Core>();

It is written in managed C# with no native code, and depends on nothing
but the base class library. The translator and the runtime carry one
version number: a translation runs on the runtime of the version that
made it.

## What it does not do yet

It has what FORTRAN 77 needs, its input and output whole, and what the
translator takes of Fortran 90. A record of two gigabytes or more, and
the functions that compilers add to the language's own beyond the common
ones, are among what is missing, and the translator refuses a program
that needs them.

## Terms

Apache-2.0, the text of which is at <https://www.apache.org/licenses/LICENSE-2.0>.

## Where to ask

Questions, faults and requests go to <https://github.com/fortrania/dc-fortrania/issues>.
