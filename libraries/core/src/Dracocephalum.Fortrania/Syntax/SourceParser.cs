namespace Dracocephalum.Fortrania.Syntax;

/// <summary>
/// Parses every statement of a file and assembles them into a tree: program
/// units, and within each, every block <c>IF</c> and <c>DO</c> holding what
/// lies between it and its end.
/// </summary>
internal static class SourceParser
{
    /// <summary>Parses a file of program units.</summary>
    /// <param name="source">The file, split into statements.</param>
    /// <returns>The program units the file holds.</returns>
    /// <exception cref="FortranSyntaxException">
    /// A statement is malformed or not supported yet, a block is not closed
    /// where it should be, or the last program unit has no <c>END</c>.
    /// </exception>
    public static SourceFile Parse(SourceStatements source)
    {
        ArgumentNullException.ThrowIfNull(source);

        var assembler = new Assembler(isInclude: false);
        foreach (var statement in source.Statements)
        {
            assembler.Add(statement);
        }

        var units = assembler.FinishFile();
        if (units.Count > 0)
        {
            units[^1] = units[^1] with { TrailingComments = source.TrailingComments };
        }

        return new SourceFile(units, source.TrailingComments);
    }

    /// <summary>Parses a file that other files draw in with <c>INCLUDE</c>.</summary>
    /// <param name="source">The file, split into statements.</param>
    /// <returns>The statements the file holds.</returns>
    /// <exception cref="FortranSyntaxException">
    /// A statement is malformed or not supported yet, a block is not closed
    /// within the file, or the file starts or ends a program unit.
    /// </exception>
    public static IncludeFile ParseInclude(SourceStatements source)
    {
        ArgumentNullException.ThrowIfNull(source);

        var assembler = new Assembler(isInclude: true);
        foreach (var statement in source.Statements)
        {
            assembler.Add(statement);
        }

        return new IncludeFile(assembler.FinishInclude(), source.TrailingComments);
    }

    private sealed class Assembler(bool isInclude)
    {
        private readonly List<ProgramUnit> _units = [];
        private readonly Stack<Block> _open = new();

        // The units that hold the one being read, innermost on top, each
        // as far as it was read when its CONTAINS came, with the
        // procedures it holds so far.
        private readonly Stack<(ParsedStatement? Header, List<Construct> Body, List<ProgramUnit> Contained)> _outer = new();
        private List<Construct> _body = [];
        private ParsedStatement? _header;
        private bool _unitIsOpen;

        // The procedures the unit being read holds so far, and whether
        // it has had its CONTAINS, after which only procedures stand in
        // it.
        private List<ProgramUnit> _contained = [];
        private bool _hasContains;
        private int _lastLine;

        // The interface block being read, with the procedures it has
        // named so far; nothing between blocks.
        private (ParsedStatement Header, List<string> Procedures)? _interface;

        // Where the next construct goes: the innermost open block, or the
        // unit's own body when none is open.
        private List<Construct> Target => _open.TryPeek(out var block) ? block.Body : _body;

        public void Add(SourceStatement source)
        {
            _lastLine = source.Line;

            // A FORMAT statement is taken from its text: what it holds is
            // not made of the language's tokens.
            if (_unitIsOpen && FormatText.TryRead(source.Text, out var format))
            {
                if (source.Label is null)
                {
                    throw new FortranSyntaxException(source.Line, "A FORMAT statement has no label, so nothing can name it.");
                }

                Target.Add(new Construct.Simple(new ParsedStatement(new Statement.FormatSpecification(format), source)));
                return;
            }

            var tokens = Lexer.Tokenize(source);
            var kind = StatementClassifier.Classify(tokens, startsProgramUnit: !isInclude && (!_unitIsOpen || _hasContains));
            var parsed = new ParsedStatement(StatementParser.Parse(tokens, kind), source);

            switch (parsed.Statement)
            {
                case Statement.Program or Statement.Subroutine or Statement.Function or Statement.BlockData or Statement.Module:
                    OpenUnit(parsed);
                    return;
                case Statement.End:
                    CloseUnit(parsed);
                    return;
                case Statement.Contains:
                    if (!_unitIsOpen || _hasContains || isInclude)
                    {
                        throw new FortranSyntaxException(source.Line, "CONTAINS stands once in a program unit, after its statements.");
                    }

                    CheckNothingIsOpen(source.Line, "CONTAINS stands");
                    _hasContains = true;
                    return;
            }

            if (_hasContains)
            {
                throw new FortranSyntaxException(source.Line, "Only procedures stand after CONTAINS, each from its heading to its END.");
            }

            _unitIsOpen = true;
            if (TryAddToInterface(parsed))
            {
                return;
            }

            switch (parsed.Statement)
            {
                case Statement.BlockIf:
                    _open.Push(new IfBlock(parsed));
                    break;
                case Statement.ElseIf or Statement.Else:
                    InnermostIf(parsed, "has no block IF to belong to").StartBranch(parsed);
                    break;
                case Statement.EndIf:
                    var ifBlock = InnermostIf(parsed, "has no block IF to close");
                    _open.Pop();
                    Target.Add(ifBlock.Close(parsed));
                    break;
                case Statement.SelectCase:
                    // A SELECT CASE is kept as the block IF it is written
                    // as later, each CASE the header of a branch, until
                    // the cases are written as conditions: its own first
                    // branch is empty.
                    _open.Push(new IfBlock(parsed));
                    break;
                case Statement.Case:
                    var select = InnermostSelect(parsed, "has no SELECT CASE to belong to");
                    if (select.Body.Count > 0 && select.IsAtFirstBranch)
                    {
                        throw Misplaced(parsed, "CASE follows statements that stand between SELECT CASE and its first CASE");
                    }

                    select.StartBranch(parsed);
                    break;
                case Statement.EndSelect:
                    var selectBlock = InnermostSelect(parsed, "has no SELECT CASE to close");
                    _open.Pop();
                    Target.Add(selectBlock.Close(parsed));
                    break;
                case Statement.Do or Statement.DoWhile:
                    _open.Push(new LoopBlock(parsed));
                    break;
                case Statement.EndDo:
                    if (!_open.TryPeek(out var top) || top is not LoopBlock loop)
                    {
                        throw Misplaced(parsed, "END DO has no DO to close");
                    }

                    if (loop.EndLabel is { } named)
                    {
                        throw Misplaced(parsed, $"END DO cannot close a DO that ends at the statement labelled {named}");
                    }

                    _open.Pop();
                    Target.Add(new Construct.Loop(loop.Header, loop.Body, parsed));
                    break;
                case Statement.Entry:
                    CheckEntry(parsed);
                    Target.Add(new Construct.Simple(parsed));
                    break;
                default:
                    Target.Add(new Construct.Simple(parsed));
                    CloseLoopsEndingAt(parsed);
                    return;
            }

            // Only a statement that stands on its own can be the last of a
            // loop: a block or another loop cannot end one (ANSI X3.9-1978,
            // 11.10).
            if (source.Label is { } label && _open.Any(block => block is LoopBlock { EndLabel: { } end } && end == label))
            {
                throw new FortranSyntaxException(source.Line, $"The statement labelled {label} ends a DO, and cannot open or close a block.");
            }
        }

        // The statement a DO names is the last one the loop runs, on every
        // turn, so it is in the loop's body. Loops inside one another may
        // name one statement: it is then the innermost one's, and every one
        // of them ends there.
        private void CloseLoopsEndingAt(ParsedStatement last)
        {
            if (last.Source.Label is not { } label)
            {
                return;
            }

            while (_open.TryPeek(out var block) && block is LoopBlock { EndLabel: { } end } loop && end == label)
            {
                _open.Pop();
                Target.Add(new Construct.Loop(loop.Header, loop.Body, last));
            }

            // One that names the label and is not the innermost block is cut
            // across by a block IF that opened inside it and has not closed.
            if (_open.FirstOrDefault(block => block is LoopBlock { EndLabel: { } other } && other == label) is { } outer)
            {
                throw new FortranSyntaxException(
                    last.Source.Line,
                    $"The DO on line {outer.Line} ends at the statement labelled {label}, which stands inside the block IF on line {_open.Peek().Line}.");
            }
        }

        public List<ProgramUnit> FinishFile()
        {
            if (_unitIsOpen)
            {
                throw new FortranSyntaxException(_lastLine, "The file ends before the END of its last program unit.");
            }

            return _units;
        }

        public List<Construct> FinishInclude()
        {
            CheckNothingIsOpen(_lastLine, "The file ends");
            return _body;
        }

        private void OpenUnit(ParsedStatement header)
        {
            if (isInclude)
            {
                throw new FortranSyntaxException(header.Source.Line, "An include file cannot start a program unit.");
            }

            // After CONTAINS a unit holds procedures of its own, and the
            // one being read waits for each to end.
            if (_unitIsOpen && _hasContains)
            {
                _outer.Push((_header, _body, _contained));
                _body = [];
                _contained = [];
                _hasContains = false;
            }
            else if (_unitIsOpen)
            {
                throw new FortranSyntaxException(header.Source.Line, "A program unit starts before the END of the one before it.");
            }

            _header = header;
            _unitIsOpen = true;
        }

        private void CloseUnit(ParsedStatement end)
        {
            if (isInclude)
            {
                throw new FortranSyntaxException(end.Source.Line, "An include file cannot end a program unit.");
            }

            CheckNothingIsOpen(end.Source.Line, "The program unit ends");
            var unit = new ProgramUnit(_header, _body, end) { Contained = _contained };

            // A procedure that stood inside another unit is one of that
            // unit's, which goes on being read where it was left.
            if (_outer.TryPop(out var outer))
            {
                outer.Contained.Add(unit);
                (_header, _body, _contained) = outer;
                _hasContains = true;
                return;
            }

            _units.Add(unit);
            _body = [];
            _contained = [];
            _header = null;
            _unitIsOpen = false;
            _hasContains = false;
        }

        // An interface block is gathered into the one statement that
        // opens it, which the unit has when the block ends.
        private bool TryAddToInterface(ParsedStatement parsed)
        {
            var line = parsed.Source.Line;
            if (_interface is not { } open)
            {
                switch (parsed.Statement)
                {
                    case Statement.Interface { Name: null }:
                        throw new FortranSyntaxException(line, "An INTERFACE without a name, which describes procedures of other units, is not handled yet.");
                    case Statement.Interface when _header?.Statement is not Statement.Module:
                        throw new FortranSyntaxException(line, "An INTERFACE that gives procedures one name stands in a module; elsewhere it is not handled yet.");
                    case Statement.Interface:
                        CheckNothingIsOpen(line, "An INTERFACE stands");
                        _interface = (parsed, []);
                        return true;
                    case Statement.ModuleProcedure or Statement.EndInterface:
                        throw new FortranSyntaxException(line, "The statement belongs to an INTERFACE block, and none is open.");
                    default:
                        return false;
                }
            }

            var header = (Statement.Interface)open.Header.Statement;
            switch (parsed.Statement)
            {
                case Statement.ModuleProcedure named:
                    open.Procedures.AddRange(named.Names);
                    return true;
                case Statement.EndInterface end when end.Name is null || end.Name == header.Name:
                    Target.Add(new Construct.Simple(open.Header with { Statement = header with { Procedures = open.Procedures } }));
                    _interface = null;
                    return true;
                case Statement.EndInterface end:
                    throw new FortranSyntaxException(line, $"END INTERFACE names {end.Name}, and the block that is open is {header.Name}.");
                default:
                    throw new FortranSyntaxException(line, $"Only MODULE PROCEDURE statements are handled in the INTERFACE {header.Name} yet.");
            }
        }

        private void CheckNothingIsOpen(int line, string what)
        {
            if (_interface is { } unfinished)
            {
                throw new FortranSyntaxException(line, $"{what} with the INTERFACE on line {unfinished.Header.Source.Line} still open.");
            }

            if (_open.TryPeek(out var block))
            {
                var opener = block switch
                {
                    IfBlock => "block IF",
                    LoopBlock { EndLabel: { } label } => $"DO that ends at the statement labelled {label}",
                    _ => "DO",
                };
                throw new FortranSyntaxException(line, $"{what} with the {opener} on line {block.Line} still open.");
            }
        }

        private void CheckEntry(ParsedStatement entry)
        {
            if (_open.Count > 0)
            {
                throw new FortranSyntaxException(entry.Source.Line, "An ENTRY cannot stand inside a block IF or a DO.");
            }

            if (!isInclude && _header?.Statement is not (Statement.Subroutine or Statement.Function))
            {
                throw new FortranSyntaxException(entry.Source.Line, "An ENTRY can stand only in a subroutine or a function.");
            }
        }

        private IfBlock InnermostIf(ParsedStatement statement, string problem)
        {
            if (_open.TryPeek(out var block) && block is IfBlock { IsSelect: false } ifBlock)
            {
                return ifBlock;
            }

            var word = statement.Statement switch
            {
                Statement.ElseIf => "ELSE IF",
                Statement.Else => "ELSE",
                _ => "END IF",
            };
            throw Misplaced(statement, $"{word} {problem}");
        }

        private IfBlock InnermostSelect(ParsedStatement statement, string problem)
        {
            if (_open.TryPeek(out var block) && block is IfBlock { IsSelect: true } select)
            {
                return select;
            }

            throw Misplaced(statement, $"{(statement.Statement is Statement.Case ? "CASE" : "END SELECT")} {problem}");
        }

        private FortranSyntaxException Misplaced(ParsedStatement statement, string problem)
        {
            var inside = _open.TryPeek(out var block)
                ? $"; the innermost open block is the {(block is IfBlock { IsSelect: true } ? "SELECT CASE" : block is IfBlock ? "block IF" : "DO")} on line {block.Line}"
                : string.Empty;
            return new FortranSyntaxException(statement.Source.Line, $"{problem}{inside}.");
        }
    }

    private abstract class Block(ParsedStatement header)
    {
        public ParsedStatement Header { get; } = header;

        public int Line => Header.Source.Line;

        public abstract List<Construct> Body { get; }
    }

    private sealed class LoopBlock(ParsedStatement header) : Block(header)
    {
        public override List<Construct> Body { get; } = [];

        // The label of the statement the loop ends at, where its DO names one.
        public int? EndLabel { get; } = header.Statement switch
        {
            Statement.Do counted => counted.EndLabel,
            Statement.DoWhile conditional => conditional.EndLabel,
            _ => null,
        };
    }

    private sealed class IfBlock(ParsedStatement header) : Block(header)
    {
        private readonly List<IfBranch> _branches = [];
        private ParsedStatement _branchHeader = header;
        private List<Construct> _branchBody = [];

        public override List<Construct> Body => _branchBody;

        /// <summary>Gets a value indicating whether the block was opened by <c>SELECT CASE</c> and not by a block <c>IF</c>.</summary>
        public bool IsSelect => Header.Statement is Statement.SelectCase;

        /// <summary>Gets a value indicating whether no branch has been started since the block opened.</summary>
        public bool IsAtFirstBranch => _branches.Count == 0;

        public void StartBranch(ParsedStatement branchHeader)
        {
            if (_branchHeader.Statement is Statement.Else)
            {
                throw new FortranSyntaxException(
                    branchHeader.Source.Line,
                    $"Nothing but END IF can follow the ELSE on line {_branchHeader.Source.Line} of this block IF.");
            }

            _branches.Add(new IfBranch(_branchHeader, _branchBody));
            _branchHeader = branchHeader;
            _branchBody = [];
        }

        public Construct.If Close(ParsedStatement end)
        {
            _branches.Add(new IfBranch(_branchHeader, _branchBody));
            return new Construct.If(_branches, end);
        }
    }
}
