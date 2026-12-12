# Design

Why the repository is shaped the way it is. Type comments say what the code
does; this page holds the decisions a reader could not infer from it.

## A translation keeps the terms of its sources

The translator and the runtime are under the Apache License 2.0, and
nothing here is translated from anybody else's sources. What a user
translates is a derived work of what they translated and stays under its
terms, which the translator cannot know: a translated file's header names
the unit and the file it came from and claims nothing more, and the
comments of the source, a notice of its own among them, are carried into
it. A project that publishes a translation says what its terms are.

## Fortrania's lexer finds no keywords

FORTRAN 77 gives blanks no meaning outside a character constant and reserves
no words. `DO 10 I = 1, 5` and `DO10I=1,5` are the same statement, and
`DO10I = 1.5` is an assignment to a variable. Whether a statement begins with
a keyword can only be decided by looking at the whole of it.

So the work is split. `Lexer` removes blanks and returns a run of letters and
digits as one name, without looking for keywords. The parser first decides
what kind of statement it has, and then splits a keyword off the front of a
name where that kind calls for one.

The alternative rejected was to treat blanks as separators, as later
standards do. It would lex the reference sources, which are written with
blanks in the conventional places, but it would not be FORTRAN 77, and the
translator is meant to be general.

## A Hollerith constant is a character constant that a number may take

`4HABCD` is a count, an `H`, and so many characters that are text whatever
they are. FORTRAN 77 keeps it in a format and names it elsewhere only as
what the standard before it had; the libraries of that time still pass
one to a routine and give one as a value in `DATA`.

**Nothing marks where one begins.** `4HABCD` is spelled as the end of
`REAL*4 HABCD` is. So one is taken only where a constant may stand and a
name may not go on: after an opening parenthesis, a comma, a slash, an
equals sign or an operator written between periods, and after the
asterisk of a repeat count in a `DATA` statement alone. `HollerithConstant`
has the rule, for the reader of lines, which must not take a mark among
the characters for the start of a comment or of a constant, and for the
lexer.

**The lexer writes it as a character constant** of its characters, and
gives it a token of its own kind. From there on it is a character
constant, with one thing more it may do: where a number is wanted, it is
its characters as they lie in memory.

- **Given to a number, in `DATA` or by an assignment**, it is that
  number: its characters from the left, blanks after them up to the size
  of what takes them, and no more characters than that size. The
  translation has the characters and not the number, `I = 4HABCD` as
  `i = Hollerith<int>("ABCD"u8)`, and the runtime reads the number from
  them. Which number four characters are depends on the order a machine
  keeps the bytes of a number in, and one translation runs on machines
  of either order: written as a number, it would print `DCBA` on the
  other. It was the one place where the translator would have written
  an order of bytes into what it translates. It costs nothing: the
  platform's compiler makes the one constant of it, which was looked at
  in the code it makes, and a reader sees the text. Where the characters
  written are not the ones the number takes, the constant as written
  stands beside them as a comment, `"TOOL"u8 /* 7HTOOLONG */`, and where
  some are dropped a warning says so. No compiler tried says anything of
  that.
- **Passed to a procedure that takes a number or an array of numbers**,
  it is the address of its characters and no length, with blanks after
  them up to a whole number of eight bytes, since the procedure reads
  numbers.
- **Passed to a procedure that takes text, or to one the translation
  does not have**, it is passed as a character constant is, with its
  count as its length.
- **Compared with a number it is refused**, as the reference compiler
  refuses it, and so is a character constant given to a number, which is
  not this.

All of it is what the reference compiler was seen to do, and Intel's
beside it. `VARIANCES.md` has the two places where the reference
compiler's answer is whatever lay in memory.

## How a file ends its lines is told from the file

A line feed ends a line, with a carriage return before it or without. A
carriage return on its own ended lines on systems of long ago, and is
also what a conversion or an editor leaves in the middle of a line by
accident. One file of a library counted has one, inside a comment.

**The file is counted before it is cut**, in `SourceLines`: the carriage
returns on their own, and the line feeds.

- **As many of the first as of the second, or more**: they are the
  file's line ends, and each ends a line as a line feed does.
- **Fewer**: they are strays. Each is taken out as though it were not
  there, ending nothing and filling no column, which is what the
  reference compiler does with one wherever it stands.

**What was taken out is said**, a warning with the count and the first
line. The second rule reads one file wrongly: a part from a system of
long ago set into a file that is not, whose lines then run together, and
in the fixed form what runs past column 72 is not read. The warning is
what tells whoever has such a file. A setting that says which rule a
file is read by is planned for the day one is met.

**A statement typed past column 72 is said too.** Nothing past that
column is read, which is the rule of the form: columns 73 to 80 were the
number of a card in its deck. A statement that was typed too long is cut
the same way, silently, and then means something else or nothing. So what
a line of a statement has past column 72 is looked at, and a warning says
how many lines of the file have something there that is no number of a
card. The file is counted first, as it is for how its lines end:

- **Most lines of statements have something in columns 73 to 80**: the
  file is a deck of cards, and nothing there is warned of, whatever it
  is. Decks were numbered, or carried the name of the routine on every
  card, or the mark of a revision, and no rule tells all of those from
  the end of a statement by their look.
- **No more than half have**: every such line is counted. Nothing tells
  the number of one card from a statement typed too long, and what is
  not known is said.
- **Past column 80** nothing is the number of a card, in either.

A line that ends in a comment is not counted, since what is cut is the
comment's, and comment lines are not looked at. The number of a card
begins at column 73 with no blank before it, so a blank there tells
nothing: the validation suite has 72,323 such lines and the warning says
nothing of them.

**A name two files define is said with both files**, and each such name
of a run, where the first alone was said before and without the other
file. A library that comes as two sets of files, each with the helpers
of the other, is given as one set.

## What a name means is kept per program unit, not per use

In FORTRAN 77 a name stands for one thing throughout a program unit: a
variable, a named constant, a function, a subroutine. `F(X)` is an array
element everywhere in the unit or a function reference everywhere in it,
and the text of one statement cannot say which. Declarations and every use
in the unit decide it together.

So the parser leaves `F(X)` undecided, as one kind of node, and analysis
answers once per name: the `SymbolTable` of a unit gives each name its kind
and type. A later stage that meets `F(X)` looks `F` up. No second tree with
the answer written into each node is built, because the answer never
differs from node to node.

The two exceptions are narrow and are handled where they arise. Inside a
function its own name is the variable that holds the result. And a statement
function's dummy arguments are names of that one statement, sharing only
their type with the unit's variable of the same name.

## What crosses program units is a summary, not a tree

To translate a call, Fortrania has to know the procedure called: how many
arguments it takes, which are arrays, what type each is. That is a fact about
another program unit, often in another file.

Each unit is therefore reduced to a `UnitSummary`: how each of its entry
points is called, and every call it makes itself. A summary holds nothing of
the unit's text. A program is read in two passes: the first keeps only the
summaries, in a `ProcedureCatalogue`, and the second reads each file again
and translates it with the catalogue at hand. No more than one file's tree
is in memory at a time, and a file needs translating again only when it, an
include file it names, or the summary of something it calls has changed.

The role is that of a C header, except that nobody writes it: FORTRAN 77 has
no declarations of other units' procedures, so the summary is drawn from the
definition.

Calls are set against definitions with a light hand. The language asks that
arguments agree in type and shape, but a compiler that takes one file at a
time cannot check it, and programs written for such compilers lean on
arguments being passed by address: one value where an array is expected, an
array of one type read as another, a function called as a subroutine for its
side effects. `CallChecker` passes all of these and refuses only what no
address can stand in for, such as a wrong number of arguments or text where
a number is expected.

Whether a procedure reads or writes an argument is often decided several
calls down, where the argument finally meets an assignment. A summary
therefore records two things per dummy argument: what the unit's own
statements do with it, and each place it is passed on. `ArgumentEffects`
follows those places through the summaries of the whole program until the
answers stop growing. It never needs a tree, and it can be given the answers
of a library worked out earlier.

The answer is kept per entry point, not per program unit. A unit with
several `ENTRY` statements is commonly one routine that stores a value and
another that returns it, sharing a dummy argument's name; taken as a whole
that argument would be both read and written, and so would every argument
passed to either routine anywhere in the program. Each entry point answers
only for the statements control reaches from it.

Where nothing can be known the answer is both: an argument passed to a
procedure that is itself a dummy argument, or to one the program does not
define. And nothing is said about order, so an argument that is written and
then read back counts as read.

## What emitted code looks like, and why

The emitter writes each program unit as methods of one partial class, every
argument a pointer. These are the choices it made.

**A library is one class, and a program unit one file of it.** The code
translated from one set of sources is a single partial class, and each
program unit adds its methods to it in a file of its own. An instance of
the class is one independent copy of the library: every routine is an
instance method, and everything the FORTRAN keeps between calls belongs to
the instance. Being partial, the class also takes hand-written files, which
is how a routine the translator is told to leave out is supplied.

A library that calls another, as the reference sources' support library
calls their main one, is a class of its own. Both are made over the one
context of their program, and the second finds the first there. They may
be one project or two: two are translated apart, the first's summary kept
beside its project file and the translation of the second reading it, as
*A project is translated apart by the summaries of those it calls into*
has it; *What is translated is set out in settings files, and the project
is its own* says how each is described.

A main program is a method like any other, and where a project is
scaffolded as a program a `Main` is written that makes the context, gives
it the console and the command line, lets it run commands, calls that
method and returns the exit code. A library has none.

`STOP` throws an exception of the runtime's, from any depth, and so does the
`EXIT` the runtime supplies. The `Main` catches it and returns its
code; a program that hosts the library catches it like any other, and is not
ended by a routine it called. The reference sources do end the program from
library code: their default action on an error calls `EXIT`, and two files
of the main library have a `STOP`.

**Every argument is an address.** A number or an array of numbers is a
`double*`, `float*` or `int*`, a logical value an `int*`, and text a
`byte*` with its length in bytes beside it, which is how FORTRAN itself
passes a `CHARACTER` argument. Translated code calls translated code the
same way. Addresses and not spans, because that is what the source
language does:

- A FORTRAN call passes an address and nothing else. A routine may be
  handed `A(3)` and treat it as the start of an array, and many arrays
  are declared with no size at all. A span needs a length that the source
  does not have.
- An array access stays an array access: `STATE(I)` becomes
  `state[i - 1]`, so translated code can be read beside the routine it
  came from.
- The same array is often passed as both input and output, which an
  address permits without ceremony.
- An interface for callers outside .NET needs this shape anyway, and
  becomes a forward of one line for each routine.
- There is no bounds check, and one register for each argument.
- Programs pass arguments that do not agree with what the procedure
  declares, and an address honours each as the original does: a single
  variable or a constant where an array is expected, a whole array where
  one value is, a double precision array to a routine that moves
  integers, a logical or double precision variable where an integer is
  expected. Where the types differ the emitter casts the pointer. A
  function called as a subroutine has its value dropped.

**Nothing an address reaches may move.** What outlives a call, the
variables a unit keeps, is
native memory that the context owns and frees when it is disposed. A
method's other arrays and character variables are on the stack or in the
context's arena, as the context says. A managed array is never handed
inward without being pinned for the length of the call, which is for
whoever calls a translation from managed code to see to.

**A character constant's address is taken as it stands.** The compiler
stores the bytes of a `u8` literal in the assembly itself, and the span
it yields points into the loaded image: memory that was never on the
managed heap, so nothing can move it, and no `fixed` block is needed. A
constant passed as an argument therefore costs nothing but its address.
Measured on .NET 10.0.11, x64: the address was unchanged after five
compacting collections, the page belonged to the assembly's image and was
read-only, and the byte after the constant was zero. Three limits come
with it:

- It holds for as long as the assembly is loaded. Loaded into a
  collectible context and unloaded, the image and every such address go
  with it; a translation is not to be used that way.
- It is not extended to an ordinary `string` literal, which lives on the
  heap and stays put only by a detail of the implementation.
- It is not extended to constant data wider than a byte. The image stores
  such data little-endian, so on a big-endian machine it would have to be
  converted. A number given as an argument is stored in a local of the
  method and that local's address passed, and the values of `DATA`
  statements are stored into a unit's block on its first call, which a
  variable given a value by `DATA` needs in any case, being both writable
  and the context's own.

Being read-only is useful in itself: translated code that writes through
the address of a constant, which FORTRAN forbids and faulty code does,
stops at once and does not go on with a changed constant.

**A value with no address is passed through an expression.** A constant or
an expression given as an argument has to be stored somewhere its address can
be taken. A statement before the call would do that, but a call can stand in
the condition of an `ELSE IF` or a `DO WHILE`, where there is no place for a
statement that runs each time the condition does. So the store is itself an
expression: `Arg(&_i1, n + 1)` stores into a local set aside for it
and returns its address, and the just-in-time compiler inlines it to the
store. The locals are reused from statement to statement.

**A logical value is an integer in storage and a `bool` in an expression.**
The language gives a logical variable the room of an integer and lets the
two share storage, and programs pass arrays of one to routines that move the
other. Stored as `bool` they would not be the same size. In an expression
the natural C# type is kept, so a condition reads as written.

**An integer power multiplies, in the reference compiler's order.** `X**N`
with an integer `N` is repeated multiplication, and the order of the
multiplications decides the last bit. The runtime's `Pow` multiplies in the
order the reference compiler's library does, so the results agree exactly.
The exponents a program mostly writes, 2, 3 and 4, are chosen ahead of
the general loop and are each its multiplications in its order; `Pow` is
written in line, and an exponent is nearly always a constant, so only
the one choice is left where it is used. Three squares divided and added
up, the reference sources' commonest use, take a third of the time they
took through the loop, and the multiplications written out by hand take
no less. A translation is written as before, `Pow(x, 2)`, and no pass
was needed.
A real exponent goes to the platform's `Math.Pow`, which may differ from
another platform's in the last place.

**A `DO` loop takes one of two forms.** The language fixes the number of
passes before the first and leaves the variable one step past the last value
used. With an integer variable and a step known when translating, a plain
`for` with a comparison against the limit does exactly that and is what a
person would write. Otherwise the count is worked out first, as the language
defines it, and counted down.

**A type with a number of bytes after it names a type the translator
has, or is refused.** `REAL*8` is `DOUBLE PRECISION`, and `REAL*4`,
`INTEGER*4`, `LOGICAL*4` and `COMPLEX*8` the types they are without the
number. `COMPLEX*16`, also written `DOUBLE COMPLEX`, is the one type
here that FORTRAN 77 has not. The number is no part of that language,
and the libraries of its time are full of it. Any other size,
`INTEGER*8` or `REAL*16`, is refused with its line: the number was once
read and dropped, which made a `REAL*8` variable single precision
without a word, and nothing translated so far had one.

**A name no statement declares takes its type from its first letter, as
the unit says with `IMPLICIT` or as the language has it.** `IMPLICIT
DOUBLE PRECISION (A-H,O-Z)` gives the letters a type, with a number of
bytes or a length after it as a type statement has; a letter it does
not name keeps the language's own rule, an integer from I to N and a
real otherwise. It holds for every name of the unit that needs a type:
a variable, an array, a named constant, a statement function, a dummy
argument, the function the unit is and the functions it calls.

- **It counts for the whole unit wherever among the declarations it
  stands.** The language puts it before them, compilers take it after
  one as well, and a name is given its type when all of the unit's
  declarations have been read.
- **A letter is given a type once**, and a unit that says `IMPLICIT
  NONE` gives none: either is refused with its line, as the reference
  compiler refuses it.

**A complex value is one of two types of the runtime's.** `COMPLEX` is
`FortranComplex`, two `float`s, and `COMPLEX*16` is
`FortranDoubleComplex`, two `double`s, the real part first and nothing
else, which is the storage the language gives a complex value. A
variable, an array, an argument and a function's result of either are
written as those of any other number are, with the type's name where
`float` would stand.

- **The arithmetic is the types' operators**, so `A * B` is written `a *
  b`. They are inlined, and work a product and a quotient out as the
  reference compiler does, which a test holds to its bits.
- **A complex constant is written where it is named**, as the two
  numbers given to the type's constructor: C# has no constant of such a
  type to declare. Each part is a number with or without a sign, and
  the constant is of double precision where either part is written so.
- **A conversion to or from a complex value is written out**, `z =
  (FortranDoubleComplex)x`: the types convert by name alone, so that
  nothing becomes complex, or stops being it, without the translator
  saying so. A number stored in a complex variable is its real part
  with an imaginary part of zero; a complex value stored in a number
  is its real part.
- **A complex value and one of double precision meet as a complex value
  of double precision**, which loses nothing of either. The types are
  otherwise brought together as the language has it, the later of the
  two as they are listed.
- **A complex value is made by the type's constructor and taken apart
  by the runtime's functions.** `CMPLX ( X, Y )` is `new
  FortranComplex(x, y)`, each part converted to the precision of the
  result, and `DCMPLX` the same of double precision. `AIMAG`, `CONJG`
  and `ABS` are calls, `Aimag(z)`; `REAL`, `DBLE` and `INT` are the
  conversion to a number, which gives the real part. A part and the
  size of a value of double precision are of double precision under
  the generic name too, `REAL ( Z )`, as the compilers that have the
  type give it: FORTRAN 77, which has no such type, says nothing.
- **`ABS` is the square root of the sum of the squares**, which is what
  the reference compiler's library gives on Windows, to the bit. For
  single precision it is worked out in double and rounded. For double,
  where a square would overflow or lose bits, the parts are scaled by a
  power of two first. `VARIANCES.md`, *Where a result is one of
  several*, has what else it could be.
- **A complex value and a number are both made the type they meet as
  before the operator**, `*c * (FortranComplex)(*x)`. The reference
  compiler does not multiply each part by the number: it makes a
  complex value of the number and multiplies the two, which gives
  another sign to a part that is zero, and something else than a number
  where a part is infinite. The translation does the same and gets its
  bits.
- **A complex value to an integer power is the runtime's `Pow`**, which
  multiplies in the order the reference compiler's library does: for a
  negative exponent the reciprocal of the base first, then one times
  the base, squared and multiplied in as the bits of the exponent say.
  A square is not written `z * z`, as a real one is, for the same sign
  of a zero. The reference compiler gives the same bits for an exponent
  that is a constant and for one that is a variable.
- **The mathematical functions of a complex value are the runtime's,
  written from those of a real one.** The root is the root of half the
  size and half the real part, each halved before they are added so
  that the sum overflows nowhere the root does not, with the other part
  from it; `EXP` is e
  to the real part times the cosine and the sine of the imaginary one;
  `LOG` the logarithm of the size and the angle; `SIN` and `COS` the
  products of the circular and the hyperbolic functions of the parts.
  In single precision each step is in single precision. A power whose
  exponent is no integer is e to the exponent times the logarithm of
  the base, both first made complex values of one type, so `(-4.0,
  0.0) ** 2.0` is not quite 16, in the reference compiler's program as
  here. On Windows each gave the bits of the reference compiler's
  library for 3,000 values in each precision. The real functions under
  them are the system's, so on another system the digits are that
  system's.
- **Near the largest and the smallest numbers they are the reference
  compiler's library too**, which a comparison over those ranges
  showed and partly made so: the root was first written with the sum
  halved after it was made, which overflowed at the top of the range
  and differed among the smallest numbers, and an infinite part or one
  that is zero now gives what that library gives. Two of its answers
  are kept though better ones exist, and `PENDING.md` says which.
- **Under a format a complex value is two real ones**, its parts, each
  with an edit descriptor of its own, written and read. List-directed
  it is one value: the parts in parentheses with a comma between, set
  to the right of a field as wide as two real numbers and three
  characters more. A part that has an exponent is written with one
  digit more than the same number by itself, which is the reference
  compiler's doing and is kept, since a file it wrote is compared with
  one written here. Read list-directed, blanks may stand inside the
  parentheses, the record may end there, and a count before the value
  gives it that many times.
- **In `DATA` a complex constant is one value**, and a number given to
  a complex variable is its real part. **In `EQUIVALENCE` a complex
  variable is the two reals it is**, which is what programs use it
  for; it is aligned as one of its parts is. Written unformatted to a
  file of the other byte order, each part is turned round by itself.
- **What is left**: `PENDING.md`, *`COMPLEX`: what is left*.

**A loop that ends at a labelled statement is the same loop.** `DO 10 I =
1, N` runs up to and with the statement labelled 10, on every turn, so
that statement is the last of the loop's body and nothing is written for
the label itself. Loops inside one another may name one statement: it is
the innermost one's, and each of them ends there. The statement need not
be `CONTINUE`.

**A jump is written as a jump, and a label as a label.** `GO TO 20` is
`goto L20;`, and the statement labelled 20 has `L20: ;` before it, an empty
statement carrying the label, since C# wants a statement after one and
what follows may be a declaration or the end of a block. FORTRAN 77 lets
control go to a statement of the block the jump is in or of one around it,
and never into a block from outside (ANSI X3.9-1978, 11.6.1.2 and
11.10.8), which is the rule C# has; so nothing is rewritten into loops for
the code to be right, and the compiler finds a loop made of jumps as it
finds one that is spelled.

- **A label nothing jumps to is not written.** C# warns of one, and most
  labels of a program only end a loop.
- **A jump to the last statement of the loop it is in goes to that
  statement**, which then runs and the loop turns: no `continue` is
  written, and one would skip the statement.
- **A jump to an `END IF` lands after the block**, and one to an `END DO`
  at the end of the loop's body.
- **A jump into a block or a loop from outside is refused**, with the
  lines of the jump and of the label. Older code may have it; none of the
  libraries counted in `PENDING.md` does.
- **A label is `L` and its number.** No variable is spelled so, a
  variable's name being in lower case.
- **A computed `GO TO` is its selector worked out once and a chain of
  tests**, `if (_selector1 == 1) goto L20; else if (_selector1 == 2) ...`,
  and control goes on where the selector counts to no label, as the
  language has it. A `switch` would say the same; the chain is made of
  statements every pass over the tree already reads, and the lists are
  short.
- **An arithmetic `IF` is its value worked out once and tested against
  zero**: below it, equal to it, and otherwise, which is also where a
  value that is no number goes, as in the reference compiler's program.
  Where two of the three labels are one, one test is written.
- **`ASSIGN 10 TO K` gives `K` the number 10, and `GO TO K` tests `K`
  against each label it may hold**: those the statement lists, or, where
  it lists none, every label an `ASSIGN` of the unit gives that variable.
  The language says only that the variable then holds no number a program
  may use, so any number that tells the labels apart would serve, and the
  label's own reads best beside the source. A label of a statement that
  cannot be jumped to may be assigned, since a variable so given may name
  a format; only the jump is held to where it may land.
- **`ERR=` and `END=` on a statement of input or output are a test of
  what the statement gave back.** Its status is kept, given to `IOSTAT`
  where the statement has one, and tested: above zero goes to the label
  of `ERR=`, below zero to that of `END=`. What neither answers for ends
  the program as it would without them, unless `IOSTAT` has it.
- **A subroutine with alternate returns gives back a number, and its
  caller tests it.** `SUBROUTINE CHECK ( X, *, * )` is a method that
  returns `int` and has no parameter for an asterisk; `RETURN 2` is
  `return 2;`, and a plain `RETURN` or the end of the subroutine `return
  0;`. `CALL CHECK ( X, *10, *20 )` keeps what came back and jumps to the
  first label for 1 and to the second for 2; any other number goes on,
  which is what the language says of one that counts to no label. Every
  entry of such a unit gives a number back, one that takes no label too,
  since they are one body of statements. What crosses program units is
  how many alternate returns a procedure takes, which a summary holds
  only where there are some, so the summaries written before have not
  changed. A subroutine with alternate returns is not passed as an
  argument: the pointer it would be called through has no place for the
  number.
- **Measured against the reference compiler**: MINPACK, whose 23 routines
  are loops that end at labels and jumps and nothing else new, translates,
  compiles without a warning, and solves a least-squares problem and a
  system of equations to the reference compiler's digits, every one.
  EISPACK, 75 routines with computed jumps and arithmetic `IF`s among
  them, does the same for the eigenvalues and vectors of a symmetric
  matrix and the eigenvalues of a general one.

**FORTRAN names are written in lower case, and the methods keep their
spelling.** A variable `STATE` becomes `state` and the subroutine `VADD`
stays `VADD`, so no variable can meet a member of the class, the two differing
in case, and the code reads beside its source. A name that is a C# keyword
once in lower case takes the `@` escape. Locals the emitter adds begin with
an underscore, which begins no FORTRAN name.

**A name the emitter derives is obvious before it is idiomatic.** Code
written by hand is named by someone who can see what is around it; the
emitter names things for every source it will ever be given, and its reader
is usually setting the output beside the FORTRAN. So a derived name, a
method beside a procedure's own (`_VADD_core`, `_VADD_with_arena`), a local
or a field the emitter adds (`_locals`, `_region`, `_stateMemory`), has four
properties, where C#'s own style would give `VADDCore`:

- **The source name is kept whole**, so the output maps back to the source
  by eye and by search. `VADDCore` would run into the name, and since
  FORTRAN names ignore case and the usual extensions allow them longer than
  six letters, it could be read as a routine `VADDCORE`.
- **No source name can take its form.** It begins with an underscore, which
  begins no FORTRAN name with any extension, so no source can make a name
  that meets it; the emitter cannot check every source in advance.
- **A search finds a procedure's names together.** `_VADD_` finds every
  method derived from `VADD` and nothing else, where `VADD` alone also finds
  `VADDG`.
- **The role is one affix, the same everywhere, and the platform's word for
  it where there is one.** `_core` is the method that does the work behind a
  public one that checks first, the `XCore` of .NET's own patterns, as
  `DisposeAsyncCore`; `_with_arena` says what the variant adds.

The C# style analyzers do not read these files, which open with
`// <auto-generated>`; these rules are the emitter's own and are kept here.

**The emitter is tested by running what it writes.** The tests translate
FORTRAN, compile the result with the C# compiler as a library, and call it.
The values they expect are the ones the reference compiler's program prints
for the same source, so the tests say what the code does and not how it
reads. One test compares text, to keep the shape above from drifting
unnoticed.

**A character value is an address and a length.** There is no string
object and no terminator: a variable is so many bytes, an array of them is
those end to end, a substring is an address further in with a shorter
length, and a constant is the address of a `u8` literal, which the compiler
keeps in the assembly where nothing moves it. So taking a substring or an
element costs an addition and passing one costs two arguments, and nothing
is copied or allocated until an assignment copies. Assignment and comparison
are calls to the runtime, which pads the shorter with blanks as the language
defines. A dummy argument takes its length from the caller even when its
declaration fixes it, because the caller cannot know which it is.

Two other forms were measured and not taken. An assignment whose lengths
the translator knows could be a copy written in place of the call: it came
to the same time at 8 and at 20 bytes, the compiler carrying the constants
through the call by itself, and the call is what reads as the FORTRAN
does. One character assigned to one is the exception, and is a store. A
test of equality that does not find the order of the two was first
measured as no faster and left, and was taken later, when it was measured
again on values that differ early: *Equality of character values is
tested as equality* and *A short character value is assigned without the
framework*, below. And a copy for two values known not to
overlap, which need not look which way to go: against the runtime's own
copy it was level at 4 bytes, 5% ahead at 8, 7% behind at 20 and 32 and
13% behind at 100, and it would copy wrongly the day two values did
overlap.

**A character value that is made needs a place, and gets the cheapest that
is right.** Concatenation and a character function's result are values
that were not there before. Joined in an assignment, the pieces are copied
straight into the variable assigned to, one after another, and nothing is
copied twice. That would go wrong where a piece is part of that same
variable, since what is written first would be read afterwards; the emitter
sees that by the variable's name, and then joins elsewhere first. Anywhere
else, as an argument or in a comparison, the value lies in a local of the
method set aside for it. Such a local is as long as the value can be at
most, which is known when translating for everything but a dummy argument
of assumed length, and the language does not allow one of those in a
concatenation outside an assignment. The locals are declared once at the
top of the method and used again from statement to statement, so a loop
does not grow the stack. One of more than 4,096 bytes is too large for
it, as a local array of that size is, and lies where those do: a program
that joins its whole command line with a message, a text of thousands of
characters, does so in the arena. Only a statement function is refused
such a value, which has the stack alone. A character function is handed the place for its
result, of the length the calling unit declares for it, and gives the
address back, which makes a reference to it a value like any other.

**The bytes of a character value are UTF-8.** A `CHARACTER` value is a
run of single bytes of a fixed length, and translated code works on runs
of bytes. ASCII is already valid UTF-8 and no character of several bytes
contains an ASCII byte, so a program's own parsing is unaffected, and
text it does not inspect passes through intact. A .NET `string` exists
only where the runtime meets the system: the name of a file it opens, the
command line, the text of an exception. Nothing on a computation path
converts to or from UTF-16, and every length is in bytes. `PENDING.md`,
*Text outside ASCII is not handled yet*, has what is not built of it.

**An expression is a tree before it is text.** The emitter does not write
an expression: it builds one, of nodes that say what is computed and from
where, a local, what lies at an address, an element so far on from one, an
operator, a call, a conversion, and a writer turns the finished tree into
C#. The writer chooses spelling and parentheses and nothing else, from how
strongly each node binds, so the emitter never asks where parentheses go
and never reads its own text back to find out what it wrote. Two things
are told apart in the tree that look alike in the text. The program's own
arithmetic keeps the grouping the source gave it, since the order in which
real numbers are added changes the last digit; the translator's own, an
address or a length or a position, is whole numbers that it made up, where
grouping does not matter, and has nodes of its own that a pass may fold.
And parentheses the source wrote are a node, because they fix how an
expression is evaluated; every other pair is the writer's.

**A program unit is a tree before it is a file.** What holds for an
expression holds for all of it. A statement is a node: an assignment, a
call, a branch, a loop, a return, a line of comment. What stands at the
top of a method is nodes, a taking from the stack among them, which says
what is taken and how much and not how C# spells it. A method is its
name, its parameters, the comments about it and its statements; a file is
the unit's name, the class it is a part of and its members, the unit's
block of kept variables and its loader first. The emitter builds that
tree and decides everything; one writer for expressions, one for
statements and one for a file turn it into C#, and choose spelling and
layout. Nothing reads emitted text back any more, and what was collected
as text and searched to decide a blank line is asked of the tree. It was
moved a part at a time, each part checked by translating the reference
sources and comparing every file with the one before. Passes change it
before it is written: the layout of local buffers, the character
constants' block, and the rewrites below.

**Constants are joined when translating.** The values of literals and
named constants are known then, so a concatenation of them alone is
written as one literal, however it is grouped, and needs no place at all;
constants side by side among other values are one piece. Most of the
reference sources' concatenations are of this kind, an error message or a test's
title written across continuation lines: of 18,062 joined when run, 442
are left. The bytes are the same, so there is no setting for it. That is
the rule for what the translator writes more simply than the source says:
what keeps the behaviour exactly is always done, and only a different
behaviour would be a choice, among the variances.

**What a unit keeps between calls lies in a block of the instance, and is a
pointer inside the method.** Kept are the variables a unit declares `SAVE`
or initializes with `DATA`, the second because every compiler since has
kept those and programs count on it, and local arrays too large for the
stack, which may be kept since the language has no recursion. Each unit has
one block of the program's memory for them, handed out zeroed on the
unit's first call, when the `DATA` values are stored; a value of zero needs
no storing, and a run of equal values is one fill. A method that names a
kept variable loads the block's address, tests it, and declares a pointer
into it for each one it names. From there on a kept variable is written exactly as a
dummy argument is, which is also a pointer, so the rest of the emitter does
not tell the two apart. The memory is the program's, held by its context,
and is freed when the context is disposed; the garbage collector does not
free it.

**A common block is storage of the context, declared by each library and
taken on its first use.** `COMMON` is the one storage FORTRAN 77 has
that every unit of a program reaches: a block is shared by its name,
and each unit lays it out with its own variables, so that only the bytes
are the same from one unit to the next. Here a block is an object of the
context, a `FortranCommonBlock`, that the libraries naming it all hold,
and the context is the program: two contexts each have their own block
of a name, which is what lets them run side by side.

- **A unit lays a block out by itself.** Its variables follow one
  another in the order its `COMMON` statements give them, with nothing
  between, which is where the language puts them; a variable that
  `EQUIVALENCE` lays over one of them has its place there too, and may
  make the block longer at its end. Nothing is asked of the other
  units' variables: a unit that sees two numbers where another sees an
  array of four words reads the same bytes.
- **In a method a variable of a block is a pointer**, as one the unit
  keeps between calls is: the method takes the block's address from the
  block's object, tests it, and declares a pointer for each variable it
  names. No such variable is kept in a local while the method runs,
  since any procedure it calls may change it.
- **A library declares its blocks when it is made, and says how many
  bytes its units take of each.** The class holds a field for every
  block its units name, set in its constructor from the context's
  `SharedMemory`. Nothing is taken then: the block notes the largest
  size declared.
- **The storage is taken the first time a procedure uses the block**, at
  the largest size declared by then, and is zero. So the libraries of a
  program, made one after another before anything runs, have all said
  their size before the block is given one. Storage that is taken never
  moves and never grows: an address into it is held by whatever method
  is running and by whatever was passed one.
- **After that a library that fits joins, and one that does not is
  refused.** A library made later that takes no more of the block than
  it has uses it; one that takes more is refused when it is made, with
  both sizes and both libraries in the message.
- **A block's name is known within its project.** The libraries of one
  project share the block of a name. Two projects that happen to use
  one name each have their own, as two libraries may each have a
  procedure of one name: in a collection of libraries by many hands,
  two that meet in a name by chance would otherwise write over each
  other, as they would in one FORTRAN program. A library declares a
  block under its project, and the context says which block that is,
  which is where a wider or a narrower sharing can be said later.
- **Units that take different amounts of a named block are said when
  they are translated**, and the block is given the larger: the language
  has a named block the same size everywhere, and one of the units may
  be mistaken. Of blank common each unit may take what it likes.
- **`SAVE` of a block's name asks for what a block always has here**: it
  is kept for as long as its context lives.
- **A block data subprogram is the first values of its blocks, stored
  when a block's storage is taken.** It is no procedure and nothing
  calls it. For each block it has values for it becomes one method,
  which its library hands the block when the library is made and the
  block runs once, straight after its storage is taken and found zero.
  A method for each block, and not one for the unit, so that taking one
  block's storage does not take another's before its size is settled.
  A value of zero is not stored, and a block given zeros alone has no
  method.
- **It follows the rule of sizes.** A block has its first values from
  one block data subprogram: a second for the same block is refused
  when the project is translated, and by the block when a library
  brings one. One that comes for a block that has its storage would
  never be run, and is refused as a size that does not fit is. A second
  library of a class brings what the first brought and is given no say.
- **The rest of a character variable that `DATA` gives a part of is
  blanks**, which is what the reference compiler has there; one given
  nothing is zeros, as all storage handed out is.

**What a method takes from the stack is not cleared.** The class the
translator writes carries `[SkipLocalsInit]`, which holds for every method
of every file of it, so a local array or character variable on the stack
is as FORTRAN has it: without a value until the program gives it one. The
reference compiler does not clear one either. A program that reads a local
it never set is wrong in FORTRAN as well, and gets whatever the stack
held, which may differ from one call to the next. What a unit keeps
between calls is not touched by this, and is still handed out zeroed.

**Equality of character values is tested as equality.** The emitter
writes every comparison of character values as the runtime's `Compare`,
which orders two values of any lengths, and a question about how it came
out. Where the question is whether they are equal, a pass writes less:
one byte against one byte is a comparison of the two bytes, `*c == 'U'`
or `*(name + i - 1) == *c`, and anything else is the runtime's `IsEqual`.
The reference sources' main library has some 1,600 such tests against a
constant, most of them in chains where all but one fail, and some 200
between two variables, one of which every traced routine makes as it
returns. A comparison that asks for an order stays `Compare`.

- **`IsEqual` compares the first bytes where it is used and calls for
  the rest.** A test that fails on its first byte, as most in a chain do,
  takes a sixth of the time `Compare` took; one that holds takes between
  the same and a little over half. It takes its two values either way
  round.
- **The rest compares up to 64 bytes itself**, in the overlapping pieces
  `Assign` copies in, below: the bytes the two values share, and then
  the blanks the longer must end in. Only more than 64 of either go to
  the framework's comparison and search. Against the framework for every
  length, and once the first bytes agree, a routine's name of six
  characters against a place of thirty-two takes six tenths of the time
  where they are equal and four fifths where they are not; thirty-two
  against thirty-two takes seven tenths, and five against eight four
  fifths.
- **The whole test written in line was measured too, and not taken.** It
  is faster where the values are equal, but it is several calls for the
  just-in-time compiler to write in line, and in four methods of the
  reference sources it used up what that compiler allows a method, after
  which the method's other small calls were no longer written in line
  either. One comparison of two bytes uses next to nothing of it.

**A short character value is assigned without the framework.** An
assignment of character values is the runtime's `Assign`, which copies
as much as fits and fills what room is left with blanks. Most of what a
FORTRAN program assigns is a name of a few characters into a variable of
a few dozen, and the framework's copy and fill, made for any number of
bytes, take longer to begin than that takes to move.

- **One character assigned to one is a store.** `OUT(I:I) = IN(J:J)` is
  written `*(@out + i - 1) = *(@in + j - 1)`, and a constant as its
  byte; one position written twice, `TEXT(I:I)`, is known to be one
  character whatever `I` is. A store takes a sixth of the time the call
  took. The reference sources' main library has some 400, most of them
  in loops that move text a character at a time.
- **`Assign` copies and fills up to 64 bytes itself**, as two or four
  pieces that cover them and overlap where the count is no multiple of a
  piece: sixteen bytes, eight, four, or single ones. Every piece is read
  before any is stored, so the two values may overlap as before. More
  than 64 bytes go to the framework. Against the framework's copy and
  fill for every length, six characters into thirty-two take a little
  over half the time, twenty-eight into eighty three quarters, and a
  blank into eighty nine tenths; a copy with nothing to fill, and one of
  a single byte, take the same.
- **A length the compiler can see was fast already.** Where both lengths
  are written in the call and the just-in-time compiler writes `Assign`
  in line, it writes the copy out for that length, with either form. The
  figures above are for the other kind: a length worked out as the
  program runs, or a call not written in line.

**A scalar argument is kept in a local.** Every argument is an address,
and a method that reads and stores a number behind one does so in memory
each time: the compiler cannot know that no other address of the method
reaches the same place, so it keeps nothing of it in a register across a
store. FORTRAN 77 does know: no two arguments of a procedure may be the
same storage where either is given a value (ANSI X3.9-1978, 15.9.3.6),
which is what lets its own compilers do the same. So an argument that is
one number or logical value is read into a local where the method starts,
used there, and stored back where the method ends, under a remark that
says so:

    /* Scalar arguments, kept in locals while the method runs: ... */
    double x_value = *x;
    double c3_value = *c3;
    ...
    c3_value = 1.0 - x_value * pairs[i - 1] * c3_value;
    ...
    *c3 = c3_value;

- **A statement that passes the address on is bracketed.** Before a call
  or a transfer that is given the argument itself, the local is stored
  where the method has given it a value; after it, the local is read
  again, since what was called may have stored to it.
- **Some arguments are left behind their addresses**, where the above
  cannot be done simply or gains nothing: one whose address is passed on
  in the condition of a branch or a loop; one a single statement both
  reads and passes on, since what is called may store before the value
  is read; one a statement function names; one never read; and one read
  no more often than it would be read again around the statements that
  pass it on, unless a loop reads it. Arrays and character values are
  always behind their addresses.
- **A call that breaks the rule is looked for, and the procedure it calls
  written without the locals.** The translator sees every call of a
  project: where two arguments are one variable, an array and an element
  of it, one element written twice with the same subscripts, or names an
  `EQUIVALENCE` lays over each other, and the procedure called gives
  either a value and could keep either in a local, those two arguments of
  it stay behind their addresses, and the call is listed in the run's
  result, `AliasedPlaces`. Two elements of one array written differently
  are taken for two, as the language asks and its compilers assume.
  Character arguments are no concern: text changed in place, which
  libraries allow, is never in a local.
- **A call through an argument reaches any procedure.** Where one passes
  one storage twice, every procedure of the project that is passed as an
  argument keeps all of its arguments behind their addresses.
- **A project is translated the same whichever others are translated with
  it.** A call from another project that breaks the rule changes nothing
  in the project called, which may be compiled already, and is warned
  of. A caller outside every translation, a host's own code, is not seen
  at all, and has to keep the rule as a FORTRAN caller would.
- **A setting leaves every argument behind its address**,
  `"argumentAliasing": "allowed"` under `emit`, for sources that break
  the rule where the translator cannot see it.
- **A method that ends by an exception stores nothing back.** That is a
  procedure it called stopping the program, after which FORTRAN has no
  values either.
- **A local is read again after every statement that passes its address
  on, whatever is called.** Leaving the reading out where the procedure
  called only reads the argument was measured and gains nothing: a
  bisection with one such reading taken out of each turn takes the same
  time. A value kept across a call is read from memory after it in any
  case, from the stack where not from behind its address.

Measured in `tools/benchmarks`, `ScalarArgumentBenchmarks`, on the series
of the reference sources' `STMP03`, two loops of nine turns over one
argument read and one stored: 0.65 of the time through the addresses,
half of the pairs between 0.62 and 0.67, the same bits. On the reference
sources' own tests the gain is small: fifteen of the families that
compute most, run one after another five times each way, took 0.965 of
the time, a family's own times varying by more than that from run to run;
over all the quick families run together, nothing that can be told from
the noise. The translation of the main library keeps 1,391 arguments in
locals, in 607 of its 1,420 files, and its tests pass with the same results,
the 8,604 values compared with the reference compiler's among them.

**A kept scalar is in a local while its method runs.** A single number
or logical value that a unit keeps between calls lies in the unit's
block, and a method reaches it by an address as it reaches an argument,
with the same cost: read and stored in memory at every use, a loop's
counter among them where the unit keeps everything, as many of the
reference sources' do. No other name reaches such a variable, unless an
`EQUIVALENCE` lays one over it, so the same pass reads it into a local
where the method starts and stores it back where the method ends, under
a remark of its own:

    /* Kept scalars, in locals while the method runs: ... */
    double sum_value = *sum;
    int i_value = *i;
    ...
    for (i_value = 1; i_value <= _last1; i_value += 1)

- **A call that may come back into the unit is bracketed.** FORTRAN 77
  forbids a procedure to call itself by any way round, another of its
  entry points included, and programs do it all the same where an error
  is reported from inside what reports errors. What comes back reads and
  stores the same variables by addresses of its own. So before such a
  call every kept scalar the method has stored is stored, and after it
  every one is read again.
- **Which calls may come back is worked out from the project's calls.**
  A call may if what it reaches, followed through the project, includes
  the calling unit; if anything it reaches calls through a procedure
  argument, which may be any procedure, one of this project passed by
  another among them; if it goes to another project and passes a
  procedure; or if it goes to a procedure the translation does not have.
  A procedure of another project that is passed none cannot come back:
  it does not know of this one. A project is translated the same
  whichever others are translated with it.
- **A call that is passed the scalar itself** is bracketed for that one,
  as for an argument, whatever it reaches.
- **Left behind its address** is one under an `EQUIVALENCE`; and, as with
  arguments, one whose address is passed on in the condition of a branch
  or a loop, one a single statement both reads and passes on, one a
  statement function names, one never read, and one read too seldom to
  pay. A condition that calls what may come back counts as passing every
  kept scalar on, and so does a statement function that calls a
  procedure.
- **There is no setting.** What the pass relies on is seen when
  translating, and where it is not seen the scalar is left.

Measured in `tools/benchmarks`, `SavedScalarBenchmarks`: a bisection
whose every variable is kept and which calls a series on each turn, the
shape of the reference sources' `PROP2B`, takes 0.92 of the time, and a
loop whose counter is kept and which shifts twelve elements 0.36, the
same results from both. In the translation of the reference sources'
main library and its support library the pass applies in 475 methods of
289 files, and of 236 loops whose counter lay in a unit's block 36 are
left. On their tests: fifteen of the families that compute most, run one
after another four times each way, took 0.977 of the time, two of the
four pairs showing nothing; all the quick families, run one after another
twice each way, show nothing. The 8,604 values compared with the
reference compiler's are the same.

**A loop that copies or fills an array is done at once where it is
long.** A `DO` loop from the first element, one at a time, whose one
statement stores to the element of its turn from the same element of
another array or from a value it does not change, keeps its loop and
gains a second way beside it, under a remark that says so:

    /* A long run is done at once and a short one by the loop; ... */
    if (ShouldMoveElements(vin, vout, _last1))
    {
        i = MoveElements(vin, vout, _last1);
    }
    else
    {
        for (i = 1; i <= _last1; i += 1)
        {
            vout[i - 1] = vin[i - 1];
        }
    }

- **A length known when translating is decided then.** A loop to a
  number, or to a constant the procedure names, is left as it was
  where that is under sixteen; a longer fill is the runtime's alone,
  with no loop beside it; a longer copy keeps both, since whether two
  arrays overlap is not known until the program runs.
- **A setting writes the loop alone**, `"arrayLoopOptimization": "disabled"` under
  `emit`, and the remark above each such loop names it.
- **Otherwise the program chooses as it runs.** The runtime's copy is
  taken for sixteen elements or more, where it is from a sixth faster
  than the loop to six times as fast over a thousand, and not where the target starts inside the source
  after its start: there the loop reads what it has just written, which
  a copy made at once does not. A fill is taken by its length alone.
- **The runtime's forms are calls that give back the loop's variable.**
  Written in line they made every run of three elements a third slower,
  since the procedure then kept its length across a call of the
  framework's; as calls that return it, a short run costs between what
  it did and a sixth more.
- **Few loops, in procedures that much else calls.** The reference
  sources' main library has nineteen such loops, among them the ones
  that copy and clear arrays for the rest. Over their test suite those
  are called 640 million times: 385 million of the calls are for fewer
  than eight elements, and four fifths of the elements moved are in
  runs of eight or more.
- **A loop that looks for a whole number is looked through by the
  runtime.** A loop from the first element whose one statement tests the
  element of its turn against a whole number and, where they are equal,
  does what ends in a return, is written as the runtime's `FindElement`
  and one test of where it stopped, with the loop beside it for a run
  under sixteen as for a copy. The first find is then the only one, and
  nothing the loop does changes what it compares. The framework's search
  looks at several elements at a time: forty elements and two hundred
  take a third of the loop's time where the value is the last, and four
  the same. A loop over real values is left: its test tells a value that
  is no number from itself, and the framework's search does not. The
  reference sources have one such loop, `ISRCHI`, which the rest call
  to look a number up, and which took 1.6% and 3.3% of two profiles of
  their tests.
- **The small routines for vectors and matrices are left to the
  translator.** `VDOT`, `MXV`, `MXM`, `VCRSS` and their like could each
  be a unit left out and written by hand with the framework's vectors.
  Looked for in the same two profiles and not found: none of the four
  takes a fiftieth of a percent as a method of its own, and of their like
  only two show, at about one percent of one profile each. A routine this
  small is written in line where it is called and its time counted there,
  so this says that none is a place where time goes, and not that they
  take none.

**A library keeps its character constants in one block.** A constant
written where it is used, as a literal of bytes whose address is taken,
is several calls for the just-in-time compiler to write in line, and
that compiler writes only so many in line in one method. A method with
some hundreds of constants uses the allowance up; from there on each
constant is a call with a slot of its own in the method's frame, and
every other small procedure of the runtime the method uses is a call
too. Measured on the reference sources' test program, a method of 1,500
lines took 68 KB of frame that way. So a pass gives each constant a
place in a block that the library's class keeps, in a file of its own,
and a method takes the block's address once and adds a number to it,
with the constant written beside the number as a note:
`_text + 310 /* "thu w" */`. The same method then takes 456 bytes.

- **One block for a library, each constant once.** Units share a
  constant they both have. The price is that a constant added to one
  unit moves those after it, and the files of the units that use them
  are written again.
- **Each constant ends in a zero byte and the next starts on a multiple
  of eight.** Nothing needs the zero, a length being passed with every
  address; it keeps a read past the end from giving the next constant.
- **The bytes are in the assembly**, as a literal's are, so nothing is
  made when a program starts, and a procedure that stores into a
  constant it was passed fails as it did.
- **A setting writes them the old way**, `"textConstantPooling":
  "disabled"` under `emit`: each constant where it is used, as the FORTRAN has it, for a small program
  or for whoever reads the translation.

**Where a method keeps its local buffers is the context's to say.** The
stack is the fastest place and needs a thread whose stack is deep enough,
some 90 KB for the reference sources beside what the just-in-time
compiler takes; a thread that was given a small one cannot run them. So a
context has a setting, and a method with arrays or character variables
takes them as one piece: from the stack, or from a place in an arena of
native memory the context holds, by a test on entry. A method with scalars
alone has nothing to choose, and scalars are ordinary locals whichever is
chosen: they are few bytes, and a local can live in a register where a
place in the arena cannot.

- **A place is fixed when a program is translated.** FORTRAN 77 has no
  recursion, so a procedure can start where the buffers of its deepest
  caller end. Nothing is taken or given back on a call and nothing is to
  be undone after an exception.
- **Each project has a region of its own**, laid out from that project's
  calls by name alone, so that a library is translated once and serves
  any program. The arena puts the regions one after another, a project's
  after those of every project that can call into it, and has room for
  all a call can reach before anything runs, since each project says what
  it reaches.
- **A region is as large as the libraries made so far need.** Each library
  of a project asks, when it is made, for what its own procedures and
  those of the project's libraries it calls into need, however far down,
  and the region grows to the most any has asked for. Libraries that
  never call each other overlap, so a program that makes only one has the
  arena that one needs, and one that makes both has the larger, not the
  two together. A library is made on its first call, maybe while its
  caller runs; its caller asked for all of it already, and another
  project that calls in asked for the whole of the project, so it asks for
  nothing that is not there. Finer than a library it cannot be: a
  procedure's first call comes while others run, and to ask on every call
  would cost every call a test.
- **The arena is used in copies, opened one on top of another.** A call
  from outside, while nothing translated runs, opens the first. So a
  procedure that has buffers and a place is written as three methods: its
  entry, public and of its own name, tests whether a copy is open, the
  region saying `BufferSource.None` where none is, and calls the core, or
  calls it through `_NAME_with_arena`, which pushes a copy, calls, and pops
  it in a `finally`; the core, `_NAME_core`, internal, takes the buffers and
  does the work, testing only for the stack. A core calls the cores of the
  procedures of its project it calls that have one, since a copy is open
  while it runs, and everything else, the host, another project, a
  procedure of the project without buffers that may itself be the
  outermost call, calls the entry. A procedure called through an argument
  may call back into a library whose chain is still running, which no
  layout of one project can foresee, so its forwarder opens one more copy
  for the call. Every copy is laid out alike, and a procedure takes its
  buffers from the one open when it is entered. How deep the copies go is
  the host's to limit, sixteen callbacks unless it says otherwise.
- **Memory is never taken from under a procedure that runs.** A library
  that asks for more than the arena has, or that moves a region, changes
  the layout while procedures may be running in it, and some code that
  does so the translation cannot see: a host's writer or stream called
  during a `WRITE`, a routine written by hand. So each copy of a depth that
  is open is replaced by one laid out anew, the current one at once and
  one deeper down when its depth is open again, and the old one is kept,
  for the procedures that hold addresses into it, until its depth is
  closed: by the forwarder's `finally` for a callback, by the outer
  method's for a call from outside. A pointer into the arena is never
  moved and never copied, since nothing knows where all of them are; a
  procedure entered after the change takes its buffers from the new copy,
  and those running finish in the old. It is all done when a library is
  made and when a copy opens or closes, and nothing of it on a call.
- **The setting has three values**, `LocalBufferPlacement`, of the type
  `BufferPlacement`: the stack
  for everything, the arena for everything, and between them the one a
  context has unless it is told otherwise, balanced, which is the stack
  for what is small and the arena for what is too large for it. What
  balanced comes to is the translation's: where it drew the line, 4,096
  bytes each, and a library translated for one place alone keeps to
  that. A context that asks for a mode a library was not translated for
  is refused when the library is made over it, and not at a call, so
  that the setting never means something else than it says.
  - **The stack for everything takes no part in the arena**, the large
    with the small, and is the host's to have the stack for: a
    translation reports each project's region, and what a call can
    reach of it is the most the stack is asked for beside what the
    just-in-time compiler takes. A procedure with a large buffer has a
    second test for it, on what the region says of the large ones,
    which does not change.
  - **Three words for what a program holds.** Local buffers are a
    call's, and placed by this setting. Saved state is a unit's, its
    `SAVE` and `DATA`, in a block of its own for each library. Context
    state is the program's, what its units share: files, the screen,
    common blocks. `GLOSSARY.md` has each.
- **What a unit does not keep is taken for a call, however large it
  is.** A unit's block holds what the program has it keep, `SAVE` and
  `DATA`, and nothing for its size: an array, a set that shares storage
  or a made character value of more than 4,096 bytes is too large for
  the stack, and lies in the arena unless the context chose the stack
  for everything, in a second piece after the procedure's first. So where a local lies is a
  matter of placement alone, and one that is not kept is treated as the
  others are: it has no value from the call before, and a call through
  a procedure argument has one of its own. Compilers that keep what is
  large, the reference compiler among them, are stricter with a program
  that comes back to a procedure still running, which FORTRAN 77
  forbids; here such a program finds its large arrays as it finds its
  small ones.
  - **A project that has such a buffer has its region in a context that
    chose the stack too**, and says so when its library is made. No call
    opens a copy for it there, the test on entry being the arena's, so
    the arena has a copy for the time none is open, which the outermost
    call uses, and a call through a procedure argument opens its own as
    ever. A project without such a buffer takes no part in the arena of
    a context on the stack, as before.
  - **A host's method that calls back into a library opens a copy for
    it**, on the stack as in the arena, now that a library may have
    something there in both.
  - **Sized on the reference sources**: 26 such buffers in the library,
    4 KB to 111 KB, take its region from 73 KB to 380 KB, and the test
    program's from 114 KB to 1.9 MB with the library's. What the units
    keep for good, 122 MB in the library, is all the program's own
    `SAVE`.
  - **Measured** on the reference sources' test program, its families
    summed, against the translation before, turn about on the stack:
    484.2 s against 476.7 s, the mean of five runs each, 1.02 of it,
    where one run differs from the next by more. In the arena, one run
    each, 500.6 s against 474.5 s. Neither is a finding by the rule for
    one. Every family passes in both, and the values compared with the
    reference compiler's build are the same to the last bit.
  - **A call through a procedure argument costs more on the stack than
    it did**, and what it costs in the arena: the copy its forwarder
    opens is told to every project that has a place in it, which on the
    stack was none. `ArenaCopyBenchmarks`: opening and closing a copy
    takes 1.5 to 1.7 times as long with one such project and 2.1 to 2.4
    times with three, some 20 ns, 31 ns and 46 ns at the least. It
    shows where the procedure passed does next to nothing, as in the
    test families that pass one, which leaned slower by family; a
    procedure that reads an ephemeris takes a thousand times that.
    Opening and closing was made cheaper for it, for the arena too: a
    depth that has its copy is told so by one test, and only the
    regions that have a place are visited.
- **A procedure on a chain of calls that comes back to itself**, or called
  from one, has no place, and keeps its buffers on the stack in both
  modes, those too large for it as well, with a comment above them that
  names the chain the translator found. Each of its calls then has
  buffers of its own, which is what compilers that allow recursion give
  it, and its thread is to have the stack for them.
- **The arena is data and lies nowhere near a return address**, so an
  overrun there cannot turn a return aside as one on the stack can; what
  is lost is that the stack's own check stops the program, where an
  overrun in the arena spoils the next routine's buffer and shows as a
  wrong answer. A procedure's address is never kept in the arena.

It was measured before it was built, with the shapes written by hand in
`tools/benchmarks`, against a method that takes its buffers from the stack
and asks nothing:

| Shape | A method that does nothing | One that does some fifty nanoseconds of work |
|---|---|---|
| tests the setting, then takes from the stack | 11% to 35% slower | the same |
| tests the setting, then takes from the arena | 12% to 22% slower | the same, within 6% either way |
| asks nothing, takes from the arena | 11% to 21% faster | 4% to 5% faster |
| ten arrays as one piece and not ten | | the same |
| a scalar passed by its address, in the arena and not a local | | 8% slower |

- **The test on entry is lost in a method that works**, so one library
  that chooses when it runs costs nothing that was measured, provided
  only a method with arrays or character variables tests.
- **A scalar stays an ordinary local in either mode**: the arena was the
  slower place for it in every run.
- **A `stackalloc` costs by being in the method, not by where it stands.**
  The machine code for one at the top of a method and one inside a branch
  is the same but for the test: either way the method sets up a frame
  pointer and checks the stack's cookie on every return, which a method
  with no `stackalloc` does neither of, and a constant one larger than a
  few dozen bytes is taken by moving the stack pointer and not folded into
  the frame. That, with the test, is what the slowest shape on an empty
  method paid.

Telling the copies apart needs a third way, a call that opens a copy, and
where that test is made decides what it costs. Made on entry to every
method, the stack tested first, it cost little on the stack and some 0.5
to 1.4 ns a call in the arena, 8% to 30% of a method that does little:
whichever way the compiler lays out to run straight through is the cheap
one, and the other pays a second test. Made in an entry that only calls
from outside a running chain reach, with the core testing the stack alone,
as the methods are now written, it was measured against the test on every
method, `BufferSourceBenchmarks`:

| A call of | On the stack | In the arena |
|---|---|---|
| a core that calls nothing, from inside the project | the same | 13% faster |
| a core that calls something, as translated ones do, from inside the project | 14% faster | 8% to 12% faster |
| its entry, compiled into the caller, from outside | the same for one that calls something; 10% slower, half a nanosecond, for one that calls nothing | the same for one that calls something; 13% faster for one that calls nothing |

A call from inside a project, which nearly all are, so costs what it did
before copies were opened, in both modes, and the two modes come within a
tenth of each other. The ratios move with what else the benchmark holds, as
the tool's `README.md` warns.

Two other shapes were measured and set aside. Working out the address in
the arena only in the branch that takes it, and not before the test, made
the arena some 9% faster and the stack as much slower; the stack, the
default, keeps the shorter way. Taking the `stackalloc` out of the method
altogether, a body given its buffers' address by an entry that tests, and
a method of its own taking them from the stack and calling the body from
there, was the same in the arena, 0.95 to 1.06, whether the entry was
compiled into its caller or called, and a fifth to three fifths slower on
the stack. A call costs more than the frame pointer and the cookie it saves
the body, so the `stackalloc` stays in the core, in its branch.

Two designs were set aside. Limits that split a method's buffers between
the stack and the heap as it runs cost a cut to compute and a choice per
buffer, for a gain over two modes that no one had asked for. Taking each
method's buffers from the heap on every call and giving them back on
return, as f2rust does for its large arrays, costs an allocation per call
and a release on every way out.

The test program of the reference sources, run with buffers on the stack
and in the arena, takes a thread's stack of 96 KB and not of 64 KB in
either; the deepest family touches 72 KB of stack with buffers on it and
44 KB without. `PENDING.md`, *Local buffers: what is not built*, has
what is left.

**A call that needs buffers of its own takes a frame.** A procedure has
its one place in the arena because it runs once at a time. One that may
be running twice, since it calls itself or is come back to by what it
calls, has no place, and neither has what is called from such a chain.
For those the context has a second arena, `DynamicLayoutArena`, `context.DynamicLayoutArena`:
a stack, as the thread's is, that each call takes a frame from as it is
entered and sets back as it returns.

- **It is of blocks that never move.** Frames are taken one after another
  from a block of the context's heap, and a frame that does not fit what
  is left begins the next block. Translated code holds addresses into
  its buffers, so nothing that is in use may be moved to make room, as a
  list that grows moves what it holds; a file kept in memory is of
  blocks for the same reason. No frame lies in two blocks, so a procedure
  sees ordinary memory.
- **Blocks are powers of two, from 64 KB to 1 MB**, each twice the one
  before. A frame larger than the largest has a block of its own size,
  and is not made twice as large for a power of two.
- **A block nothing is in is given back at once, but for one** kept above
  the block in use. Without it a loop whose calls cross from one block
  into the next would take a block and give it back at every turn.
- **While no frame is taken the arena keeps its first block**, and one
  that was never used holds nothing. A library says what its calls are
  likely to need, and the first block is made that large, 1 MB at most;
  where a library that needs more joins one that needed less, nothing is
  taken or given back then, and the smaller first block is given back
  when nothing is in it, for the next to be made larger.
- **Nothing is asked of a host**: there is no call that trims, and no
  setting yet. The two sizes are constants until they have been tried.

**It was measured**, `DynamicLayoutArenaBenchmarks`, a procedure three calls
deep with a buffer for each call, against the thread's stack:

| Buffer | The thread's stack | A frame | A frame, the arena told what its library needs | A block of the heap for each call |
|---|--:|--:|--:|--:|
| 8 KB | 35 ns | 1.1 to 1.3 times | 1.3 times | 17 to 19 times |
| 128 KB | 180 ns | 2.9 times | a quarter | 7 times |

A frame costs a nanosecond or three more than the stack for a call. A
block of the heap for each call, which is the safe way and the reference
compiler's for an array it learns the size of on entry, costs some 200
ns a call. A large buffer on the stack is the slow one: the stack has to
be touched page by page as it is taken, so three buffers of 128 KB cost
four times what three frames do. An arena that keeps only the smallest
block takes a second for those at every outermost call, which is the 2.9
times, and is what a library's word on its needs is for.

**A procedure that has no place takes a frame for what is too large for
the stack.** Its buffers that fit the stack keep it, each by itself, as
they did; those that do not are one frame, taken as the call begins.
Three methods are written for it, as for a procedure that has a place:

- **The entry**, by the procedure's name. In a context that chose the
  stack for everything it calls the core and no more. Where no frame is
  taken yet, this call is the first to take one, and it calls the core
  through the guard. Otherwise it notes where the arena stands, calls
  the core, and sets the arena back.
- **The core**, which takes the frame, or a piece of the stack in a
  context that chose the stack, and does the work. It has no exception
  handling.
- **The guard**, which calls the core and lets go of every frame however
  the call ends. So a `STOP` or a failure nine calls down leaves nothing
  taken, and no procedure between has a `try` and a `finally`: one call
  has, the one that found the arena empty.

A copy of the other arena that is closed, after a call through a
procedure argument, sets the arena of frames back to where it stood when
the copy was opened, so what a host's method caught inside such a call
is let go of there.

**A library says what its calls need.** The translator knows the frame
of each procedure that takes one, and the library tells the context's
arena their sizes when it is made, `Declare`. The arena counts them by
the power of two that holds each, which is all it needs to add those of
another library, and keeps room for what nine in ten of them fit in,
four calls deep, between 64 KB and 1 MB. Frames larger than a block are
set aside before the count, so one procedure that asks for 20 MB among
six that ask for a few kilobytes decides nothing; it has a block of its
own when it is called.

**Checked by chains of calls of every kind**, a test: procedures with a
place, procedures that call themselves or each other, one called from
such a chain, calls through a procedure argument that come back into a
procedure while it runs, and a unit with two entry points, 166 calls one
inside another. Each writes a number of its own over its buffers as it
begins and finds it there as it ends. It prints what the reference
compiler's program prints wherever the context keeps buffers, the
stack, the arenas or both, and after a `STOP` from deep inside it the
arena of frames is empty and the program runs again the same. A routine
four calls deep with 400 KB at each, which ran the stack out, runs.
`PENDING.md`, *The arena of frames: what is left*.

**One call takes a page of the stack for its buffers and no more.** A
buffer of up to 4,096 bytes kept the stack, each by itself, and a
procedure with many such took the sum: two thousand arrays of 3 KB are 6
MB, which no thread's stack has, and the reference compiler's build of
such a routine ends by a fault as the translation did. So a call has
4,096 bytes of the stack for its buffers in all.

- **What has a size that is known** is given its part when translating,
  the smallest first: where a procedure has more than the page, it is
  its largest that go with those too large for the stack, to its place
  in the arena or into its frame, and none because of where it was
  declared. The language says nothing of where one local lies to
  another.
- **A buffer of a known size of 64 bytes or less is not counted**, a
  line of cache, and keeps the stack. It is what lies between a limit
  for the call and a limit for each buffer: at none the page is all a
  call takes, and the most a procedure of the reference toolkit takes
  with it is 5,024 bytes. One sized as the call begins is always
  counted: how many of them a call takes is not known before it runs.
- **A page and a half is the most a call takes, whatever its buffers
  are.** Those too small to count keep the stack for as long as all the
  buffers there are under 6,144 bytes together, and the rest of them go
  where the large ones go: a procedure with thousands of them would
  otherwise take the sum. What is left for the buffers sized as the
  call begins is no more than what is under that either.
- **What has a size the call works out** has what is left of the page,
  which the method counts down as it takes each: a local array sized by
  an argument that fits is on the stack, and the next that does not is
  a frame. Nothing records which was which: the stack gives its own
  back as the method returns, and the arena is set back to where it
  stood whatever was taken from it.
- **Both numbers are the translation's**, and what is left of the page
  is written into the code for the buffers sized as the call begins;
  the context says only where it keeps buffers.
- **A context chooses for the buffers sized as a call begins apart
  from the others**, `AutomaticBufferPlacement`, with the same three
  values and balanced unless it is told otherwise. The stack keeps all
  of them there and however large, as it was asked; the arenas has
  every one a frame whatever its size. It does not follow
  `LocalBufferPlacement`, so the stack for what has a known size and
  frames for what has not is to be had, which is what one of the
  reference compilers does, and a context that is to keep everything
  on the stack, or nothing but scalars, sets both. More kinds of
  buffer sized as a program runs come with the array language, a
  function's array for a result and what an expression of arrays is
  worked out in, and are this setting's.
- **What is left of the page does not know what the context chose for
  the others.** It is the translation's number, the page less the
  buffers of a known size that were counted, also where those are in
  the arena and took nothing of the stack: the array then has a little
  less of it than it could.
- **A context that chose the arenas for the buffers of a known size**
  has those that fit the stack of a procedure without a place in a
  frame too, which the region says, `SmallSource`.

**A translation says how much stack each procedure can take.** The emitter
counts what each method takes with `stackalloc` and which procedures it
calls, passes and calls through an argument; the translator follows the
calls, which form a graph without cycles since the language has no
recursion, and gives each procedure its deepest chain, in
`TranslationResult.StackUse`. A procedure passed as an argument is counted
where the procedure it reaches calls one it was passed, beneath the call
that passed it, and the figure is an upper bound because which argument is
called there is not told apart. Counting a passed procedure on top of the
caller's deepest call instead, the simpler bound, compounds through the
reference sources' searches, which pass their functions down several levels, and
came to 587 KB where this comes to 76 KB. The figures leave out the
just-in-time compiler's own frames, which come on top. The same result
lists each variable `EQUIVALENCE` puts off its type's alignment, and each
call that passes a 4-byte number where the procedure takes an 8-byte one,
for `docs/rules/portability.md`, *Alignment*. The tool that translates the
reference sources writes all three beside the translation. Over N0067,
counting only what the translation takes itself:

- The main library's deepest procedures are the geometry finders,
  `GFPOSC`, `GFSNTC` and `GFSUBC`, at some 76 KB and 53 calls deep; the
  everyday entry points take 55 to 70 KB, and time conversion about 6 KB.
- What makes the deepest chains deep is the main library's dynamic frames,
  whose routines come in copies, `ZZSPKEZ0` and `ZZSPKEZ1` among them,
  that stand in for recursion.
- No procedure is reached again beneath itself, no variable lies off its
  alignment, and no call passes a 4-byte number where an 8-byte one is
  taken.

**A translated library computes, and is handed everything else.** What the
libraries a FORTRAN program is linked from share, they share because they
are one process: one set of units, one screen and keyboard. Here that is a
`FortranContext`, and a translated class is made over one: a library that
calls into no other takes the context in its constructor, and keeps the
context's memory and its input and output. Beyond what its routines keep
between calls, an instance owns nothing and decides nothing; whoever makes
the context chooses where files come from and where the screen goes, and
disposes it. Two libraries made over one context are two parts of one
program, and see the same unit under the same number. Two contexts are two
programs that know nothing of each other, on as many threads. The class's
one file that belongs to no unit holds that constructor.

**Every translated class derives from `FortranLibrary`, and is an
`IFortranLibrary`.** What is the same for every library is the runtime's
and written once: its context, `Context`, the refusal of a context that
is not there, and the making of a library on those it calls into, which
holds them to one context. What a library computes and what it keeps
between calls is its own class's, with the context's memory, its input
and output and its local buffers kept in fields of its own as they
were, since its procedures read them on every call. `IFortranLibrary` is
what every library is, whatever its class, for code that holds libraries
of several; `IFortranLibrary<TSelf>` adds how a context makes one of a
class. What a library's class is apart from any instance, its name and
its program units, is `FortranLibraryInfo`, which had the name
`FortranLibrary` until an instance's base class took it.

**A library is given the libraries it calls into, and asks its context for
none.** The emitter is told which other libraries the one it writes calls,
and a name the library does not define itself is looked for in them. Such
a call is written on a field of the class that holds the other library,
which the constructor was given. So what a library calls into is said by
its constructor and found by nothing, and the context is where a library
runs and not where it finds the others.

- **It is given only those that none of the others reaches, and reads the
  rest from them.** Each class has a property for every library it was
  made on, as it has its context: a test program that calls its
  utilities, and with them the library they are written for, takes the
  utilities alone, `new TSpiceMain(testUtil)`, and reads the library from
  them. Whoever makes the libraries of a program by hand cannot then give
  two of them different libraries of one class. Which library a library
  of another project was made on is in that project's summary, with its
  procedures.
- **Those it is given are of one context, or the constructor refuses**,
  naming the library that is of another and the one it differs from; the
  class every library derives from does it. What a context holds for all its
  libraries is then theirs together: the files and their units, the
  local buffers, and the common blocks, which FORTRAN shares by name
  across a program.
- **Two libraries that call each other are refused when they are
  translated**, each named, with the advice to declare their sources as
  one library: neither could be made first. It can only happen within a
  project, where the settings chose the split, and projects that call
  each other were refused already. Sources of one library call each other
  as they like. They were allowed while a library asked its context for
  the other on first use; no library translated so far had them.

**A context makes a library the first time it is asked for it, and knows no
other.** Every emitted class says how it is made over a context, through a
static member its interface requires, `Create`, which the translator writes
knowing what the class's constructor takes: it asks the context for each
library the class is given. So `GetOrCreate` needs no reflection and nothing
registered beforehand, it is to the context what resolving a singleton is
to a container, and a program is one object to its host, the context,
whose libraries pull in what they call into. `TryGet` gives the library
of a class where the context has made one, and makes none.

- **A constructor adds nothing to the context.** A library made by its
  constructor is its maker's alone, and asking the context for one of its
  class makes another. A library added itself when it was made, and one
  made by hand first was the one `GetOrCreate` gave; that went with the lookup,
  since a library that is given what it calls into has no use for being
  found.
- **A second library of a class in one context is allowed, with what it
  shares as its limit**, and each constructor says so in its remarks:
  whoever makes one sees to it that the libraries of a program are made
  on one another. What a program does with two libraries of a class is
  its author's to decide, who knows the FORTRAN, and this is the whole of
  the choice:

  | | They share | Each has its own |
  |---|---|---|
  | Two libraries of a class in one context | files, units and what `INQUIRE` answers, the screen and keyboard, local buffers, common blocks | what a library saves, its `SAVE` and `DATA` |
  | Two contexts with one `FortranIO` | the files themselves, by the rules for sharing them | units, the screen and keyboard, local buffers, what a library saves |

- **What works so is a library that keeps what it knows in `SAVE` and
  opens no file**: two generators of random numbers, two solvers each
  with a problem of its own, where FORTRAN has the routines copied under
  other names. What does not is one that keeps a table of the files it
  opened, which neither knows of the other's: a library that asks whether
  a file is open is told of the other's unit, and a `STOP` in either ends
  the program of both. Files and the screen are not kept apart for them
  on purpose: units and a screen of its own are most of what a context
  is, so a library that wants them wants a context.
- **Its memory goes back with the context**, and not before.

**A context can be named by a number, and none is there by default.**
Code that is not .NET cannot hold an object, so a context gives a handle
that stands for it and is turned back into it: a place in a table and the
turn that place is on, so that the handle of a context that is gone is
refused and not taken for its successor's. The runtime has no context of
its own beside those: none is made unasked and none is the process's by
default, since new code has no reason to prefer a call that names no
context, and a default that made itself would hand a library the console
and leave to run commands that nobody granted. The one thing that needs a
default, a library that stands in for a native one under that one's own
function names, keeps one for itself.

**What a file's settings are called follows the platform, and FORTRAN's
word gives way once.** How a file is treated is said by
`FortranFileMemoryMode`, what it has in memory, `FortranFileAccess`,
what a program may do to it, and `FortranFileMemoryRetention`, how long
what is held is kept. They began as the disk provider's and are named
for a file, since the plan in `PENDING.md` has them said once for every
provider.

- **`FortranFileAccess` is what the platform's `FileAccess` is**: read
  and written, read, or changed in memory alone, which the platform's
  mapped files call by the same three names. It is where a host looks.
- **What `ACCESS=` says is `FortranFileAccessMethod`**, sequential or
  direct, and a request's `AccessMethod`. FORTRAN's keyword is
  `ACCESS`, so the name a FORTRAN programmer would look for is the one
  that gave way; the standard's own words for what the keyword says are
  the access method. A call the translation emits still says `access:`,
  as the statement does.

**A context's memory comes from one heap.** Two parts of the runtime hold
memory that never moves: `StateMemory`, what program units keep between
calls, and `StaticLayoutArena`, the copies of the local buffers. Both take it
from the context's `FortranHeapContext`, `context.Heap`, which takes it
from an `IFortranHeap` that contexts may share. The names follow the rule
of input and output: the plain one is shared and safe for several
threads, and the one that ends in `Context` is one context's, serves one
caller at a time and takes no lock.

- **What stays as long as the context does is carved from blocks.** A
  program unit's state is taken once and never given back, so the pieces
  are cut one after another from blocks of 64 KB, each zero, and a
  context of a thousand units takes a few blocks from the heap where it
  took a thousand. A piece larger than a quarter of such a block is a
  block of its own. What is left at the end of a block is left. A block
  that is carved holds pieces of one use, so each use has a run of them
  of its own, and the heap, told the use with every block, can give each
  its own kind of memory.
- **What is large, or given back early, is a block of the heap's by
  itself.** A copy of the arena is both: it is replaced when a library
  that needs more is made, and the old one freed when the call that may
  be using it has returned.
- **A block never moves**, so an address into it is good until it is
  freed with nothing held to keep it in place.
- **A block that is to be zero is asked of the system as zero, and not
  written over.** A unit's state is zero when it is handed out, and a
  large program has units whose state is a table of hundreds of
  megabytes of which a run touches a few pages. Memory the system gives
  as zero costs nothing until a page of it is touched; memory written
  over is paid for whole, in time and in what the process holds, by
  every context at the unit's first call. The system has zero memory and
  memory at an alignment and not both at once, so the native heap takes
  a block with room before it and keeps there the address to give back.
  A heap a host derives is asked for the same.
- **It is counted by what it is for.** `GetBytes` says what is handed out
  as saved state and as local buffers, and `ReservedBytes` what is
  taken from the heap, blocks whole. `StateMemory.Allocated` and
  `StaticLayoutArena.Bytes` say what they said.
- **What the runtime asks of a heap is one call, `IFortranHeap.Rent`**,
  which gives a block that gives itself back, `IFortranHeapBlock`: an
  address, a length, a way to make it longer, and `Dispose`. A context, a
  `FortranIO` and a provider of files in memory are given the interface
  and call nothing else of a heap, so a heap that is a host's own from
  the ground up implements those two and derives from nothing. It was
  not so at first: the runtime called a heap's own two calls for a bare
  block where it kept count of the blocks itself, a context's and a
  file's, which only a heap derived from the runtime's class
  could serve, and which let what a heap is made of show in three of its
  callers.
- **A block is asked where it is once.** Whoever holds a block takes its
  address when it is rented or made longer, and keeps it: a context the
  address of the block it carves, a file in blocks an array of its
  pieces' addresses, a file in one block the block with its address as
  one object a reader takes whole. So nothing that reads or writes calls
  through the interface, and a record is read as it was. Measured,
  three runs of each against the runtime before, interleaved, each a
  ratio to a baseline the change does not touch: reading a file in
  pieces 1.03 where it was 1.06 and 1.07, reading one in a block 0.85
  where it was 0.91, writing one 0.92 where it was 0.93 to 0.99, and
  touching and running over a context's state the same. What it costs
  is where blocks are taken: making a context's memory and carving 256
  units of it read 0.25 to 0.26 of taking a block of the system's for
  each, where it read 0.20 to 0.25, some ten nanoseconds a unit, once,
  for the object a block now is and a use that is looked up.
- **A heap is told what the memory is for**, `FortranHeapUsage`, with
  every block and again when it is given back: saved state, working
  buffers, or what is held of a file. One that keeps the memory of each
  use apart, pinned arrays for one and the system's for another, chooses
  by it and finds by it where a block goes back.
- **A `FortranHeap` is a heap that only says where the bytes come
  from**, and has two calls to derive, one to take a bare block and one
  to give it back; `Rent` and the block are made of those for it.
  `FortranHeap.Native` is the system's own. One deriving from it gives
  memory that never moves, which is all that is asked of it.
- **Taking a bare block and giving one back are a heap's own to do, and
  nobody's to call**, the runtime no more than a host. They are what a
  heap is derived to give; whoever
  wants memory takes a block that gives itself back, `Rent`, and
  disposes it. A block given back by hand can be given back twice, to
  another heap, or with a length that is not its own, and a handle that
  is disposed can be none of those. It is the platform's own shape for
  this, a handle whose release only the handle may call. Since a heap
  cannot then ask another heap for a block as a caller would, one is put
  around another by deriving from `DelegatingFortranHeap`, as a file and
  a provider are. A block made longer is not handed on by it but taken,
  copied and given back by the heap's own two calls, so that a heap that
  counts or keeps blocks sees every one by overriding those two.
- **A block is given back with its length.** Whoever holds a block knows
  how long it is, so a heap keeps no record of every block to find it
  out, and one that hands blocks out again can sort them by it.
- **Who tells the collector of memory it does not count is who holds
  it, and only where a finalizer gives it back.** The collector counts
  its own memory. Told of other memory, it comes sooner, which is worth
  something where an object it has to come to holds that memory: a file
  kept in memory, dropped with its provider. Memory given back when its
  holder is disposed is told to nobody, a context's blocks and a
  snapshot of a disk file: the collector could do nothing about it and
  would only run the more often. So the heap is not the one to tell, not
  knowing how its blocks go back; it says whose the memory is,
  `IsManaged`, and the holder tells of what is not the collector's.
- **Disposing the context gives everything back at once**, the blocks
  it carves and those taken by themselves. Dropped without that, a context keeps its native memory until
  the process ends, as before.
- **Memory that lives by itself is a `FortranHeapBlock`**, which
  `heap.Rent` gives: the address, the length and the heap, given back to
  it when the block is disposed, once however often that is called. A
  bare address has to be carried with its heap and freed by hand, which
  is right for the thousands of pieces a context carves and wrong for a
  file's memory, held by whoever has the file. The block carries its
  length to the heap that takes it back, which a heap that keeps blocks
  to hand out again needs and an address alone does not say; and it can
  be told to clear itself first, `ClearsOnDispose`, so that what it held
  is not handed to the next taker. A snapshot of a disk file is one.
- **A block can be made longer**, `Resize`, which a heap does where the
  block lies if it can and by moving it if it cannot, `Reallocate`. It
  is the one thing that moves a block, and whoever holds the block sees
  to it that nobody is reading when it does.

`HeapBenchmarks` takes the state of 256 program units, 16 to 2048 bytes
each, writes a byte of each and gives it all back, which is a context's
whole life as far as its memory goes. Carved from blocks it took 0.23 to
0.27 of the time a block of the system's for each unit took, three runs.
None of it is on a computation path. A unit's state is aligned to 16
bytes as the system's blocks were, and now lies beside its neighbours'
where it lay wherever the system put it; what that does to a program's
speed was not measured.

**What a host decides for a program is one object.** `FortranContextOptions`
holds it: where files and memory come from, the context's name and what
else tells it from another, whether the console is the program's, its
command line, whether it may run commands, its clock, what `RECL` counts,
how a line ends, where local buffers are kept and how deep calls
through an argument may go, `LocalBufferPlacement` and `CallbackDepth`.
Left as made it gives nothing but files on disk, and
`Standalone` is what a FORTRAN program run on its own has. A context is
made from one. A call inside a library is unchanged,
and one across libraries costs a load of that member more.

**Variables that share storage are pointers into one run of bytes.**
`EQUIVALENCE` says that two variables, or elements of them, begin at the
same byte. The emitter gathers the variables that share, directly or
through one another, works out where each begins in bytes from the start of
the set, and declares each as a pointer to its place, of its own type. The
set lies in the unit's block when any of its variables is kept between
calls, and is taken for the call otherwise, as an array of its size is. Nothing
converts: a number read through a variable of another type shows the other
type's bytes, in the order the machine keeps them, which is what the
language says and what programs use it for. A variable may begin where its
own type would not be aligned; x64 and ARM64 read it all the same, and
32-bit ARM may not, as `docs/rules/portability.md` has it under
*Alignment*. Two lists that put one variable in two places are an error in the
source, found here because this is where places are worked out.

**An entry point is a method of its own.** A unit with `ENTRY` statements
has several ways in, and is commonly one routine holding saved variables
with an operation per entry. Each entry point, the unit's own heading
included, becomes a method that takes that entry's dummy arguments and
holds the statements control passes through from there, as `EntryLayout`
gives them. Kept variables are shared through the unit's block. Other
locals belong to each method, since the language does not keep them between
calls. In a function the results of all entry points are one variable under
several names, so each of those names is the result of the method it is
written in; results of different types, one stored through the name of
another, are refused. Where control runs on from one entry point into the
next, the first method holds the statements of both: the same statement is
then written twice, and no call stands in for running on, because a call
would give the second its own locals. The form `f2c` writes, one body with
every entry's arguments and a selector, is always correct too, and was not
chosen because every call then passes every entry's arguments.

**A method declares only what its statements name.** A method for one entry
point names few of its unit's variables, and a local array it does not name
would still be taken from the stack on every call; a method that names no
kept variable does not ask for the unit's block. The same holds for a unit
with one way in. The language forbids an entry's statements to name a dummy
argument of another entry, since nothing was passed for it, and programs do
it all the same in branches never taken. The method declares such a name as
a local holding zero or blanks, an array with one element and text of
assumed length one character, so that the statement does something
harmless where the original would follow an address nobody set.

**A statement function is a local function that captures nothing.** It is
written in each method that refers to it. Its own arguments are passed by
value, a character one as the address of its first byte, since an
expression can only read them. Where its expression names a variable of
the unit, that variable is passed as well, under its own name and in the
form the method has it, a value or an address, so that the expression
reads the same inside the function as outside. C# would let the function
use the method's variable directly, and would then keep that variable in
memory for the whole method and not in a register, which is the wrong
trade for a function called from a loop. A function that calls no procedure
of the program is declared `static`, and the compiler then refuses a
capture written by mistake. Not translated yet are a statement function of
type `CHARACTER`, an argument of assumed length, and a logical argument
passed on to a procedure.

**A procedure is passed as its address and what it belongs to.** C# gives
no address of an instance method, so the unit that passes a procedure of
the program has a static forwarder to it in its own file, and passes two
values, as a text is its address and its length: the forwarder's address,
and the library that has the procedure. The forwarder takes that object
first and then the procedure's arguments, and calls the procedure on it.
A unit that is passed a procedure has a parameter for each, the second
named for the first, `udstep` and `udstep_target`, and calls through the
pointer with what came with it in front.

- **Nothing is allocated, and nothing is looked up.** A delegate over an
  instance method would be made on every pass. The forwarder was given the
  context in front, and asked it for the procedure's library, one load
  from a list; it is given the library now, which costs nothing and
  reaches the instance that passed the procedure, where a context has two
  of a class.
- **It is an `object`, since whoever calls through the pointer cannot know
  whose it is**: the procedure passed may belong to another library than
  the one that calls it, a routine of the program's own handed to a
  routine of the library it uses. The forwarder knows, and takes it as
  its library without a check, `Unsafe.As`: a forwarder is private to the
  translation, which always passes it with the library it is of, so a
  wrong object there is a fault of the translator's and not of a
  program's.
- **A host passes a method of its own with any object**, which the method
  is given first: its own state, the context, a delegate that a layer
  above it calls. A layer that takes procedures of another form, a
  pointer with nothing in front as a C program has it, passes a method of
  its own with that pointer wrapped as its object.
- **A procedure is passed on with the object it came with.** A host's
  method that is itself given a procedure, as a routine that says whether
  a function passed to it is decreasing is, has both, and calls or passes
  on the one with the other; nothing checks that it does.
- **Measured**, `ProcedureArgumentBenchmarks`: a call through the pointer
  takes 0.87 of what it took where the forwarder only calls, and 0.95 to
  0.98 with the copy of the arena a forwarder opens, which is most of
  the call. Neither is a finding by the rule for one; it is not slower.
  The reference sources' test program runs as fast as it did, 462.7 s
  summed over its families against 462.6 s, the mean of three runs each.

A forwarder still opens a copy of the arena around the call, since the
procedure may call back into a library whose chain of calls is still
running. A host's method that calls back into a library does the same, on
the context it knows.

**The pointer is typed where the unit calls it, and `void*` where it does
not.** The language checks nothing about a procedure argument, and a unit
that only passes one on says nothing of what it takes, not even whether it
is a subroutine. So a unit's summary records, for each dummy procedure, the
shape its own calls show, `ProcedureShape`, and the parameter has that type;
a caller in C# then gets a compile error for a method of the wrong shape.
Where the unit never calls it, or two of its calls take it differently, the
parameter is `void*` and is cast at each call. A pointer is likewise cast
wherever it goes from one of these forms to another. The casts exist for
the compiler alone: nothing is checked when the program runs, and a
procedure of the wrong shape does there what it does in FORTRAN. Not
translated yet are a function of the language passed as an argument, and a
procedure passed that the program does not define.

**What a procedure looks like from outside is a convention, and can be
replaced.** Its name, the type of a logical result and the place of a
character argument's length are asked of an `EmitConvention`, not decided
in the emitter. Fortrania's own keeps the FORTRAN name, returns a `bool`
and puts each length directly after its address, where the two read as the
pair they are; the one for `f2c` gives the lower-case name with its
underscore, returns an integer and puts all lengths after all other
arguments, so that code written against that translator's output finds what
it expects. The translation
inside a procedure does not change with the convention.

**Every emitted file switches off the diagnostics it is known to raise.** A
faithful translation has statements that cannot be reached, variables set
and never read, and variables assigned to themselves, because the source
has them. The emitter names those three in a `#pragma` at the top of each file and adds whatever the options
list, so that a project with warnings as errors can take the files as they
are. A convention with lower-case method names is the usual reason to list
more.

**The runtime's methods are called with no name before them.** Every
emitted file has `using static` for the runtime's class, so what the
translation adds reads as `Assign(key, 8, name, name_len)` and stays small
beside what was translated. The options can ask for a short name instead,
`F.Assign(...)`. Inheriting the methods from a base class would read the
same, but when the runtime is compiled in as source its types are internal,
and a public class cannot derive from an internal one; nor would the
emitted class then be free to take a base of the user's. Extension methods
are not open to it either, since a pointer cannot be the value one extends.
Inside the emitted class a method of the class is found before anything a
`using` brings in, so where the program has a procedure emitted under the
very name that would be written, the runtime's method is written with the
full name of its class.

**Small forms of later Fortran are taken where they are simple and change
nothing.** Libraries written in FORTRAN 77 have been touched since with
a few forms of Fortran 90, and a file that has one is otherwise refused
whole. A form is taken where two things hold: no program of FORTRAN 77
means something else by it, and it comes to what the translator already
writes. The source is then translated as its authors publish it, which
is worth more than a copy edited back. What does not meet both waits for
the stage of that language.

- **`EXIT` and `CYCLE`** belong to the innermost loop they are in, and
  are jumps to a label, as every other jump is written: an `EXIT` to
  one after the loop, a `CYCLE` to one at the end of its body, from
  where the loop steps on. A label is written for a loop that has the
  statement and for no other. The loop's variable keeps the value it
  had, as the language has it.
- **`CHARACTER(8)` and `CHARACTER(LEN=8)`** say what `CHARACTER*8` says.
  In FORTRAN 77 a name stands between the word and a parenthesis, so
  neither can be taken for the other.
- **`END SUBROUTINE`, `END FUNCTION` and `END PROGRAM`**, with the
  unit's name or without, are `END`.
- **Attributes after the type and two colons before the names**,
  `INTEGER, INTENT(IN) :: K, LDA`. The two colons are what tells such a
  declaration, and no statement of FORTRAN 77 has them outside
  parentheses, so one is told before an equals sign in it is taken for
  an assignment. Each attribute taken says what a statement of FORTRAN
  77 says, and is given to the symbol table as that statement would be:
  `DIMENSION`, for the names that give no bounds of their own;
  `EXTERNAL`; `SAVE`; and `PARAMETER`, with a value after each name.
  `INTENT` is read and not used: what a procedure reads and writes
  through its arguments is worked out, and is not taken on a
  declaration's word. `EXTERNAL`, `INTRINSIC` may have the two colons
  with no type. Not taken: `ALLOCATABLE`, `POINTER`, `TARGET` and
  `OPTIONAL`, which are of the next language whole, and a value given
  where a name that is no constant is declared.
- **`RECURSIVE` before `SUBROUTINE`**, and the subroutine may call
  itself. A routine on a chain of calls that comes back to itself has
  no place in the arena and keeps its buffers on the stack, *Where a
  method keeps its local buffers is the context's to say*, so two calls
  of it that are both running have each their own, and what the routine
  keeps between calls is one for both, as the language has it. What is
  too large for the stack is a frame each call takes: *A call that
  needs buffers of its own takes a frame*. It may pass itself to a
  procedure that calls it back.
  A subroutine that calls itself without the word is refused as
  before. A `RECURSIVE` function is not taken yet: it needs a name for
  its result that is not its own, `RESULT`.
- **A local array whose size an argument gives**, `DOUBLE PRECISION
  W(N)` where `N` is a dummy argument and `W` is not: an automatic
  array, which FORTRAN 77 has only for dummy arguments. Its bounds are
  worked out as the call begins, and it is a frame of the context's
  arena of frames of that size, let go of as the call returns: *A call
  that needs buffers of its own takes a frame*. One that fits what the
  call may still take of the stack is on the stack, and every one in a
  context that chose the stack for everything: *One call takes a page
  of the stack for its buffers and no more*. A dimension whose upper
  bound is below its lower has no elements, and then neither has the
  array. It is indexed as a dummy array with such bounds is, and passed
  on as any array. A procedure that has buffers of a known size beside
  it keeps its place in the arena for those: its entry, its core and
  its opener are as they were, and the core lets go of the frames that
  the body takes. One that is kept between calls, given a value by
  `DATA`, in a common block or sharing storage is refused, as the
  language refuses it.
- **A named constant as a part of a complex constant**, `(ZERO, ONE)`,
  which Fortran 2003 allows. Two names in parentheses with a comma
  between them are nothing in FORTRAN 77. That each is a named constant
  that is a number is seen when the constant is typed.
- **An exclamation mark begins a comment** wherever it is the first
  thing on a line, but in column 6, and after a statement to the end of
  its line. Not in a character constant, and not among the characters
  after a count and an `H`, where it is text. A comment after a
  statement is kept with the statement's other comments.
- **A name that begins with E or D directly after a length**, `REAL*8
  E1`, is no extension, and is here because the same reading of the
  source gives it: blanks mean nothing, so the lexer reads `8E1`, a
  number, and the parser takes it apart again into the length and the
  name.
- **A few functions of Fortran 90**: `LEN_TRIM`, `CEILING`, `FLOOR`,
  `EXPONENT`, and those that ask about a numeric type, `HUGE`, `TINY`,
  `EPSILON`, `RADIX`, `DIGITS`, `MINEXPONENT` and `MAXEXPONENT`. One
  that asks about a type does not evaluate its argument, which may be a
  whole array, and its answer is a constant: it may stand in a
  `PARAMETER` statement or in a bound, and is written as a literal.
- **A name that is such a function and a procedure of the translation
  both is refused until the unit says which it means.** Here a program
  of FORTRAN 77 could mean something else: it may have a `FLOOR` of its
  own and reference it with no declaration, since its language has no
  function of that name. A unit that does is told to declare the name
  `EXTERNAL` or `INTRINSIC`. The same holds for every function here that
  FORTRAN 77 does not have, the bit functions and the names of double
  precision complex among them. A name declared as an array or a
  variable was never in question.

**A statement over arrays is written as the loops it stands for, before
anything else looks at the unit.** `Z(I:J, C) = Z(I:J, C) + Z(I:J, D)`
is a `DO` over the elements, with a variable made for it. It is done on
the unit as it was parsed, once its names are known, and the unit is
then read again: so what checks a unit, summarizes it and writes it
meets only what FORTRAN 77 has, and nothing after had to learn a new
statement. The loops are those a programmer of FORTRAN 77 would have
written, and what is done for such loops is done for these, a long fill
or copy handed to the runtime among it. This is the first part of
arrays as Fortran 90 has them; `PENDING.md`, *Arrays of the next
language: the design to build from*, has the whole and what is left.

- **What is taken**: an assignment whose left side is a whole array or
  a section of one, with subscripts that run by any step, backwards
  too. On the right, arrays and sections of as many dimensions, single
  values, operators, and the functions of the language that take one
  value and give one, each applied element by element.
- **One question is asked of each array**, its element at a turn of the
  loops, and nothing else is known of it. An array answers from its
  bounds and a section from the subscripts it was written with. What
  brings its shape with it, later, is one more way to answer.
- **The loops run over the subscripts of what is stored to**, the first
  dimension innermost, as the elements lie. A subscript on the right is
  the loop's variable where the two sections begin alike, and the
  variable and a number where they begin a known distance apart, so
  that the common statement reads as the loop it is.
- **A section of one dimension is written as a substring is**, `S(1:N)`.
  It is parsed as a substring, as FORTRAN 77 has it, and read as a
  section where the name is an array's.
- **A single value is read once, before the loops**, unless it is
  plainly the same at every turn: an element, or what a function gives,
  goes into a variable made for it. The language has the right side
  worked out before anything is stored, and `A(K:L, M) = A(K, M) *
  Q(1, 1:N)` stores to the element it multiplies by at its first turn.
  A function is called once, as it is written once.
- **The array stored to may stand on the right where no turn reads what
  an earlier turn stored.** That is so where a single subscript of the
  two is known to differ; where every dimension that runs is written as
  the stored one's; and where one dimension runs, by ones, from no
  earlier than the stored one does. Anything else wants a copy first,
  which is not written yet, and the statement is refused, as is one
  between two arrays that share storage by `EQUIVALENCE`.
- **Shapes are set against each other when translating**, where they
  can be: two sections with as many elements whatever a variable in
  their subscripts is, `B(I-1:I, I-2:I)` being two by three, are seen
  to have them, and two that differ by a known number are refused.
  What cannot be told is left to the program, which is right or wrong
  as it is with the reference compiler.
- **A logical `IF` that holds such a statement becomes a block**, since
  the loops are several statements. A label on the statement is on the
  first of what it became.
- **The largest and the smallest of a section, and where they stand**,
  `MAXVAL`, `MINVAL`, `MAXLOC` and `MINLOC`, are functions of the
  runtime, wherever an expression may stand. The section is given as
  FORTRAN 77 gives part of an array to a procedure: its first element,
  how many it has, and how many elements of the array lie from one to
  the next, which is the leading dimension for a row and below nothing
  for a section that runs backwards. So the call is written where the
  function stood, in a condition as well, and nothing is read
  beforehand. What the runtime gives where the language leaves a choice
  is what the reference compiler's gives, measured: the first of
  several; the place none and the least number of the type for a
  section of no elements; and a value that is no number passed over
  unless all are. They are taken of an array or a section with one
  dimension that runs, `MAXLOC` and `MINLOC` with the dimension given,
  which makes the place a single number.
- **A section in a list that is read or written** is the implied `DO`
  over its elements that FORTRAN 77 writes.
- **A temporary array is memory a statement takes and gives back.**
  Where a statement over arrays needs somewhere to keep values, a local
  array is made for it, declared with no upper bound as no local of a
  program is, which is an address and nothing else until the statement
  takes memory for it. The memory is a frame of the context's arena of
  frames, taken where the statement is and let go of after it. It is
  never the stack's, whatever the context chose: the stack gives
  nothing back before the method returns, and the statement may be in
  a loop. A statement that ends by a `STOP` leaves the frame to the
  call that ends, which lets go of every frame taken under it. Three
  statements no program writes say it to the rest of the translator:
  memory taken for a temporary array, given back, and the storage of
  one run of elements copied over another.
- **The copy that two sides which overlap want** is the first use of
  it: every value is worked out into a temporary array, and stored
  from there, so `S(2:5) = S(1:4)` gives what the language says and
  not what a loop from the first element would.
- **An array written out**, `(/ 1, N, 2*N /)`, is a temporary array
  given its values one after another. It may stand in an assignment
  over arrays and as an argument of a `CALL`.
- **What `TRANSFER` gives** is a temporary array with the storage of
  its source copied over it as it lies, no more than either has. Its
  mold says the type and nothing else. As an argument, the procedure
  has a copy, and what it stores there is gone when it returns: the
  reference compiler does the same, measured, where passing the source
  itself would have been less work. It is taken with its size given,
  of elements that lie together.
- **Not taken yet**, and refused by name: a statement over arrays that
  a labelled `DO` ends at; a section given to a function of the
  program's; an array as a subscript; text read from the array stored
  to; a whole array whose last dimension has no upper bound, which no
  statement can mean; the functions above over more than one dimension,
  of an expression of arrays, or with a mask; an expression of arrays
  in a list that is read or written; an array worked out as an argument
  of a function, or of a call with labels to return to; `TRANSFER` with
  no size, or of a single value; and text in a temporary array.

**Free form has a reader of its own, which gives what the reader of fixed
form gives.** A statement as a reader hands it on is its text, its label,
its line and its comments, and nothing of the columns it stood in: so the
form of Fortran 90 is one more way to make statements, and the lexer, the
parser and everything after them are the same for both.

- **Which reader reads a file is told by the file's name**, free for one
  that ends in `.f90`, `.f95`, `.f03`, `.f08`, `.f18` or `.f23` and fixed
  for any other, unless the entry of the settings that names the file
  says `"form": "free"` or `"fixed"`. A file that is included is read in
  the form of the file that includes it.
- **All of the form is read**: an ampersand at the end of a line that
  goes on, and at the start of the next where the statement is to go on
  from that character, which a name or a character constant cut in two
  needs; an exclamation mark before a comment; a semicolon between the
  statements of a line; a label before a statement.
- **Comments stay with their statement**, as in fixed form: those on
  lines of their own before it, those beside it, and those between its
  lines.
- **A line is read to its end, however long.** In this form the length
  of a line changes nothing of what it means, and the standard of 2023
  has lines of ten thousand characters; the reference compiler refuses
  one past 132 unless asked, which `VARIANCES.md` lists.
- **A blank does not yet count.** The lexer is that of fixed form, to
  which a blank outside a character constant is nothing. A program in
  free form reads the same with its blanks taken out, but for one that
  names a variable as a keyword and leans on the blank to tell the two.
- **A line for the C preprocessor is refused**, as before.

**A kind is written as the type it names, before the names of the unit
are gathered.** Fortran 90 says how wide a number is by a kind, a whole
number known when translating, where FORTRAN 77 has a type for each
width. So `REAL(WP)` is `DOUBLE PRECISION` where `WP` is eight, `0.5_WP`
is `0.5D0`, `REAL ( X, WP )` is `DBLE ( X )`, and `KIND ( 1.D0 )` is the
number eight: written so on the unit as it was parsed, and nothing after
that knows of kinds. They are of the language and not of the form, and
are taken in fixed form as well.

- **A kind is the bytes of one number**, as the reference compiler has
  it: four and eight for a real and for each part of a complex value,
  four for a whole number and a logical. A kind there is no type for,
  `REAL(16)` or `INTEGER(8)`, is refused.
- **What gives a kind**: a number; a named constant of the unit that
  was given one, by arithmetic too; `KIND` of a number as it is written
  or of a name declared before; `SELECTED_REAL_KIND`, which is four up
  to six digits and eight up to fifteen; and `SELECTED_INT_KIND`.
- **Where a kind may stand**: in parentheses after a type, with `KIND=`
  or without, in a declaration and before `FUNCTION`; after a number
  and an underscore; and as the last argument of `REAL`, `INT` and
  `CMPLX`, by its place or by `KIND=`, which is the one argument given
  by name that is taken.
- **A function of the language over constants is a constant**, as
  Fortran 90 has it, for those whose value here is the one a compiler
  works out: the conversions, rounding to a whole number, the square
  root, the absolute value and the largest and the smallest. With the
  functions that ask about a type, they are what the constants of a
  library say the limits of its numbers by, and those come out to the
  last bit as the reference compiler's do.

**A `SELECT CASE` is written as the block `IF` it stands for.** Each
`CASE` is a branch whose condition says that the value is one of the
case's, equal to a single value or within a run, and `CASE DEFAULT` is
the `ELSE`, wherever it stood: no value is of two cases, so the order of
the others changes nothing. It is of the language and not of the form,
and is taken in fixed form as well.

- **The parser hands it on as a block `IF` already**, with `SELECT
  CASE` and each `CASE` as the headers of the branches and an empty
  branch first, so nothing between the parser and the step that writes
  the conditions had to learn a new block. That step runs once the
  names of the unit are known, since how a value is compared depends on
  its type: a logical by `.EQV.`, the rest by `.EQ.`.
- **The value is worked out once**, into a variable made for it, unless
  it is a name or a number: a function that gives it is called once, as
  it is written once. Text has a length such a variable would have to
  be given, so it stays where it stands, and text that a function gives
  is refused.
- **Its label and its comments** are on the first statement of what it
  became, and each `CASE` keeps its own.
- **It is not the target language's own statement for choosing.** That
  statement takes only values known when compiling and no run with an
  end left out, and would be faster only where the cases are many;
  `PENDING.md` has it among what the translator could write more
  simply.

**A module of constants is a class of them, nested in its library's, and
a `USE` is the declaration of what it brings in.** A module is a program
unit that is never called: a place with a name that holds what other
units bring in by `USE`. Of what a module may hold, named constants are
taken, which is what a library says the limits of its numbers by;
`PENDING.md`, *Free form and modules: the design to build from*, has the
whole of the design and what is left of it.

- **The class.** A library has a static class `Modules`, and each module
  of it a static class there of the module's name, in a file of its
  own. A host reads a constant with no context:
  `Library.Modules.LIMITS.DHALF`. A number or a logical is a constant
  of the target language. What that language has no constant for is a
  value that is read and not written: a complex number a static field,
  and text a property that gives its bytes where they lie in the
  assembly, with the blanks of its declared length.
- **A `USE` is written as declarations, on the unit as it was parsed.**
  Each name it brings in becomes a named constant of the unit, under
  the name the `USE` gives it, with the value the module has for it,
  before kinds are written as types: a kind is often a constant of a
  module. With `ONLY` the names listed are brought in, and without it
  every name, those listed under their other names. Nothing after that
  knows of `USE`.
- **The constant of the unit is given by the module's own**, `const
  double half = Modules.LIMITS.DHALF;`, where the target language has a
  constant for its type. So the two stay one to whoever reads the code
  or asks an editor where a constant is used, and it costs nothing: the
  target language's compiler puts the value in. A complex value and
  text are written where they are used, as any constant of those types
  is.
- **Modules are looked into before the units that use them**, wherever
  the two stand among the files, and a module after those it uses. So
  every file is parsed first, and only then are names gathered. Two
  modules that use each other are refused.
- **A module shows what it brought in from another as its own**, as the
  language has it where nothing is said to be private.
- **The language's own module of kinds**, `ISO_FORTRAN_ENV`, is known
  to the translator and written nowhere: its kinds are the bytes of one
  number, as everywhere here.
- **Not taken yet**, and refused by name: a variable or a type of a
  module, and what says that a name is private.

**A module that has procedures is a class one of which is made with its
library, and its procedures are methods of that class.** The class stands
where the class of a module of constants does, nested in `Modules` of its
library's, with the constants in it as before; it is static no longer.

- **The library makes it and holds it.** The library's constructor makes
  one of each such module last, with itself, and has it in a field
  `_NAME` and a public property `NAME`: a host calls
  `library.NAME.PROCEDURE(...)`. The module's constructor is internal and
  copies what a procedure takes from its library, the context, the
  memory of what is kept, the input and output and the region of the
  arena, under the names a procedure of the library has them by. So a
  procedure of a module is written as any procedure is.
- **A procedure of a module is known by the module's name, a dot and its
  own**, everywhere the translator keeps procedures: the catalogue of its
  source, the calls a method makes, where each lies in the arena. No name
  of the language has a dot, so a library and a module of it may each
  have a procedure of one name, and a unit may call both, one under
  another name. Only what is written drops the module's name, since the
  class says it.
- **A call says how its procedure is reached**: one of the same class by
  its name; one of a module from the library through the field,
  `_NAME.`; one of the library from a module through the library it was
  made with, `_library.`; one of another module through both. What does
  the work of a procedure, past the entry that looks for the arena, is
  reached the same way, so a chain of calls through modules opens the
  arena once.
- **The modules of a library share its region of the arena**, and its
  state: where the buffers of each procedure lie is worked out over the
  library and its modules as one, from who calls whom.
- **A `USE` brings a procedure in as it does a constant**: it is declared
  as a procedure of another unit, a function with its type, and with
  where it is from. `ONLY`, another name by `=>`, and a module that shows
  what it took from another all hold for it.
- **A procedure sees its module**: the constants of the module and the
  procedures beside it, without a `USE`, but for a name it declares
  itself. How each procedure of a module is called is found first, from
  its heading and its declarations, so that each sees the others whatever
  their order.
- **Each procedure is a file of its own**, `Modules.NAME.PROCEDURE.g.cs`,
  beside the module's.
- **Refused by name for now**: a function of a module that gives text, a
  common block named in a procedure of a module, a procedure of a module
  passed as an argument or one passed from within a module.

**A name that stands for several procedures is written, at each
reference, as the one the arguments suit.** A module gives the name in an
`INTERFACE` block that lists procedures of its own by `MODULE PROCEDURE`.
Which is meant is settled when translating, so what is written is a call
of one procedure, and nothing is chosen as the program runs.

- **The block is one statement of the module**, gathered as it is read:
  the name, and the procedures listed. Each is to be a procedure the
  module has, and all functions or all subroutines.
- **A `USE` brings the name in with its procedures**, each under a name
  no program can write, and the name itself as a list of those. `ONLY`,
  another name by `=>`, and a module that shows what it took hold for it
  as for a procedure. A procedure of the module sees the name without a
  `USE`.
- **A procedure suits** where it takes as many arguments as are given
  and each is of the type and of the number of dimensions it declares:
  an array given whole has its dimensions, anything else none. The
  language sees to it that at most one suits; none, or more than one, is
  an error that names the reference.
- **It is done before anything else asks for types**, as a pass over the
  parsed unit like those for `SELECT CASE` and for statements over
  arrays, and from the arguments outwards, since a reference may stand
  among the arguments of another.
- **The name is in what is written too, for a host.** The module's class
  has a method of the name for each of its own procedures the name stands
  for, which passes on to that procedure; C# tells them apart by the
  types of the parameters. Translated code never calls them. Two
  procedures the language tells apart may be written with parameters of
  the same types, since an array and one value are both an address and a
  logical is kept as an integer: neither is then given the name, a
  comment says so, and each is called by its own. A name a module took
  from another has its methods in that module's class only.
- **Refused by name for now**: a block without a name, a block outside a
  module, anything in a block but `MODULE PROCEDURE`, an argument given
  under a name, and the name used without arguments.

**A procedure inside another that uses nothing of it is written as a
procedure beside it.** A unit may hold procedures of its own after
`CONTAINS`, which only it can call. One that names no variable and no
constant of the unit needs nothing from it as the program runs, so it is
taken out before the unit is looked into, and from there on is a program
unit like any other, in the class the unit is in.

- **Its name is the unit's, `_inner_`, and its own**, as
  `SISNAN_inner_SLAISNAN`: no program can write that, since a name is
  read in capitals, so it meets no procedure of the program, and two
  units may each hold a procedure of one name. The unit, and the
  procedures beside it, have their references to it written under that
  name and are told of it as of a procedure of another unit.
- **It keeps what it saw of the unit that costs nothing to keep**: what
  the unit brings in by `USE`, and how the unit types a name that is not
  declared, unless it says that itself. A function given no type keeps
  the one its first letter gave it, in so many words, whatever its new
  name begins with. In a module it sees the module as the unit does.
- **A name may so come in more than once**, by the procedure's own `USE`
  and by the unit's; it is declared the first time. The same holds for
  one name shown by two modules a unit uses.
- **One that names a variable, a constant or a statement function of the
  unit is refused**, by the name it uses: that is a variable two
  procedures share while both run, which nothing here has yet. So is a
  name it does not declare that the unit has, which the language makes
  the unit's.
- **Refused besides**: one that gives text, and one in a main program
  that has no name.
- **The kind in the heading of a function may be a constant the function
  brings in or declares**, as in `real(wp) function f ( x )` with the
  `USE` below it: the statements of a unit are read for kinds before its
  heading is.

**The conditions of the C preprocessor say which lines of a file are
read.** A library holds several builds in one file by them, with threads
and without, with one way of asking whether a number is one and with
another. `#if`, `#ifdef`, `#ifndef`, `#elif`, `#else` and `#endif` are
taken, in both forms of source, before a reader makes statements of the
lines: a line the conditions drop is not read at all, and a line of the
preprocessor itself never is. Lines keep their numbers.

- **The names are a translation's to define**, in `"definitions"` of a
  source of its settings, each with the whole number it is. None is
  defined unless said, which keeps what a file has for a build that
  defines nothing: of the largest library, the lines for one thread.
- **A condition is of whole numbers**, as the preprocessor has it: a
  name is the number it is defined as and nothing where it is not,
  `defined ( NAME )` is one or nothing, and the operators are those for
  comparing and for joining.
- **Only the conditions are taken.** A name is not replaced in the
  lines kept, and a line that defines, includes or asks anything else
  of the preprocessor is refused where it is kept, and not read where
  it is dropped.
- **Whatever the file is called.** The reference compiler runs the
  preprocessor for a file whose name says so, a capital letter in what
  follows the dot, or when asked. A line that begins with `#` is
  nothing in the language, so reading it as the preprocessor does
  changes no program.

What the next language has beyond these is in `PENDING.md`, *Free form
and modules: the design to build from*.

**A `FORMAT` statement is its text, given to the statement that names its
label.** `WRITE (6, 100) X` with `100 FORMAT ( F10.5 )` is written as
`WRITE (6, '( F10.5 )') X` would be: the runtime is handed the format as
characters and reads it there, so a format in a statement of its own and
one in a character constant are one thing to it. The `FORMAT` statement
leaves no statement behind, and its label is no place a jump can go.

- **It is told from its text, before the lexer reads it.** What stands
  in a format is not made of the language's tokens: after a count and an
  `H` any character may follow, a blank counts there, and an apostrophe
  need not have a partner. The statement is one where its text is
  `FORMAT`, a list in parentheses and nothing more; `FORMAT ( 2 ) = 5`,
  an element of an array of that name, has something after its
  parenthesis and stays an assignment.
- **The text is kept as written**, blanks and all, for the same reason.
- **Text between quotation marks** is taken as text between apostrophes
  is. FORTRAN 77 has apostrophes alone; every compiler takes both, and
  the validation suite in the form it is distributed in today has
  little else.

**An input or output statement is calls on the program's `FortranIOContext`.**
The translated code knows a file as FORTRAN does, by a name when it opens
it and by a unit number afterwards; what is behind a unit is the runtime's
alone. `OPEN`, `CLOSE`, `INQUIRE` and `REWIND` are one call each, with the
specifiers the statement gives passed by name and the rest left out. A
`READ` or `WRITE` is a call that begins it, one for each item of its list,
and one that ends it, so that an implied loop in the list is an ordinary
loop around the item's call. Each statement gives a status. It is stored
where `IOSTAT` says, and where the statement has none it goes to `Require`,
which throws for anything but zero: FORTRAN ends the program there, and a
library must not.

**A statement that names a unit or a file says which program unit it is
in.** For every program unit the translator emits a class, which holds
the one instance there is of it, and the statement's call passes that
instance first: `OPEN`, `CLOSE`, `INQUIRE`, `REWIND`, `BACKSPACE`, and
the call that begins a `READ` or a `WRITE`.

    public static partial class ProgramUnits
    {
        public sealed class RECS : FortranProgramUnit { public static readonly RECS Value = new(); private RECS() { } }
    }
    ...
    ios = _io.Open(ProgramUnits.RECS.Value, unit, file: new(name, name_len));

The runtime notes it, `FortranIOContext.CurrentProgramUnit`, and reads it
nowhere, since it is to serve any program. It is for whoever the
statement reaches outside the runtime, a host's file or its log:

- **An `OPEN` that fails with `IOSTAT` throws nothing**, so there is no
  stack to say where it was.
- **A scratch file has no name**, and what tells two apart is who opened
  each.
- **Who reads a file is often not who opened it**, so the call that
  begins a transfer says it again.

What the class is, and what was left out:

- **The instance is the description.** It is a `FortranProgramUnit`, and
  says its name and its library of itself, so nothing is looked up to
  learn what a statement passed, and the compiler refuses anything that
  is no program unit. What more comes to be said of a unit is a member
  of the class, and no call changes for it.
- **It is made when its class is first used**, by the class, and never
  again: a unit no statement of which is reached makes none, and no
  method gives all of a library's their values at once.
- **Every program unit has a class**, whether or not it reads or writes,
  and they are public, nested in the library's class under
  `ProgramUnits`. A host names a program unit by it,
  `Library.ProgramUnits.RECS.Value`, which the compiler checks and which
  stops compiling when a later version of a library has no such unit,
  where a name in a string would go on comparing unequal. Were only the
  units that read or write to have one, a `WRITE` added to a unit would
  add a public type, and one taken out would take a type away, which is a
  break to whoever named it.
- **It is named as the method the unit's own heading became**, so it is
  what a stack trace shows, also where a translation's settings name
  methods otherwise than FORTRAN does. It cannot be nested in the
  library's class directly, where the method has that name. A unit with
  `ENTRY` statements has one, and so has a unit written for several
  platforms, in the file of the methods that choose between its variants.
- **`FortranLibraryInfo.ProgramUnits` lists a library's**, by looking at what
  is nested in its class, so nothing is searched.
- **It says nothing of which program is running.** The instance is the
  same for every context; the context is known to the runtime already,
  since the call is made on the context's own `FortranIOContext`.
- **No call for an item and none that ends a statement carries it**, and
  no statement on a character variable, which reaches no file.
- **No line of the source.** A line in the emitted calls would change
  every file that opens something whenever the source above it moved,
  and a debugger has it.
- **Not the stack.** A frame gives the method and never the instance,
  costs some tens of microseconds, names the caller where a small unit
  was inlined, and may have no names in a program compiled ahead of time.
- **Not the platform's own description of a method.** A unit with `ENTRY`
  statements is several methods, the description cannot hold what is
  FORTRAN's, and it lets its holder call the method.

**It costs a read nothing that can be measured.** `ProgramUnitBenchmarks`
reads a record of 1024 bytes whole from a file in memory, the
shortest path a read has, 60 to 160 ns on the machine it was run on. The
runtime has no read without the program unit to set against it, so the
same work is done once more: the store alone gave a ratio of 1.00 to
1.04, and a whole further call that stores 1.05 to 1.07. A record read
from disk was measured at some 15 µs.

**How a call is told was measured five ways**, in
`ProgramUnitPassingBenchmarks`, each against an object held in a static
field of the calling class, which is the least a call can be given:

| The call is given | Ratio | |
|---|---|---|
| the instance a class of the unit's own holds | 1.06 to 1.09 | slower, under a nanosecond a statement |
| the type of such a class, as an argument | 0.98 to 1.00 | same |
| the type as its type argument | 1.52 to 1.67 | slower, some 3 to 8 ns a statement |
| the type as the type argument of a method written into its caller, which passes it on as an argument | 0.98 to 0.99 | same |

- **The instance is read from another class's field on each call**, in
  code compiled once and without tiers, as the benchmarks' is: the
  class may not have been used yet when the caller is compiled. Compiled
  in tiers, which is the default, the field of a class already used is a
  constant; that was not measured.
- **A method with a type argument is compiled once for every class it
  may be given**, so that thousands of classes do not make thousands of
  copies of it. In that one copy the type is not known, and is looked up
  on each call from what the caller hands over unseen. That the class is
  sealed, and that the call is to no virtual method, change nothing:
  both are about which method is called, and the cost is inside it.
- **A struct for the class would be compiled for each by itself**, with
  its type a constant in each copy and nothing looked up: one copy of
  every one of the twelve calls for every program unit, which is the
  greater cost by far.
- **A method small enough to be written into its caller loses nothing**,
  since the caller knows the type: the last row. It costs twelve more
  methods, and the lookup wherever code is not optimized, a build for
  debugging and a method's first calls.

**A class that holds its own instance was taken from nine ways to hold
what a unit is.** The first built was an object for each unit that reads
or writes, in a static field of the library's class. Each way was
measured in a program of 3000 units written out by a script, built by
itself beside one with none, and run in a process of its own several
times; the figures are what a way adds, the least of five or seven runs
on a machine that is not steady:

| For 3000 units | The file, a unit | The managed heap | The process's own memory | First use of all |
|---|--:|--:|--:|--:|
| an object each, in a static field of the library's class | 49 bytes | 150 KB, at once | 13.7 MB, at once | some 75 ms, at once |
| a nested class each, holding such an object | 89 | 145 KB | 0.7 MB | 380 ms |
| a class each, holding its own instance | 91 | 120 KB | 0.4 MB | 950 ms |
| a type with a type argument each, holding an object | 126 to 146 | 240 KB | 0.9 MB | up to 1 s |
| one array, from the names each by `nameof` | 33 | 120 KB, at once | 6 to 10 MB, at once | not measured |
| one array, from the names as one run of bytes | 16 | 216 KB, at once | 0.8 MB, at once | 100 ms |
| an empty static class each, by its type | 27 | none | 0.2 MB | 20 ms |
| a sealed class with an interface, by its type | 53 | none | 0.2 MB | 140 ms |
| the same, as the call's type argument | 53 | 95 KB | 0.4 MB | 180 ms |

- **What gives thousands of fields their values is one method**, and
  compiling it took the 13.7 MB, which is not given back and is the same
  whether one unit is used or all. An array filled from a list of names
  is the same method made shorter.
- **A struct in place of the object changes none of it:** the objects are
  the 150 KB, and the method is the megabytes.
- **A class that makes its own instance has a method of its own**, small,
  and run when the class is first used: no megabytes, 40 bytes of heap
  for a unit that is used, and 0.2 to 0.3 ms for its first use on this
  machine, which is the most any way costs there.
- **A class that is only named makes nothing**, and is the least in every
  column. It is passed as a type, which the compiler does not tell from
  any other type, and what it says is read by looking the type up.
- **What a statement costs differed between the ways by less than runs
  of one of them differed**, in that program; the benchmark above is what
  tells them apart.

The class that holds its own instance is taken for what the instance is:
a value of the runtime's own type, checked where it is passed, that says
what it is with nothing looked up and can come to say more. It is paid
for at a unit's first use, once, and by under a nanosecond a statement
where code is compiled without tiers. At the 141 units of the reference
sources that read or write, no way differed from another by anything that
showed. `TODO.md` has the entry for looking at the first use again where
a library has thousands of them.

**The status values are the reference compiler's.** The sources test only
whether a status is zero, negative or positive, but they print the number
in their messages, so the runtime gives the number the reference compiler
gives for the same failure, each one measured: the operating system's for a
file that is missing or already there, and the compiler library's own from
5001 on. A statement that does not fit how its unit was opened gives one
of two: 5001 where it has what the unit cannot take, a format or none, or
a record number, and 5003 where it lacks the record number direct access
needs. A statement on a unit that has no file gives 5005, whichever
statement it is.

**Where the runtime behaves otherwise than the reference compiler, it is on
purpose and it is written down.** [`VARIANCES.md`](VARIANCES.md) lists every
such place, with what the reference compiler does, what the runtime does
and why; a new one is added there in the change that makes it.

**The call that begins a transfer is named for whether it has a format,
and takes its record by name.** A `READ` or a `WRITE` has a format or
none, and names its record by `REC` or does not, and the translator sees
both in the statement. So there are two names, `ReadFormatted` and
`ReadUnformatted`, and `WriteFormatted` and `WriteUnformatted` beside
them, and the record is an argument given by name:
`ReadUnformatted(unit, u, record: n)`. A statement without `REC` is then
the same call without that argument, and no third and fourth name. All
four are built; the reference sources use two, formatted without a record
and unformatted with one.

**An unformatted item says in what size its bytes would be turned
round.** The call for an item gives an address and a count of bytes, by
which an array of four 8-byte values and one of eight 4-byte values are
alike. A file written on a machine of the other byte order is read by
turning each value round, so the call says a third thing, which the
translator knows from the item's type: 1 for `CHARACTER`, which is left
as it is, and the size of an element for a number. It was passed before
the runtime read it, so that such a file could be served without a
translation being made again; *An unformatted file of the other byte
order is read and written*, below, has what reads it.

**What that costs was measured between two builds of the runtime**, the
one before and the one with it, each with a small program of its own in
one process, in pairs as the benchmarks are, and with the build before
set against a second copy of itself for what a pair shows of nothing:

| A statement that reads, from a file in memory | With it, over before | Before, over before |
|---|---|---|
| a record whole, 1024 bytes | 0.95, 0.98, 1.03 | 0.89, 0.99, 1.02 |
| a record as eight items of 8 bytes | 1.07, 1.11, 1.13 | 0.98, 1.04, 1.05 |

A record read whole is no slower. One taken apart into eight items is
some 5% slower than the copies differ by, which over eight items and a
statement of 150 to 400 ns is about a nanosecond an item. That is paid
for a file being served without a translation made again, and is small
beside a record read from disk, measured at some 15 µs. The two programs
and what paired them were written for this and are kept nowhere; the
benchmark tool has no way yet to set one build against another.

**A record read by number is one read from the file.** Direct access
divides a file into records of the length `OPEN` gives, and a statement
names its record. Reading fetches the record once, into a buffer the
instance keeps, and copies each item out; an item that is the whole record
is read straight to where it goes. Writing puts the items together in the
buffer, zeros where they do not fill it, and writes the record when the
statement ends, so a statement that fails writes nothing. Bytes are copied
as they are, in the machine's order. What the unit of `RECL` is the
language leaves to the compiler: bytes here by default, as in the reference
compiler, and a property of `FortranIOContext` for the compilers that count words.

**A record in sequence has its length before it and after it.** A unit
opened unformatted and not for direct access holds records of any length,
one after another, and FORTRAN leaves how they are told apart to the
compiler. The reference compiler writes a signed count of 4 bytes, the
record, and the count again, in the machine's byte order, and the
compilers in use beside it write the same, so that is what the runtime
writes and reads. An empty record is two zeros, and the file ends where it
ends.

- **The runtime puts the counts on and takes them off**, between the
  statement and the file. A file sees bytes at an offset as for any other
  access, so every file serves records in sequence, a host's own among
  them.
- **Writing puts the items together in the context's buffer**, which
  grows with them, the count before and after, and all of it goes to the
  file by one call when the statement ends. The record is then the last
  of the file, as with text: what the file held after it is cut off when
  the unit is next rewound, backspaced or closed, and a read before that
  finds the end.
- **Reading takes the count first**, and the unit is after the record
  from then on, whatever the items take. The record is fetched when the
  first item asks, once, and an item that is the whole record is read
  straight to where it goes. What the items leave is passed over, so a
  statement with no item skips a record, and an item past the record's
  end fails the statement with the next record still next.
- **`BACKSPACE` steps back by the count after the record**, which is what
  that count is for. Read forwards it is passed over unread, as the
  reference compiler passes it.
- **A file that is not laid out so is refused** with the reference
  compiler's numbers: 5009 where the file ends inside a count, 5017 where
  it ends inside a record.

The bytes written and the status of each statement are checked against
the reference compiler's for the same program, a file of its writing
among the tests. [`VARIANCES.md`](VARIANCES.md) has the two places it is
not followed.

`SequentialRecordBenchmarks` sets a record of 64 bytes in sequence
against the same record by number, each two items, in a file in memory,
three runs:

| A run of 64 records | In sequence, over by number | By number again, over by number |
|---|---|---|
| read | 1.30, 1.29, 1.36 | 1.00, 1.00, 1.00 |
| written | 0.85, 0.88, 0.88 | |

A read in sequence calls the file twice, for the count and for the
record, where one by number calls it once, and that is the third it is
slower by, some 45 ns. A write is faster, since a record by number is
cleared to its length first. A record by number goes through the same
calls for its items as before, changed in two places: where a record ends
is read from the context and no longer from the unit, and what `Put` does
for an item that does not fit is a method apart. What that did to it was
not measured, the benchmark tool having no way to set one build against
another.

**A file name goes to the provider a rule names, and a stream can be
given a name.** What a name stands for is asked in two places, the
context's own first.

- **A `FortranIO` of the context's own**, `FortranIOContext.Local`,
  where its host gave it one: what its rules take is its, and the rest
  is left to the next. It is how a host names a stream or bytes for one
  context alone, mounted in a provider of that `FortranIO`'s. A context
  once kept such names itself, `Register`, outside everything a
  `FortranIO` decides: no rule took such a file, and it was not held,
  counted, synchronized or listed. That is gone, since the one way does
  all of it.
- **The context's `FortranIO`**, whose rules say which of its providers
  gives the file and how it is treated. That provider answers everything
  about the file: whether it exists, under what name it is the same file
  as another, opening it and deleting it.

`FortranIO` is the shared half of a program's input and output, as
`FortranIOContext` is one context's. A host makes one and may give it to
several contexts, which then find the same files under the same names.
Every context is given one, to its constructor, and none makes its own:
whoever made a `FortranIO` disposes it, after the contexts it gave it
to. What it holds and how a request finds its way:

- **Left as made it has one provider, `DiskFileProvider`:** a name is a
  path on disk, opened through the operating system's own handle and read
  and written a record at a time with no buffer in between; a file that
  may only be read is opened for reading.
- **`MemoryFileProvider` keeps every file in memory:** a program that
  writes files and reads them back finds each as it left it, and nothing
  reaches the disk. Contexts given one `FortranIO` that holds it share
  its files, and a context given a `FortranIO` of its own has files no
  other sees. A file there is blocks of the heap and may be of any
  length: *A file kept in memory is blocks of the heap, and is never
  moved*, below. A host mounts memory of its own there under a name,
  which a program reads and does not change: *A file a host mounts is
  the host's*, below.
- **A provider has a name, and a rule names the provider it means.** The
  name is the provider's type's unless it says another, `Name`, and is
  one of a kind among a `FortranIO`'s providers. A provider is never asked
  whether a file is its own: what it is asked about, it answers.
- **One provider may be the default**, and takes every file no rule
  gives to another: the one `DefaultProvider` names. Where it names
  none there is none, and every rule names its provider; which provider
  was given first says nothing, so the providers are in no order. A
  `FortranIO` given no providers makes one of the disk's files, which is
  then the default, there being no other.
- **One gives the units a program starts with**, the screen and the
  keyboard: the one `ConsoleProvider` names, or the one named
  `ConsoleFileProvider`. No rule takes those units, and where there is no
  such provider what a program writes to them goes nowhere unless its
  context is given a writer.
- **A file is routed once.** A unit keeps the provider that opened its
  file and how the file was treated, and a `CLOSE` that deletes goes to
  that one as it was, whatever the rules would say of the `CLOSE`.
- **Two names are one file when one provider says so**, which for the
  disk is the full path, compared without regard to case where the file
  system has none. Names of two providers are never compared.
- **Where there is no provider for a request**, none given or none but
  the console's, an `OPEN` fails with status 2, as for a file that is not
  there, and an `INQUIRE` says the file does not exist.
- **A `FortranIO` is as it was made.** Its providers, its rules and its
  options are given once, to its one constructor, and what does not fit
  is refused then and not at the first `OPEN` hours into a run: two
  providers of one name, a name of a provider or a condition that is not
  there. It is then safe to share between contexts on several threads
  with nothing to guard. A provider is asked by several contexts at
  once: `DiskFileProvider` keeps the snapshots that units are connected
  to under a lock, and `MemoryFileProvider` guards which files there are,
  and what one holds may be read while another context writes it.

**A provider is handed one request, by reference.** `FortranFileRequest`
says which file and who asks:

| It says | From |
|---|---|
| the context's input and output, and through it the context | the context the statement runs for |
| the program unit | the statement's call |
| the unit number | the statement; none for an `INQUIRE` by file |
| the file's name | the statement, without trailing blanks; empty for a scratch file |
| status, access, form and the bytes in a record | what an `OPEN` said |
| how characters are held in bytes | one value today |
| which of the units a program starts with it is for | the unit, for the screen and keyboard; none for a file |

- **It is a value passed by reference**, so an `OPEN` allocates nothing
  for it, and a provider that passes a changed one on to another changes
  it with a `with` expression.
- **The runtime reads none of it back** and decides nothing by it.
- **The status is FORTRAN's own**, with a scratch file among its values,
  so a provider has one way to open and no second one for a file with no
  name.
- **One member says one thing today.** Later standards let an `OPEN`
  name an encoding. It is in the request now so that a provider written
  now is asked the same way then.

**A context has a name, and what else its host gives it.** A program unit
is the same for every context, so which program is running is the
context's to say. `FortranContextOptions` takes a `Name` and `Properties`,
objects of the host's own under names of its choosing; the context takes
a copy of both when it is made and gives them back to be read and not
changed. The runtime reads neither. A provider reaches them through the
request.

**What a provider gives is one opening's own.** A `FortranFile` is bytes
read and written at a position, and a provider gives a new one for each
`OPEN`, also where the bytes behind two are the same, so that a file can
keep what its request said. It is called once for a record that is
unformatted and once for a block read or a line written that is
formatted, and never for an item. Two members go beyond bytes at a
position:

- **`Flush` hands on what a file still holds**, and does nothing in a
  file that holds nothing back, which is every one the runtime has but a
  stream's. `FortranIOContext.Flush()` calls it for every connected
  unit; it is a host's to call between two calls into a program, since
  FORTRAN 77 has no statement for it.
- **`CanSeek` says whether positions mean anything to the file.** A file
  that cannot seek takes bytes in the order they come: *The screen and
  the keyboard are files that cannot seek*, below.

**A provider is extended by wrapping it**, since those of the runtime are
sealed. Two classes hand everything on to what they wrap, and a host
derives from one and overrides what it wants done before or after:

- **`DelegatingFortranFileProvider` wraps a provider**: an `OPEN` logged,
  a name changed, some requests refused.
- **`DelegatingFortranFile` wraps a file**, which a wrapping provider puts
  around what the other opened: the bytes of every record counted, or
  checked. It adds a call for a record or a block, never for an item.
- **A wrapped provider and the bare one are two to the runtime**, which
  takes two names for one file only where the same provider opened both.
  A host gives a `FortranIO` the one it means.

**How a file is treated is said once, by the `FortranIO`'s options and
rules.** `FortranIOOptions` says which provider is the default, how a
file is read, what may be done to it, how long it is kept, a buffer, and
the rules that say otherwise for some files. It holds nothing but text,
numbers and names of values, so that a host's settings bind to it as
they stand:

    "FortranIO": {
      "MemoryMode": "Snapshot",
      "Rules": [
        { "Path": "data/**", "MemoryMode": "Mapped", "Access": "CopyOnWrite", "MemoryRetention": "UntilCleared" },
        { "Status": "Scratch", "Provider": "MemoryFileProvider" },
        { "Condition": "LoaderOnly", "Access": "Read" }
      ]
    }

- **A rule says which files by what can be written down**: a pattern of
  the name, the status, the program unit's name, the unit number, the
  access method and the form. Each is left out or has to hold, so a rule
  that says none takes every file.
- **A pattern has `*` within a folder's name, `**` for any number of
  folders and `?` for one character**, and `/` and `\` are one. One from
  the root is matched against the name made full, so that a file is
  taken however a program spells its path; any other against the name as
  given. Case counts as it does to the file system of the machine. The
  matching is the runtime's own few lines and refers to no package.
- **What cannot be written down has a name**: a rule's `Condition` names
  a function of the request a host gives the `FortranIO` in code, under
  that name. So a settings file still holds every rule, and nothing a
  function could decide is lost.
- **A rule then says how its files are treated**: the provider, where it
  is not the default, how a file is read, what may be done to it, how
  long it is kept, a buffer, and the order of the bytes of its numbers.
  What it leaves out is as the options say, so a rule says only what is
  different.
- **The first rule that takes a file decides**, and the options where
  none does. A file is treated as it was when it was opened.
- **An `INQUIRE` by file says nothing but the name**, so a rule that asks
  for a status, an access method, a form or a unit does not take it, and
  it goes where the other rules send it. A rule that sends files to
  another provider by what only an `OPEN` says sends an `INQUIRE` of the
  same file elsewhere.
- **Who opens a file is often not who the host has in mind:** in the
  reference sources a few routines open nearly every file for all the
  others. A condition on the library or on the context tells more than
  the program unit.
- **The byte order of the options is the last asked, and a rule's the
  first.** A rule's says what the file holds, before what an `OPEN` or the
  context says; the options' is for every context that says none, after
  both, as it was on `FortranIO` before there were options.

**A context has a tag, and a rule may say which tags it is for.** Contexts
given one `FortranIO` are treated as groups so, and still share what is
held of a large file between them, where a `FortranIO` for each group
would hold it once for each.

- **A context's tag is given when it is made**, `FortranContextOptions.Tag`,
  and a rule's `Tags` are those of the contexts it takes. A rule with
  none takes every context, tagged or not; one with some never takes a
  context with none.
- **The rules of a tag are found once**, the first time a context of it
  opens a file, and an `OPEN` goes through those alone: what a tag costs
  an `OPEN` is finding them again by the tag, one lookup, and a context
  with none costs nothing.
- **A request says the tag, and so does a file's closing**, through the
  context's input and output, for a condition or a handler to use.

**A file is held for the rule that took it.** Two rules that take one
file hold it each on its own, as each says: one as a snapshot and one
mapped, or each kept from changes. A file changed in memory alone is
then its rule's: two groups kept from changes by two rules each have
their own copy, and the contexts of one rule share one. A file a program
made, or deleted, is so for the contexts of its rule, and as it is
where it is for the rest. What two rules' holdings of one file do to it
is the system's to order, as for any two handles on one file. Who has a
file is still counted once for the file, whatever rule took it, so
`Share` holds across rules.

**A disk file may be given a buffer, and is given none unless asked.**
`BufferSize`, in the options or a rule, opens a file read from the disk
with nothing held in memory as a buffered stream in place of the bare
handle. The runtime keeps no buffer of its own, since one is safe only
for a file nothing else has open, which a host knows and the runtime
does not; which files get one is the rules'. `DiskBufferBenchmarks`, on
real files, three runs each:

| | Ratio to no buffer | A call without, with |
|---|---|---|
| a line of 40 characters written in sequence | 0.13 | 4 to 11 µs, 0.5 to 1.3 µs |
| a record of 1024 bytes read by number, the file within the buffer | 0.03 | 6 to 8 µs, 0.2 to 0.25 µs |

- **The lines are the least a buffer gives**, since the benchmark hands
  the buffer on once for every 64 of them. **The records are the most**,
  eight of them in a buffer that holds them all; a file larger than its
  buffer, read here and there, fills the buffer again at each read.
- **What it costs is what a buffer is.** What is written reaches the file
  when the buffer fills, when the unit is closed and at
  `FortranIOContext.Flush()`: until then no other program sees it, and a
  program that stops without closing loses it. Each opening has a buffer
  of its own, so a file must not be open twice while one of the two
  writes it. What is read is as the file was when the buffer was filled.
- **A stream is moved only where it does not stand already.** A buffered
  stream writes out what it holds whenever it is moved, to where it
  stands as well, so `StreamFile` asks where the stream is before it
  moves it; with a move for every record the lines above were no faster
  with a buffer than without, 1.02 to 1.05. It no longer asks a stream
  for its length before reading either, which for a file is a call to
  the system: a stream at its end reads nothing. With that call the
  records above were at 0.84.

**A file on disk may be held in memory while it is read, as a snapshot
or mapped.** A record read from disk is a call to the system, several
microseconds; from memory it is a copy. What a file is to have in memory
is its `MemoryMode`, a `FortranFileMemoryMode`, in the options or a rule:

    new FortranFileRule { Path = "*.dat", MemoryMode = FortranFileMemoryMode.Snapshot }

- **`None`, which it is unless set, is nothing held by the provider**:
  each record is a call to the system, or goes through the file's
  buffer. The operating system keeps what it reads of any file in a cache
  of its own whatever this says, which is not what is named here.
- **`Snapshot` is a copy of the whole file, taken once.** The file is
  read into a block of its size from the `FortranIO`'s `Heap`, the
  system's unless given, aligned to a page, and closed. After that
  nothing is read from disk and every read takes the same time, which
  suits a program that uses most of a file. Contexts that open the file
  through one `FortranIO` get one snapshot between them, counted, and
  given back when the last unit is closed. What is done to the file on
  disk meanwhile is not seen through it.
- **`Mapped` has the operating system map the file**, which reads a page
  when it is first touched and shares the pages with every program that
  maps the file. Opening costs nothing by the file's size, which suits a
  large file a program uses a part of. The file stays open, shared as a
  file on disk is, and must not be made shorter by anyone meanwhile: on
  some systems a read of a page that is no longer there stops the
  process, where a read from disk would have failed a statement.
- **Either is for a file that is there already**, asked for as old or
  with no status. A file that is made, replaced or scratch is on the
  disk whatever the rules say.
- **How a file is read is all this says.** What a program may do to the
  file is another setting, below, and a file held in memory does what
  one on the disk does, only faster.
- **One that is only read is a `MemoryRegionFile`**, which is the
  contract of memory taken for a file: an address, a length, whether it may be written, and
  an owner that keeps the memory there and is disposed with the file. A
  host makes one of memory of its own the same way. It keeps no position,
  so a region that is only read serves any number of contexts on any
  threads, each with a file of its own over it, and it keeps its length:
  a write past its end is refused.
- **Neither has a limit of two gigabytes**: the region's length and a
  read's offset are `long`, and a snapshot is read a gigabyte at a call.

`DiskMemoryBenchmarks` reads and writes records of 1024 bytes by number,
on the disk, in a snapshot and in a file mapped, three runs. Read, either
took 0.02 of the time a read from disk took, each run: 60 to 180 ns a
record against 3 to 8 µs. Written, either took 0.03 to 0.04 of a write to
disk. What opening costs, a whole read for the one and nothing for the
other, is not in those figures, nor what writing a file back costs when
it is flushed, nor a file larger than the machine's memory, which only a
mapping can hold.

**What a program may do to a file on disk is a setting of its own.**
`MemoryMode` says how a file is read. `Access`, a `FortranFileAccess`,
says what a program may do to it, and the two are chosen apart:

| | `ReadWrite`, unless set | `Read` | `CopyOnWrite` |
|---|---|---|---|
| `None` | the disk, a call to the system for a record | the disk; a write fails with 13 | the disk until the first write, then a snapshot taken then |
| `Snapshot` | memory, written back when the file is flushed and when a unit on it is closed | memory, one copy for every context; a write fails with 13 | memory, and never written back |
| `Mapped` | memory the system shares with the disk and writes when it will, and at once when the file is flushed | mapped to be read; a write fails with 13 | mapped to be read until the first write, then mapped as the program's own |

- **A program reads and writes unless a host says otherwise.** FORTRAN
  77 has no file that is only read, so `OPEN` cannot say it and the
  runtime does not assume it: a snapshot and a mapped file are written
  as a file on the disk is.
- **`Read` is a host's to say**, for files a program is not to change.
  A write then fails with 13, and so does making a file, replacing one,
  a scratch file, and a `CLOSE` that deletes; a file that is to be there
  and is not fails with 2, as it does anywhere.
- **Every unit on a file has the one copy of it**, of whichever context,
  so each reads what another wrote, and it is written back once. It is
  kept while a unit is connected and gone with the last.
- **What is written to a snapshot is in memory until it is written
  back**, and lost if the program stops before: that is what such a file
  is, as a buffer is. It is written back when the file is flushed,
  `FortranIOContext.Flush` or the program's own `CALL FLUSH`, and when a
  unit on it is closed, the megabytes of it that were written and no
  others.
- **A mapped file begins as one to read**, and is mapped anew, to be
  written, at the first write. One that may be written is counted
  against what the system can promise from the first, on some systems,
  written or not, and a file a program only reads is spared that. The
  mapping it leaves is kept until the last unit is closed, since another
  unit may be in the middle of it; both are of the same file, so what is
  written through either is the file's.
- **Either grows by blocks of the heap behind it.** A snapshot and a
  mapping are of a fixed length. What a program writes past that length
  goes to a `SegmentedMemory` behind it, and a read or a write is sent
  to the one or the other by its position. Nothing is moved to make
  room, so a read takes no lock, as with a file kept in memory. What is
  behind is written to the end of the file on the disk when the file is
  flushed, and stays in memory besides until the last unit is closed.
- **A file is made shorter by a length kept beside it**, as text written
  in sequence cuts its file off. The file on the disk is given that
  length when it is written back; one that is mapped when the mapping is
  gone, since some systems refuse it before.
- **Where the file on the disk may only be read**, a write to it mapped
  fails with 13, there being no mapping to write; a snapshot takes the
  write, and the `CLOSE` or the flush that would write it back fails
  with 13.

Reading a file that may be written took 1.03, 1.10 and 1.04 of reading a
snapshot that may only be read, three runs, and a file mapped 0.95, 1.11
and 1.04, against a control of 1.00: some 3 to 6 ns a record of 60 to
180, for one copy every unit shares and a look at where the file's fixed
part ends.

**Under `CopyOnWrite` a program reads and writes, and nothing it does
reaches the disk.** It is the third answer of `Access`, named with the
platform's word for a file mapped so, and is for the program that writes
to what it was only meant to read, for a run made to see what it would
do, and for files that lie where nothing may be written.

- **A file that is only read costs what it costs under `Read`.** One
  read from the disk is read there, a snapshot is a snapshot, and a
  mapping a mapping, until something is written.
- **At the first write the file becomes the program's own.** One read
  from the disk has a snapshot taken of it then. A snapshot is written
  where it lies. A mapping is taken anew as the program's own, where the
  system copies a page when it is first written and reads the rest from
  the file: a record changed in a file of two gigabytes costs a page.
  From there the file grows and is made shorter as one written back
  does, by blocks of the heap behind it and a length beside it.
- **A file the program makes, replaces or takes as scratch is in memory
  alone**, in blocks, so that nothing at all is written where the files
  are.
- **A file the program deletes is gone for the program and stays on the
  disk.** It is not found again, and may be made new.
- **What was written, made and deleted is gone when the file is closed,
  unless it is said to be kept**, `MemoryRetention`, below. A
  program that writes a record, closes the file and opens it again finds
  the file as the disk has it, and not the record. That is the same for
  every way of holding a file, and the price of nothing being held that
  a host did not ask to have held.
- **A host that keeps what programs did takes it afterwards, and says
  when it is done with it.** The `FortranIO`'s `FileEntries` has an entry for
  every file kept, saying what a program did to it, written, made or
  deleted, which the host opens to read; it lets go of one, `Release`,
  or of all, `Clear`, which has the deleted files found again. One
  dropped without being cleared or disposed
  gives its memory back when the collector comes to it, which is told of
  what is held. A host that keeps nothing takes a file when it is
  closed, `FortranIOContext.FileClosing`.
- **A file mapped as the program's own is kept open** for as long as a
  unit has it or it is kept, and is not to be made shorter by anyone
  meanwhile.

It is the layer above of an overlay file system, over the files of any
provider, and takes no copy of a file that is mapped. Read from the
disk, a file that would be copied when written took 1.01 of a plain read
from disk, three runs, and once written 0.02, as a snapshot.

**Nothing is held in memory after its last unit unless a host says
so.** `MemoryRetention` is the third setting of a file on disk, and has
two answers:

- **`UntilClosed`, which it is unless set.** What a provider holds of a
  file goes when the last unit connected to it is closed. A snapshot is
  taken anew by the next `OPEN`, and under `CopyOnWrite` what a program
  wrote, made and deleted is gone.
- **`UntilCleared`.** It stays until the provider is told to let go,
  `Clear`. A snapshot that is only read stays for the next `OPEN`, which
  takes another only where the file's time or length has changed on the
  disk; and under `CopyOnWrite` what a program did stays so for whoever
  opens the file next.

One answer for every way of holding a file, so that a host need learn no
exception, and one word to look for: wherever memory may be held after a
context is done, the code says `UntilCleared`. A file written back to
the disk is let go with its last unit whatever is said, being on the
disk, and so is a mapping, which costs nothing to take again.

**What is held of a file is the `FortranIO`'s, whatever provider the
file is from.** The table of files, every snapshot and every file
changed in memory alone, and the heap their memory comes from, are the
`FortranIO`'s, so that a provider is a source of bytes and no more: it
says whether a file is there and which file a name is, opens it and
deletes it.

- **A file held in memory is read and written through its provider.** A
  snapshot is read whole through a file the provider opens to be read,
  and written back through one it opens to be written; a file kept from
  changes is read through the provider's own until the first write. So
  a snapshot, `CopyOnWrite` and what is kept work for a file of any
  provider, of memory or of a host's own, as for one on the disk.
- **A file that takes bytes in order is read to its end to be held**,
  having no length to ask: into a block twice as long whenever it is
  full, which then lies as any snapshot does and is read at any
  position. A snapshot of one that is kept is never out of date, since
  nothing tells that it is; one read with nothing held is read to its
  end when it is opened under `CopyOnWrite`, having no position to be
  read at by several.
- **A file is mapped only from a provider whose files are the operating
  system's**, `IFortranFileHandleProvider`, which gives the system's
  handle of one; the disk's is one. Options or a rule that would map
  the files of any other are refused when the `FortranIO` is made. The
  same handle says when the file was last written, by which a snapshot
  that is kept is known to be out of date; of a provider without one the
  length alone tells.
- **A file to be only read is given so by any provider.** Where a
  provider gives one that can be written, it is put inside one that says
  it cannot, so a write to it fails with 13 as it does on the disk.
- **A `FortranIO` is disposed, and gives back everything at once.** What
  was written to a held file is written back first where it goes back,
  then every file, snapshot and kept change is given back, and nothing
  more is opened. No statement may run meanwhile, as with any object
  that is disposed, so a host disposes its contexts first.
- **A unit left connected fails, and reads nothing given back.** Its
  file says so at its next statement, which ends with a status. Nothing
  more is asked of a read for it: a held file that is given back has no
  length, and finds out why only where a read finds itself past the
  end; a snapshot only read is told it is gone, and its file already
  looks at a flag of its own at every read. A unit's own file, a handle
  on the disk or a mapping that is the unit's, is not held and is closed
  with the unit.
- **A file is looked for in the table only where the table holds
  something**, so a `FortranIO` that holds nothing asks a provider what
  it asked before, and no more.

**A `FortranIO` knows every file a unit has open through it, and a host
sees them as its `FileEntries`.** Every `OPEN` takes the unit's place among
those that have the file, of any context, and every `CLOSE` gives it up,
whether the file is held in memory or is the provider's own handed to
the unit. That is what lets an `OPEN` be refused for who else has the
file, and what lets a host see what is open.

- **`FileEntries` lists every file open and every file kept**: one entry for
  the units that have a provider's own file, one for each file held in
  memory, and one for each file a program deleted that is kept from
  being found. A file treated in two ways is two entries. The screen
  and keyboard are no file of the `FortranIO`'s and are not among them.
- **An entry says which file, how it is held, what a program did to it,
  how many units have it, and whether it is kept**, as of the moment it
  was given. It keeps nothing alive.
- **An entry is opened to be read**, `TryOpen`, as a `FortranFile` that
  cannot be written, as the platform's archive gives a stream for each
  of its entries. One held in memory is counted among its file's units
  until it is disposed, so what it reads is not given back under it;
  one that is the provider's own is read through a file the provider
  opens for it, which holds nothing.
- **What is kept is let go through it**: `Release` lets go of one file
  no unit has, and is refused for one a unit has; `Clear` lets go of
  everything no unit has.
- **An enumeration walks a copy** taken when it begins, so it never sees
  a list half changed. An entry may be out of date by the time it is
  used, and one let go meanwhile is opened no more. Reading a file a
  program writes at the same moment gives what is there, which is the
  host's to see to.
- **Both are abstract classes**, `FortranFileEntryCollection` and
  `FortranFileEntry`, as the platform's `TimeProvider` is and
  `FortranHeap` is: a host derives a stand-in for its own tests, and a
  member can be added later without breaking one.
- **Each context keeps its own units**, which a host's listing reads,
  so that an `OPEN` writes nothing another context's `OPEN` reads. A
  record of a unit that let go is kept for the next `OPEN`, so that an
  `OPEN` makes nothing, and a listing copies what it needs out of the
  records while they are its.

**What a name stands for to a statement is a connection, and a context
asks a `FortranIO` for nothing else.** An `OPEN` or an `INQUIRE` asks
once, `TryResolve`, and is given what the name stands for there, or
nothing where no provider takes the file, which a context's own
`FortranIO` leaves to the shared one so. Everything after that is asked
of the connection: whether the file is there, whether it is the file
another stands for, to open it, to close it and to delete it. FORTRAN's
own word for what an `OPEN` makes between a unit and a file is a
connection, and this is that seen from the `FortranIO`'s side.

- **It was five things passed back and forth.** A context was given a
  provider and a treatment, worked out the file's identity itself, and
  handed all three back with a list of its units to have the file
  opened, taking a record of its hold in return; it kept the provider on
  each unit to tell one file from another, and the treatment to say the
  request again at a `CLOSE` that deletes. Half of what a `FortranIO`
  does was done by its caller, and what it is made of, providers,
  treatments and its count of units, showed there.
- **Each type has one thing to say about a file.** A provider is where
  bytes come from; a `FortranFile` is the bytes of one that is open; a
  connection is what a name means to one unit, and that unit's hold;
  an entry of `FileEntries` is what a host sees of a file over every
  context, which it may read and not change.
- **The file is the provider's own object, and the connection's to
  dispose.** A connection opens it, and a read or a write is a call on
  the file with nothing between, as before. Disposing the connection
  disposes the file and gives back the unit's hold on it, in one call,
  whether a file was opened or not: an `INQUIRE` and an `OPEN` that
  fails have a connection and no file, and a `CLOSE` that deletes needs
  the connection after the file is gone. So it could not be the file's
  to end, and a caller with two things to end in the right order had a
  way to end one and not the other.
- **A connection is made for one statement and never given again.**
  They were kept and given again at first, so that an `OPEN` made
  nothing. But an `OPEN` makes a unit and a file besides, and an
  `INQUIRE` its strings, so one small object more was all that was
  saved; and what it cost was a disposed connection that could come
  back as another file's, which is what kept it from being disposable,
  and a `FortranIO` of a context's own kept alive by connections that
  waited.
- **Two connections are asked whether they are equivalent, and are not
  compared as equal.** `IsEquivalentTo` says that they are of one file,
  which is less than that they are one: each is a unit's own with what
  that unit may do and a file of its own to dispose, so a list that
  takes one out by equality would take out another unit's. A scratch
  file's is equivalent to none, itself among them.
- **The screen and the keyboard are connections too**, which their
  provider opens as they are: nothing of them is held or counted.

**A `FortranIO` is an interface of one call, as a heap is.**
`IFortranIO.TryResolve` gives an `IFortranFileConnection`, and a
context, its `Local` and its constructor take the interface: an input
and output that is a host's own from the ground up implements those two
and derives from nothing. `FortranIO` is the runtime's own, providers
and rules.

- **Most hosts want a provider and not this.** One that has files of
  its own to give, a store, an archive, a network, writes an
  `IFortranFileProvider` and gives it to a `FortranIO`, which then
  holds, shares and synchronizes those files as its rules say. An
  `IFortranIO` is for what decides otherwise which file a name is and
  how it is had: another policy whole, or a stand-in that records what
  a program opened.
- **A connection says the byte order its input and output would have.**
  An `OPEN` asks the file, the statement and the context first, and what
  the name was resolved by last; that is the connection's to say, a
  context not knowing which of two answered.
- **Two connections are compared by asking one of them**,
  `IsEquivalentTo`, and what an identity is is its giver's to say.
  The runtime's own compares the provider and the name the provider
  gives a file to be known by. Of a disk that is the full path, so two
  paths to one file, a link's say, are two files: `TODO.md` has what
  that costs and what would mend it.
- **`FileEntries` is not on it.** A context never lists files; a host
  does, and has the class it made.
- **Measured**, three runs against the runtime before any of this,
  interleaved, each a ratio to a provider's own file opened and
  disposed: an `OPEN` and a `CLOSE` 5.46 to 5.52 where they were 5.07
  to 5.47, and an `INQUIRE` by file 2.22 to 2.25 where it was 2.02 to
  2.19. That is some thirty nanoseconds a statement, the one object
  made, and under what the tool takes for a finding. With connections
  kept and given again the two read level with before. Reading and
  writing records are as they were.

**Who else may have a file is a setting, `Share`.** `FortranFileShare`
is beside `FortranFileAccess` as the platform's `FileShare` is beside
its `FileAccess`, in the options or a rule:

| `Share` | While a unit has the file |
|---|---|
| `ReadWrite`, unless set | anyone may have it, to read and to write |
| `Read` | others may have it only where they do not write it, and the unit has it only where nobody else writes it |
| `None` | nobody else may have it, and the unit has it only where nobody else does |

- **It is asked of every unit, of every context, given one
  `FortranIO`**, both ways: an `OPEN` is refused where a unit that has
  the file forbids it, and where it forbids a unit that has the file. It
  fails with 13, as a file another program holds that way does on
  Windows.
- **A unit writes the file where what it writes reaches it.** One under
  `CopyOnWrite` writes nothing there, and is a reader to `Share`.
- **A file read from the disk with nothing held is opened so by the
  operating system too**, which holds it against other programs; a file
  held in memory is held against the units of the `FortranIO` alone.
- **A scratch file is no file another unit can ask for**, and holds
  nothing against another.
- **FORTRAN 77 has a file connected to one unit at a time**, and `None`
  is that. The runtime lets several units have a file unless told, as
  the reference compiler does.
- **What it costs is paid only where it is said.** Each file has one
  number of four counts, how many units, how many write, how many share
  only for reading, how many with nobody, which an `OPEN` checks and
  counts itself into in one atomic exchange and a `CLOSE` takes itself
  off in one addition, so that nothing is made and nobody waits for a
  lock. Where neither the options nor a rule says `Share`, nothing can
  be refused, and nothing is counted. A unit's count is taken before the
  file is opened, so two `OPEN`s at once cannot both pass, and taken off
  again where the file cannot be opened.

An `OPEN` and a `CLOSE` with nothing between them, of a provider that
holds nothing, the least of seven runs of 100,000, six rounds of each
build in turn against the one before the table:

| Nanoseconds an `OPEN` and `CLOSE` | Before | Without `Share` | With `Share` said |
|---|---|---|---|
| one context | 600 to 825 | 1,155 to 1,221, once 440 | 880 to 1,430 |
| eight contexts, a file each | 1,363 to 1,794 | 1,946 to 2,574 | 2,729 to 3,097 |
| eight contexts, one file | 1,166 to 1,554 | 1,449 to 2,249 | 3,543 to 4,541 |

- **A program pays this once a file**, not for a record, and opens its
  files and then reads; a record read from a file in memory is some 60
  ns, and a file on the disk takes some microseconds to open.
- **One context's figures are of two kinds**: most runs some 0.4 µs
  above the build before, and one below it. What an `OPEN` now does adds
  less than that, which a run with neither the record nor the count
  showed at 833 to 869; the rest is how the longer path is compiled
  from one run to the next, which these runs do not settle.
- **Eight contexts on one file contend for its count** where `Share` is
  said: they share one number, and each exchange that loses is tried
  again. Before the count was one number, one lock for every file made
  them 3 to 4 times as slow, and a list for each file under a lock of
  its own 6 to 9 times.

**One provider of the disk is one account of it.** Two disk providers in
one `FortranIO`, each given some of a disk's files by the rules, would
each keep their own files in memory and know nothing of the other's: a
file that reached both, by two spellings say, would be two files, one
written in memory and one on the disk. With one, a file is one file,
every unit on it has the one copy, and it is treated as it was when it
was first opened. The rules say how the one provider treats a file, and
which provider a file is from where they are of different kinds: a
disk, memory, a host's own.

**A host is told when a unit is closed, and has the file to read.**
`FortranIOContext.FileClosing` is raised for every unit that is closed,
before its file is: by a `CLOSE`, by an `OPEN` that connects the unit to
another file, and for every unit still connected when the context is
disposed. It is of the context and of no provider, so it is the same for
a file on disk, one kept in memory, and a stream a host mounted.

- **A handler is told which unit, which file and which program unit**,
  whether the file is gone with the closing, deleted or scratch, and
  whether this is the last unit on what is behind it, as far as the
  file's provider says; and it has the file as a stream to read, from its
  start, for as long as the call lasts.
- **It is what makes letting go at a close the rule that can be kept.**
  A host that wants what a program wrote takes it here, at the moment
  the program is done with it, and nothing need be kept for it.
- **It is passed a value by reference**, as a provider is passed a
  request, so a `CLOSE` allocates nothing for it, and with no handler
  costs one test more.
- **A handler runs on the program's thread, inside the statement.** The
  program waits for it, it is not to use the context's units meanwhile,
  and an exception it throws comes out of the call into the program and
  is no status of the statement. The file is closed all the same, and a
  context that is disposed closes every unit before the first such
  exception is thrown.

**A file kept in memory is blocks of the heap, and is never moved.**
`MemoryFileProvider` held each file in one managed array, made longer by
copying it into a larger one. Such a file stopped under two gigabytes,
took twice its size while it grew, and gave a reader on another thread
whatever the array happened to be. It is now pieces from the provider's
`Heap`, the system's unless set:

- **Each piece is twice the one before**, from 4 KB to 4 MB, the
  eleventh, and of 4 MB from there on. A small file takes little, the
  many scratch files of a test above all, and a large one is never asked
  for more than 4 MB at once, on a machine that may not have a gigabyte
  to give in one block.
- **A file that grows takes another piece and copies nothing.** Which
  piece a position is in is worked out from the position, a count of
  leading zeros for the pieces that double and a shift for the rest.
- **A piece is not moved, and not given back while the file is in
  use.** That is what lets a read go without a lock: it takes the
  length and then the pieces, and every byte below that length is in a
  piece that was there before the length was. What makes a file longer
  is done under a lock of the file's, and the length is the last of it
  made known. So a context may read a file while another writes it or
  makes it longer, and gets what was there before or after, never memory
  that is not the file's.
- **A file cut off keeps its blocks** for what is written next, and what
  lay past the new end reads as zeros when the file grows over it again.
- **The memory goes back when the file is deleted and the last unit
  connected to it is closed.** `Clear` deletes every file at once. A
  provider dropped with files in it gives their memory back when the
  collector comes to them.
- **A file of the provider's is copied out**, `TryGetContents`, where it
  was handed out as the array it lay in.
- **The pieces are a unit by themselves**, `SegmentedMemory`: a run of
  bytes that grows, read and written at any position, with how it is
  read without a lock while it grows. A file kept in memory is one with
  a name and a count of its units around it. It stands by itself so that
  it can be put after memory of a fixed length, a snapshot or a mapping,
  for a file that outgrows it: `PENDING.md`, *What a write does to a
  file on disk is a setting of its own*.

**Or a file kept in memory is one block, made longer as it grows.**
Pieces are one of two layouts, `MemoryFileProvider.Layout`, and the one a
provider has unless told. The other is `Contiguous`: the file in one
block of the heap, twice as long each time the file outgrows it. A read
is then one copy with nothing to find first, and the file's bytes lie
together, which a file handing out its bytes in place of a copy would
want. What it gives up is what pieces are for: making it longer may move
it, and then the file is copied and both blocks are held for a moment.

How it is laid out and where its memory comes from are two questions.
The second is the provider's `Heap`, so a file in one block of managed
memory is this layout over a heap of pinned arrays, when there is one,
and not a third layout.

A block that moves is given back, and a context on another thread may be
reading it. No read takes a lock for that; how the file grows keeps it
safe, by how many units are connected to the file when it does:

- **One unit connected is the one that writes**, and a context serves
  one caller at a time, so nobody else can be reading. The block is made
  longer by the heap, where it lies if the heap can, and what it leaves
  is given back at once.
- **More than one, and the block it leaves is kept.** A longer one is
  taken, the file copied into it and made known, and the old one stays
  for whoever is in the middle of it. What is kept goes when one unit is
  left to make the file longer again, or none is left at all; because the
  blocks double, it is never more than about the file's size again.
- **A unit is connected under the file's lock, and so is a file made
  longer.** Without that a second context could connect just after the
  count was read as one, take the address of the block, and have it given
  back under it. A copy for the host, which is no unit, is made under the
  same lock.
- **A read takes the length and then the block**, as with pieces: a
  block is made known before any length it has to hold.
- **A write within the file's length takes no lock either, and is done
  again where the file moved meanwhile.** A write into a block that is
  being copied to a longer one may come after its bytes were copied, and
  would be lost with the old block. The file counts its moves, odd while
  one is under way; a write looks at the count, writes, and looks again,
  and where the count is odd or has changed it writes again under the
  lock. Each side makes what it wrote known to every thread before it
  looks at the other's, the mover its count before it copies and the
  writer its bytes before it looks at the count again, without which
  each could miss the other.

Three tests hold this, over a heap that fills a block with a byte no test
writes when it is given back, and never hands it out again, so that a
read of memory given back finds that byte every time:

- units that come and go while files grow, each record holding its own
  number, find no other;
- a unit rewriting a file's first records while another makes the file
  longer finds each as it left it, over sixty files;
- the blocks a file holds are counted as units come and go.

Each was run with its rule taken out, to see that it fails: with a block
given back while shared, some 4,000 reads found the byte; with a write
not done again, one or two were lost in each run.

`MemoryFileBenchmarks` reads records of 64 bytes by number, here and
there over a file of 64 KB, against the same bytes as one array, which
was registered with the context then and is mounted now, and writes
records of a file that long already, three runs:

| A run of 64 records | Pieces | One block | The baseline again |
|---|---|---|---|
| read, over one array | 1.06, 1.12, 1.08 | 0.90, 0.96, 0.92 | 1.00, 1.01, 0.99 |
| written, over pieces | | 0.94, 0.92, 0.93 | 1.00, 1.00, 1.00 |

Pieces cost a read some 5 ns for finding the piece. A write to one block
under the file's lock, which is how it was first built, took 1.37 to
1.43 of a write to pieces, and with no check at all 0.83; counting the
moves is what the difference between 0.83 and 0.93 pays for.

**A program can be run on real files without changing them**, by
`CopyOnWrite` over the provider the files are in, with what a program
did kept until the host lets go of it:

    var options = new FortranIOOptions
    {
        DefaultProvider = nameof(DiskFileProvider),
        Access = FortranFileAccess.CopyOnWrite,
        MemoryRetention = FortranFileMemoryRetention.UntilCleared,
    };
    using var io = new FortranIO(options, FortranHeap.Native, [new DiskFileProvider()]);
    using var context = new FortranContext(new FortranContextOptions(), FortranHeap.Native, io);

It is not a snapshot that can be written: a snapshot is one copy every
context reads, and what is written is somebody's own. Whose, the host
says by how it shares the `FortranIO`: contexts given one share what it
holds, and a `FortranIO` of their own has copies no other sees. Two
names are one file where the provider says so, so a file is kept under
what makes it one file there, a full path for a disk, and under the name
a program first gave it for the host, `FortranFileEntry.Name`.

**A `FortranIO` can have no files but those its programs make.**
`NullFileProvider` has none, as the null device is a file with nothing
in it:

    var options = new FortranIOOptions
    {
        DefaultProvider = nameof(NullFileProvider),
        Access = FortranFileAccess.CopyOnWrite,
        MemoryRetention = FortranFileMemoryRetention.UntilCleared,
    };
    using var io = new FortranIO(options, FortranHeap.Native, [new NullFileProvider()]);

- **Under `CopyOnWrite` a file a program makes is the `FortranIO`'s**,
  held in its memory and never asked of the provider, as anything a
  program makes is there. It is for running a program without leaving
  files behind, and many at once without their files meeting, a
  `FortranIO` for each group.
- **It is kept as the settings say, and no longer.** Under
  `UntilClosed` a file made, closed and opened again is not there, since
  nothing is anywhere else. The settings are not overruled for one
  provider: a host that wants the files kept says so.
- **Under anything else it is the null device.** An `OPEN` of a file
  that has to be there fails, and one that makes a file gets
  `FortranFile.Null`, which drops what is written and is at its end when
  read, at any position, as the null device is for the reference
  compiler and `Stream.Null` among streams. A file deleted was never
  there.
- **It has nothing to map**, so a rule that maps its files is refused
  when the `FortranIO` is made, as for any provider with no file of the
  system's.

`MemoryFileProvider` is the other way to have files in memory: a disk
made of memory, on which programs make, write and delete files as on a
disk, and which outlives every `FortranIO` it is given to. A host takes
what programs left there afterwards, and has a file grow in one block
there, `Layout`, where what a `FortranIO` holds grows in blocks.

**A file a host mounts is the host's.** `MemoryFileProvider.Mount` puts
memory of the host's under a name, read and written where it lies and
never copied, and what the memory is says what the file is:

    var memory = new MemoryFileProvider(heap);
    memory.Mount("kernels/planets.bsp", kernel);   // ReadOnlyMemory<byte>: a file only read
    memory.Mount("results.dat", buffer);           // Memory<byte>, or an array: a file of a fixed size

- **Memory to be only read is a file marked so on a disk.** A `WRITE`
  to it is refused as for any file that may only be read.
- **Memory that may be written is an ordinary file of a fixed size.** A
  program reads and writes it where it lies, and the host sees what was
  written at once. The file is as long as the memory to start with, and
  is made shorter and longer within it, so a sequential file written
  again from its start ends where the program left it; what lay past a
  cut is zeros when the file grows over it again, as on a disk. The host
  reads where it ends through `TryOpenRead` or `TryGetContents`. An
  array mounts so, as `MemoryStream` takes one to be written; one to be
  only read is given as `ReadOnlyMemory<byte>`.
- **A write past the memory finds the disk full**, status 28. The
  reference compiler gives the system's number for every error of the
  system's, which is why a missing file is 2 and a refusal 13, and 28 is
  the number for a disk with no room left; a real disk that fills gives
  it here too.
- **Which files there are, the host alone says.** An `OPEN` that
  replaces a mounted file and a `CLOSE` that deletes it are refused, as
  for a file that may only be read, and one that makes a file of its
  name finds it there.
- **The host takes it away, `Unmount`.** The next `OPEN` finds no file
  of that name, and a unit that has it keeps it until it is closed.
  Mounting over a file a program made takes that file's place.
- **A program that is to change what the host does not let it is given
  the file under `CopyOnWrite`**, where what it does is the
  `FortranIO`'s and the host's bytes stay as they were. So a file put
  there to start from is mounted and copied on write, and there is no
  call that copies bytes in.
- **The same memory may be mounted with any number of providers**, and
  read by any number of contexts at once; written by several, it is as
  any file shared is,
  under *What several threads may do at once is one boundary*.
- **The files programs make come from the provider's heap**, given when
  it is made, and are laid out as it says. One provider is both: memory
  the host mounted, and a disk of memory for the rest.
- **It holds for every medium whose files are the host's**, streams
  too, below.

**A stream a host mounts is the host's too.** `StreamFileProvider`
holds names, and for each one stream or what makes one:

    var streams = new StreamFileProvider();
    streams.Mount("input.txt", stream);                           // one stream, shared by every unit on it
    streams.Mount("kernels/planets.bsp", () => OpenFromTheStore()); // a stream of its own for each OPEN
    var io = new FortranIO(options, FortranHeap.Native, [new DiskFileProvider(), streams]);

- **A program reads and writes a stream where the stream lets it, and
  makes, replaces and deletes none.** An `OPEN` of a name not mounted
  that would make a file, a scratch file's among them, is refused, 13,
  and one that has to find it finds none, 2; one that makes a file of a
  mounted name finds it there, 17. A stream that is replaced is the same
  stream emptied, where it can seek and be written, and is refused
  otherwise; one is never deleted. A program that is to make files
  beside the streams is given them under `CopyOnWrite`.
- **A file is what its stream is.** One that can seek is read and
  written at any position. One that cannot, a pipe or a socket, takes
  bytes in the order they come, as the screen and the keyboard do: it
  is for formatted records in sequence, and a direct or unformatted
  `OPEN` of it is refused. A `WRITE` and then a `READ` on one unit is a
  request and its answer, since nothing marks the end of such a file
  after a write, and a read asks for no more than a line it does not
  have yet. The other end hanging up is the end of the file.
- **What makes a stream gives each `OPEN` one of its own**, disposed when
  its unit is closed: a socket is a connection for each `OPEN`.
- **One stream is shared by every unit on it**, each read and write of it
  whole under a lock. One that can seek has one lock, since a read and a
  write both move it. One that cannot has a lock for reading and one for
  writing, as a socket has two ways: a read that waits for what has not
  been sent yet holds up no write, which would be sent the question it
  waits on the answer to. A stream that cannot seek is read once, by
  whoever reads first.
- **Whether the provider disposes a stream** is said when it is mounted,
  as a reader of a stream says, and it is disposed when it is unmounted
  and its last unit is closed, or when the provider is disposed.
- **Names are looked up with no lock**, and mounted and unmounted while
  contexts run. A name unmounted is not found at the next `OPEN`, and a
  unit that has its stream keeps it.
- **Nothing here waits longer than the stream does.** FORTRAN has no
  time to give up after, and a read of a socket waits for as long as the
  socket does; a host that wants it given up sets that on the socket,
  and the read then fails with a status.

**A context may have a `FortranIO` of its own, asked before the shared
one.** `FortranIOContext.Local` is none unless a host sets it, between
calls into a program:

    var streams = new StreamFileProvider();
    streams.Mount("input.txt", stream);
    var options = new FortranIOOptions
    {
        Rules = [new FortranFileRule { Condition = "Mounted", Provider = nameof(StreamFileProvider) }],
    };
    context.IO.Local = new FortranIO(options, FortranHeap.Native, [streams], mounted);

- **It takes what its rules give a provider, and the shared one takes
  the rest.** With a default provider it takes every file, and the shared
  one is asked nothing. With none, `DefaultProvider` left unset, it takes
  what one of its rules takes, and each of those rules names its
  provider, or the `FortranIO` is refused when it is made. A condition
  that asks the provider whether it has the file, as above, makes it what
  registering a stream is: what is mounted is its own, and the rest goes
  on.
- **Registered bytes and streams come before it, and the screen and the
  keyboard are the shared one's.**
- **A unit keeps the `FortranIO` that opened its file**, beside its
  provider, and is read, written, closed and deleted through it after
  `Local` is set to another or to none. Setting it is a field set, and
  says where the next `OPEN` goes and nothing more.
- **One may be the own of several contexts at once**, as the shared one
  is. It counts each context's units in itself, for `FileEntries` and
  `Share`, and the shared one counts none of them.
- **A context keeps its units in each `FortranIO` it opened through in a
  list of its own there**: the shared one's in a field, and those of its
  own among the few it used, each made at the first `OPEN` through it.
  Those whose units are all closed go when another is made, so a host
  that gives each call a `FortranIO` of its own leaves none of them
  behind: fifty thousand such calls on one context left nothing after a
  collection.
- **Whoever sets it owns it**, and the context never disposes it. One
  disposed under a unit still open fails that unit's next statement with
  a status, and the unit is still closed.
- **A context with none of its own pays nothing for it.** An `OPEN` and a
  `CLOSE` took 1089 ns at the median before it and 1112 after, beside
  1100 for a copy of the build before, twelve rounds of each in turn, and
  allocate 8 bytes more, the unit's reference to its `FortranIO`. One of
  its own adds a pass over its rules.

**What a program left in a file, a host takes as a stream.**
`FortranFileStream` is a `FortranFile` as a stream to read, the other
way round from `StreamFile`. A file keeps no position, the unit has it,
so the stream has one of its own and begins at the file's start whatever
the program last did. It reads the file a part at a time and holds no
copy, so a file of any length is saved, sent on or handed to whatever
reads a stream, where `TryGetContents` copies it whole into an array and
so stops at two gigabytes.

- **`MemoryFileProvider.GetNames` and `TryOpenRead`** say which files
  there are and give one as such a stream, and a `FortranIO`'s
  `FileEntries` does as much for what it holds, by the names the
  programs gave.
- **The stream counts as a unit connected to the file**, so a file
  deleted while a host is saving it keeps its memory until the stream is
  disposed.

**What several threads may do at once is one boundary.** FORTRAN 77 has
no threads, and no later standard has two threads of a program on one
unit; what brings threads here is a host with several contexts that
share files through one `FortranIO`. Mostly they read the same files and
write their own. So the runtime promises this, of everything a context
can share, and no more:

1. **Nothing several threads do is unsafe.** Whatever contexts read and
   write of what they share, the runtime reads and writes no memory that
   is not the file's and keeps its own records whole. It holds when the
   host breaks the third rule too. A type that is said not to be safe for
   several threads is taken, on this platform, to give wrong contents or
   an exception and never a fault, and so it is here.
2. **A read is exact while nobody writes that file.** Any number of
   contexts may read one file at once, and each read gives what was last
   written.
3. **A write wants the file to itself to be foreseen.** While a context
   writes a file, another's read of the bytes being written gives what
   was there before, what is there after, or some of each; two writes to
   the same bytes leave one or some of each. A write to other bytes is
   never lost. Keeping contexts apart there is the host's.
4. **A context is never shared.** It serves one caller at a time.

What follows is that no read takes a lock anywhere, a write takes one
only to make a file longer, and a read is not promised a whole record
while that record is being written, unless the `FortranIO` is
synchronized.

**A `FortranIO` that is synchronized makes the third rule exact.**
`FortranIOOptions.IsSynchronized`, off unless set, says it of every file
opened through it: a read sees each write to the file whole, of
whichever context, and two writes to it come one after the other.

- **Each file has a sequence**, kept beside its count of units, so that
  every unit on it, of any context, has the same one. A write takes the
  file's lock and makes a number odd while it is under way and even
  after; a read takes no lock, takes the number before and after, and
  reads again where it was odd or changed. Readers never wait on each
  other.
- **It is put around a unit's file**, whatever provider gave it, so a
  disk's file, memory, a mount and a host's own provider are all
  exact the same way, the disk's between contexts and not only as the
  system orders it. It guards what a file holds and not where it lies:
  that a read never reaches memory given back each kind of file sees to
  already, as the first rule says, so the sequence only has a read that
  overlapped a write read again.
- **A file that sees to it itself is left as it is**,
  `FortranFile.IsSynchronized`: a stream's unit, whose every read and
  write is whole under the stream's lock. So is a file only read, under
  `Read`, which nobody in its entry writes, and a scratch file, which
  is one unit's.
- **Off it costs nothing**: no file is put inside another, and an
  `OPEN` asks one field it was asked before. On, a record read and
  written costs, with nobody else on the file:

  | A record of 64 bytes | Read | Written |
  |---|---|---|
  | of a file in memory | 1.21 to 1.23 | 1.41 to 1.51 |
  | of a file held by the `FortranIO` | 1.22 to 1.25 | 1.41 to 1.43 |

  Those are three runs each of `SynchronizedFileBenchmarks`, the same
  file not synchronized the baseline. Full fences cost 1.35 to 1.49 a
  read and 1.65 to 1.76 a write: on x86 and x64 loads keep their order
  with loads and stores with stores, so there a sequence needs only
  volatile reads and writes, and the fences are elsewhere alone.

  A read while another context writes the same file waits for the
  write, where it would have read half of it; with a record of 64 KB
  written over two thousand times while it was read, a read that is not
  synchronized found it torn 28 to 75 times, and one that is never.
  The sequence is the file's, so a write to any record has a read of
  another made again: with another context writing the file without a
  pause, a read took 466 to 536 ns where it took 146 to 223.
- **It is said of one file through one `FortranIO`.** Two files are not
  ordered with each other, and another program, or another `FortranIO`,
  that writes the file is the system's to order.

| What is shared | The first rule | Written by several |
|---|---|---|
| Bytes a host mounts to be read only | holds | not written |
| A snapshot of a file | holds | as the third rule says; not written under `Read` |
| A file under `CopyOnWrite`, however it is held | holds: what it leaves when it is first written is kept while another unit may be in it | as the third rule says |
| A disk file mapped into memory | holds, unless another program makes the file shorter | as the third rule says; not written under `Read` |
| A file kept in memory, in either layout | holds | as the third rule says |
| A stream mounted once, shared by every unit on it | holds: each read and each write is whole under the stream's lock, one for both where it can seek and one for each way where it cannot | as the third rule says |
| Any file through a `FortranIO` that is synchronized | holds | exact: each read sees a write whole, and two writes come one after the other |
| A `FortranIO` that is the own of several contexts, `Local` | holds, as the shared one does: each context keeps its units in it in a list of its own | as the third rule says |
| A disk file | holds, by the operating system | as the third rule says |
| A disk file with a buffer | holds | not to be open twice while one of the two writes it |
| The providers and rules of a `FortranIO` | holds | fixed when it is made |
| The files of a `FortranIO`, `FileEntries`, and who has each | holds: an `OPEN` counts its unit in by one atomic exchange where `Share` is said, each context keeps its own units, and a list is a copy taken under their locks | reading a file a unit writes gives what is there |
| Disposing a `FortranIO` | excluded: no statement of a context given it may run meanwhile | a unit left connected fails at its next statement |
| A `FortranHeap` | holds: it is called from several threads at once | |
| A block of a heap's, `FortranHeapBlock` | holds: it is given back once, whichever threads dispose it | not guarded: nobody reads it while it is made longer or given back |
| Memory a host mounts in a `MemoryFileProvider` | holds: what makes it longer makes its length known last | as the third rule says |
| A stream unmounted while units have it | holds: it is disposed once, when the last of them is closed | |
| A writer or reader a host gives several contexts | holds where it is safe for several threads, as the console's are | each record whole, a line in one call, in no promised order |
| The handles of contexts, `FortranContext.Handle` | holds: one table of every context's, given under a lock and read without one | |
| `FortranFile.Null`, `FortranFile.NullConsole` and `NullFileProvider` | holds: they keep nothing | |

Each row is held by tests that run its sharers on threads of their own.
`FortranIOThreadTests` has any file, however given and held, read by
many contexts at once and written by some while others read, with
nothing read that was not written and no write lost; the rest are
`FortranIOSynchronizedTests`, the heap's, the mounts', the streams', the
context's and the console's. Each was shown to fail with what it holds
taken out, the lock or the order, but one: a stream unmounted between an
`OPEN`'s look and its taking the stream, which the provider sees to under
the stream's own lock, is too narrow a moment for a test to meet.

**What an object of the runtime is given it leaves, and what it makes it
disposes.** The runtime has no container of services and refers to none,
so how its objects come by one another is written here once, and held to
in every type. Three rules:

1. **Whoever makes an object disposes it.** An object never disposes what
   it was given through its constructor or a property, since whoever gave
   it may have given it to others.
2. **What is shared is as it was made.** A heap, a `FortranIO` and a
   context say everything about themselves when they are made and change
   nothing of it afterwards. What changes later is what a context does
   with its files, and what a provider holds.
3. **What was made last is disposed first:** the contexts, then the
   `FortranIO` they were given, then its providers. A heap is not
   disposed at all: its blocks are given back by whoever took them.

| Object | Is given | Makes, and so disposes | Changes after it is made |
|---|---|---|---|
| A heap, `IFortranHeap` | nothing; one put around another, that other | nothing: a block is its taker's to give back | nothing |
| `MemoryFileProvider` | a heap; memory a host mounts | the memory of the files programs make | which files there are, and what they hold |
| `StreamFileProvider` | streams a host mounts, each to be disposed or left open as the host says | nothing but the streams it was told to dispose | which streams are mounted |
| `DiskFileProvider`, `ConsoleFileProvider`, `NullFileProvider` | nothing | nothing they keep | nothing |
| `FortranIO` | its options, read once; a heap; its providers; what its rules' conditions name | what it holds of files in memory | nothing; what is kept in memory is let go through `FileEntries` |
| `FortranContext` | its options, read once; a heap; a `FortranIO` | its `FortranIOContext`, `FortranHeapContext`, `StateMemory` and `StaticLayoutArena`; each library, the first time it is asked for | nothing of its own |
| `FortranIOContext` | the `FortranIO`; a `FortranIO` of its own, `Local`; the writers and reader of the screen and keyboard | its units, and the file of each | all it is given but the first, each read at the next `OPEN` or the next statement |
| `FortranHeapContext` | the heap | every block it took | nothing |
| `StateMemory`, `StaticLayoutArena` | the context's `FortranHeapContext` | nothing: their memory goes back with it | nothing |
| A translated library | the context | nothing: its state is the context's memory | nothing |

- **A context is fixed in everything but its files.** Its name, tag,
  properties, operating system, command line, clock and leave to run
  commands are read from its options when it is made, and have no
  setter: a translated library and a provider are handed the context, and
  neither can give the program a leave its host did not. What stays
  open to change is on its `FortranIOContext`, by the host, between
  calls: where the screen goes, a `FortranIO` of its own, and how its
  next file is opened.
- **A context gives its memory back whatever closing its files throws.**
  A host's handler of `FileClosing` may throw, and so may a file that
  cannot write what it still held. Every unit is closed all the same,
  each counted off its file, the memory is given back, and the first
  exception comes out last. Nothing but `Dispose` gives a context's
  native memory back, so it must not stop half way.
- **A translated library takes what it needs from the context when it is
  made:** the state memory, its region of the arena, and the input and
  output, each kept in a field. Another library is asked of the context
  the first time a call needs it. It is not disposable, since it holds
  nothing that is its own.
- **What only a context makes, only a context can make.** A
  `FortranIOContext`, a `FortranHeapContext`, a `StateMemory` and a
  `StaticLayoutArena` have no public constructor: a host has them of its
  `FortranContext`, and one made by itself would be of no context, with
  nothing a translated library could be made over. They are public as
  types, since translated code and a host call them.
- **What the process holds is nothing of a context's.** The native heap,
  the descriptions of libraries and program units, and the null files
  are one each for the process and keep nothing. The one table that
  names contexts is the handles', which a context leaves when it is
  disposed.

**They fit a host's container as they are, by its usual lifetimes.**
The runtime needs no container, and nothing in it is in the way of one:

- **A `FortranIO` is a service made once.** It has one public
  constructor, and takes its providers as a sequence, which is how a
  container hands over every provider registered. A container disposes
  what it made in the reverse of the order it made it in, so a
  `FortranIO` goes before the providers made for it, and both after
  every context of a scope: the third rule, with nothing written for it.
- **A context is made for a scope or for each use,** from its options
  and the `FortranIO`, and disposed with the scope.
- **A library is asked of its context,** `context.GetOrCreate<T>()`, which a
  host registers as a service of the scope where it wants a library
  injected by its type.
- **A provider is disposable where it holds anything:**
  `StreamFileProvider` its streams, `MemoryFileProvider` the memory of
  its files, so that a container gives both back when it is disposed,
  and not the collector some time after.

What registers them, and binds the options from a host's settings, is
the hosting package's: `PENDING.md`, *One caller at a time, and a pool of
contexts*.

**A constructor of theirs leaves nothing to a default.**
`FortranIO(options, heap, providers)` and
`FortranContext(options, heap, io)` take the options first and the
services after them, every one of them said, and refuse one left
`null`: what a host gives is then what it said, in its own code as
through a container, and nothing is made behind it. A `FortranIO` given
no providers has none, and one whose options name no default provider
has no default one, where it once made a provider of the disk's files
for itself. The system's own heap is said too, `FortranHeap.Native`, to
a provider of files in memory as to these.
The one parameter that may be left out is the last of a `FortranIO`'s,
`ruleConditions`, what the conditions its rules name stand for: it is
code, which no settings hold, so a host with no such rule has nothing to
register. The program a translation emits says all of it for itself, the
disk's provider as the default one, and so needs no package of hosting.

**A method opens with a verb, and two kinds are left that do not.** The
C# rules ask it, and a pass over the code renamed what was named for
what it returns, `TypeOf` to `ResolveType` and its like. Two kinds stay
as they are, each decided and not overlooked:

- **A method of the emitter named for the node it makes**, `Binary`,
  `Element`, `Variable`, `Condition`: some hundred of them, each read
  where a tree is put together, `Binary(left, operation, right)`, where
  the class says what is being done and a verb before every one would
  say it a hundred times more. The rules allow the shape, a factory
  under a class that supplies the verb.
- **`Fortran.AddrOf`**, which is public and written into every
  translation that has a text constant. It is named as the operation it
  stands for is said, and renaming it would change every translation
  for the sake of its spelling.

**What a running program hands its host is one kind of exception, and
what a host does wrong is the platform's.** The test is whether a host
that calls the runtime as it is meant to be called could still be handed
it, for what the FORTRAN did or met:

- **It could: a `FortranRuntimeException`**, which a host catches to
  catch them all. `FortranIOException` is a statement that failed with
  no `IOSTAT` to tell the program; `FortranStopException` a program that
  ended itself, which is caught with the rest since it too is the
  program's doing, and before them by a host that tells it apart;
  `FortranCallbackDepthException` calls through a procedure argument
  running one inside another past what the context allows.
- **It could not: the platform's own.** An argument that cannot be, an
  object used after it is disposed, a library made twice over one
  context: these are faults of the host's code, and are thrown as any
  .NET library throws them.
- **What a file's provider throws is the platform's too**, an
  `IOException` and its kinds, since that is what a host's own provider
  is written to throw; the context turns it into a status for the
  program, or into a `FortranIOException` where the statement has no
  `IOSTAT`.
- **Dividing by zero is left as the processor raises it.** Zero raised
  to a negative whole power throws `DivideByZeroException`, as a
  division by zero in translated code does with nothing of the
  runtime's between, and catching that to throw another would cost every
  division.

The translator has the same split within itself, and none of it is seen
outside. A fault of the source being translated, by whichever stage
finds it, is a `FortranDiagnosticException`: the form of a line, a
statement, what the statements mean together, or what the writers cannot
write yet. It is caught where a file or a program unit is done with, and
becomes a message of the run. Any other exception is a fault of the
translator's own and is let through, so that a bug is never reported as
an error at some line of the source. The two bases are named for what
each is and share nothing: the translator's assembly does not refer to
the runtime's.

**A statement notes its unit and its record beside its program unit.**
`FortranIOContext.CurrentUnit` and `CurrentRecord` say them, for a file
that wants to know which record of which unit a read is for; the runtime
reads neither. That is two more stores for every statement that names a
unit or a file. `ProgramUnitBenchmarks` does the two once more beside a
read of a record of 1024 bytes from a file in memory, and three runs gave
1.01, 1.01 and 1.02, each within what the pairs of one run differ by.

**A format is followed as the items come.** A format is a character value,
most often a constant and sometimes put together when the program runs, so
the runtime reads it then, and keeps the last one read since a statement is
mostly run again with the format it had. A formatted `READ` or `WRITE` is a
call that begins it with the unit and the format, a call for each item, and
one that ends it. Each item's call follows the format to the next part that
takes a value, doing on the way what the parts before it ask, blanks, text,
the end of a record, and edits the item as that part says; when the format
is used up and items are left it starts again as the language lays down,
on a new record. The item's call is typed as the item is, an integer, a
real, a logical or a character value, which is how the runtime can refuse
an integer under `F` editing as the reference compiler does. What the
runtime writes for each kind of editing was set against the reference
compiler's output line by line, and the tests keep that output.

**A number is rounded from its exact value, half way to even.** The digits
come from the framework's own conversion, which is exact to any length, and
are then laid out as the format asks. The framework rounds a number that is
exactly half way upwards, and the reference compiler's library to the even
digit, so that case is settled here: where twenty digits past the last one
kept still look like a half, the number's whole expansion is taken and
looked at. It is rare, and only it pays for the long conversion.

**`G` editing follows the rule of the language for the number's exact
value.** A number is written without an exponent where it lies between a
tenth and ten to the count of digits, each less half a unit of the last
digit written, and with one otherwise.

- **The number is rounded to its digits first, and where the point then
  falls says the form.** That is the rule, in the words later standards
  give it, and it needs no limit worked out: the digits come from the
  number's exact value. A number within a bit of a limit so falls on
  the side its value puts it.
- **The reference compiler differs there, and is not followed.** Its
  library works the limits out in floating point, and a number within
  a bit of one may fall on the other side: the number of double
  precision nearest 0.999995 is below it and rounds to `0.99999` in
  five digits, and that library writes `1.0000`. The runtime did the
  same steps for a time and wrote the same; it was measured, and the
  rule taken. `VARIANCES.md` has the row and what was measured.
- **The number is then written as `F` writes it**, in the field less the
  blanks that stand for the exponent, four or the exponent's digits and
  two. A number that fills that narrower field fills the whole with
  asterisks. The scale factor counts only where an exponent is written.
- **A value that is no number is written and read as its own letter has
  it**: an integer as `I`, a logical value as `L`, characters as `A`.
  The digits after the point may then be left out.
- **`ES` of Fortran 90** is `E` with one digit before the point whatever
  the scale factor, and is taken as the other small forms of that
  language are.
- **`EN` of Fortran 90** writes an exponent that is a multiple of three,
  with one to three digits before the point, the number rounded to
  those and its decimals from its exact value. Where the rounding
  carries, the number is a one and zeros with a digit more before the
  point, or with one digit and the next exponent. The reference
  compiler settles how many digits to work out before it rounds, from
  an estimate, and for a number within a bit of a power of ten writes
  a digit less or cuts the last one off; that is not followed either,
  and `VARIANCES.md` has the row.
- **A scale factor with `F`** moves the point of the number written, and
  is given to the rounding as so many more digits to keep, so that no
  digit is worked out from a product.
- **`SP` has a number that is not negative written with a plus sign**,
  an integer or a number of any other editing, from there to the end of
  the statement or to an `S` or `SS`, which take it back.
- **`T`, `TL` and `TR` say the column the next item begins at**, counted
  from the first, or back or on from where the record has come to. A
  record written is as long as the furthest column written, whatever
  was written after it further left, and columns passed over are
  blanks; `TL` does not go back past the first column.

**A field read as a number is read as the reference compiler's library
reads it.** The language says what a field of digits, a point and an
exponent is, and leaves the rest, which programs meet all the same: a
field with a sign and nothing else, a blank inside an exponent. So the
reader is written to that library's answers, which the cases below
gave, 1,134 of them:

- **A blank counts for nothing, or for a zero**: `BLANK` in `OPEN` says
  which for the unit, nothing by default, and `BN` and `BZ` in a format
  say it from there to the end of the statement. Blanks before the
  field's first character never count, and a field of blanks is zero.
  As zeros they count in the exponent too, so that a short number at
  the left of a wide field is a large one.
- **A sign with nothing after it is zero.** In a field read as an
  integer it is no number, unless blanks are zeros.
- **An exponent follows `E`, `D` or `Q`, in either case, or a sign
  alone.** Blanks straight after the letter never count, and it has to
  have a digit.
- **No exponent beyond 9999 either way**, counted once the point is
  where the format puts it for a field that has none: such a field is
  no number, where a smaller exponent that the type cannot hold gives
  an infinity or a zero.

**A unit no `OPEN` connected is opened by the statement that uses it,
where the context names the file.** The language leaves it to a compiler
which units a program may use unopened, and compilers since the first
on Unix connect any unit, to a file `fort.` and the unit's number in the
working directory. A library does not: it would leave files wherever its
host happens to run. So a context has an option,
`ImplicitOpenFileNameTemplate`, nothing by default, and the statement
fails as it did.

- **Given the template, the statement opens the unit as an `OPEN` that
  names the file would**, and goes on: for formatted transfer where the
  statement has a format, and for unformatted where it has none, in
  sequence either way. `ENDFILE` opens for unformatted transfer, which
  is what the reference compiler was seen to do; `REWIND` opens nothing
  and `BACKSPACE` fails, as there. Access by record number is never
  implied, having a record length to say.
- **The template is the file's name with `{unit}` for the number**:
  `fort.{unit}` is the name compilers use, and `{unit:000}` writes the
  number by a format of the platform's. `{env:NAME}` is an environment
  variable. Named placeholders, since the template is written in a
  settings file by whoever runs the program; a numbered one would be
  the platform's own notation and say nothing there.
- **It is taken apart once, when the context is made**: the variables
  are read then and never again, a placeholder that is not known or a
  variable that is not set is refused then, and a name is afterwards
  the pieces with the number between them. A template without `{unit}`
  is refused, since it would give every unit one file.
- **What the name stands for is the `FortranIO`'s to say, as for any
  file.** The request says that no `OPEN` asked for it, `IsImplicit`,
  and a rule may take files by that: to memory, to a folder, or to no
  provider, which refuses them.
- **A program run on its own has `fort.{unit}`**, with the console and
  the command line it has for the same reason: it is then the program
  the reference compiler would have built.

**A format given by a variable is one of the formats its unit assigns the
variable.** `ASSIGN 10 TO F` gives the variable the label's number, as
it does for an assigned `GO TO`, and `WRITE ( 6, F )` tests the variable
against each label of a `FORMAT` statement that an `ASSIGN` of the
method gives it, and passes that statement's text. The texts are
constants of the method, so nothing is looked up when the program runs
but the number.

**A function of the language passed as an argument is a method of the
runtime.** The language lets a program pass one under its specific name,
`SIN` or `DSQRT` or `IABS`, and not one that converts a type, compares
character values, or takes any number of arguments. A passed procedure
is the address of a static method and what it belongs to; the runtime's
`FortranSpecificFunctions` has such a method for each name, which gives
what the function gives where a program refers to it, and the unit
passes that with its own library for what it belongs to, which the
method does not look at.

**At a `PAUSE` the context tells whoever listens, and the program goes on
only where the answer is to.** The statement once stopped a program
until its operator had it continue, and the language says no more of
it than that: execution ceases, what follows the word can be seen, and
resuming is not the program's to do. Compilers agree on nothing beyond
that, `VARIANCES.md` has two of them. So the context has an event,
`Pausing`, with what the statement has after the word, the program unit
it is in and the library that unit is of, and whoever handles it is the
operator: the answer is to resume or to stop.

- **Nobody told, the program ends there**, by the exception `STOP` ends
  it with. A program that pauses cannot go on until something is done,
  and with nobody to do it the reference compiler's program ends too.
  Nothing waits, so a host is not held.
- **The exception says why, and who**: its `Reason` is that the program
  paused, where it is `STOP` or `CALL EXIT` otherwise, its `Text` has
  what the statement said, and its `Library` and `ProgramUnit` are
  those of the statement, for a `STOP` as for a `PAUSE`. Its code is zero, as the reference compiler's
  program ends with, which a host is not to take for a program that
  came to its end.
- **A context that uses the console asks at the keyboard where nobody
  is told**, in the reference compiler's words and on the error unit:
  the line typed has the program go on where it is `go`, and anything
  else ends it, the end of the input too.

`STOP` writes what follows it on the error unit, `STOP 7` or `STOP DONE`, and
ends the program: with the number where it has one, which a program run
on its own gives its system, and with zero otherwise. A `STOP` by itself
writes nothing. The exception has the characters as its `Text`.

**A character array named as a format is its elements end to end.** The
language has it so, and programs that build a format in pieces rely on
it; an element of one is that element alone.

**`ENDFILE` makes the record before the unit's position the last.** The
file is cut there, as a `WRITE` in sequence cuts it, and the unit is
left after its end: a `READ` finds the end of the file, and `BACKSPACE`
steps back over that end before it steps over a record.

**`INQUIRE` answers of a connection what `OPEN` made it**: `ACCESS`,
`SEQUENTIAL`, `DIRECT`, `FORM`, `FORMATTED`, `UNFORMATTED`, `BLANK`,
`RECL` and `NEXTREC`, by unit and by file. Where nothing is connected
the words are the reference compiler's, `UNDEFINED` and `UNKNOWN`, and
so is the record length of a unit read in sequence, the largest
integer, which says that it has no limit.

**Formats are set against the reference compiler by cases that are made.**
A list of formats and a list of values give a program that writes each
value with each format; what the reference compiler's build of it wrote
is kept in a file beside the runtime's tests, one case a line, and a
test writes every case again and compares the fields character for
character. A value is kept as its bits, so that the test is given the
number the program had and not one read back from decimal. The limits
of `G` have a file of their own: each limit and the numbers one bit to
either side of it, in both precisions. The cases where that compiler
departs from the rule are in a file apart, with the field the rule
gives and the field it wrote, and the test for them holds the runtime
to the first and away from the second. Cases that read have a field
where the others have a value, and the number the reference compiler
read from it.

**Text in sequence is lines, and bytes.** A unit opened for formatted
sequential access reads and writes records that are lines. Reading finds
the end of a line in the bytes itself, in a part of the file read ahead for
the unit, and takes a line feed, a carriage return, or the two together for
it, so a file made on one system is read on any other. Writing ends a
record with the running platform's line ending, which is what the reference
compiler writes there, or with whatever `NewLine` is set to. A record
written becomes the last of its file, as the language has it: what followed
it is cut off when the unit is next rewound or closed. Nothing is decoded
or encoded on the way, so text that is not ASCII passes through as the
bytes it is.

**An unformatted file of the other byte order is read and written.** A
file is in the order of the machine that runs the program unless
something says otherwise, as in FORTRAN, where the standard says nothing
of it and each compiler has an extension. Four places can say it, and the
first that says one decides:

1. *The file a provider gives*, `FortranFile.ByteOrder`, set when the
   file is made. A rule of the `FortranIO` may say one, `ByteOrder`,
   which the disk's provider gives every file the rule takes, so which
   files are of an order is a matter of the rules: the name, the program
   unit, anything the request holds. The request has what the statement
   asked for, to be seen and not obeyed.
2. *`CONVERT=` on the `OPEN`*, `NATIVE`, `SWAP`, `LITTLE_ENDIAN` or
   `BIG_ENDIAN`, which the translator passes as one more argument given
   by name. It is outside FORTRAN 77, and is taken because the reference
   compiler and Intel's give it one meaning; `SWAP` is the reference
   compiler's alone.
3. *The context*, `FortranIOContext.ByteOrder`, from
   `FortranContextOptions.ByteOrder`.
4. *The shared `FortranIO`*, `ByteOrder`, for every context given it.

- **The order is the reference compiler's own:** what is said from
  outside the program before the statement, and the statement before a
  default, so that a host can put a program right without translating it
  again. The reference compiler's environment variable is not read: a
  context's variables are for what the program asks for, and the
  options say it with a type.
- **It ends as one flag of the unit**, set when the file is opened and
  kept: whether the file's order is the other than the machine's. A
  `CONVERT=` on a unit that is connected already says nothing, as with
  the reference compiler.
- **Every number of an unformatted transfer is turned round** on the
  way, in sequence or by record number, by the size the item's call
  gives, and so are the counts around a record in sequence. Text is
  left as it is, and a formatted file has no order to turn.
- **A file of the other order read as the machine's** has counts that
  mean nothing, as often as not a huge one. A record of a megabyte or
  more by its count is set against the file's length before a buffer is
  made for it, so such a file fails its first read and takes no memory.

The bytes written are the reference compiler's for the same statements,
and a file of its writing is among the tests; Intel's compiler was seen
to write the same but for a `LOGICAL` that is true, which it writes as
-1 in either order.

`ByteOrderBenchmarks` sets records in sequence of the other order
against the same in the machine's, each an integer and an array of seven
double precision values, in a file in memory, three runs:

| A run of 64 records | The other order, over the machine's | The machine's again, over the machine's |
|---|---|---|
| read | 1.39, 1.38, 1.36 | 1.00, 1.00, 1.00 |
| written | 1.62, 1.62, 1.59 | |

That is 35 to 70 ns a record for its two items and two counts. A unit in
the machine's order pays one test for an item, of a value the context
holds; what that did to it was not measured, the benchmark tool having no
way to set one build against another.

**Text by record number is records of one length, with no line endings.**
A unit opened for direct access and formatted holds records of the
length `OPEN` gives, in characters, and a statement names its record by
`REC` and has a format. It is laid out as the reference compiler lays it
out, and is the nearest thing in the runtime to an internal file: the
same format, items and buffer, and a record of a fixed length at the end
of them.

- **Writing fills the record with blanks** after what the items wrote,
  and writes it whole, with nothing to end it. One longer than the
  unit's fails the statement with the end of the record, -2, and is not
  written.
- **Reading takes a field past the record's end as blanks**, as text in
  sequence does, and a last record that the file ends in the middle of
  as followed by blanks.
- **A slash in the format moves to the record after**, read or written.
- **A record never written is zeros**, where a file has records after
  it, since that is what a file holds where nothing was written.
- **A record that is not there** fails a read with 5002, by number or
  reached by a slash.
- **The language has no list-directed transfer by record**, and no
  record number for a character variable; the translator refuses both.

The bytes written and the status of each statement are checked against
the reference compiler's for the same program.
[`VARIANCES.md`](VARIANCES.md) has the four places it is not followed.

`DirectTextBenchmarks` sets a record of 40 characters by number against
the same text as a line in sequence, a format of one item, in a file in
memory, three runs:

| A run of 64 records | By number, over in sequence | In sequence again, over in sequence |
|---|---|---|
| written | 0.88, 0.88, 0.88 | 1.01, 1.01, 1.00 |
| read | 0.99, 0.98, 0.99 | |

A record by number has no line ending to add or to look for. Text in
sequence passes one more test for a record than it did, whether its unit
is one for direct access; what that did to it was not measured, the
benchmark tool having no way to set one build against another.

**A character variable read or written as text is an internal file.** The
statement gives the variable's address, the length of a record, and the
number of records: one for a variable, an element or a substring, and one
for each element of a whole array. Everything else is formatted or
list-directed transfer as it is for a file, so a format behaves the same
whatever its records are written to. A record is written to the variable
when it is whole, blanks after what was written, and one that does not fit
is not written at all.

**The screen and the keyboard are units 6, 0 and 5 until a file is opened
on them, and are asked for as any file is.** An asterisk for the unit is
6 to write and 5 to read. What each is, is asked when the unit is first
used, in the two places a file name is asked in:

- **The context's own first**: the writers and the reader a host set on
  it, `Output`, `Error` and `Input`. `UseConsole` sets the three to the
  process's console.
- **Then the providers**, with a request that has no name and says which
  of the three it is for. `ConsoleFileProvider` takes those requests and
  gives the process's console; the providers for files take none of them.
- **Where nothing gives one**, what is written is dropped and a read
  finds the end of the file, `FortranFile.NullConsole`: a console that
  is not there, which takes bytes in order alone as a console does, so
  that a program does on it what it would do on one. That is what a context
  gets without asking: it is one of perhaps many in a process, on as
  many threads, and the console belongs to the process and not to any of
  them.

A provider is asked once for each, and its file kept until the context
is disposed, or a `CLOSE` or an `OPEN` on the unit ends its being the
screen. A host that sets the context's own writer afterwards has it take
over, and gives the unit back to the providers by unsetting it. So a host
can send one context's screen to a log by a provider with a condition,
wrap it, or see which program unit wrote to it first; which unit writes
each line a file asks the context, `CurrentProgramUnit`.

**The screen and the keyboard are files that cannot seek.** A
`FortranFile` says so with `CanSeek`, and the same holds for any file a
provider gives that takes bytes only in the order they come, a pipe say:

- **It is for text in sequence.** An `OPEN` for direct access is refused,
  a `REWIND` leaves it as it is, and a `BACKSPACE` is refused.
- **It is never cut off.** A file that can seek ends after the last
  record written, which the runtime sees to; this one is never asked.
- **A read gives what has come**, and nothing only at the end, where a
  file that can seek gives fewer bytes than asked only at its end.
- **Nothing is read ahead of the line a statement wants.** The runtime
  asks the file again only when it holds no whole line, and a keyboard's
  file gives a line at a read, so a prompt written after a `READ` cannot
  come late. A carriage return at the end of what has come ends its
  line there; the line feed that may follow is not waited for, which at
  a keyboard would be the next line, and is skipped when it comes.
- **A keyboard that has ended may be asked again**, and is, where a file
  read again after its end is an error.

`TextWriterFile` and `TextReaderFile` are such files over a writer and a
reader of text, and are what the context's own three and the console's
provider are made of. Here alone bytes become characters, since a writer
takes characters and has an encoding of its own:

- **A character whose bytes come in two calls is written when the second
  has come**, by a decoder that keeps what a call left unfinished.
- **The program's bytes are taken for UTF-8**, of which ASCII is a part,
  unless the file is told another encoding: a program written for
  Latin-1 otherwise shows a mark for every byte past 127.
  `ConsoleFileProvider.Encoding` says it for the console.
- **A line of ASCII is widened and not decoded.** `ConsoleLineBenchmarks`
  sets a line of 40 characters written to the screen, a writer that
  counts and keeps nothing behind it, against the same line written to a
  file in memory, three runs each:

  | The screen is reached | Ratio to the file |
  |---|---|
  | as before it was a file: a string made of the line, and written | 1.38 to 1.40 |
  | as a file, every line through the decoder | 1.55 to 1.58 |
  | as a file, a line of ASCII widened | 1.23 |

  The first allocates a string for every line and the other two nothing.
  A line with a byte past 127 in it, and every line in an encoding that
  is neither UTF-8, ASCII nor Latin-1, goes through the decoder.

One thing is as it was and differs from the reference compiler: after a
`CLOSE` of unit 6, a `WRITE` to it fails as to a unit that is not
connected, where the reference compiler opens a file named for the unit.

**List-directed output is laid out as the reference compiler lays it out.**
The language leaves the layout to the compiler, and a program written
against one compiler reads what that compiler writes, so the runtime
writes the same: a blank to begin the record, an integer in eleven columns,
a number to all the digits its type holds, plain where it is neither very
large nor very small and with an exponent otherwise, a character value as
it is, and a blank between two items unless both are character values. The
record is one line however long. Reading takes values apart at blanks,
commas and the ends of records, with what the language allows there: a
value in apostrophes or quotation marks, which may run on into the next
record, a count and an asterisk before a value given several times, two
commas for an item that keeps its value, and a slash that ends the list.
The item's own type says how its value is read, as with a format, and the
item's call is the same call.

**A main program is a method that takes nothing.** It is emitted like a
subroutine, under the program's name, or `MAIN` where the source gives it
none. What starts it is not the translated code's business: a host calls
the method, and a project scaffolded as a program gets a `Main` that
does.

**What a program takes from its compiler's library, the context supplies.**
Procedures that no standard of the language defines are called by the
reference sources and by most programs of their time: `EXIT`, `IARGC`,
`GETARG`, `GETENV`, `DATE_AND_TIME`, `SYSTEM` and `FLUSH`. A call of one is written
on the program's context, which has a method for each. They are the
context's because they are about the program and not the library: its
command line, its clock, which the host can replace, and whether it may
have the operating system run a command, which it may not unless the host
says so. `EXIT` throws as `STOP` does. `FLUSH` has the file of a unit
hand on what it still holds, a buffer's or a snapshot's, and of every
unit where it names none, which the reference compiler takes and Intel's
does not; a unit that is not connected is left. A procedure of the program that has
one of these names is the program's own and is called as any other.

## The validation suite of the language prints what the reference compiler's builds print

The reference sources do not use all of FORTRAN 77, and their tests
cannot show that the rest is translated rightly. What does is a suite
made to test a compiler of the language, and a tool that runs it both
ways.

**`tools/conformance` sets a translation against the reference
compiler.** Its `suite` command translates every program of a folder as
one library, with the command, as a user would; builds it; builds each
program with the reference compiler too; runs both, each in a folder of
its own with the program's data on the keyboard; and compares what they
print line for line, and what they end with. It is run by hand: it needs
that compiler and takes minutes, and the pipeline that builds every
change is to stay quick.

**The suite is the validation suite of FORTRAN 77 of the United States'
standards institute**, version 2.1: 192 programs that test a compiler
statement by statement and say of each test whether it passed, and nine
files of data. Translated as one library, 271 program units, every
program prints what the reference compiler's build of it prints, 10,464
lines, and ends with the same status. Four of the suite's tests fail
under the reference compiler, in three programs, and the same four fail
here.

**It is kept with the tool**, under `Suites/fcvs21` in the tool's
project, byte for byte as the institute published it but for two lines
taken off 40 of its programs, which no compiler takes as they were
archived. The README beside it has where it is from, the institute's
statement on its use, and the alteration; `NOTICE` says that it is not
this repository's work. The tool's `verify` command fetches the archive
it came from, as sources are fetched, and shows that the copy kept is
that archive and the one alteration.

**A construct is tested as it is built**, by a small program of this
repository's own in the emitter's tests, with what the reference
compiler's build of it printed beside it. Running those needs no
FORTRAN compiler; writing one does.

## A project is translated apart by the summaries of those it calls into

What a unit shows another is its summary, above; what a project shows
another is the same, gathered. Each project a run translates writes
`<name>.fortrania-summary.json` beside its project file: for each of its
sources the class it became, and for each procedure its interface, what
it does with each argument, how deep a call of it can go and how deep
beneath it a procedure it was passed can be called; and the project's
working region, its own bytes and what a call into it can reach. Its
assembly carries it, and a project that calls into it is translated
against it, reading none of its sources.

- **The summary is part of what is built, so it is kept with the
  source.** It lies beside the project file and is committed with it, as
  `packages.lock.json` is; a diff of it says when what callers see has
  changed, and a checkout whose translation is committed can be built
  without translating, its summary there to embed. A run may keep it
  elsewhere, `TranslationProject.Summary` or the command's `--summary`.
- **What each argument is used for is the effect, not the uses.** A unit's
  summary says what its own statements do with an argument and where they
  pass it on; a caller in another project cannot follow where it is
  passed, since it reads none of the project's sources. So the summary
  carries the answer `ArgumentEffects` works out over the whole project,
  the projects it calls into counted too, and where each argument is
  passed is left out.
- **Translated one project at a time, a translation gives the same files
  as all at once**, byte for byte. Verified on the reference sources: the
  test program translated against the main library's summary, with the
  toolkit's sources gone, gave the same 593 files and the same stack use
  as the two translated together, in 44 seconds where the two take 2
  minutes 46.
- **A procedure to a line.** The toolkit's summary is some 2,000 lines and
  1.1 MB, and is read in a diff as well; the same text is written for the
  same project, so a translation that changes nothing a caller sees
  rewrites nothing.
- **A summary comes in an assembly or as a file.** A reference the options
  name, `TranslationRunOptions.References` or the command's `--reference`, is
  an assembly, read for its resource `Fortrania.Summary.json` without
  being loaded, or a summary file, for a project not built yet; the
  project it holds takes part as one read from its summary does. One that
  an assembly brings has no folder here, and whoever passed the assembly
  refers to it; one a summary file brings is referred to by a project
  file beside the file, where there is one. An assembly without the
  resource is passed over. Two references defining one procedure are
  refused, since a call could not tell which it reaches, and so is one
  holding a project of the run.
- **Told never to fetch, a project whose sources are not here is compiled
  as it was translated last**, read from its summary, where what it wrote is all
  there: the summary, and each manifest with every file it lists. The
  summary alone is not that, since it is committed where the translation
  may not be.

## What is translated is set out in settings files, and the project is its own

A settings file describes FORTRAN to translate: its sources, how they are
translated and where to. The paths in it are taken from where it lies. It
is JSON that may hold `//` and `/* */` comments and trailing commas, as
.NET's own `appsettings.json` may, because a file a person edits needs the
reason beside the setting; standard JSON has neither, and a strict reader
elsewhere refuses such a file.

    {
      "output": "$(IntermediateOutput)/fortrania",
      "sources": [
        { "name": "TestUtil", "files": [ { "paths": [ "testutil/*.f" ] } ] },
        { "name": "TSpiceMain", "files": [ { "paths": [ "tspice/*.f", "tspice/*.pgm" ] } ] }
      ]
    }

- **What changes the code that is written has a group of its own,
  `emit`.** A setting that says neither what is translated nor where,
  but which of two ways the same program is written, is under it, so
  that the root of a file is its sources and its folders and nothing a
  reader has to tell from them:

      "emit": { "textConstantPooling": "disabled", "arrayLoopOptimization": "disabled" }

  **A key there names what the translator does or what the sources may
  do, and its value is a word.** What is switched on or off is `enabled`
  or `disabled`; none is `true` or `false`, so one that comes to have a
  third answer keeps its key, and one that is a number says what it
  counts. The answer of a file that gives none is the first, and for
  these three it is the fastest:

  | Key | Answers | The first gives | The other gives |
  |---|---|---|---|
  | `textConstantPooling` | `enabled`, `disabled` | a method with hundreds of constants that stays fast, and its frame small | each constant where it is used, as the FORTRAN reads |
  | `arrayLoopOptimization` | `enabled`, `disabled` | a long copy, fill or search done by the runtime, several times as fast | the loop alone, some lines shorter |
  | `argumentAliasing` | `forbidden`, `allowed` | scalar arguments kept in locals, faster wherever one is used in a loop | sources that pass one storage as two arguments, which FORTRAN 77 forbids, run as they were written |

  Each is said where it shapes the code, and a remark the translator
  writes beside what one of them would change names the key and the
  answer under its group. A setting that is not for speed says so in
  its row when it joins them.
- **In code the file is `TranslationOptions`, and what one run is told
  `TranslationRunOptions`.** The words of the documents stay: a
  settings file holds settings. The classes are named as the platform
  names what a component is given, options, and a part of the file is
  nested in the class of the whole, `TranslationOptions.SourceOptions`,
  `FileOptions`, `VariableOptions`, `LocalOptions` and `EmitOptions`, so
  that one file has every setting with its default and its reason, and
  a name of one of them meets no other of the platform's. The file's
  class has the plain name, being what a plugin and a host read; the
  run's is met by whoever calls `Translator.Run`, the command above all,
  and is named for that call. What the run says of the runtime it
  compiles against is its own part, `TranslationRunOptions.RuntimeOptions`.
- **The project is what compiles them, and says the rest.** A project,
  `TranslationProject`, is an assembly: its name, which is the assembly's,
  the settings files it is made of, and where its summary is kept. Its
  name is what other projects know it by, the name of its summary and of
  the region of local buffers its code registers at run time, and its
  namespace where nothing else gives one; it is never taken from the
  settings, since every settings file of the project would have to say
  the same, and a build gives it as it gives the assembly its name. What
  the assembly is besides, its framework, how it refers to the runtime,
  whether it is an executable, is its project file's, as a project says it
  of the `.proto` files it compiles. Settings of a project once stood in
  the file, and were read only to write a project file the first time,
  after which they said nothing.
- **The settings files of a project are one translation.** Their sources
  call each other freely, in both directions, and share one region of
  local buffers, laid out over all of their procedures: a project of
  two files that never call each other needs as much as the larger, not
  both. So a project is translated whole or not at all; there is no
  freezing one of its files and translating another, which would move the
  region under the frozen file's code.
- **A run translates one project or several.** `Translator.Run` takes one
  or several, and those of one run call into each other: one translated
  with those it calls into is translated as it is against their
  summaries, above. Nothing is inherited from another file, so two that
  read one download each say where it is.
- **Each source is a class.** A source is one FORTRAN library: its files,
  always given as a list, and a name that is its class. Two libraries of
  one project stay two classes, so that a library's class is the same
  however it is packaged and two libraries may each have a routine of one
  name. A settings file may give its classes a namespace of their own; the
  project's name is the default.
- **A class may not have the name of a part of its namespace**, which C#
  allows and every use of the name then trips over. The translator refuses
  it and asks for a class name; it does not rename by itself, since the
  class would then not have the name that was written.
- **`output` says where a settings file's sources are written, and has no
  default**, so that nothing is written to a folder nobody named; `"."`
  is the settings file's own. Every relative path is taken from where the
  settings file lies, so that projects whose settings lie apart refer to
  each other from where each is. Two settings files of a run may not be
  written to one folder, where each keeps a manifest of its own.
  Translated sources go to a folder of their own there, a folder per
  source, and a new translation removes there only files that say they
  were generated. The classes are partial, so hand-written files beside
  them add to the same classes.
- **When to translate is not the settings' to say.** A file is translated
  when the project is; whether the project is, its build says, as protobuf
  leaves a file out of generation by an item's metadata and not by the
  file; *A project translates its FORTRAN as it builds* has how.
- **References between projects follow from the calls**, since the
  translator knows which source defines every routine called; there is
  nothing to say of them. Projects that call each other in a circle are
  refused, since their regions are laid out one after another; sources of
  one project may call each other freely.
- **All of it or none.** The settings are checked, every source read and
  checked, and every unit emitted before the first file is written, so an
  error anywhere leaves what is on disk as it was. A file whose text is
  already what it should be is not written again, and a build that looks
  at dates sees no change.

**A source's files are what its paths find, less what it ignores.** Each
entry of `files` is an object, its `paths` and `ignores`, and the platform
it is for where there is one, below:

    { "paths": [ "$(Toolkit)/src/**/*.f" ],
      "ignores": [ "**/test_*.f", "regex:^spicelib/zz.*\\.f$" ] }

- **One shape.** A list is a JSON array, never a string with a separator in
  it: a separator such as `;` may be part of a file's name on every
  system, and an array keeps a comment beside each item. A bare string for
  an entry would be a second way to say the same thing.
- **A path is a glob.** Any part may have `*` and `?`, and a part that is
  `**` stands for any number of folders, none among them; as the last
  part, for every file beneath. The folder before the first part with a
  wildcard is the path's root. A name is compared as the file system
  compares it, and a folder a link leads to is not followed beneath `**`,
  which could lead in a circle.
- **An ignore filters what the paths found, and wins.** It is a glob, or
  a regular expression after `regex:` (`glob:` may say the first). It is
  matched against a file's path from the root of the path that found it,
  parts joined by `/`: not the full path, which holds the machine's own
  folders, nor one from the settings file, from which a variable may lead
  anywhere. Both kinds ignore case, so that one settings file ignores the
  same files everywhere. A glob matches the whole of that path, so
  `**/test_*.f` is a name at any depth; a regular expression matches
  anywhere in it unless anchored, as `Regex.IsMatch` does, and runs
  without backtracking, so that none can take time without end. A path
  whose every file is ignored found what it names; one that finds nothing
  is an error.
- **A regular expression only filters.** Finding files needs a folder to
  list, which a glob says and a regular expression does not, so `paths` are
  globs alone. The prefix is the one Mercurial's patterns take, `re:`
  written out: `:` stands in no file's name on Windows but after a drive.
- **A build watches the paths, and is told what was ignored.** A file that
  comes to match a path is a change, and the build translates again. One
  the settings ignore is written to the inventory as ignored, so that its
  being there is no change; a new one is, once, until the inventory says
  so.

**A source may take a routine from another platform's copy, and its
library chooses which runs.** FORTRAN that runs on several platforms often
comes as a copy for each, alike but for a few routines. An entry of a
source's `files` that says a platform names files that stand in for the
source's own on it:

    { "name": "Core", "files": [
        { "paths": [ "linux/*.f" ] },
        { "paths": [ "windows/zzplatfm.f" ], "osPlatform": "windows" } ] }

- **Each unit of a platform's files is a variant of the unit of its name**
  among the source's own, those of the entries that say no platform, the
  base, which runs wherever no variant does. A source has to have files
  of its own; a variant with no base is refused, and so is one that is not
  called as its base is: the same procedures, the same arguments, the same
  C# signature, since callers are written against the base.
- **The platform is .NET's: `osPlatform`, `processArchitecture`, or
  both.** A system is named as `OperatingSystem.IsOSPlatform` names it,
  `windows`, `linux`, `macos`, and is not checked, since .NET's set is open:
  a name it does not know runs where a context is told it is on that
  system and nowhere else. An architecture is a member of .NET's
  `Architecture`, a closed set, so any other is an error. Of the variants
  that suit a platform, the one that gives both is chosen first, then one
  that gives the system, then the architecture; among equals, the first
  given.
- **One class still, and the choice is made once.** The unit is written
  for each platform under names derived from its own, `_ZZPLATFM_windows`
  and `_ZZPLATFM_base` in `ZZPLATFM.windows.g.cs` and `ZZPLATFM.base.g.cs`,
  each with its own saved state, and `ZZPLATFM.g.cs` holds a method of
  the procedure's own name that calls the one chosen. The library's
  constructor chooses, from its context, into a field that is zero for the
  base; a call costs that field's test and is compiled into its callers.
  One package serves every platform, which a choice made when the
  translation is compiled would not.
- **The context says which platform it is on.** `FortranContext.IsOSPlatform`
  answers from the machine, or from `FortranContextOptions.OSPlatform`
  where a host gives one: a host on Linux can run what was translated for
  Windows, to test it above all. A given system is matched by its name
  alone, without regard to case, `macos` and `osx` being one as they are
  to .NET; no other name is taken for another, so as not to close the set.
  A record written as text ends as that system's lines do unless
  `NewLine` says otherwise, so what the program writes and what a variant
  expects of its files agree. The architecture is the process's and
  cannot be given: a variant for another would run on this one all the
  same, and a test of it would test nothing.
- **To every caller the variants are one procedure.** In the graph of
  calls the method of the procedure's name calls each variant, so a
  caller has room beneath it for the deepest; what the procedure does to
  an argument is what any variant does; and the project's summary holds the
  procedure once.

**A project file is written only when asked.** A run told to scaffold,
`TranslationRunOptions.Scaffold` or the command's `--scaffold`, writes a
project file of the project's name in its folder, the folder of its
summary, where there is none, and a `Program.cs` where it has a main
program, which makes it an executable: a whole project from nothing, which
from then on is whoever's has it. What of the translation lies outside that
folder, which the SDK does not find by itself, the project file includes.
What a scaffold writes is the run's to say, as all of it is the project's
once it is written:

- **An executable has one entry.** With several main programs the run
  names the one its program starts with, and until it does the scaffold
  is refused.
- **The framework** is .NET 10's unless the run gives another.
- **The runtime is referred to in one of three ways.** By default as its
  package, in the translator's own version, which needs nothing of the
  repository and holds wherever the project is put. As a project, where
  the options give its path. Or as its package with no version, where the
  options say to omit it and the version comes from elsewhere: central
  package management is the usual case, which refuses a reference that
  carries a version and names it in a list of the repository's. It is
  asked for and never worked out, because a reference that nothing gives
  a version does not fail: the restore warns and takes the lowest version
  there is.
- **Each project it calls into that has a project file** is referred to
  by it.

**What a translation does beyond translating is a plugin's.** Mending one
routine for the platform it runs on, adding a licence notice to every file,
writing a report: none of it is the translator's to know. A plugin is a
class of its own assembly that implements `ITranslationPlugin`, and is
called before and after each stage, reading, analysis and writing, with
one `TranslationContext` that holds more as the run goes. It can bring
whatever it needs, a C# syntax tree and its rewriters among them, and the
translator depends on none of it. It changes the files in `BeforeWrite`,
before they are written: what it makes is what is written, so a changed
plugin rewrites the files it changes and no others, with no `--force`;
and what it reports is one of the translation's messages, with a file and
a line, so an error stops the run before anything is written. A step of a
build that is no change to the translation, packing or checking say, is
MSBuild's own: a target with `AfterTargets="TranslateFortran"` runs after
the translation and before the compiler, translated or up to date.

Settings once listed commands to run after a translation, `onSuccess`,
told in their environment which files were written. A command could change
a file only once it was written, so the translator had to keep what a
command changed until the FORTRAN behind it did, and a changed command
needed every file written again to reach them; it reported nothing a build
could point to; and it ran a program a build step already could. Plugins
and the build's own targets took its place.

- **Named in three places, and loaded once.** The settings' `plugins`,
  paths from their folder that may name variables; `--plugin` on the
  command line; and in a build, a project reference with
  `ReferenceOutputAssembly="false"` and `OutputItemType="FortraniaPlugin"`,
  the SDK's own way to have a project built first and its assembly handed
  over and not compiled against, as an analyzer is. A program that
  translates through `Translator` may also pass plugins it made. An
  assembly named twice is loaded once, and it and its `.deps.json` are
  among what the run read, so a build translates again when a plugin is
  built again. In a build, the reference is the way: a path in the settings
  to a build's output depends on the configuration it was built in.
- **Each assembly is loaded apart, and shares one assembly with the
  translator**, the one that defines the interface, so that both mean the
  same type by it; anything else is the plugin's, found as its
  `.deps.json` says, so two plugins may bring two versions of one library.
  A plugin with packages of its own sets `EnableDynamicLoading`, which
  copies them beside its assembly. It runs in the translator's process
  with the translator's runtime, `net10.0`, and is trusted as the
  settings that name it are, as a project file is trusted with the
  targets it imports: whoever can change either can run code in the build.
- **Called in the order each gives**, `Order`, zero unless it says, and
  in the order given where two give the same. A plugin may change only what
  its method says, today the files' text before they are written, whose
  first line stays the one that says a file was generated, since that is
  what lets a later run remove it. An exception a plugin throws is an error
  naming it and the point.
- **The contract lives in the translator's assembly for now**, in a
  namespace of its own, `Dracocephalum.Fortrania.Plugins`, so that moving
  it to a package of its own when it is settled changes no plugin's
  source. The stages before writing give the projects and messages and
  nothing of the analysis yet: what they hand a plugin is to be shaped by
  a plugin that needs it, and the tree the writers work on waits for *A
  tree between the analysis and the writers*, in `PENDING.md`, before any
  plugin sees it.
- **What the translator's assembly makes public is what runs a
  translation and what a plugin is handed**, and nothing of how it
  translates: `Translator`, its options and the settings, the projects,
  the result with its messages and what it found of a program's layout,
  and the plugin's interface, context and files. The lexer, the
  statements, the symbols, the analysis and the writers are internal,
  since a type made public is a promise to keep, and nothing outside the
  translator is written against them. A plugin loses nothing by it: it
  never was handed any of them. One that comes to need a part of the
  analysis is given it through its context, as the bullet above says,
  and that part is made public then.

**A path may name a variable, so that a shared settings file names no
machine.** Wherever the settings give a path, `$(Name)` stands for a value
looked for first in a local settings file beside them, of the same name
with `.local` before the extension and meant to stay out of version
control, then in the environment, then under `variables` in the settings.
Where a translation's sources are on one machine is said there, and never
in the file that is shared. A variable with no value anywhere is reported
before anything is read.

**A variable can say where to download the folder it names.** Besides a
value, a variable may give an archive's address, its SHA-256 hash and how
many leading folders to drop. When the folder is not there, it is filled
before anything is read; when it is, nothing is fetched, so a developer's
own link to the sources wins and a fresh checkout on a build server fetches
them. The hash is required, and an archive whose hash differs is refused,
so what is translated is always what was named. The archive is written and
expanded beside the folder and moved into place at the end, so an
interrupted fetch leaves no folder that looks whole; an entry whose path
would leave the folder is refused, and links in it are passed over. A value
given by the local settings file or the environment is somebody's own
folder and is used as it is. The formats are those .NET reads by itself,
zip, tar, and tar compressed with gzip, and one it does not: tar
compressed by the `compress` program of Unix, a name ending in `.tar.Z`,
which archives of FORTRAN from the years of the language are still
handed out in. `UnixCompressDecoder` reads that one, some two hundred
lines: a table of strings built as the data is read, with codes that
widen from nine bits to sixteen, and what is left of eight codes passed
over at each change of width, as the program wrote them. It is set
against an archive the format's own writer made, which is a test, and
was set against two real archives of several megabytes, which gave what
another reader of the format gives, byte for byte.

A run can be forced, and then writes every translated file again and lists
it as written, whatever is on disk, for a rebuild that is to start from
nothing.

**A translated file says what it was translated from, and no more.** Its
header names the program unit and the file it came from, without a folder,
so that nothing of the machine it was translated on is in it, and no date,
so that the same sources give the same bytes, and no version of the
translator, so that a new translator changes only the files whose
translation it changes. What a particular library has to say in its
files, a licence notice say, is added by a plugin.

**The source's comments are carried, where they stand.** A comment says
what the code beside it is for, and a routine of the reference sources
opens with its documentation, the disclaimer their publisher's rules require
among it; a translation without them is harder to read and is not
allowed to be published. Each comment line becomes a `//` line at the
indentation of the code it comes before, with the text after the comment
character less the indentation the lines of its block share: in fixed
form that indentation stood for the code's, which the C# has its own of,
and what is lined up within the block stays lined up. Line comments with
a space are C#'s own, StyleCop's SA1005; `f2c` writes `/* */` since C had
no other, and a block comment would need its text kept from holding `*/`.
A blank line stays one, and a run of them is one; a block of comments that
follows code has one before it, as SA1515 asks, and one that comes before
a closing brace has none after it. Where the code does not stand where
the source has it, the comments go where it does: those before the statement that names a
procedure go before its method, those up to the first executable
statement go at the top of the method before what it declares, since
declarations are gathered there; those before an `ELSE` go inside the arm
it opens, and those after the last `END` of a file follow the last
method. An entry point's method has the comments that follow its `ENTRY`.
Comments of an include file are the include file's, and are not carried
into each unit that includes it. Of the reference sources and their tests, 811,320
comment lines, each is carried once; the main and support libraries'
translation grows from 12 to 37 MB.

**A file is written where it is not already what the translation makes of
it.** Its text is compared with the file on disk, line endings aside, since
a checkout may change them: a file the translation does not change keeps
its time and is not compiled again, one changed by hand is put right, and
one that is gone is written. Each settings file's folder of translated
sources lists its files in a manifest, `Generated/.fortrania-manifest.json`,
by source and by name with no folder, so that it may be committed with
them. It is what says a translation is all there, to be compiled in place
of sources that are not; a manifest that cannot be read says nothing is.
Its name is one no settings file has, so a folder of translated sources is
never taken for settings. A file's first line says it was generated, which
is how a file the translator no longer makes is told from one somebody
wrote.

The settings files, the command line and the build step all read into the
same description, kept in the translator's library and not in any of them.

## The command is `fortrania`, and its first word what to do

`Dracocephalum.Fortrania.Cli` is a .NET tool whose command is
`fortrania`, and `fortrania translate csharp` translates to C# the project
settings files make.
It is a thin program over `Translator.Run` and holds no rule of a
translation's own. The package is named for what it is beside the
translator's, a command line; *tool* is a word of this repository's
layout already, for what is never published.

    fortrania translate csharp --name <project> [settings]... [--summary <file>]
                               [--reference <assembly or summary>]... [--plugin <assembly>]...
                               [--force] [--fetch never|once|always] [--inventory <file>]
                               [--diagnostics <file>] [--namespace <namespace>]
                               [--scaffold [--entry <program>] [--framework <framework>]]
    fortrania --version

- **A run is one project, and its name is always given.** `--name` is the
  project's, its assembly's, and is never guessed: a build passes its
  assembly's, and nothing else is the same wherever the project is
  compiled. A project translated against another names the other by
  `--reference`, an assembly or a summary file.
- **Each settings file is named, or those of a folder taken.** Named as a
  folder, or not at all, the command takes every `fortrania.json` and
  `*.fortrania.json` in that folder or the one it is run in, and refuses
  none. It looks in no folder above, so that no file is taken that nobody
  pointed at. Its paths are taken from where it lies, as
  `Translator.Run`'s are, so a translation is the same from whatever folder
  it is started. All of them are the one project.
- **What the project is, is the command's to say**, for a translation
  made from the command line alone: `--scaffold` writes the project around
  it, with `--entry` and `--framework` for what it writes, `--namespace`
  gives its classes another namespace, and `--summary` keeps its summary
  elsewhere than beside the first settings file. `--entry` and
  `--framework` without `--scaffold` are refused, since they would do
  nothing.
- **`--fetch` says when the sources are downloaded, as the translation
  runs**, those the settings say where to download from. `once`, the
  default, downloads a folder that is not there and never again once it
  is. `never` reaches no server: a project whose sources are not on the
  machine is compiled as it was translated last, read from its summary,
  where that is all there, and one with neither fails and says to fetch.
  `always` downloads on every run and replaces the folder, but only one a
  fetch made, which holds the file `.fortrania-fetched` saying what from: a
  folder without it is somebody's own, and is refused and left as it is.
  The new folder is checked and expanded beside the old, which is moved
  aside and back again where the new cannot take its place, so a download
  that fails leaves the sources as they were. Two fetches of the same
  sources at once, as two projects of one build may make, each download
  to a folder of their own, and the one that finishes second takes the
  first's folder. Fetching is not a command of its own: a translation
  fetches what it reads, and no pipeline has yet wanted the one without
  the other.
- **`--inventory` is for a build**: a list of what the run read and what
  its translation is made of, by which the build tells when to translate
  again and what to compile; *A project translates its FORTRAN as it
  builds* has it. It holds every path in full, so it is the build's own
  and lies in its intermediate folder, where the summary, which is
  embedded and committed, holds none.
- **`--diagnostics` writes what the run reported to a file**, in SARIF, the
  format the tools around a build read: the C# compiler writes it, an
  editor shows it against the source, and a host of repositories shows
  it on the lines of a pull request. A format of our own would be
  smaller and was not taken, since nothing would read it. The lines the
  command prints are as they were; the file is beside them, for what
  comes after the run.
  - **Every error and warning is a result**, with its level, its file
    and its line. A message has no rule yet, the messages having no
    codes; the file holds a result without one as readily as with one.
  - **What the run found that is no warning is a note of its own
    rule:** a call that passes one storage as two arguments,
    `aliased-arguments`; a variable off its type's alignment,
    `unaligned-variable`; a call that passes a 4-byte number where 8
    bytes are read, `widened-argument`. Only the translator's caller
    could ask for these before. A call that is warned of besides is
    said once, as the warning.
  - **What is in it is what someone is to look at:** a list that is
    empty means there is nothing to. So how much of the stack each
    procedure takes is not there, being a row for every procedure
    whether or not anything is the matter; a chain that takes more than
    a limit would be, and is `TODO.md`'s.
  - **It is written whether the translation was done or not**, a
    failed one having its errors there, and holds every path in full,
    so it is the build's own and lies in its intermediate folder as the
    inventory does. A program that translates through `Translator`
    writes one with `TranslationDiagnostics.Write`, and reads its
    errors and warnings back with `ReadMessages`.
- **The first word is what to do, and the second what to translate to.**
  Another thing to do, `build` or `run` say, is a word
  beside `translate`, and another target a word beside `csharp`, each
  with options of its own. `translate` is the repository's own word for
  the job, its translator and its translations; `transpile` would say it
  compiles, which it does not. `csharp` is spelled out as other tools
  spell it, and `cs` stays at hand as a shortening.
- **A word or an option may be shortened at a prompt** to any start of
  it that no other shares, as the consoles of network switches and
  `diskpart` take one: `fortrania t cs --name Example --fo`. A word given
  in full is always that word, `--name` beside `--namespace` among them;
  a start that several share is refused with each of them named. Since a
  word added later may share a start, a script, a build file and the
  build package spell every word in full. No library was taken for it:
  the common ones for .NET have no such matching, and the rule is a few
  lines.
- **Not a name made of the target**, as `f2c` and `f2j` are: that needs
  a name for each, and the obvious ones are not all free, `f2fs` being a
  file system and `f2` alone a tool that renames files. The short names
  stay where they clash with nothing: the project is tagged `f2cs` and
  `f2csharp`.
- **One command, and no second name for it.** A tool package gives one
  command, so a short name would be a second package to publish and to
  keep in step, for what a start of each word already does at a prompt.
  A program standing alone is named `fortrania` too.
- **Messages go to the error stream** in the form a build reads, a file
  and its line, and the outcome to the output. It exits with zero when
  it did as asked, one when the settings or the translation failed, and
  two for a command line it does not take.

## A project translates its FORTRAN as it builds

`Dracocephalum.Fortrania.Build` is a package of build targets: a project
that references it translates its own FORTRAN before it compiles, the way
a project compiles `.proto` files, and comes after the projects it
references, so that a build of a solution, of one project or of several
finds everything in order. It is built in `libraries/core` with the
translator and the runtime, so that the three keep one version, and is a
development dependency, which a package of the project does not pass on.

- **A project's settings files are items of their own**, `Fortrania`, as
  its `.proto` files are `Protobuf` items: every `fortrania.json` and
  `*.fortrania.json` in its folder, which a project may take out or add
  to the usual way, `<Fortrania Remove="old.fortrania.json" />`, or turn
  off with `EnableDefaultFortraniaItems`. They are picked up by default,
  where protobuf's are not, since a settings file beside a project is
  there to be translated, where a `.proto` is often another's to import.
  They are no longer `None` items, and an editor offers `Fortrania` as
  what a file is for. The package's props add them, so that they are
  there before the project's own items.
- **The project is named for its assembly.** The build passes
  `$(AssemblyName)` as the translation's name, and all its settings files
  are the one translation; the project file is the project's own, and the
  build never scaffolds.
- **References are what the project references.** The build passes the
  translator the assemblies its project and package references resolve
  to, the framework's left out, and the translator reads the summary each
  translated one carries; *A summary comes in an assembly or as a file*,
  above, has it. MSBuild is the one place references are said, and a
  program that has a translated library only as a package is translated
  against it rightly.
- **The summary is kept beside the project file and embedded**, as
  `<assembly>.fortrania-summary.json` and `Fortrania.Summary.json`, for a
  project that references this one, and a copy is put beside the assembly
  for that project's build to watch.
- **Whether a translation is kept is where it lands.** In the project's
  folder the SDK compiles it as any file there, and the build adds only
  what it wrote there for the first time, which the SDK did not see when
  it listed the folder; whether it is committed is the repository's
  `.gitignore`'s to say. Anywhere else the build adds the whole
  translation to the compilation. The variable `$(IntermediateOutput)` is
  the build's intermediate folder, so that `"output":
  "$(IntermediateOutput)/fortrania"` lies under `obj/`, per project and
  per configuration, and goes with `dotnet clean`; the command, which has
  no such folder, says the variable has no value. A clean removes only
  what lies in that folder, so a translation kept in the project's folder
  stays, and so does the summary.
- **`FortraniaTranslate`**, `never`, `ifChanged` or `always`, is for one
  build, and for the whole project, since its settings files are one
  translation. `never` runs nothing: no settings read, no sources, no
  download. The SDK compiles what the project's folder holds, what a
  translation in the intermediate folder left is compiled as the last
  inventory lists it, and the summary beside the project file is
  embedded; a project told never that has no summary is refused, since
  nothing could call into it. It is protobuf's `ProtoCompile="false"`,
  for a project and not a file. `always` writes every file again. Empty or
  `ifChanged`, the project is translated when what it was made from
  changed.

**The step runs only when its outcome could differ.** A translation that
changes nothing still reads and analyses every unit, eighteen seconds for
the toolkit's library, so the build does not ask the translator. The
command writes an inventory of each run, `--inventory`, as
`obj/fortrania.inventory`: every file it read, the file patterns its
sources name, the files those matched that the settings ignore, and every
file the translation is made of. The build runs the step when one of those
it read is newer than the inventory, when a file that is not ignored comes
to match a pattern or one read or made is gone, when the
command line changes, a new version of the package or other settings or
references among it, or when the copy of a referenced project's summary
changes, which it does only when the summary does, so that a library
compiled again for any other reason translates nothing that calls into
it. A variable's value taken from the environment is not watched; a build
told `always` translates whatever is there.

**A build that does not translate says the last run's warnings again.**
A warning of a translation was seen by the build that translated and by
no later one, since on those nothing ran to say it, though what it is
about was still in the source. The step has the command write what it
reports to a file, `--diagnostics`, as
`obj/<assembly>.fortrania-diagnostics.sarif`, and where it finds nothing
to translate it has the command say the file's errors and warnings
again, `fortrania show diagnostics`, as the lines a build reads for
them. So a warning stays on every build until what it is about is
mended.

- **The command reads the file, and not the build.** A build's own
  language has no reader of JSON, and a task of the package's would be
  an assembly loaded into the build; the command is run already, and
  says a line as it did the first time, so a build shows the two alike.
- **What ran is told by what the run gave**, its exit code, which is set
  only where the command ran: a step that is skipped as up to date
  gives nothing, and that is when the file is said again.
- **The option is a noun and the command a verb.** The option was
  `--report` when it was first built, a word that is both, which reads
  as an instruction to report; the rules for a command line ask a word
  that is not, as `--inventory` is. `show diagnostics` has the verb
  first and what is shown after it, as `translate csharp` has, with
  room for another thing to show. The class that writes and reads the
  file is `TranslationDiagnostics`, one word for the one thing.

**Sources are fetched as the translation runs, once unless told otherwise.** A
package's targets are imported once restore has run, so its first
restore, on a clean machine, cannot fetch anything; the step fetches
instead, as it translates, and only when it is to translate. It passes
`FortraniaFetch` to the command as `--fetch`: `once` unless set, `never`
for a machine that is never to reach a server, where a project whose
sources are not there is compiled as it was translated last, and `always`
to download again on every translation. The policy is left out of the
command line the build compares, since how the sources come is not what
they are translated to.

**The targets run the command as a program of its own**, carried in the
package under `tools/`, with the `dotnet` the build runs on, and load
nothing into the build: Visual Studio and `dotnet build` load build tasks
into different runtimes, and a separate program is the same one for both.
The translator knows nothing of MSBuild. A source generator is not the
way either: one runs inside the editor as the user types, and is not meant
to read thousands of files and write a hundred thousand lines. Its
messages, in the form a build reads, are the build's errors and warnings.

## A package's version is in the code, and the build says what kind it is

`Version.props` holds one number, major, minor and patch, and it is the
next release's. Every package built beneath the file takes it, so the
translator and the runtime always carry the same one, which is how a user
knows which runtime a translation runs on. A component that is versioned
apart carries a file of its own, found first; none does yet.

What follows the number is not written anywhere. A build is one of three
kinds, and says which: one that is published nowhere, on a developer's
machine or for a pull request, `0.1.0-dev`; the
pipeline's build of the default branch, `0.1.0-ci.42`, with the pipeline's
own counter; a release, `0.1.0` and nothing after it. So no commit exists
only to change a version for a build, and a version cannot be told what it
is not: a package without a label was built as a release. The counter
stands after a dot, where it is compared as a number.

**Two registries, and each takes one kind.** The pipeline's builds go to
the package registry the host keeps beside the repository, which only
those with access read, and the oldest are removed there as new ones
arrive, since they are of no use once a few newer exist and the space is
limited. Releases go to nuget.org and nothing else does: a version there
is permanent, and whoever reads it should be able to take it for
finished.

**A pipeline for each kind, and they share their steps.** `dev` runs for
a pull request: it restores from the lock files, builds and runs the
unit tests, and has nothing that publishes, so nothing a pull request
starts can reach a registry. `ci` runs for the default branch: the same
steps, then it packs, and *Deploy* publishes exactly the packages that
run tested. The steps are written once and both call them. Each names
what it is started by: `dev` everything a build reads, `ci` what a
package is built from, so a change to the tools or to tests alone is
built and tested as a pull request and publishes nothing when it is
merged. Neither is given a secret: the registry beside the repository
takes the run's own token, which may write this repository's packages
and is gone when the run ends.

**A package has a page of its own.** `PACKAGE.md` beside a project file
is packed as the package's `README.md`, which is what a registry shows of
it. It is written for someone who has only the package: what it is, the
few lines that use it, what it does not do yet, and whole addresses for
the rest. The component's `README.md` is for someone in the repository,
with links that hold only there, and is not packed. A change to a
`PACKAGE.md` alone starts the pipeline that publishes, as no other
document does, since it changes what a package holds.
