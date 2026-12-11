# conformance

Sets Fortrania against a reference compiler: translates a suite of
FORTRAN programs, runs the translation beside that compiler's builds, and
says where the two differ.

| | |
|---|---|
| Category | `tools/` |
| Kind | tool |
| Solution | `Dracocephalum.Fortrania.Conformance.slnx` |
| Projects | `src/Dracocephalum.Fortrania.Conformance`, `test/Dracocephalum.Fortrania.Conformance.Tests` |

## What it does

`suite` takes a folder of programs, one main program to a file, named as
the file is. It translates them together as one library with the command,
as a user would, builds that library around a small program that runs the
main program it is named, and builds every program with the reference
compiler too. Each is then run both ways, in a folder of its own, with a
file of its name ending in `.DAT` on the keyboard where the suite has
one, and what the two print is compared line for line, with what they
end with.

It refers to the command and the runtime as projects, so what is checked
is the translator and the runtime as they are in the tree.

`verify` shows that a suite kept with the tool is what its publisher
handed out. It fetches the archive that the suite's `source.json` names,
as sources of a translation are fetched, hash and all, makes the one
alteration a suite kept here may have, and sets each file against the
one kept, byte for byte.

## Run it

    dotnet build Dracocephalum.Fortrania.Conformance.slnx --nologo -v:q
    dotnet test  Dracocephalum.Fortrania.Conformance.slnx

    dotnet run --project src/Dracocephalum.Fortrania.Conformance -- suite --sources <folder> --work <folder>

For the suite kept with the tool:

    dotnet run --project src/Dracocephalum.Fortrania.Conformance -- suite --sources src/Dracocephalum.Fortrania.Conformance/Suites/fcvs21 --pattern "*.FOR" --work <folder>
    dotnet run --project src/Dracocephalum.Fortrania.Conformance -- verify --suite src/Dracocephalum.Fortrania.Conformance/Suites/fcvs21 --work <folder>

`suite` needs the reference compiler, gfortran, on the path, or named
with `--compiler`; `verify` needs the network. The folder given as `--work` is emptied and filled again.
A run of the validation suite named below takes a few minutes.

It ends with 0 where every program printed the same both ways, 1 where
one differed or a step failed, and 2 where the command line could not be
followed.

**It is run by hand, and not by the pipeline that builds every change.**
It needs a compiler the build machines do not have, and takes minutes
where that pipeline takes seconds for this component: its build and its
own tests, which start no program.

## Configuration

None beside the command line. A suite is given as a folder: one kept
with the tool, under `Suites` in its project, or any other.

## Notes

- **The suite kept with it** is the FORTRAN 77 validation suite of the
  United States' standards institute, version 2.1, 192 programs and
  nine files of data, as the institute published it but for two lines
  taken off 40 of the programs. `Suites/fcvs21/README.md` in the project
  has where it is from, the institute's statement on its use, and what
  was altered. It is not this repository's work and not under its
  licence.
- **Another copy of that suite is about**, altered so that compilers of
  Fortran 95 take it: one `FORMAT` statement made to conform, and the
  Hollerith strings in `FORMAT` statements written between apostrophes,
  so that it does not test `H` in a format. The tool was first run on
  that one, and both print the same.
- **A program that waits for a keyboard** it was given nothing for is
  stopped after `--timeout` seconds, on either side, and counted as
  differing.
- **What a program writes to its error output is not compared**: the
  two say of a `STOP` what they say in their own words.
