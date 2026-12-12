using System.Globalization;

namespace Dracocephalum.Fortrania.Syntax;

/// <summary>
/// Parses a classified statement into its parts. A kind or a form it does
/// not handle is reported as unsupported, never skipped; PENDING.md lists
/// them under <i>FORTRAN 77 that Fortrania does not handle yet</i>.
/// </summary>
internal static class StatementParser
{
    private const string FunctionKeyword = "FUNCTION";
    private const string RecursiveSubroutine = "RECURSIVESUBROUTINE";
    private const string DoubleColonExpected = "Two colons are expected before the names of a declaration that has attributes.";

    // Longest first, so that DOUBLEPRECISION is not read as a name after DO.
    private static readonly (string Keyword, DataType Type)[] TypeKeywords =
    [
        ("DOUBLEPRECISION", DataType.DoublePrecision),
        ("DOUBLECOMPLEX", DataType.DoubleComplex),
        ("CHARACTER", DataType.Character),
        ("INTEGER", DataType.Integer),
        ("LOGICAL", DataType.Logical),
        ("COMPLEX", DataType.Complex),
        ("REAL", DataType.Real),
    ];

    /// <summary>Parses <paramref name="statement"/> as a statement of the given kind.</summary>
    /// <param name="statement">A tokenized statement.</param>
    /// <param name="kind">Its kind, as <see cref="StatementClassifier"/> decided it.</param>
    /// <returns>The statement's parts.</returns>
    /// <exception cref="FortranSyntaxException">The statement is malformed, or its kind or a part of it is not supported yet.</exception>
    public static Statement Parse(TokenizedStatement statement, StatementKind kind)
    {
        ArgumentNullException.ThrowIfNull(statement);

        return kind switch
        {
            StatementKind.TypeDeclaration => ParseTypeDeclaration(statement),
            StatementKind.Dimension => new Statement.Dimension(ParseEntityList(SplitKeyword(statement, "DIMENSION"))),
            StatementKind.Parameter => ParseParameter(statement),
            StatementKind.Implicit => ParseImplicit(statement),
            StatementKind.Save => ParseSave(statement),
            StatementKind.Common => ParseCommon(statement),
            StatementKind.External => new Statement.External(ParseNameList(SkipDoubleColon(statement, SplitKeyword(statement, "EXTERNAL")))),
            StatementKind.Intrinsic => new Statement.Intrinsic(ParseNameList(SkipDoubleColon(statement, SplitKeyword(statement, "INTRINSIC")))),
            StatementKind.Include => ParseInclude(statement),
            StatementKind.Data => ParseData(statement),
            StatementKind.Equivalence => ParseEquivalence(statement),
            StatementKind.Assignment => ParseAssignment(statement),
            StatementKind.Call => ParseCall(statement),
            StatementKind.BlockIf => new Statement.BlockIf(ParseConditionThenWord(statement, "IF")),
            StatementKind.ElseIf => new Statement.ElseIf(ParseConditionThenWord(statement, "ELSEIF")),
            StatementKind.LogicalIf => ParseLogicalIf(statement),
            StatementKind.Do => ParseDo(statement),
            StatementKind.DoWhile => ParseDoWhile(statement),
            StatementKind.Stop => ParseStop(statement),
            StatementKind.Pause => ParsePause(statement),
            StatementKind.Return => ParseReturn(statement),
            StatementKind.Else => ExpectAlone(statement, new Statement.Else()),
            StatementKind.EndIf => ExpectAlone(statement, new Statement.EndIf()),
            StatementKind.EndDo => ExpectAlone(statement, new Statement.EndDo()),
            StatementKind.SelectCase => ParseSelectCase(statement),
            StatementKind.Case => ParseCase(statement),
            StatementKind.EndSelect => ExpectAlone(statement, new Statement.EndSelect()),
            StatementKind.Continue => ExpectAlone(statement, new Statement.Continue()),
            StatementKind.Exit => ExpectAlone(statement, new Statement.Exit()),
            StatementKind.Cycle => ExpectAlone(statement, new Statement.Cycle()),
            StatementKind.GoTo => ParseGoTo(statement),
            StatementKind.ArithmeticIf => ParseArithmeticIf(statement),
            StatementKind.AssignLabel => ParseAssignLabel(statement),
            StatementKind.End => ExpectAlone(statement, new Statement.End()),
            StatementKind.Program => ParseProgram(statement),
            StatementKind.Subroutine => ParseSubroutine(statement),
            StatementKind.Function => ParseFunction(statement),
            StatementKind.Entry => ParseEntry(statement),
            StatementKind.BlockData => ParseBlockData(statement),
            StatementKind.Contains => ExpectAlone(statement, new Statement.Contains()),
            StatementKind.Module => ParseModule(statement),
            StatementKind.Interface => new Statement.Interface(ReadOptionalName(SplitKeyword(statement, "INTERFACE"))),
            StatementKind.EndInterface => new Statement.EndInterface(ReadOptionalName(SplitKeyword(statement, "ENDINTERFACE"))),
            StatementKind.ModuleProcedure => new Statement.ModuleProcedure(ParseNameList(SkipDoubleColon(statement, SplitKeyword(statement, "MODULEPROCEDURE")))),
            StatementKind.Use => ParseUse(statement),
            StatementKind.Read => ParseRead(statement),
            StatementKind.Write => ParseWrite(statement),
            StatementKind.Print => ParsePrint(statement),
            StatementKind.Open => new Statement.Open(ParseControlListStatement(statement, "OPEN")),
            StatementKind.Close => new Statement.Close(ParseControlListStatement(statement, "CLOSE")),
            StatementKind.Inquire => new Statement.Inquire(ParseControlListStatement(statement, "INQUIRE")),
            StatementKind.Rewind => new Statement.Rewind(ParsePositioningStatement(statement, "REWIND")),
            StatementKind.Backspace => new Statement.Backspace(ParsePositioningStatement(statement, "BACKSPACE")),
            StatementKind.EndFile => new Statement.EndFile(ParsePositioningStatement(statement, "ENDFILE")),
            _ => throw new FortranSyntaxException(statement.Source.Line, $"A {kind} statement is not supported yet."),
        };
    }

    // Returns a reader placed just after the keyword.
    private static Reader SplitKeyword(TokenizedStatement statement, string keyword) =>
        new(statement.SplitKeyword(keyword.Length), 1);

    private static Statement.TypeDeclaration ParseTypeDeclaration(TokenizedStatement statement)
    {
        var first = statement.GetText(statement.Tokens[0]);
        foreach (var (keyword, type) in TypeKeywords)
        {
            if (!first.StartsWith(keyword, StringComparison.Ordinal))
            {
                continue;
            }

            var reader = SplitKeyword(statement, keyword);

            // CHARACTER(8) and CHARACTER(LEN=8), which are not FORTRAN 77's,
            // say what CHARACTER*8 says. In FORTRAN 77 a name stands
            // between the word and a parenthesis, so the two cannot be
            // taken for one another.
            var length = type == DataType.Character && first.Length == keyword.Length
                ? reader.TryParseLengthInParentheses() ?? reader.TryParseLength()
                : reader.TryParseLength();

            // A parenthesis directly after a type that is not CHARACTER
            // holds its kind, REAL(WP), which is Fortran 90's: in FORTRAN
            // 77 a name stands between the two.
            var kind = type != DataType.Character && first.Length == keyword.Length ? reader.TryParseKind() : null;

            if (StatementClassifier.HasDoubleColon(statement))
            {
                return ParseAttributedDeclaration(reader, new TypeSpecification(type, length) { Kind = kind });
            }

            // "CHARACTER*80, A" is allowed a comma after the length.
            if (length is not null)
            {
                reader.TryRead(TokenKind.Comma);
            }

            return new Statement.TypeDeclaration(new TypeSpecification(type, length) { Kind = kind }, ParseEntityList(reader));
        }

        throw new FortranSyntaxException(statement.Source.Line, $"'{first}' does not start with a supported type.");
    }

    // "EXTERNAL :: F" says what "EXTERNAL F" says.
    private static Reader SkipDoubleColon(TokenizedStatement statement, Reader reader)
    {
        if (StatementClassifier.HasDoubleColon(statement))
        {
            reader.Expect(TokenKind.Colon, DoubleColonExpected);
            reader.Expect(TokenKind.Colon, DoubleColonExpected);
        }

        return reader;
    }

    // A declaration in the form of Fortran 90: attributes after the type,
    // each after a comma, two colons, and the names. The attributes taken
    // are those that say what a statement of FORTRAN 77 says, DIMENSION,
    // EXTERNAL, SAVE and PARAMETER, and INTENT, which says what the
    // translator works out for itself and is read and not used.
    private static Statement.TypeDeclaration ParseAttributedDeclaration(Reader reader, TypeSpecification type)
    {
        List<DimensionBound>? dimensions = null;
        var isExternal = false;
        var isSaved = false;
        var isConstant = false;
        while (reader.TryRead(TokenKind.Comma))
        {
            var attribute = reader.ReadName("An attribute is expected after a comma in a declaration.");
            switch (attribute)
            {
                case "INTENT":
                    reader.Expect(TokenKind.LeftParenthesis, "An opening parenthesis is expected after INTENT.");
                    if (reader.ReadName("IN, OUT or INOUT is expected after INTENT.") is not ("IN" or "OUT" or "INOUT"))
                    {
                        throw reader.Fail("IN, OUT or INOUT is expected after INTENT.");
                    }

                    reader.Expect(TokenKind.RightParenthesis, "A closing parenthesis is expected after INTENT.");
                    break;
                case "DIMENSION":
                    reader.Expect(TokenKind.LeftParenthesis, "An opening parenthesis is expected after DIMENSION.");
                    dimensions = ParseDimensions(reader);
                    break;
                case "EXTERNAL":
                    isExternal = true;
                    break;
                case "SAVE":
                    isSaved = true;
                    break;
                case "PARAMETER":
                    isConstant = true;
                    break;
                default:
                    throw reader.Fail($"The attribute {attribute} of a declaration is not translated yet.");
            }
        }

        reader.Expect(TokenKind.Colon, DoubleColonExpected);
        reader.Expect(TokenKind.Colon, DoubleColonExpected);

        var entities = new List<DeclaredEntity>();
        var constants = new List<NamedConstant>();
        do
        {
            var name = reader.ReadName("A name to declare is expected.");
            var own = reader.TryRead(TokenKind.LeftParenthesis) ? ParseDimensions(reader) : null;
            entities.Add(new DeclaredEntity(name, own ?? dimensions ?? [], reader.TryParseLength()));
            if (reader.TryRead(TokenKind.Assign))
            {
                if (!isConstant)
                {
                    throw reader.Fail($"{name} is given a value where it is declared, which is not translated yet unless it is a PARAMETER.");
                }

                constants.Add(new NamedConstant(name, reader.ParseExpression()));
            }
            else if (isConstant)
            {
                throw reader.Fail($"{name} is declared a PARAMETER and is given no value.");
            }
        }
        while (reader.TryRead(TokenKind.Comma));

        reader.ExpectEnd();
        return new Statement.TypeDeclaration(type, entities) { IsExternal = isExternal, IsSaved = isSaved, Constants = constants };
    }

    private static List<DeclaredEntity> ParseEntityList(Reader reader)
    {
        var entities = new List<DeclaredEntity>();
        do
        {
            var name = reader.ReadName("A name to declare is expected.");
            var dimensions = reader.TryRead(TokenKind.LeftParenthesis) ? ParseDimensions(reader) : [];
            entities.Add(new DeclaredEntity(name, dimensions, reader.TryParseLength()));
        }
        while (reader.TryRead(TokenKind.Comma));

        reader.ExpectEnd();
        return entities;
    }

    // Called just inside the opening parenthesis of an array declarator.
    private static List<DimensionBound> ParseDimensions(Reader reader)
    {
        var bounds = new List<DimensionBound>();
        do
        {
            if (reader.TryRead(TokenKind.Star))
            {
                bounds.Add(new DimensionBound(null, null));
                continue;
            }

            var first = reader.ParseExpression();
            if (!reader.TryRead(TokenKind.Colon))
            {
                bounds.Add(new DimensionBound(null, first));
            }
            else if (reader.TryRead(TokenKind.Star))
            {
                bounds.Add(new DimensionBound(first, null));
            }
            else
            {
                bounds.Add(new DimensionBound(first, reader.ParseExpression()));
            }
        }
        while (reader.TryRead(TokenKind.Comma));

        reader.Expect(TokenKind.RightParenthesis, "A closing parenthesis is expected after array bounds.");
        return bounds;
    }

    private static Statement.Parameter ParseParameter(TokenizedStatement statement)
    {
        var reader = SplitKeyword(statement, "PARAMETER");
        reader.Expect(TokenKind.LeftParenthesis, "An opening parenthesis is expected after PARAMETER.");

        var constants = new List<NamedConstant>();
        do
        {
            var name = reader.ReadName("The name of a constant is expected.");
            reader.Expect(TokenKind.Assign, "An equals sign is expected after the name of a constant.");
            constants.Add(new NamedConstant(name, reader.ParseExpression()));
        }
        while (reader.TryRead(TokenKind.Comma));

        reader.Expect(TokenKind.RightParenthesis, "A closing parenthesis is expected after the constants.");
        reader.ExpectEnd();
        return new Statement.Parameter(constants);
    }

    private static Statement ParseImplicit(TokenizedStatement statement)
    {
        if (statement.Tokens.Count == 1 && statement.GetText(statement.Tokens[0]) is "IMPLICITNONE")
        {
            return new Statement.ImplicitNone();
        }

        // A type, a length perhaps, and letters or ranges of letters in
        // parentheses; then a comma and the next type.
        var reader = SplitKeyword(statement, "IMPLICIT");
        var rules = new List<ImplicitRule>();
        do
        {
            var word = reader.ReadName("A type is expected in an IMPLICIT statement.");
            var keyword = Array.Find(TypeKeywords, known => known.Keyword == word);
            if (keyword.Keyword is null)
            {
                throw reader.Fail($"'{word}' is not a type an IMPLICIT statement can give.");
            }

            var type = new TypeSpecification(keyword.Type, reader.TryParseLength());
            reader.Expect(TokenKind.LeftParenthesis, "An opening parenthesis is expected before the letters of an IMPLICIT statement.");
            do
            {
                var first = ReadLetter(reader);
                var last = reader.TryRead(TokenKind.Minus) ? ReadLetter(reader) : first;
                if (last < first)
                {
                    throw reader.Fail($"The letters {first}-{last} of an IMPLICIT statement are not in order.");
                }

                rules.Add(new ImplicitRule(type, first, last));
            }
            while (reader.TryRead(TokenKind.Comma));

            reader.Expect(TokenKind.RightParenthesis, "A closing parenthesis is expected after the letters of an IMPLICIT statement.");
        }
        while (reader.TryRead(TokenKind.Comma));

        reader.ExpectEnd();
        return new Statement.Implicit(rules);
    }

    private static char ReadLetter(Reader reader)
    {
        var name = reader.ReadName("A letter is expected in an IMPLICIT statement.");
        return name.Length == 1 && char.IsAsciiLetterUpper(name[0])
            ? name[0]
            : throw reader.Fail($"'{name}' stands where an IMPLICIT statement has one letter.");
    }

    // Names of variables, and of common blocks between slashes, in any
    // order; none at all saves everything.
    private static Statement.Save ParseSave(TokenizedStatement statement)
    {
        var reader = SplitKeyword(statement, "SAVE");
        var names = new List<string>();
        var blocks = new List<string>();
        if (reader.IsAtEnd)
        {
            return new Statement.Save(names, blocks);
        }

        do
        {
            if (reader.TryRead(TokenKind.Slash))
            {
                blocks.Add(reader.ReadName("The name of a common block is expected between the slashes."));
                reader.Expect(TokenKind.Slash, "A slash is expected after the name of a common block.");
            }
            else
            {
                names.Add(reader.ReadName("A name is expected."));
            }
        }
        while (reader.TryRead(TokenKind.Comma));

        reader.ExpectEnd();
        return new Statement.Save(names, blocks);
    }

    // Variables, each with its bounds where it is an array, that go into
    // blank common until a name between slashes says another block; two
    // slashes with nothing between them say blank common again. The comma
    // before a block's name may be left out.
    private static Statement.Common ParseCommon(TokenizedStatement statement)
    {
        var reader = SplitKeyword(statement, "COMMON");
        var blocks = new List<CommonBlockDeclaration>();
        do
        {
            var name = string.Empty;
            if (reader.TryRead(TokenKind.Slash))
            {
                if (!reader.TryRead(TokenKind.Slash))
                {
                    name = reader.ReadName("The name of a common block is expected between the slashes.");
                    reader.Expect(TokenKind.Slash, "A slash is expected after the name of a common block.");
                }
            }
            else if (!reader.TryRead(TokenKind.Concatenate) && blocks.Count > 0)
            {
                throw reader.Fail("The name of a common block between slashes, or a comma, is expected.");
            }

            var entities = new List<DeclaredEntity>();
            do
            {
                var variable = reader.ReadName("The name of a variable is expected in a COMMON statement.");
                entities.Add(new DeclaredEntity(variable, reader.TryRead(TokenKind.LeftParenthesis) ? ParseDimensions(reader) : [], null));
            }
            while (reader.TryRead(TokenKind.Comma) && !reader.IsAtBlockName);

            blocks.Add(new CommonBlockDeclaration(name, entities));
        }
        while (!reader.IsAtEnd);

        return new Statement.Common(blocks);
    }

    // A possibly empty list of names separated by commas, to the end of the statement.
    private static List<string> ParseNameList(Reader reader)
    {
        var names = new List<string>();
        if (reader.IsAtEnd)
        {
            return names;
        }

        do
        {
            names.Add(reader.ReadName("A name is expected."));
        }
        while (reader.TryRead(TokenKind.Comma));

        reader.ExpectEnd();
        return names;
    }

    private static Statement.Data ParseData(TokenizedStatement statement)
    {
        var reader = SplitKeyword(statement, "DATA");
        var groups = new List<DataGroup>();

        do
        {
            var targets = new List<DataTarget>();
            do
            {
                targets.Add(ParseDataTarget(reader));
            }
            while (reader.TryRead(TokenKind.Comma));

            reader.Expect(TokenKind.Slash, "A slash is expected before the values of a DATA statement.");

            var values = new List<DataValue>();
            do
            {
                var first = reader.ParseConstant();
                values.Add(reader.TryRead(TokenKind.Star) ? new DataValue(first, reader.ParseConstant()) : new DataValue(null, first));
            }
            while (reader.TryRead(TokenKind.Comma));

            reader.Expect(TokenKind.Slash, "A slash is expected after the values of a DATA statement.");
            groups.Add(new DataGroup(targets, values));

            // The comma between one group and the next is optional.
            reader.TryRead(TokenKind.Comma);
        }
        while (!reader.IsAtEnd);

        return new Statement.Data(groups);
    }

    private static DataTarget ParseDataTarget(Reader reader)
    {
        if (!reader.TryRead(TokenKind.LeftParenthesis))
        {
            return new DataTarget.Variable(reader.ParseVariable());
        }

        // An implied DO: items, then "variable = first, last [, step]". The
        // control variable is the one name in the list followed by an equals
        // sign, which is the only way to tell where the items end.
        var targets = new List<DataTarget>();
        while (!reader.IsNameThenAssign)
        {
            targets.Add(ParseDataTarget(reader));
            reader.Expect(TokenKind.Comma, "A comma is expected after an item of an implied DO.");
        }

        var variable = reader.ReadName("The control variable of an implied DO is expected.");
        reader.Expect(TokenKind.Assign, "An equals sign is expected after the control variable.");
        var first = reader.ParseExpression();
        reader.Expect(TokenKind.Comma, "A comma is expected between the bounds of an implied DO.");
        var last = reader.ParseExpression();
        var step = reader.TryRead(TokenKind.Comma) ? reader.ParseExpression() : null;
        reader.Expect(TokenKind.RightParenthesis, "A closing parenthesis is expected after an implied DO.");

        if (targets.Count == 0)
        {
            throw reader.Fail("An implied DO has nothing to repeat.");
        }

        return new DataTarget.ImpliedDo(targets, variable, first, last, step);
    }

    private static Statement.Equivalence ParseEquivalence(TokenizedStatement statement)
    {
        var reader = SplitKeyword(statement, "EQUIVALENCE");
        var sets = new List<IReadOnlyList<Expression>>();

        do
        {
            reader.Expect(TokenKind.LeftParenthesis, "An opening parenthesis is expected before the names that share storage.");

            var set = new List<Expression>();
            do
            {
                set.Add(reader.ParseVariable());
            }
            while (reader.TryRead(TokenKind.Comma));

            reader.Expect(TokenKind.RightParenthesis, "A closing parenthesis is expected after the names that share storage.");
            if (set.Count < 2)
            {
                throw reader.Fail("At least two names are needed to share storage.");
            }

            sets.Add(set);
        }
        while (reader.TryRead(TokenKind.Comma));

        reader.ExpectEnd();
        return new Statement.Equivalence(sets);
    }

    private static Statement.Assignment ParseAssignment(TokenizedStatement statement)
    {
        var reader = new Reader(statement, 0);
        var target = reader.ParseVariable();
        reader.Expect(TokenKind.Assign, "An equals sign is expected after the target of an assignment.");
        var value = reader.ParseExpression();
        reader.ExpectEnd();
        return new Statement.Assignment(target, value);
    }

    private static Statement.Call ParseCall(TokenizedStatement statement)
    {
        var reader = SplitKeyword(statement, "CALL");

        // A subroutine's name, and then or not its arguments in
        // parentheses. An asterisk and a label among them is no value: it
        // is where an alternate return of the subroutine comes back to.
        var name = reader.ReadName("A subroutine name and its arguments are expected after CALL.");
        var arguments = new List<Expression>();
        var labels = new List<int>();
        if (reader.TryRead(TokenKind.LeftParenthesis) && !reader.TryRead(TokenKind.RightParenthesis))
        {
            do
            {
                if (reader.TryRead(TokenKind.Star))
                {
                    labels.Add(reader.TryReadTargetLabel() ?? throw reader.Fail("A statement label is expected after the asterisk of an alternate return."));
                }
                else
                {
                    arguments.Add(reader.ParseExpression());
                }
            }
            while (reader.TryRead(TokenKind.Comma));

            reader.Expect(TokenKind.RightParenthesis, "A closing parenthesis is expected after the arguments of a CALL.");
        }

        reader.ExpectEnd();
        return new Statement.Call(name, arguments) { ReturnLabels = labels };
    }

    // "IF ( condition ) THEN" and "ELSE IF ( condition ) THEN".
    private static Statement.SelectCase ParseSelectCase(TokenizedStatement statement)
    {
        var reader = SplitKeyword(statement, "SELECTCASE");
        reader.Expect(TokenKind.LeftParenthesis, "An opening parenthesis is expected after SELECT CASE.");
        var selector = reader.ParseExpression();
        reader.Expect(TokenKind.RightParenthesis, "A closing parenthesis is expected after the value of a SELECT CASE.");
        reader.ExpectEnd();
        return new Statement.SelectCase(selector);
    }

    private static Statement.Case ParseCase(TokenizedStatement statement)
    {
        if (statement.GetText(statement.Tokens[0]) is "CASEDEFAULT")
        {
            return ExpectAlone(statement, new Statement.Case([]));
        }

        var reader = SplitKeyword(statement, "CASE");
        reader.Expect(TokenKind.LeftParenthesis, "An opening parenthesis is expected after CASE.");
        var ranges = new List<CaseRange>();
        do
        {
            // A value, or a run of them with a colon, either end of which
            // may be left out.
            var low = reader.IsAt(TokenKind.Colon) ? null : reader.ParseExpression();
            if (!reader.TryRead(TokenKind.Colon))
            {
                ranges.Add(new CaseRange(low, null, IsRange: false));
                continue;
            }

            var high = reader.IsAt(TokenKind.Comma) || reader.IsAt(TokenKind.RightParenthesis) ? null : reader.ParseExpression();
            if (low is null && high is null)
            {
                throw reader.Fail("A run of values in a CASE has a least or a greatest value.");
            }

            ranges.Add(new CaseRange(low, high, IsRange: true));
        }
        while (reader.TryRead(TokenKind.Comma));

        reader.Expect(TokenKind.RightParenthesis, "A closing parenthesis is expected after the values of a CASE.");
        reader.ExpectEnd();
        return new Statement.Case(ranges);
    }

    private static Expression ParseConditionThenWord(TokenizedStatement statement, string keyword)
    {
        var reader = SplitKeyword(statement, keyword);
        var condition = reader.ParseCondition();

        if (reader.ReadName("THEN is expected after the condition.") is not "THEN")
        {
            throw reader.Fail("THEN is expected after the condition.");
        }

        reader.ExpectEnd();
        return condition;
    }

    private static Statement.LogicalIf ParseLogicalIf(TokenizedStatement statement)
    {
        var reader = SplitKeyword(statement, "IF");
        var condition = reader.ParseCondition();

        // What is left is a statement of its own.
        var rest = reader.TakeRest();
        var kind = StatementClassifier.Classify(rest, startsProgramUnit: false);

        if (kind is StatementKind.LogicalIf or StatementKind.BlockIf or StatementKind.ElseIf or StatementKind.Else
            or StatementKind.EndIf or StatementKind.Do or StatementKind.DoWhile or StatementKind.EndDo
            or StatementKind.End or StatementKind.Empty)
        {
            throw reader.Fail($"A logical IF cannot guard a {kind} statement.");
        }

        return new Statement.LogicalIf(condition, Parse(rest, kind));
    }

    private static Statement.Do ParseDo(TokenizedStatement statement)
    {
        var reader = SplitKeyword(statement, "DO");
        var label = reader.TryReadLabel();
        var variable = reader.ReadName("The loop variable is expected.");
        reader.Expect(TokenKind.Assign, "An equals sign is expected after the loop variable.");
        var first = reader.ParseExpression();
        reader.Expect(TokenKind.Comma, "A comma is expected between the bounds of a DO.");
        var last = reader.ParseExpression();
        var step = reader.TryRead(TokenKind.Comma) ? reader.ParseExpression() : null;
        reader.ExpectEnd();
        return new Statement.Do(label, variable, first, last, step);
    }

    private static Statement.DoWhile ParseDoWhile(TokenizedStatement statement)
    {
        var reader = SplitKeyword(statement, "DO");
        var label = reader.TryReadLabel();

        if (reader.ReadName("WHILE is expected.") is not "WHILE")
        {
            throw reader.Fail("WHILE is expected.");
        }

        var condition = reader.ParseCondition();
        reader.ExpectEnd();
        return new Statement.DoWhile(label, condition);
    }

    private static Statement.Pause ParsePause(TokenizedStatement statement)
    {
        var reader = SplitKeyword(statement, "PAUSE");
        var code = reader.IsAtEnd ? null : reader.ParseConstant();
        reader.ExpectEnd();
        return new Statement.Pause(code);
    }

    private static Statement.Stop ParseStop(TokenizedStatement statement)
    {
        var reader = SplitKeyword(statement, "STOP");
        var code = reader.IsAtEnd ? null : reader.ParseConstant();
        reader.ExpectEnd();
        return new Statement.Stop(code);
    }

    // The unconditional form is a label and nothing after it. The computed
    // one is a list of labels in parentheses and then the selector, and
    // the assigned one a variable and then, or not, such a list; each with
    // or without a comma between the two.
    private static Statement ParseGoTo(TokenizedStatement statement)
    {
        var reader = SplitKeyword(statement, "GOTO");
        if (reader.TryReadTargetLabel() is { } label)
        {
            reader.ExpectEnd();
            return new Statement.GoTo(label);
        }

        if (reader.TryRead(TokenKind.LeftParenthesis))
        {
            var labels = ReadLabelList(reader);
            reader.TryRead(TokenKind.Comma);
            var selector = reader.ParseExpression();
            reader.ExpectEnd();
            return new Statement.ComputedGoTo(labels, selector);
        }

        var variable = reader.ReadName("A label, a list of labels or a variable is expected after GO TO.");
        var hasComma = reader.TryRead(TokenKind.Comma);
        IReadOnlyList<int> allowed = reader.TryRead(TokenKind.LeftParenthesis)
            ? ReadLabelList(reader)
            : hasComma ? throw reader.Fail("A list of labels is expected after the comma of an assigned GO TO.") : [];
        reader.ExpectEnd();
        return new Statement.AssignedGoTo(variable, allowed);
    }

    // The labels of a list whose opening parenthesis has been read, and its
    // closing one.
    private static List<int> ReadLabelList(Reader reader)
    {
        var labels = new List<int>();
        do
        {
            labels.Add(reader.TryReadTargetLabel() ?? throw reader.Fail("A statement label is expected in the list of a GO TO."));
        }
        while (reader.TryRead(TokenKind.Comma));

        reader.Expect(TokenKind.RightParenthesis, "A closing parenthesis is expected after the labels of a GO TO.");
        return labels;
    }

    // ASSIGN 10 TO K. Blanks mean nothing in the source form, so the TO
    // may stand against the variable as one word.
    private static Statement.AssignLabel ParseAssignLabel(TokenizedStatement statement)
    {
        var reader = SplitKeyword(statement, "ASSIGN");
        var label = reader.TryReadTargetLabel() ?? throw reader.Fail("A statement label is expected after ASSIGN.");
        var word = reader.ReadName("TO and a variable are expected after the label of an ASSIGN.");
        var variable = word switch
        {
            "TO" => reader.ReadName("A variable is expected after the TO of an ASSIGN."),
            _ when word.StartsWith("TO", StringComparison.Ordinal) => word[2..],
            _ => throw reader.Fail("TO is expected after the label of an ASSIGN."),
        };
        reader.ExpectEnd();
        return new Statement.AssignLabel(label, variable);
    }

    private static Statement.ArithmeticIf ParseArithmeticIf(TokenizedStatement statement)
    {
        var reader = SplitKeyword(statement, "IF");
        var value = reader.ParseCondition();
        var negative = reader.TryReadTargetLabel() ?? throw reader.Fail("Three statement labels are expected after the expression of an arithmetic IF.");
        reader.Expect(TokenKind.Comma, "A comma is expected between the labels of an arithmetic IF.");
        var zero = reader.TryReadTargetLabel() ?? throw reader.Fail("Three statement labels are expected after the expression of an arithmetic IF.");
        reader.Expect(TokenKind.Comma, "A comma is expected between the labels of an arithmetic IF.");
        var positive = reader.TryReadTargetLabel() ?? throw reader.Fail("Three statement labels are expected after the expression of an arithmetic IF.");
        reader.ExpectEnd();
        return new Statement.ArithmeticIf(value, negative, zero, positive);
    }

    private static Statement.Return ParseReturn(TokenizedStatement statement)
    {
        var reader = SplitKeyword(statement, "RETURN");
        if (reader.IsAtEnd)
        {
            return new Statement.Return();
        }

        var alternate = reader.ParseExpression();
        reader.ExpectEnd();
        return new Statement.Return { Alternate = alternate };
    }

    // For a statement that is one word and nothing else.
    private static T ExpectAlone<T>(TokenizedStatement statement, T parsed)
        where T : Statement
    {
        if (statement.Tokens.Count != 1)
        {
            throw new FortranSyntaxException(statement.Source.Line, $"'{statement.GetText(statement.Tokens[1])}' is not expected here.");
        }

        return parsed;
    }

    private static Statement.Program ParseProgram(TokenizedStatement statement)
    {
        var reader = SplitKeyword(statement, "PROGRAM");
        var name = reader.ReadName("The name of the program is expected.");
        reader.ExpectEnd();
        return new Statement.Program(name);
    }

    private static string? ReadOptionalName(Reader reader)
    {
        if (reader.IsAtEnd)
        {
            return null;
        }

        var name = reader.ReadName("A name is expected.");
        reader.ExpectEnd();
        return name;
    }

    private static Statement.Module ParseModule(TokenizedStatement statement)
    {
        var reader = SplitKeyword(statement, "MODULE");
        var name = reader.ReadName("The name of the module is expected.");
        reader.ExpectEnd();
        return new Statement.Module(name);
    }

    // USE name, USE name, ONLY: names, USE name, names under others, and
    // each with ", INTRINSIC ::" or "::" before the name.
    private static Statement.Use ParseUse(TokenizedStatement statement)
    {
        var reader = SplitKeyword(statement, "USE");
        var isIntrinsic = false;
        if (reader.TryRead(TokenKind.Comma))
        {
            if (reader.ReadName("INTRINSIC is expected after the comma of a USE.") is not "INTRINSIC")
            {
                throw reader.Fail("Only INTRINSIC may stand between USE and the two colons; a module that is not the language's own is used without it.");
            }

            isIntrinsic = true;
            reader.Expect(TokenKind.Colon, "Two colons are expected after INTRINSIC.");
            reader.Expect(TokenKind.Colon, "Two colons are expected after INTRINSIC.");
        }
        else if (reader.TryRead(TokenKind.Colon))
        {
            reader.Expect(TokenKind.Colon, "Two colons are expected before the name of a module.");
        }

        var module = reader.ReadName("The name of a module is expected.");
        var names = new List<UseName>();
        var hasOnly = false;
        if (reader.TryRead(TokenKind.Comma))
        {
            if (reader.IsOnlyNext)
            {
                reader.ReadName("ONLY is expected.");
                reader.Expect(TokenKind.Colon, "A colon is expected after ONLY.");
                hasOnly = true;
            }

            if (!reader.IsAtEnd)
            {
                do
                {
                    var local = reader.ReadName("A name of the module is expected.");
                    if (reader.TryRead(TokenKind.Arrow))
                    {
                        names.Add(new UseName(local, reader.ReadName("The name in the module is expected after the arrow.")));
                    }
                    else if (hasOnly)
                    {
                        names.Add(new UseName(local, local));
                    }
                    else
                    {
                        throw reader.Fail($"{local} is given no other name; without ONLY, a USE lists only names that are given another.");
                    }
                }
                while (reader.TryRead(TokenKind.Comma));
            }
        }

        reader.ExpectEnd();
        return new Statement.Use(module, isIntrinsic, hasOnly, names);
    }

    private static Statement.BlockData ParseBlockData(TokenizedStatement statement)
    {
        var reader = SplitKeyword(statement, "BLOCKDATA");
        var name = reader.IsAtEnd ? null : reader.ReadName("The name of the block data subprogram is expected.");
        reader.ExpectEnd();
        return new Statement.BlockData(name);
    }

    private static Statement.Function ParseFunction(TokenizedStatement statement)
    {
        var reader = new Reader(statement, 0);
        TypeSpecification? returnType = null;

        // An untyped function starts with the keyword itself; otherwise a
        // type, and perhaps a length, come first.
        if (!reader.TryReadKeyword(FunctionKeyword))
        {
            foreach (var (keyword, type) in TypeKeywords)
            {
                if (reader.TryReadKeyword(keyword))
                {
                    returnType = new TypeSpecification(type, reader.TryParseLength()) { Kind = reader.TryParseKind() };
                    break;
                }
            }

            if (returnType is null || !reader.TryReadKeyword(FunctionKeyword))
            {
                throw reader.Fail("FUNCTION is expected, after an optional type.");
            }
        }

        var name = reader.ReadName("The name of the function is expected.");
        var (parameters, alternateReturns) = ParseParameters(reader);
        return alternateReturns == 0
            ? new Statement.Function(returnType, name, parameters)
            : throw reader.Fail("A function takes no alternate return: an asterisk is a dummy argument of a subroutine alone.");
    }

    // A dummy argument list to the end of the statement; a procedure with no
    // arguments may leave the parentheses out.
    // The dummy arguments by name, and how many asterisks stand among
    // them: each is an alternate return, which has no name and takes no
    // value.
    private static (List<string> Parameters, int AlternateReturns) ParseParameters(Reader reader)
    {
        var parameters = new List<string>();
        var alternateReturns = 0;
        if (reader.TryRead(TokenKind.LeftParenthesis) && !reader.TryRead(TokenKind.RightParenthesis))
        {
            do
            {
                if (reader.TryRead(TokenKind.Star))
                {
                    alternateReturns++;
                }
                else
                {
                    parameters.Add(reader.ReadName("The name of a dummy argument is expected."));
                }
            }
            while (reader.TryRead(TokenKind.Comma));

            reader.Expect(TokenKind.RightParenthesis, "A closing parenthesis is expected after the dummy arguments.");
        }

        reader.ExpectEnd();
        return (parameters, alternateReturns);
    }

    private static (string Name, List<string> Parameters, int AlternateReturns) ParseProcedureHeader(TokenizedStatement statement, string keyword)
    {
        var reader = SplitKeyword(statement, keyword);
        var name = reader.ReadName($"A name is expected after {keyword}.");
        var (parameters, alternateReturns) = ParseParameters(reader);
        return (name, parameters, alternateReturns);
    }

    private static Statement.Subroutine ParseSubroutine(TokenizedStatement statement)
    {
        // RECURSIVE before the keyword is Fortran 90's, and says that the
        // subroutine may call itself.
        var isRecursive = statement.GetText(statement.Tokens[0]).StartsWith(RecursiveSubroutine, StringComparison.Ordinal);
        var (name, parameters, alternateReturns) = ParseProcedureHeader(statement, isRecursive ? RecursiveSubroutine : "SUBROUTINE");
        return new Statement.Subroutine(name, parameters) { AlternateReturns = alternateReturns, IsRecursive = isRecursive };
    }

    private static Statement.Entry ParseEntry(TokenizedStatement statement)
    {
        var (name, parameters, alternateReturns) = ParseProcedureHeader(statement, "ENTRY");
        return new Statement.Entry(name, parameters) { AlternateReturns = alternateReturns };
    }

    private static Statement.Read ParseRead(TokenizedStatement statement)
    {
        var reader = SplitKeyword(statement, "READ");
        if (reader.TryRead(TokenKind.LeftParenthesis))
        {
            var controls = ParseControlList(reader);
            return new Statement.Read(controls, ParseIOList(reader));
        }

        // The short form: a format, then the list after a comma.
        var format = new IOControl("FMT", reader.TryRead(TokenKind.Star) ? null : reader.ParseExpression());
        return new Statement.Read([format], ParseIOListAfterComma(reader));
    }

    private static Statement.Write ParseWrite(TokenizedStatement statement)
    {
        var reader = SplitKeyword(statement, "WRITE");
        reader.Expect(TokenKind.LeftParenthesis, "An opening parenthesis is expected after WRITE.");
        var controls = ParseControlList(reader);
        return new Statement.Write(controls, ParseIOList(reader));
    }

    private static Statement.Print ParsePrint(TokenizedStatement statement)
    {
        var reader = SplitKeyword(statement, "PRINT");
        var format = reader.TryRead(TokenKind.Star) ? null : reader.ParseExpression();
        return new Statement.Print(format, ParseIOListAfterComma(reader));
    }

    // OPEN, CLOSE and INQUIRE: a control list and nothing after it.
    private static List<IOControl> ParseControlListStatement(TokenizedStatement statement, string keyword)
    {
        var reader = SplitKeyword(statement, keyword);
        reader.Expect(TokenKind.LeftParenthesis, $"An opening parenthesis is expected after {keyword}.");
        var controls = ParseControlList(reader);
        reader.ExpectEnd();
        return controls;
    }

    // REWIND, BACKSPACE and ENDFILE: a control list, or a bare unit.
    private static List<IOControl> ParsePositioningStatement(TokenizedStatement statement, string keyword)
    {
        var reader = SplitKeyword(statement, keyword);
        List<IOControl> controls = reader.TryRead(TokenKind.LeftParenthesis)
            ? ParseControlList(reader)
            : [new IOControl(null, reader.ParseExpression())];

        reader.ExpectEnd();
        return controls;
    }

    // Called just inside the opening parenthesis; reads through the closing one.
    private static List<IOControl> ParseControlList(Reader reader)
    {
        var controls = new List<IOControl>();
        do
        {
            var keyword = reader.IsNameThenAssign ? reader.ReadName("A keyword is expected.") : null;
            if (keyword is not null)
            {
                reader.Expect(TokenKind.Assign, "An equals sign is expected after the keyword.");
            }

            controls.Add(new IOControl(keyword, reader.TryRead(TokenKind.Star) ? null : reader.ParseExpression()));
        }
        while (reader.TryRead(TokenKind.Comma));

        reader.Expect(TokenKind.RightParenthesis, "A closing parenthesis is expected after the control list.");
        return controls;
    }

    private static List<IOItem> ParseIOListAfterComma(Reader reader)
    {
        if (reader.IsAtEnd)
        {
            return [];
        }

        reader.Expect(TokenKind.Comma, "A comma is expected before the list of items.");
        return ParseIOList(reader);
    }

    // A possibly empty list of items, to the end of the statement.
    private static List<IOItem> ParseIOList(Reader reader)
    {
        var items = new List<IOItem>();
        if (reader.IsAtEnd)
        {
            return items;
        }

        do
        {
            items.Add(ParseIOItem(reader));
        }
        while (reader.TryRead(TokenKind.Comma));

        reader.ExpectEnd();
        return items;
    }

    private static IOItem ParseIOItem(Reader reader)
    {
        // An opening parenthesis starts either an implied DO or an expression
        // in parentheses; only the first has an equals sign directly inside.
        if (!reader.IsImpliedDoNext)
        {
            return new IOItem.Value(reader.ParseExpression());
        }

        reader.Expect(TokenKind.LeftParenthesis, "An opening parenthesis is expected.");
        var items = new List<IOItem>();
        while (!reader.IsNameThenAssign)
        {
            items.Add(ParseIOItem(reader));
            reader.Expect(TokenKind.Comma, "A comma is expected after an item of an implied DO.");
        }

        var variable = reader.ReadName("The control variable of an implied DO is expected.");
        reader.Expect(TokenKind.Assign, "An equals sign is expected after the control variable.");
        var first = reader.ParseExpression();
        reader.Expect(TokenKind.Comma, "A comma is expected between the bounds of an implied DO.");
        var last = reader.ParseExpression();
        var step = reader.TryRead(TokenKind.Comma) ? reader.ParseExpression() : null;
        reader.Expect(TokenKind.RightParenthesis, "A closing parenthesis is expected after an implied DO.");

        if (items.Count == 0)
        {
            throw reader.Fail("An implied DO has nothing to repeat.");
        }

        return new IOItem.ImpliedDo(items, variable, first, last, step);
    }

    private static Statement.Include ParseInclude(TokenizedStatement statement)
    {
        var tokens = statement.Tokens;
        if (tokens.Count != 2 || tokens[1].Kind != TokenKind.CharacterLiteral || statement.GetText(tokens[0]) is not "INCLUDE")
        {
            throw new FortranSyntaxException(statement.Source.Line, "INCLUDE is followed by one file name in quotes.");
        }

        var quoted = statement.GetText(tokens[1]);
        var delimiter = quoted[0].ToString();
        var fileName = quoted[1..^1].ToString().Replace(delimiter + delimiter, delimiter, StringComparison.Ordinal);
        return new Statement.Include(fileName);
    }

    /// <summary>A position in one statement's tokens, advanced as the statement is read.</summary>
    private sealed class Reader(TokenizedStatement statement, int position)
    {
        public bool IsAtEnd => position >= statement.Tokens.Count;

        public bool IsAt(TokenKind kind) => Current == kind;

        // Whether the word ONLY and a colon are next, as in a USE.
        public bool IsOnlyNext => Current == TokenKind.Name
            && statement.GetText(statement.Tokens[position]) is "ONLY"
            && position + 1 < statement.Tokens.Count
            && statement.Tokens[position + 1].Kind == TokenKind.Colon;

        private TokenKind? Current => IsAtEnd ? null : statement.Tokens[position].Kind;

        public bool TryRead(TokenKind kind)
        {
            if (Current != kind)
            {
                return false;
            }

            position++;
            return true;
        }

        // Reads a keyword that the lexer left joined to what follows it, by
        // splitting it off the name that is next.
        public bool TryReadKeyword(string keyword)
        {
            if (Current != TokenKind.Name || !statement.GetText(statement.Tokens[position]).StartsWith(keyword, StringComparison.Ordinal))
            {
                return false;
            }

            statement = statement.SplitKeyword(position, keyword.Length);
            position++;
            return true;
        }

        public void Expect(TokenKind kind, string message)
        {
            if (!TryRead(kind))
            {
                throw Fail(message);
            }
        }

        public void ExpectEnd()
        {
            if (!IsAtEnd)
            {
                throw Fail($"'{statement.GetText(statement.Tokens[position])}' is not expected here.");
            }
        }

        public string ReadName(string message)
        {
            if (Current != TokenKind.Name)
            {
                throw Fail(message);
            }

            return statement.GetText(statement.Tokens[position++]).ToString();
        }

        // True when a slash is next, or two, which open a common block's name.
        public bool IsAtBlockName => Current is TokenKind.Slash or TokenKind.Concatenate;

        // True when a name is next and an equals sign follows it.
        public bool IsNameThenAssign =>
            Current == TokenKind.Name && position + 1 < statement.Tokens.Count && statement.Tokens[position + 1].Kind == TokenKind.Assign;

        // True when an opening parenthesis is next and the group it opens has
        // an equals sign directly inside it, which only an implied DO has.
        public bool IsImpliedDoNext
        {
            get
            {
                if (Current != TokenKind.LeftParenthesis)
                {
                    return false;
                }

                var depth = 0;
                for (var index = position; index < statement.Tokens.Count; index++)
                {
                    switch (statement.Tokens[index].Kind)
                    {
                        case TokenKind.LeftParenthesis:
                            depth++;
                            break;
                        case TokenKind.RightParenthesis when --depth == 0:
                            return false;
                        case TokenKind.Assign when depth == 1:
                            return true;
                    }
                }

                return false;
            }
        }

        public Expression ParseExpression() => ExpressionParser.Parse(statement, position, out position);

        public Expression ParseVariable() => ExpressionParser.ParseVariable(statement, position, out position);

        // A condition in its parentheses, as IF and DO WHILE write it.
        public Expression ParseCondition()
        {
            Expect(TokenKind.LeftParenthesis, "An opening parenthesis is expected before the condition.");
            var condition = ParseExpression();
            Expect(TokenKind.RightParenthesis, "A closing parenthesis is expected after the condition.");
            return condition;
        }

        // The label a DO may name as its last statement, with the comma that may follow it.
        public int? TryReadLabel()
        {
            if (Current != TokenKind.IntegerLiteral)
            {
                return null;
            }

            var label = int.Parse(statement.GetText(statement.Tokens[position++]), CultureInfo.InvariantCulture);
            TryRead(TokenKind.Comma);
            return label;
        }

        // The label a statement jumps to, where one stands next.
        public int? TryReadTargetLabel() => Current == TokenKind.IntegerLiteral
            ? int.Parse(statement.GetText(statement.Tokens[position++]), CultureInfo.InvariantCulture)
            : null;

        // The tokens not yet read, as a statement of their own.
        public TokenizedStatement TakeRest()
        {
            var rest = statement with { Tokens = [.. statement.Tokens.Skip(position)] };
            position = statement.Tokens.Count;
            return rest;
        }

        // A constant as a DATA statement allows it: a literal or a named
        // constant, with an optional sign. The expression parser cannot be
        // used, because the slash and the asterisk around a value are
        // punctuation here and not operators.
        public Expression ParseConstant()
        {
            if (Current is TokenKind.Plus or TokenKind.Minus)
            {
                var sign = Current == TokenKind.Minus ? UnaryOperator.Minus : UnaryOperator.Plus;
                position++;
                return new Expression.Unary(sign, ParseUnsignedConstant());
            }

            // Two numbers in parentheses are a complex constant.
            if (Current == TokenKind.LeftParenthesis)
            {
                position++;
                var real = ParsePart();
                if (!TryRead(TokenKind.Comma))
                {
                    throw Fail("A comma is expected between the two parts of a complex constant.");
                }

                var imaginary = ParsePart();
                return TryRead(TokenKind.RightParenthesis)
                    ? new Expression.ComplexLiteral(real, imaginary)
                    : throw Fail("A closing parenthesis is expected after a complex constant.");
            }

            return ParseUnsignedConstant();
        }

        // A part of a complex constant: a number, with or without a sign.
        private Expression ParsePart()
        {
            var part = ParseConstant();
            var number = part is Expression.Unary signed ? signed.Operand : part;
            return number is Expression.Literal { Type: DataType.Integer or DataType.Real or DataType.DoublePrecision }
                ? part
                : throw Fail("Each part of a complex constant is a number, with or without a sign.");
        }

        // Reads "*80", "*(N)" or "*(*)" when an asterisk is next.
        public LengthSpecification? TryParseLength()
        {
            if (!TryRead(TokenKind.Star))
            {
                return null;
            }

            switch (Current)
            {
                case TokenKind.IntegerLiteral:
                    return new LengthSpecification(ParseLiteral());

                // "REAL*8 E1" lexes its length and its first name as one
                // number, 8E1, which is taken apart again here.
                case TokenKind.RealLiteral or TokenKind.DoubleLiteral:
                    statement = statement.SplitLength(position);
                    return new LengthSpecification(ParseLiteral());

                case TokenKind.LeftParenthesis:
                    position++;
                    var value = TryRead(TokenKind.Star) ? null : ParseExpression();
                    Expect(TokenKind.RightParenthesis, "A closing parenthesis is expected after a length.");
                    return new LengthSpecification(value);

                default:
                    throw Fail("A length is expected after the asterisk.");
            }
        }

        // Reads "(WP)" or "(KIND=WP)" when a parenthesis is next.
        public Expression? TryParseKind()
        {
            if (!TryRead(TokenKind.LeftParenthesis))
            {
                return null;
            }

            if (Current == TokenKind.Name
                && statement.GetText(statement.Tokens[position]) is "KIND"
                && position + 1 < statement.Tokens.Count
                && statement.Tokens[position + 1].Kind == TokenKind.Assign)
            {
                position += 2;
            }

            var kind = ParseExpression();
            Expect(TokenKind.RightParenthesis, "A closing parenthesis is expected after a kind.");
            return kind;
        }

        // Reads "(80)", "(LEN=80)" or "(*)" when a parenthesis is next.
        public LengthSpecification? TryParseLengthInParentheses()
        {
            if (!TryRead(TokenKind.LeftParenthesis))
            {
                return null;
            }

            if (Current == TokenKind.Name
                && statement.GetText(statement.Tokens[position]) is "LEN"
                && position + 1 < statement.Tokens.Count
                && statement.Tokens[position + 1].Kind == TokenKind.Assign)
            {
                position += 2;
            }

            var value = TryRead(TokenKind.Star) ? null : ParseExpression();
            Expect(TokenKind.RightParenthesis, "A closing parenthesis is expected after a length.");
            return new LengthSpecification(value);
        }

        // An unparenthesized length is a bare constant: in "A*4(3)" the bounds
        // that follow belong to the declarator, not to a function reference.
        private Expression.Literal ParseLiteral() =>
            new(DataType.Integer, statement.GetText(statement.Tokens[position++]).ToString());

        public FortranSyntaxException Fail(string message) => new(statement.Source.Line, message);

        private Expression ParseUnsignedConstant()
        {
            DataType? type = Current switch
            {
                TokenKind.IntegerLiteral => DataType.Integer,
                TokenKind.RealLiteral => DataType.Real,
                TokenKind.DoubleLiteral => DataType.DoublePrecision,
                TokenKind.CharacterLiteral or TokenKind.HollerithLiteral => DataType.Character,
                TokenKind.LogicalLiteral => DataType.Logical,
                _ => null,
            };

            if (type is not null)
            {
                var isHollerith = Current == TokenKind.HollerithLiteral;
                return new Expression.Literal(type.Value, statement.GetText(statement.Tokens[position++]).ToString()) { IsHollerith = isHollerith };
            }

            if (Current == TokenKind.Name)
            {
                return new Expression.Name(ReadName("A constant is expected."));
            }

            throw Fail("A constant is expected in the values of a DATA statement.");
        }
    }
}
