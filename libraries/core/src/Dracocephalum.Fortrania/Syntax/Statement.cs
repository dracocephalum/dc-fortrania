using System.Diagnostics.CodeAnalysis;

namespace Dracocephalum.Fortrania.Syntax;

/// <summary>
/// A statement as written in the source, parsed into its parts. The node
/// types are nested here and nothing else can derive from this type, so a
/// <see langword="switch"/> over them is complete.
/// </summary>
[SuppressMessage(
    "Naming",
    "CA1716:Identifiers should not match keywords",
    Justification = "Each node is named for the FORTRAN statement it stands for, and CALL, DO, ELSE, END, RETURN and STOP are among them.")]
internal abstract record Statement
{
    private Statement()
    {
    }

    /// <summary>A type statement.</summary>
    /// <param name="Type">The type it gives its names.</param>
    /// <param name="Entities">The names declared.</param>
    public sealed record TypeDeclaration(TypeSpecification Type, IReadOnlyList<DeclaredEntity> Entities) : Statement
    {
        /// <summary>
        /// Gets a value indicating whether the names are procedures of the
        /// program's own, as <c>EXTERNAL</c> says of them: the attribute
        /// of that name, in the form of Fortran 90 that has attributes
        /// after the type and two colons before the names.
        /// </summary>
        public bool IsExternal { get; init; }

        /// <summary>Gets a value indicating whether the names are kept between calls, as <c>SAVE</c> says of them: the attribute of that name.</summary>
        public bool IsSaved { get; init; }

        /// <summary>Gets the values of the names, each a constant as <c>PARAMETER</c> makes one: where the attribute of that name is given, one for each name, in order.</summary>
        public IReadOnlyList<NamedConstant> Constants { get; init; } = [];
    }

    /// <summary><c>DIMENSION</c>.</summary>
    /// <param name="Entities">The arrays declared, each with its bounds.</param>
    public sealed record Dimension(IReadOnlyList<DeclaredEntity> Entities) : Statement;

    /// <summary><c>PARAMETER</c>.</summary>
    /// <param name="Constants">The constants defined, in order; a later one may use an earlier one.</param>
    public sealed record Parameter(IReadOnlyList<NamedConstant> Constants) : Statement;

    /// <summary><c>IMPLICIT NONE</c>.</summary>
    public sealed record ImplicitNone : Statement;

    /// <summary><c>IMPLICIT</c> with types and the letters each is given to.</summary>
    /// <param name="Rules">The ranges of letters, in order, a type with several ranges once for each.</param>
    public sealed record Implicit(IReadOnlyList<ImplicitRule> Rules) : Statement;

    /// <summary><c>SAVE</c>.</summary>
    /// <param name="Names">The variables saved.</param>
    /// <param name="Blocks">The common blocks saved, each named between slashes. With no variable and no block, everything in the program unit is saved.</param>
    public sealed record Save(IReadOnlyList<string> Names, IReadOnlyList<string> Blocks) : Statement;

    /// <summary><c>COMMON</c>.</summary>
    /// <param name="Blocks">The blocks named, in order, each with the variables put in it; a block may be named more than once.</param>
    public sealed record Common(IReadOnlyList<CommonBlockDeclaration> Blocks) : Statement;

    /// <summary><c>EXTERNAL</c>.</summary>
    /// <param name="Names">The procedures named.</param>
    public sealed record External(IReadOnlyList<string> Names) : Statement
    {
        /// <summary>
        /// Gets where each name that a <c>USE</c> brought in comes from,
        /// by the name; empty for a statement the program wrote.
        /// </summary>
        public IReadOnlyDictionary<string, ModuleOrigin> Origins { get; init; } = new Dictionary<string, ModuleOrigin>();
    }

    /// <summary><c>INTRINSIC</c>.</summary>
    /// <param name="Names">The intrinsic functions named.</param>
    public sealed record Intrinsic(IReadOnlyList<string> Names) : Statement;

    /// <summary><c>INCLUDE</c>.</summary>
    /// <param name="FileName">The file named, as written between the quotes.</param>
    public sealed record Include(string FileName) : Statement;

    /// <summary><c>DATA</c>.</summary>
    /// <param name="Groups">The pairs of names and values, in order.</param>
    public sealed record Data(IReadOnlyList<DataGroup> Groups) : Statement;

    /// <summary><c>EQUIVALENCE</c>.</summary>
    /// <param name="Sets">The sets of variables, array elements or substrings that share storage; each set has at least two.</param>
    public sealed record Equivalence(IReadOnlyList<IReadOnlyList<Expression>> Sets) : Statement;

    /// <summary>
    /// An assignment. A statement function definition is written the same way
    /// and arrives as this node too; declarations tell the two apart.
    /// </summary>
    /// <param name="Target">What is assigned to: a name, a reference or a substring.</param>
    /// <param name="Value">The value assigned.</param>
    public sealed record Assignment(Expression Target, Expression Value) : Statement;

    /// <summary><c>CALL</c>.</summary>
    /// <param name="Name">The subroutine called, in upper case.</param>
    /// <param name="Arguments">The actual arguments, which may be none.</param>
    public sealed record Call(string Name, IReadOnlyList<Expression> Arguments) : Statement
    {
        /// <summary>
        /// Gets the labels the call gives for the subroutine's alternate
        /// returns, <c>*10</c>, in order. They are no part of
        /// <see cref="Arguments"/>: an alternate return takes no argument's
        /// place but among its own kind.
        /// </summary>
        public IReadOnlyList<int> ReturnLabels { get; init; } = [];
    }

    /// <summary>A block <c>IF</c>: <c>IF ( condition ) THEN</c>.</summary>
    /// <param name="Condition">The condition.</param>
    public sealed record BlockIf(Expression Condition) : Statement;

    /// <summary><c>ELSE IF ( condition ) THEN</c>.</summary>
    /// <param name="Condition">The condition.</param>
    public sealed record ElseIf(Expression Condition) : Statement;

    /// <summary><c>ELSE</c>.</summary>
    public sealed record Else : Statement;

    /// <summary><c>END IF</c>.</summary>
    public sealed record EndIf : Statement;

    /// <summary>A logical <c>IF</c>: a condition and the one statement it guards.</summary>
    /// <param name="Condition">The condition.</param>
    /// <param name="Body">The guarded statement, which is never a block, a loop or another <c>IF</c>.</param>
    public sealed record LogicalIf(Expression Condition, Statement Body) : Statement;

    /// <summary>A counted <c>DO</c>.</summary>
    /// <param name="EndLabel">The label of the loop's last statement, or <see langword="null"/> when the loop ends with <c>END DO</c>.</param>
    /// <param name="Variable">The loop variable, in upper case.</param>
    /// <param name="First">Its first value.</param>
    /// <param name="Last">Its last value.</param>
    /// <param name="Step">Its increment, or <see langword="null"/> when omitted, which means one.</param>
    public sealed record Do(int? EndLabel, string Variable, Expression First, Expression Last, Expression? Step) : Statement;

    /// <summary><c>DO WHILE ( condition )</c>.</summary>
    /// <param name="EndLabel">The label of the loop's last statement, or <see langword="null"/> when the loop ends with <c>END DO</c>.</param>
    /// <param name="Condition">The condition tested before each pass.</param>
    public sealed record DoWhile(int? EndLabel, Expression Condition) : Statement;

    /// <summary><c>END DO</c>.</summary>
    public sealed record EndDo : Statement;

    /// <summary><c>CONTAINS</c>, of Fortran 90: what follows it in a unit are procedures of the unit's own.</summary>
    public sealed record Contains : Statement;

    /// <summary>
    /// <c>INTERFACE LA_ISNAN</c>, of Fortran 90: the opening of a block
    /// that gives several procedures one name, of which a reference takes
    /// the one its arguments suit. A unit has the whole block as this one
    /// statement, with the procedures the block names.
    /// </summary>
    /// <param name="Name">The name given, in upper case; nothing for a block that describes procedures of other units.</param>
    public sealed record Interface(string? Name) : Statement
    {
        /// <summary>Gets the procedures the block names, each in upper case, in the order written.</summary>
        public IReadOnlyList<string> Procedures { get; init; } = [];
    }

    /// <summary><c>MODULE PROCEDURE SISNAN, DISNAN</c>, of Fortran 90, in an interface block.</summary>
    /// <param name="Names">The procedures named, in upper case.</param>
    public sealed record ModuleProcedure(IReadOnlyList<string> Names) : Statement;

    /// <summary><c>END INTERFACE</c>, of Fortran 90, with the name of the block or without.</summary>
    /// <param name="Name">The name written after it, in upper case; nothing where none is.</param>
    public sealed record EndInterface(string? Name) : Statement;

    /// <summary>
    /// What a <c>USE</c> is written as for a name that stands for several
    /// procedures: the name, and the names under which the unit has each
    /// of them, which no program can write. No source has it.
    /// </summary>
    /// <param name="Name">The name the unit refers to them by, in upper case.</param>
    /// <param name="Specifics">The name the unit has each procedure under.</param>
    public sealed record Generic(string Name, IReadOnlyList<string> Specifics) : Statement;

    /// <summary><c>MODULE LA_CONSTANTS</c>, of Fortran 90: the opening of a module.</summary>
    /// <param name="Name">The module's name, in upper case.</param>
    public sealed record Module(string Name) : Statement;

    /// <summary>
    /// <c>USE LA_CONSTANTS, ONLY: WP =&gt; DP, ZERO =&gt; DZERO</c>, of
    /// Fortran 90: names of a module brought into the unit. It stands
    /// only until what it brings in is declared in its place.
    /// </summary>
    /// <param name="ModuleName">The module's name, in upper case.</param>
    /// <param name="IsIntrinsic">Whether the statement says the module is the language's own, <c>USE, INTRINSIC ::</c>.</param>
    /// <param name="HasOnly">Whether only the names listed are brought in; otherwise every name of the module is, those listed under their other names.</param>
    /// <param name="Names">The names listed.</param>
    public sealed record Use(string ModuleName, bool IsIntrinsic, bool HasOnly, IReadOnlyList<UseName> Names) : Statement;

    /// <summary>
    /// <c>SELECT CASE ( WHTSVD )</c>, of Fortran 90: the opening of cases
    /// among which a value chooses one.
    /// </summary>
    /// <param name="Selector">The value that chooses.</param>
    public sealed record SelectCase(Expression Selector) : Statement;

    /// <summary><c>CASE ( 1, 4:6 )</c> or <c>CASE DEFAULT</c>: one case of a <c>SELECT CASE</c>.</summary>
    /// <param name="Ranges">The values the case is for; none for <c>CASE DEFAULT</c>, which is for every value no other case is for.</param>
    public sealed record Case(IReadOnlyList<CaseRange> Ranges) : Statement
    {
        /// <summary>Gets a value indicating whether this is <c>CASE DEFAULT</c>.</summary>
        public bool IsDefault => Ranges.Count == 0;
    }

    /// <summary><c>END SELECT</c>.</summary>
    public sealed record EndSelect : Statement;

    /// <summary>
    /// Memory taken for a temporary array, for as long as the statement
    /// it was made for takes. No program writes this: it is made where a
    /// statement over arrays needs somewhere to keep values, and the
    /// array is a local declared with no upper bound.
    /// </summary>
    /// <param name="Name">The name of the temporary array, in upper case.</param>
    /// <param name="Count">How many elements it is to hold.</param>
    public sealed record TakeTemporary(string Name, Expression Count) : Statement;

    /// <summary>The memory of a temporary array given back, and that of every one taken after it.</summary>
    /// <param name="Name">The name of the temporary array, in upper case.</param>
    public sealed record ReleaseTemporary(string Name) : Statement;

    /// <summary>
    /// The storage of one run of elements copied over that of another as
    /// it lies, whatever the types of the two: what <c>TRANSFER</c> does.
    /// No program writes this as a statement.
    /// </summary>
    /// <param name="Target">The first element stored to.</param>
    /// <param name="TargetCount">How many elements are stored to at most.</param>
    /// <param name="Source">The first element read.</param>
    /// <param name="SourceCount">How many elements are read at most.</param>
    public sealed record TransferStorage(Expression Target, Expression TargetCount, Expression Source, Expression SourceCount) : Statement;

    /// <summary><c>FORMAT</c>: a format that statements of the unit name by this statement's label.</summary>
    /// <param name="Text">
    /// The format as it is written, from its opening parenthesis to its
    /// closing one, with every blank it has: a blank counts in a character
    /// constant and after an <c>H</c>.
    /// </param>
    public sealed record FormatSpecification(string Text) : Statement;

    /// <summary><c>EXIT</c>: leaves the innermost loop the statement is in. Not FORTRAN 77's.</summary>
    public sealed record Exit : Statement;

    /// <summary><c>CYCLE</c>: goes on to the next turn of the innermost loop the statement is in. Not FORTRAN 77's.</summary>
    public sealed record Cycle : Statement;

    /// <summary><c>CONTINUE</c>.</summary>
    public sealed record Continue : Statement;

    /// <summary>An unconditional <c>GO TO</c>.</summary>
    /// <param name="Label">The label of the statement control goes to.</param>
    public sealed record GoTo(int Label) : Statement;

    /// <summary>A computed <c>GO TO</c>: control goes to the label the selector counts to, or on where it counts to none.</summary>
    /// <param name="Labels">The labels, in order; one may stand more than once.</param>
    /// <param name="Selector">The integer expression that chooses among them, counting from one.</param>
    public sealed record ComputedGoTo(IReadOnlyList<int> Labels, Expression Selector) : Statement;

    /// <summary><c>ASSIGN</c>: a variable is given a statement label, for an assigned <c>GO TO</c> to go to.</summary>
    /// <param name="Label">The label.</param>
    /// <param name="Variable">The integer variable that takes it, in upper case.</param>
    public sealed record AssignLabel(int Label, string Variable) : Statement;

    /// <summary>An assigned <c>GO TO</c>: control goes to the label its variable was last given by <c>ASSIGN</c>.</summary>
    /// <param name="Variable">The integer variable, in upper case.</param>
    /// <param name="Labels">The labels the statement says the variable may hold, or none where it gives no list.</param>
    public sealed record AssignedGoTo(string Variable, IReadOnlyList<int> Labels) : Statement;

    /// <summary>An arithmetic <c>IF</c>: control goes to one of three labels by the sign of a value.</summary>
    /// <param name="Value">The integer, real or double precision expression.</param>
    /// <param name="Negative">The label for a value below zero.</param>
    /// <param name="Zero">The label for zero.</param>
    /// <param name="Positive">The label for a value above zero.</param>
    public sealed record ArithmeticIf(Expression Value, int Negative, int Zero, int Positive) : Statement;

    /// <summary><c>RETURN</c>.</summary>
    public sealed record Return : Statement
    {
        /// <summary>
        /// Gets the integer expression of an alternate return,
        /// <c>RETURN 2</c>, which says by which of the labels the caller
        /// gave control goes back; nothing for a plain <c>RETURN</c>.
        /// </summary>
        public Expression? Alternate { get; init; }
    }

    /// <summary><c>PAUSE</c>.</summary>
    /// <param name="Code">The integer or character constant written after it, or <see langword="null"/>.</param>
    public sealed record Pause(Expression? Code) : Statement;

    /// <summary><c>STOP</c>.</summary>
    /// <param name="Code">The integer or character constant written after it, or <see langword="null"/>.</param>
    public sealed record Stop(Expression? Code) : Statement;

    /// <summary><c>END</c> of a program unit.</summary>
    public sealed record End : Statement;

    /// <summary><c>PROGRAM</c>.</summary>
    /// <param name="Name">The program's name, in upper case.</param>
    public sealed record Program(string Name) : Statement;

    /// <summary><c>SUBROUTINE</c>.</summary>
    /// <param name="Name">The subroutine's name, in upper case.</param>
    /// <param name="Parameters">Its dummy arguments, in order.</param>
    public sealed record Subroutine(string Name, IReadOnlyList<string> Parameters) : Statement
    {
        /// <summary>Gets a value indicating whether the subroutine may call itself: <c>RECURSIVE</c> before the keyword, which is Fortran 90's.</summary>
        public bool IsRecursive { get; init; }

        /// <summary>Gets how many alternate returns the subroutine takes: the asterisks among its dummy arguments, which <see cref="Parameters"/> leaves out.</summary>
        public int AlternateReturns { get; init; }
    }

    /// <summary><c>FUNCTION</c>.</summary>
    /// <param name="ReturnType">The type written before the keyword, or <see langword="null"/> when the result's type is declared in the body or left implicit.</param>
    /// <param name="Name">The function's name, in upper case.</param>
    /// <param name="Parameters">Its dummy arguments, in order.</param>
    public sealed record Function(TypeSpecification? ReturnType, string Name, IReadOnlyList<string> Parameters) : Statement;

    /// <summary><c>ENTRY</c>: a further way into the subroutine or function it stands in.</summary>
    /// <param name="Name">The entry's name, in upper case.</param>
    /// <param name="Parameters">Its dummy arguments, in order, which need not be those of the enclosing procedure.</param>
    public sealed record Entry(string Name, IReadOnlyList<string> Parameters) : Statement
    {
        /// <summary>Gets how many alternate returns the entry takes: the asterisks among its dummy arguments, which <see cref="Parameters"/> leaves out.</summary>
        public int AlternateReturns { get; init; }
    }

    /// <summary><c>BLOCK DATA</c>.</summary>
    /// <param name="Name">The name of the block data subprogram, or <see langword="null"/> when it has none.</param>
    public sealed record BlockData(string? Name) : Statement;

    /// <summary><c>READ</c>.</summary>
    /// <param name="Controls">
    /// The control list. For the short form, <c>READ fmt, list</c>, it holds
    /// the format alone under the keyword <c>FMT</c>, and no unit.
    /// </param>
    /// <param name="Items">What is read into, which may be nothing.</param>
    public sealed record Read(IReadOnlyList<IOControl> Controls, IReadOnlyList<IOItem> Items) : Statement;

    /// <summary><c>WRITE</c>.</summary>
    /// <param name="Controls">The control list.</param>
    /// <param name="Items">What is written, which may be nothing.</param>
    public sealed record Write(IReadOnlyList<IOControl> Controls, IReadOnlyList<IOItem> Items) : Statement;

    /// <summary><c>PRINT</c>.</summary>
    /// <param name="Format">The format, or <see langword="null"/> for an asterisk, which is list-directed.</param>
    /// <param name="Items">What is written, which may be nothing.</param>
    public sealed record Print(Expression? Format, IReadOnlyList<IOItem> Items) : Statement;

    /// <summary><c>OPEN</c>.</summary>
    /// <param name="Controls">The control list.</param>
    public sealed record Open(IReadOnlyList<IOControl> Controls) : Statement;

    /// <summary><c>CLOSE</c>.</summary>
    /// <param name="Controls">The control list.</param>
    public sealed record Close(IReadOnlyList<IOControl> Controls) : Statement;

    /// <summary><c>INQUIRE</c>.</summary>
    /// <param name="Controls">The control list.</param>
    public sealed record Inquire(IReadOnlyList<IOControl> Controls) : Statement;

    /// <summary><c>REWIND</c>.</summary>
    /// <param name="Controls">The control list; a bare unit is one item given by position.</param>
    public sealed record Rewind(IReadOnlyList<IOControl> Controls) : Statement;

    /// <summary><c>BACKSPACE</c>.</summary>
    /// <param name="Controls">The control list; a bare unit is one item given by position.</param>
    public sealed record Backspace(IReadOnlyList<IOControl> Controls) : Statement;

    /// <summary><c>ENDFILE</c>.</summary>
    /// <param name="Controls">The control list; a bare unit is one item given by position.</param>
    public sealed record EndFile(IReadOnlyList<IOControl> Controls) : Statement;
}
