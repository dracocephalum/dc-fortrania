using Dracocephalum.Fortrania.Syntax;

namespace Dracocephalum.Fortrania.Analysis;

/// <summary>
/// Writes a unit that has procedures of its own after <c>CONTAINS</c> as
/// the unit without them and each of them as a unit beside it, under a
/// name no program can write, so that everything after it finds program
/// units side by side, as FORTRAN 77 has them.
/// </summary>
/// <remarks>
/// A procedure inside another sees what that one has. Of that it keeps
/// what the unit brings in by <c>USE</c> and how the unit types a name
/// that is not declared, which are written into it. A variable or a
/// constant of the unit it does not keep: a procedure that names one is
/// refused, since such a variable is one that two procedures share while
/// both run, which nothing here has yet.
/// </remarks>
internal static class InternalProcedureLifting
{
    /// <summary>Gives the name a procedure inside another is known by among the procedures of a translation.</summary>
    /// <param name="host">The name of the unit it stands in, in upper case.</param>
    /// <param name="name">Its own name, in upper case.</param>
    /// <returns>The name, which no program can write: a name of the language as it is read here has no small letter.</returns>
    public static string GetLiftedName(string host, string name) => $"{host}_inner_{name}";

    /// <summary>Gives the statements of a unit that declare, without those that do something as the program runs.</summary>
    /// <param name="unit">The unit.</param>
    /// <returns>The unit with its declarations alone, from which how it is called is found before its statements can be read.</returns>
    public static ProgramUnit KeepDeclarations(ProgramUnit unit) => unit with { Body = [.. unit.Body.Where(IsDeclaration)] };

    /// <summary>Gives a unit without the procedures it holds, and each of those as a unit of its own.</summary>
    /// <param name="unit">A unit that holds procedures.</param>
    /// <param name="build">What gathers the names of a unit.</param>
    /// <param name="getOrigin">What says where a procedure made here is from, by its new name, for a unit that stands in a module; nothing for one that stands in none.</param>
    /// <returns>The unit first, then the procedures it held, in their order.</returns>
    /// <exception cref="FortranAnalysisException">A procedure names what the unit has, or is of a kind not handled yet.</exception>
    public static IReadOnlyList<ProgramUnit> Lift(ProgramUnit unit, Func<ProgramUnit, SymbolTable> build, Func<string, ModuleOrigin?> getOrigin)
    {
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(build);
        ArgumentNullException.ThrowIfNull(getOrigin);
        var at = new SourceLocation((unit.Header ?? unit.End).Source.Line, null);
        var host = GetName(unit)
            ?? throw at.Error("A program unit without a name has procedures of its own after CONTAINS, which is not handled yet.");

        var renamed = new Dictionary<string, string>(StringComparer.Ordinal);
        var held = new List<(ProgramUnit Unit, string Name)>();
        foreach (var inner in unit.Contained)
        {
            var line = new SourceLocation((inner.Header ?? inner.End).Source.Line, null);
            if (inner.Contained.Count > 0)
            {
                throw line.Error($"A procedure inside {host} has procedures of its own, which the language does not allow.");
            }

            var name = GetName(inner) ?? throw line.Error($"What stands inside {host} after CONTAINS is no subroutine and no function.");
            if (!renamed.TryAdd(name, GetLiftedName(host, name)))
            {
                throw line.Error($"{host} has two procedures of the name {name} inside it.");
            }

            held.Add((inner, name));
        }

        // What a procedure inside the unit keeps of it: what the unit
        // brings in, and how it types a name, unless the procedure says
        // that itself.
        var uses = unit.Body.Where(construct => construct is Construct.Simple { Statement.Statement: Statement.Use }).ToList();
        var typing = unit.Body.Where(construct => construct is Construct.Simple { Statement.Statement: Statement.ImplicitNone or Statement.Implicit }).ToList();

        var lifted = new List<(string Name, ProgramUnit Unit, HashSet<string> Own, ProcedureInterface Interface)>();
        foreach (var (inner, name) in held)
        {
            var own = UseLowering.GetOwnNames(inner);
            var hasTyping = inner.Body.Any(construct => construct is Construct.Simple { Statement.Statement: Statement.ImplicitNone or Statement.Implicit });

            // A name the procedure declares itself is its own, whatever
            // stands beside it under that name.
            var seen = renamed.Where(pair => pair.Key == name || !own.Contains(pair.Key)).ToDictionary(StringComparer.Ordinal);
            var whole = inner with { Body = [.. uses, .. hasTyping ? [] : typing, .. inner.Body], Contained = [] };

            // How it is called is found under its own name: a function
            // that is given no type has the one its first letter says,
            // and is given that one in so many words under the new name.
            var called = UnitSummarizer.Summarize(build(KeepDeclarations(whole))).EntryPoints[0] with { Name = renamed[name] };
            var written = Rename(whole, seen);
            var isTyped = inner.Body.Any(construct =>
                construct is Construct.Simple { Statement.Statement: Statement.TypeDeclaration declaration } && declaration.Entities.Any(entity => entity.Name == name));
            if (written.Header is { Statement: Statement.Function { ReturnType: null } function } header && !isTyped && called.ResultType is { } given)
            {
                written = written with { Header = header with { Statement = function with { ReturnType = new TypeSpecification(given, null) } } };
            }

            if (called.ResultType is DataType.Character)
            {
                throw new SourceLocation((inner.Header ?? inner.End).Source.Line, null).Error(
                    $"{name}, a function inside {host}, gives text, which is not handled yet for a function inside another unit.");
            }

            lifted.Add((name, written, own, called));
        }

        // Each is declared wherever it can be called: in the unit, and in
        // the procedures beside it.
        var outer = Declare(Rename(unit with { Contained = [] }, renamed), lifted.Select(one => one.Interface), getOrigin);
        var table = build(outer);
        var units = new List<ProgramUnit> { outer };
        foreach (var (name, written, own, called) in lifted)
        {
            var inner = held.First(one => one.Name == name).Unit;
            foreach (var used in inner.Body.SelectMany(NameWalker.NamesIn).Distinct(StringComparer.Ordinal))
            {
                if (!own.Contains(used)
                    && !renamed.ContainsKey(used)
                    && table.Find(used) is { Origin: null, Kind: SymbolKind.Variable or SymbolKind.Constant or SymbolKind.StatementFunction })
                {
                    throw new SourceLocation((inner.Header ?? inner.End).Source.Line, null).Error(
                        $"{name}, a procedure inside {host}, names {used} of {host}; a procedure inside another that uses what that one has is not handled yet.");
                }
            }

            units.Add(Declare(written, lifted.Where(one => one.Name != name).Select(one => one.Interface), getOrigin));
        }

        return units;
    }

    private static string? GetName(ProgramUnit unit) => unit.Header?.Statement switch
    {
        Statement.Subroutine subroutine => subroutine.Name,
        Statement.Function function => function.Name,
        Statement.Program program => program.Name,
        _ => null,
    };

    private static bool IsDeclaration(Construct construct) => construct is Construct.Simple
    {
        Statement.Statement: Statement.TypeDeclaration or Statement.Dimension or Statement.Parameter or Statement.ImplicitNone or Statement.Implicit
            or Statement.Save or Statement.External or Statement.Intrinsic or Statement.Include or Statement.Use,
    };

    // A unit with procedures declared as those of other units are: a
    // function with its type, and each with where it is from. They stand
    // after what the unit brings in and how it types names, which come
    // first in a unit.
    private static ProgramUnit Declare(ProgramUnit unit, IEnumerable<ProcedureInterface> procedures, Func<string, ModuleOrigin?> getOrigin)
    {
        var source = (unit.Header ?? unit.End).Source with { Label = null, LeadingComments = [], InteriorComments = [] };
        var declarations = new List<Construct>();
        foreach (var procedure in procedures)
        {
            if (procedure.ResultType is { } result)
            {
                declarations.Add(new Construct.Simple(new ParsedStatement(
                    new Statement.TypeDeclaration(new TypeSpecification(result, null), [new DeclaredEntity(procedure.Name, [], null)]),
                    source)));
            }

            var origins = new Dictionary<string, ModuleOrigin>(StringComparer.Ordinal);
            if (getOrigin(procedure.Name) is { } origin)
            {
                origins[procedure.Name] = origin;
            }

            declarations.Add(new Construct.Simple(new ParsedStatement(new Statement.External([procedure.Name]) { Origins = origins }, source)));
        }

        var first = unit.Body
            .TakeWhile(construct => construct is Construct.Simple { Statement.Statement: Statement.Use or Statement.ImplicitNone or Statement.Implicit })
            .Count();
        return unit with { Body = [.. unit.Body.Take(first), .. declarations, .. unit.Body.Skip(first)] };
    }

    // A unit with some of its names written as others, wherever a
    // procedure can be named: its heading, a CALL, a declaration and any
    // expression.
    private static ProgramUnit Rename(ProgramUnit unit, Dictionary<string, string> names)
    {
        string Get(string name) => names.GetValueOrDefault(name, name);

        Expression? Replace(Expression part) => part switch
        {
            Expression.Name name when names.ContainsKey(name.Identifier) => name with { Identifier = Get(name.Identifier) },
            Expression.Reference reference when names.ContainsKey(reference.Identifier) => reference with
            {
                Identifier = Get(reference.Identifier),
                Arguments = [.. reference.Arguments.Select(argument => SyntaxRewriter.Rewrite(argument, Replace))],
            },
            _ => null,
        };

        Statement Write(Statement statement) => SyntaxRewriter.Rewrite(
            statement switch
            {
                Statement.Subroutine subroutine => subroutine with { Name = Get(subroutine.Name) },
                Statement.Function function => function with { Name = Get(function.Name) },
                Statement.Call call => call with { Name = Get(call.Name) },
                Statement.LogicalIf { Body: Statement.Call call } logical => logical with { Body = call with { Name = Get(call.Name) } },
                Statement.TypeDeclaration declaration => declaration with { Entities = [.. declaration.Entities.Select(entity => entity with { Name = Get(entity.Name) })] },
                Statement.External external when external.Origins.Count == 0 => external with { Names = [.. external.Names.Select(Get)] },
                _ => statement,
            },
            expression => SyntaxRewriter.Rewrite(expression, Replace));

        return unit with
        {
            Header = unit.Header is { } header ? header with { Statement = Write(header.Statement) } : null,
            Body = SyntaxRewriter.Rewrite(unit.Body, parsed => parsed with { Statement = Write(parsed.Statement) }),
        };
    }
}
