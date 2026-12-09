# dc-fortrania

[![CI](https://github.com/fortrania/dc-fortrania/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/fortrania/dc-fortrania/actions/workflows/ci.yml)

![Fortrania](docs/images/readme-banner.png)

*Corrected by Fortuna (proper).*

> Initialized with <https://github.com/dracocephalum/dc-agentics>. The
> choices made, and the toolkit commit, are in
> [`.agentics.yaml`](.agentics.yaml); open items are in [`TODO.md`](TODO.md).

Fortrania: a FORTRAN 77 to C# translator, and the small managed runtime
library the translated code runs on, with no native binaries. It was
written to translate NASA's SPICE Toolkit, which
[dc-spice](https://github.com/fortrania/dc-spice) does with it, and it
holds nothing of the toolkit: whatever is particular to one body of source
is given to it as settings or as a plugin. It is part of the
[Fortrania organization](https://github.com/fortrania), with the libraries
translated with it.

## What it gives

| Piece | Package | What it is for |
|---|---|---|
| The command | `Dracocephalum.Fortrania.Cli`, a .NET tool | `fortrania translate csharp --name Example example.fortrania.json`, a translation run by hand or by a script |
| The build package | `Dracocephalum.Fortrania.Build` | a project that references it translates its FORTRAN as it builds, again only when something it was made from changed |
| The runtime | `Dracocephalum.Fortrania.Runtime` | what translated code calls: the FORTRAN intrinsics, character values, input and output, and a context that holds a program's state |
| The translator | `Dracocephalum.Fortrania` | the library the command and the build package run, and the contract of a plugin, which takes part in a translation before and after each stage |

A project's settings file names its sources, which may download
themselves from an address and a hash the first time they are needed, and
what to call the output. [`libraries/core/README.md`](libraries/core/README.md)
has how the command and the build package are used, and
[`DESIGN.md`](DESIGN.md), *What a translation does beyond translating is
a plugin's*, how a plugin takes part.

## Where it stands

**Not released, and not settled.** It translates the whole of the SPICE
Toolkit's main library, its support library and its test program, as
their projects build, and that translation agrees with a native build of
the same sources, test for test and to the last digit where that was
compared; dc-spice is where that is checked. What it does not have yet is
a release: nothing is on nuget.org, the builds of its default branch are
not on a public registry, and what is public of its types is still to be
decided. [`DESIGN.md`](DESIGN.md) says how it works and why,
[`PENDING.md`](PENDING.md) what is planned, and [`TODO.md`](TODO.md) what
is open; the order of what comes before a first release, and of the
versions of the language after it, is in [`ROADMAP.md`](ROADMAP.md).

## What is in here

Each category folder holds independent components, one solution each. The
**map of components lives in each category's `README.md`**; this file is the
map of categories.

| Category | What lives there | Map |
|---|---|---|
| `libraries/` | packages published to NuGet | [`libraries/README.md`](libraries/README.md) |
| `tools/` | what builds, tests or measures the rest, never published | [`tools/README.md`](tools/README.md) |

## Working here

- One solution per component; **no root solution** — build the component you
  are changing.
- Build configuration is inherited from the root by every component.
- Every component has its own `README.md`: what it is, how to run it, how to
  test it.
- `agentics/` and the toolkit's shims under `.claude/skills/` are managed by
  the toolkit and replaced whole by a sync, a shim of the same name included;
  this repository's own rules live in `docs/rules/`.

## Conventions and rules

`AGENTS.md` is the index. The rules under `agentics/rules/` are the toolkit's
standard for code, tests, dependencies, pull requests, and review — for people
as much as for agents — and a sync replaces that folder whole, so an edit
there is lost. The rules this repository adds are under `docs/rules/`, with
their own index there.

## Licence

Apache License 2.0 — see [`LICENSE`](LICENSE). Copyright 2026 Chris Har.

That covers the translator and the runtime. What is translated with them
keeps the terms of its sources: [`DESIGN.md`](DESIGN.md), *A translation
keeps the terms of its sources*.
