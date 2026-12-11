# core

A FORTRAN 77 to C# translator, with the small managed runtime library the
translated code runs on.

| | |
|---|---|
| Category | `libraries/` |
| Kind | library |
| Solution | `Dracocephalum.Fortrania.slnx` |
| Projects | `src/Dracocephalum.Fortrania`, the translator; `src/Dracocephalum.Fortrania.Runtime`, what translated code calls; `src/Dracocephalum.Fortrania.Cli`, the command, `fortrania`; `src/Dracocephalum.Fortrania.Build`, the package a project references to translate as it builds; and a test project for each under `test/` |

## What it does

Fortrania reads fixed-form FORTRAN 77 source and emits C# that keeps the
original routine structure and comments. It was written to translate NASA's
SPICE Toolkit, in the tradition of `f2c`: the translated code
depends on a runtime library that supplies the FORTRAN intrinsics, string
semantics and record-based file input and output, written directly in managed
C# with no native code.

It is a general FORTRAN 77 translator and knows nothing about SPICE. Whatever
is particular to one body of source, which routines to replace by hand, what
to name the output, is configuration given to it, never code inside it.

The work is done by the library, in stages that each know only the one
before:

| Stage | Takes | Gives | State |
|---|---|---|---|
| Source form | physical lines | whole statements with their comments | done |
| Lexer | a statement | tokens | done |
| Parser | tokens | a syntax tree per program unit | done for FORTRAN 77 and a few forms of Fortran 90; [`PENDING.md`](../../PENDING.md) lists what is left |
| Analysis | every program unit | symbols, types, and what each call does to its arguments | done: each unit has a symbol table that says what every name in it stands for, every expression is typed and checked against its place, and constant expressions are evaluated; each unit has a summary of how it is called and what it calls, every call is set against the procedure it reaches, and what each procedure reads and writes through its arguments is worked out across the program |
| Emitter | the analysed program | a program tree per unit | done for FORTRAN 77: every kind of program unit, every type the language has, `COMMON` and `EQUIVALENCE`, every jump, and all of its input and output. The reference sources' two libraries and their test program, seven libraries of the language's time and its validation suite are translated whole, and what was run gives the reference compiler's results; [`DESIGN.md`](../../DESIGN.md) has how each is written, and [`PENDING.md`](../../PENDING.md) what the language has beyond those |
| Passes | a program tree | a program tree | five, each a change measured to be faster; [`DESIGN.md`](../../DESIGN.md) has each |
| Writer | a program tree | C# source | done; it chooses spelling and layout and nothing else |

The translator refuses a program unit that uses what it does not translate yet,
naming the construct and the line, and never writes a partial translation.

Everything up to the emitter is independent of the output language, and the
emitter sits behind a seam of its own, so another back end is an addition
and not a rewrite. A project, made of one or more FORTRAN libraries, is described
by the settings files it compiles, and `Translator.Run` translates one
project or several together. The
command, `fortrania`, is a thin program over that and holds no logic of
its own.

## Run it

Run these from this folder; the repository root has no solution, so a build
there fails with `MSB1003` on purpose.

    dotnet build Dracocephalum.Fortrania.slnx --nologo -v:q
    dotnet test  Dracocephalum.Fortrania.slnx

The command is a .NET tool. From a build of this folder it runs as

    dotnet run --project src/Dracocephalum.Fortrania.Cli -- translate csharp --name Example path/to/settings.json

and, installed from its package, as

    dotnet tool install --global Dracocephalum.Fortrania.Cli
    fortrania translate csharp --name <project> [settings]...

Run with nothing after its name it lists every option, and
[`DESIGN.md`](../../DESIGN.md), *The command is `fortrania`, and its first
word what to do*, has what each is for.

The settings files named, or every `fortrania.json` and
`*.fortrania.json` in the folder it is run in, are one project, named by
`--name`; its summary is kept beside the first, and `--scaffold` writes a
project file there where there is none. `fortrania --help` says
the rest; [`DESIGN.md`](../../DESIGN.md), *The command is `fortrania`,
and its first word what to do*, has why it is shaped so; at a prompt
`fortrania t cs --name Example` will do.

A project translates as it builds with the build package, its settings
files beside its project file:

    <PackageReference Include="Dracocephalum.Fortrania.Build" PrivateAssets="all" />

[`DESIGN.md`](../../DESIGN.md), *A project translates its FORTRAN as it
builds*, has what it does and the properties it takes.

## Configuration

None.

## Notes

- Which code here is held to the performance rule and which is not:
  [`docs/rules/performance.md`](../../docs/rules/performance.md).
