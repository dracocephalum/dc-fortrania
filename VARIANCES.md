# Variances

Where translated code or the runtime knowingly behaves otherwise than the
reference compiler does, for what the language leaves to a compiler.
Everywhere else the aim is the same behaviour, and a difference not listed
here is a fault.

The list is the whole of them. A change that makes another adds its row in
the same change. The last two sections are of another kind: what a second compiler
was seen to do in the same places, and where a result is one of several
that are all right, and which is used. [`PENDING.md`](PENDING.md), *A setting for each variance
from the reference compiler*, has what is to become of the rows below: each
is to get a setting that turns the reference's behaviour back on, when a
program is met that needs it.

## The compiler's library

| Where | The reference compiler | Here | Why |
|---|---|---|---|
| `CALL SYSTEM` | has the operating system run the command | runs nothing and gives status -1, unless the context's `AllowsCommands` is set | a library is not to start programs on its host's behalf unasked |
| The variables of a common block | puts each on a multiple of its size, leaving bytes unused before a number of eight bytes that follows one of four, and warns | puts each straight after the one before, as the language has it | a unit that lays the block out with other variables, an array of words over two numbers, must find them where the language says; the reference compiler does the same when told not to align |
| Two libraries that name one common block | share it, being one program | share it where they are of one project, and each have their own where they are of two | libraries by many hands meet in a name by chance, and would write over each other; `PENDING.md`, *Common blocks: what is left*, has how a wider sharing is to be said |
| `PAUSE` | writes `PAUSE` and what follows it on the error unit, then waits for a line from the keyboard: `go` goes on, and anything else, the end of the input too, ends the program with status 0 | tells whoever listens for the context's `Pausing`, and goes on only where the answer is to; with nobody told it ends the program, and asks at the keyboard as the reference compiler does only where the context uses the console | a library has no keyboard to ask at and must not hold its host; a host that listens is the operator the statement was written for |
| A routine with so many small local arrays that they do not fit the stack together, two thousand of 3 KB say | keeps them all on the stack, and ends with a fault | keeps a page of them on the stack and the rest in an arena of the context's | the sum is what the stack has to hold, and no one array is large |
| A routine that calls itself with a local array too large for the stack | keeps the array on the stack at every call, and ends with a fault when the stack runs out; its options that move arrays off the stack are for arrays sized as the routine is entered, and leave this one where it is, as Intel's does | takes it from an arena of the context's at every call, which the machine's memory ends | a host is ended by a stack that runs out, and cannot catch it |
| `IARGC` and `GETARG` | give the command line of the process | give the command line the context was told, none unless it was told one | the process's command line is its host's, not the library's |

## The source as it is written

| Where | The reference compiler | Here | Why |
|---|---|---|---|
| A line of free form past 132 characters | is refused, unless asked to take lines of any length | is read to its end | in free form the length of a line changes nothing of what it means, and the standard of 2023 has lines of ten thousand characters |
| A blank inside a name, a number or a keyword of free form, `TO TAL = 1` | is refused: in free form a blank ends a word | is taken as though the blank were not there, as fixed form has it | the lexer is that of fixed form still; a program the reference compiler takes is read the same, and one it refuses may be taken. To be mended with a lexer for free form |
| A carriage return on its own in a line of source | takes it out wherever it stands, so that a file whose lines end with them alone is one line and is refused | takes it out where the file has more line feeds than such carriage returns, with a warning, and ends a line at each otherwise | files of the systems that ended lines so are still met; `DESIGN.md`, *How a file ends its lines is told from the file* |
| A statement that goes on past column 72 | says nothing unless asked, and reads nothing past the column | reads nothing past it either, and warns, unless most lines of the file have something in columns 73 to 80, as a deck of numbered cards has | a statement cut there means something else, and nothing else tells of it |
| A Hollerith constant with more characters than the number that takes it holds | drops the rest and says nothing | drops the rest and warns | characters lost without a word are a name that is no longer the name written |
| A Hollerith constant passed where `CHARACTER*(*)` is taken | passes its address and no length, so that `LEN` there is whatever lay in memory, 19 for a constant of six characters | passes its count as its length | the count is known, and a routine that asks for the length is given it |
| A Hollerith constant passed as numbers, with fewer characters than the procedure reads | has blanks read up to a whole number of four bytes, and past that whatever follows the constant in memory, zeros where it was tried | has blanks read, up to a whole number of eight bytes | a number of eight bytes is read whole too; nothing past that is promised by either |

## Input and output

| Where | The reference compiler | Here | Why |
|---|---|---|---|
| A `READ`, `WRITE` or `ENDFILE` on a unit that is not connected | connects the unit to a file it names itself, `fort.` and the unit number, in the working directory | gives status 5005, the number the reference compiler has for a unit with no file and gives for a `BACKSPACE` of one, unless the context's `ImplicitOpenFileNameTemplate` names such files, `fort.{unit}` for the reference compiler's name; a program run on its own has that name | a library must not leave files where its host happens to run, unasked |
| A statement after one that failed | was seen to refuse a good `READ` of a record after a `WRITE` that overran another | is not affected by the earlier failure | it looks like an accident of that library and not like something to rely on |
| A `WRITE` to a file that may only be read | not measured | gives status 13, the operating system's number for it | a number had to be chosen; it is to be replaced by the measured one |
| A carriage return with no line feed after it, in text that is read | is part of the record | ends the record | a file made on any system is to be read on any other |
| Units 6, 0 and 5, while no file is opened on them | are the console | write nowhere and read nothing, until the host sets them or calls `UseConsole` | the console is the program's, and a program may hold many instances |
| A `WRITE` to a character variable that runs past its last record | leaves the record it was writing as far as it had come, and was seen to write over the first record with what came after the last | writes each record whole or not at all, and nothing past the last | a record is written when it is whole; what the variable holds after the failure is left open by the language |
| A `READ` from a character variable whose format moves past its last record before an item | gave status 0, and the item a value of blanks | gives status -1, the end of the file | the end of the file is where the language puts it |
| An unformatted record in sequence of two gigabytes or more | writes it in pieces, a negative count marking one that goes on, and reads such pieces as one record | refuses to write one, with status 5015, and gives status 5009 for a negative count | a record is held whole in one buffer; pieces are built when a record that size is wanted |
| A `BACKSPACE` over an unformatted record whose count after it cannot be right | was seen to give status 22, the operating system's number for a position before the file's start | gives status 5009, the number of a file that is not laid out as one written in sequence | the fault is the file's layout, and the number says so on every system |
| A formatted `READ` by record number whose format moves, by a slash, past the last record | gave status 0, and the items there values of blanks | gives status 5002, as for a record named by number that is not there | a record that is not there is not one of blanks |
| A formatted `READ` by record number of a number, from a record never written, which is zeros | gave the number 0 | gives status 5010, a value that is no number | bytes that are no digits are no number, here as in any other record |
| A formatted `WRITE` by record number of a record longer than the unit's | gives status -2, and was seen to leave what fitted in the file, with no blanks after it | gives status -2 and writes nothing of the record | a record is written when it is whole |
| A formatted `WRITE` by record number whose format ends in `$` | was seen to write the last record of the file without the blanks that fill it | fills the record with blanks, as any other | a record of direct access has one length |
| An unformatted record in sequence that the file ends in the middle of | reads what there is of it, and gives status 5017 only for an item past the file's end | gives status 5017 for the first item of the record | a record is fetched whole when its first item asks; it comes with records passed through a buffer |
| An `OPEN` whose `CONVERT` has a value that is none of the four | stops the program, whether or not the statement asks for its status | gives status 5002, as for any other specifier's value it does not know | a library must not stop its host |
| A formatted `WRITE` that fails part of the way through its list | has written what came before the failure, with no line ending | writes nothing of the record | a record is written when it is whole |
| A number written with `L` editing | writes it, with the option for old programs: `F` for a number whose bits are all zero and `T` for any other | gives a format error | the language has no such thing, and a number where a logical value was meant is a mistake worth hearing of |
| A number within a bit of a limit of `G`, a power of ten less half a unit of the last digit written | works the limit out in floating point, and may write the number on the other side of it: `1.0000` for the number of double precision nearest 0.999995, which is below it | writes what the rule gives for the number's exact value, `0.99999` | the rule is the language's; 68 of 14,787 numbers on and beside the limits differ |
| A number within a bit of a power of ten under `EN` | settles how many digits to work out before it rounds, and writes a digit less, zeros where digits ran out, or the last digit cut off: `9.999999E-06` for the single-precision number nearest 0.00001 under `EN15.6` | rounds the exact value, `10.000000E-06` | the number rounded is what the descriptor asks for; 30 of 13,144 numbers on and beside the powers of ten differ |
| `TL` where a character variable is read and the position has passed its last character that is no blank | counts back from that character, the blanks after it not counted as part of the record | counts back from where the position is | the record is the variable, as long as it is declared |
| A file that is open by one path and asked about by another path to it, a hard link say | takes the two for one file: an `INQUIRE` by the other says it is open, and on which unit | takes them for two files, as it tells a file on disk by its full path | the system's own number for a file is a native call for each system, where the runtime has none, and costs as much to ask as the file to open; `TODO.md` has the option that would give it |

## Set against a second compiler

What Intel's compiler was seen to do in the same places, for the rows
measured so far. Its status values are its own numbers throughout, so
only whether a statement fails is set side by side. Where it does what
the reference compiler does, a program may count on that behaviour; where
it does what the runtime does, the reference compiler's is the less
likely to be relied on. [`PENDING.md`](PENDING.md), *A setting for each
variance from the reference compiler*, has what this is for.

| Where | Intel's compiler | Is as |
|---|---|---|
| A statement after one that failed | is not affected by the earlier failure | here |
| A formatted `READ` by record number whose format moves past the last record | fails | here |
| A formatted `READ` by record number of a number, from a record never written | fails | here |
| A formatted `WRITE` by record number of a record longer than the unit's | fails, and writes nothing of the record | here |
| An unformatted record in sequence that the file ends in the middle of | gives the end of the file | neither |
| A `BACKSPACE` over an unformatted record whose count after it cannot be right | gives status 0 | neither |
| An `OPEN` whose `CONVERT` has a value that is none of its own | refuses to compile it, where the value is a constant | neither |
| A file reached by two paths, a hard link to it say, where it is open by one and asked about by the other | says it is not open, where the reference compiler says it is and on which unit | here |
| A statement that does not fit how its unit was opened | gives one number for nearly every such case, where the reference compiler and the runtime give two | neither |
| `PAUSE` | writes its line on the screen and not the error unit, goes on at an empty line, runs any other line as a command of the operating system and asks again, and asks without end once the input has ended | neither |
| `TL` where a character variable is read past its last character that is no blank | counts back from where the position is | here |
| A number within a bit of a power of ten under `EN` | rounds the exact value | here |
| A Hollerith constant assigned to a character variable | refuses to compile it, where the reference compiler and the translator take it for a character constant | neither |
| A Hollerith constant passed where `CHARACTER*(*)` is taken | passes no length either: `LEN` there is 0 | neither |
| `G`, the form it chooses | takes the limits FORTRAN 77 gives, powers of ten with nothing taken off, so that a number which rounds up to the next power is written with a digit more than asked, `100.` under `G10.2` for 99.95, where the reference compiler and the runtime write `0.10E+03` | neither |

The layout of a file is the same from both: the counts around an
unformatted record in sequence, a record of text by number filled with
blanks and ended by nothing, and a file of the other byte order.

## Where a result is one of several

The standard for floating-point arithmetic fixes what addition,
subtraction, multiplication, division and a square root give, to the last
bit. It fixes nothing so for a function, a sine or a hypotenuse, and
leaves a compiler free in how it puts the fixed operations together. So
two right implementations of one program may print different last digits.
Here the aim is the reference compiler's digits, without optimization,
and each row is a place where another choice was at hand, with what was
measured. None of them is a fault of either side.

Each is also a candidate for a setting: a caller may want the more
exact choice, or the faster one, over the reference compiler's digits.
None has one yet; [`PENDING.md`](PENDING.md), *A setting for each variance
from the reference compiler*, is where they are planned.

| Where | The choices | Used here | Measured |
|---|---|---|---|
| The functions of the language on real values: `SIN`, `EXP`, `LOG` and the rest | each system's mathematical library, which differ from one another in the last digit | the library of the system the program runs on, which is also what the reference compiler's program calls there | of 8,604 values a library of the translated kind printed, 491 differed between Windows and Linux, 508 between Windows and FreeBSD, and 763 between Linux and FreeBSD, on every system the same as the reference compiler's |
| A product and a sum, `A * B + C` | two rounded steps, or one where the processor has the instruction | two steps, always | the reference compiler at `-O2`, on a system whose compiler targets such a processor, differed from itself without optimization in 6,074 of the 8,604; it is told not to, for the comparison |
| A loop over an array | one element at a time in the order written, or several at once, which for a sum changes the order and for a function calls another routine of the library | one at a time, in the order written | the same run: 162 of the 8,604 still differed with the first row's choice alone taken away |
| `ABS` of a complex value of double precision | the square root of the sum of the squares; or a hypotenuse scaled against overflow and rounded correctly, which the platform has | the first, as the reference compiler's library on Windows gives it; where a square would overflow or lose bits, the parts are scaled by a power of two first, and the result is still that library's | 361 of 4,000 pairs differed between the two in the last digit, and none between the first and the reference compiler. Of 6,000 pairs over the whole range, 3,260 of them where a square cannot be summed as it is, none differed from the reference compiler. Not measured: other systems |
| `ABS` of a complex value of single precision | worked out in single precision; or in double precision and rounded | the second, for the same reason | 337 of 4,000 differed between the two, and none between the second and the reference compiler, nor of 6,000 over the whole range |
| `SQRT`, `EXP`, `LOG`, `SIN` and `COS` of a complex value, and a power whose exponent is no integer | the system's C library for complex values, which the reference compiler calls; or the textbook formula over the functions of a real value | the formula, in the precision of the value: the platform has no way to the first | on Windows none of 3,000 values of ordinary size in each precision differed from the reference compiler for any of them, nor of 4,000 near the largest and the smallest numbers for each function, nor of 3,000 roots at the very top of each range. Two answers of that library are kept where a better one exists: e to a real number too large for the type has an infinite imaginary part, and is infinite where its cosine would bring it back into range. Not measured: a power near those numbers, and other systems |
| A complex quotient | the plain formula, which overflows where a square of the divisor's parts does; or scaling by the larger part first | scaling, as the reference compiler does in line | the same bits as the reference compiler for 4,000 quotients in each precision |
