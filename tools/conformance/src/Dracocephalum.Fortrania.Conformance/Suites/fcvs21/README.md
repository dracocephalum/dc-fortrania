# FCVS 2.1: the FORTRAN 77 validation suite of NIST

The FORTRAN Compiler Validation System, version 2.1, of the National
Institute of Standards and Technology (NIST), an agency of the United
States Department of Commerce: 192 programs and nine files of data that
test whether a compiler follows FORTRAN 77, the standard X3.9-1978.

**This folder is NIST's work, not this repository's, and the licence of
this repository does not cover it.** NIST's own statement, below, does.
**It was altered here in one way**, which this file states as that
statement asks.

## What it is used for

`tools/conformance` translates these programs, builds them with the
reference compiler too, runs both and compares what they print:

    dotnet run --project src/Dracocephalum.Fortrania.Conformance -- suite --sources src/Dracocephalum.Fortrania.Conformance/Suites/fcvs21 --pattern "*.FOR" --work <folder>

from the folder `tools/conformance`. A program reads the file of its
name that ends in `.DAT` from its keyboard, where there is one.

## Where it came from

- **Published by NIST** as `fcvs21.tar.Z`, 1,423,425 bytes, dated
  1999-09-27, at `http://www.itl.nist.gov/div897/ctg/suites/fcvs21.tar.Z`,
  from a page of its Information Technology Laboratory that was the same
  from 1997 to 2017. That address answers no longer.
- **Taken from the copy the Internet Archive made of that address** on
  2005-12-17:
  `https://web.archive.org/web/20051217164141id_/http://www.itl.nist.gov/div897/ctg/suites/fcvs21.tar.Z`.
  The `id_` after the date asks for the bytes as they were kept; the
  address without it was seen to answer with a page of the archive's
  own at times.
- **SHA-256 of the archive**:
  `f3b75043df706b2d8f6af3bc0c57488103b51ce4cdaf28c35ded1acc9028905b`.

## NIST's statement

From NIST's page *Software Acknowledgment and Redistribution*,
`http://www.itl.nist.gov/div897/ctg/softagre.htm`, as the Internet
Archive has it from 2005-12-17, its words unchanged and its lines
broken anew. The archive has that address from 1997 to 2021.

> The conformance test suites provided here are released by the National
> Institute of Standards and Technology (NIST), an agency of the U.S.
> Department of Commerce, Gaithersburg MD 20899, USA. The test suites
> bear no warranty, either express or implied. NIST does not assume
> legal liability nor responsibility for a User's use of a test suite or
> the results of such use.
>
> Please note that within the United States, copyright protection, under
> Section 105 of the United States Code, Title 17, is not available for
> any work of the United States Government and/or for any works created
> by United States Government employees. User acknowledges that these
> test suites contain work which was created by NIST employees and is
> therefore in the public domain and not subject to copyright. The User
> may use, distribute, or incorporate these test suites provided the
> User acknowledges this via an explicit acknowledgment of NIST-related
> contributions to the User's work. User also agrees to acknowledge, via
> an explicit acknowledgment, that any modifications or alterations have
> been made to these test suites before redistribution.

Some of the programs print a line of 1978 in the head of their report,
`FOR OFFICIAL USE ONLY - COPYRIGHT 1978`. It is part of what they print
and is left as it is; the statement above is NIST's later word on the
suite as it published it.

## Acknowledgement

These test programs and their data are the work of NIST, and are used
here to test a translator of FORTRAN 77. NIST has not looked at this
use of them, and nothing here is said in its name.

## What was altered

**One thing, in 40 of the 192 programs: the first two lines were taken
off.** In the archive every program begins with a line `PROGRAM` and its
name, and an empty line, put before the program as it was. Forty of the
programs have a `PROGRAM` statement of their own as well, and so two of
them, which is not FORTRAN 77: the reference compiler refuses each of
the forty, and so does the translator. In those forty the line put
before, and the empty line after it, are not here. They are:

    FM200 FM201 FM202 FM203 FM204 FM205 FM251 FM252 FM253 FM254 FM255
    FM256 FM257 FM300 FM301 FM302 FM306 FM307 FM308 FM311 FM317 FM328
    FM351 FM352 FM401 FM402 FM411 FM413 FM509 FM514 FM517 FM520 FM700
    FM701 FM710 FM711 FM715 FM718 FM719 FM722

Nothing else differs from the archive: not the other 152 programs, not
the nine files of data, not a line of the forty after their second, and
not the number of each card in columns 73 to 80. The files are kept
byte for byte, their lines ending as the archive has them.

## Showing that this is so

`source.json` beside this file has the address of the archive and its
hash. From the folder `tools/conformance`:

    dotnet run --project src/Dracocephalum.Fortrania.Conformance -- verify --suite src/Dracocephalum.Fortrania.Conformance/Suites/fcvs21 --work <folder>

fetches the archive, refuses it unless its hash is the one named, takes
the first two lines off each program whose first line is there again as
its third, and sets every file against the one kept here, byte for
byte. It says how many files there are and how many were altered, and
names any that differ.
