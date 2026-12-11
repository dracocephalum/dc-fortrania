namespace Dracocephalum.Fortrania.Emit;

/// <summary>
/// The pass that lets a context choose where a method keeps its working
/// buffers. A method that takes buffers from the stack, each by itself,
/// comes out taking them as one piece: from the stack, or from its place
/// in its project's region of the context's arena, by a test on entry.
/// Those too large for the stack are a second piece, which lies in the
/// arena after the first unless the context chose the stack for all.
/// </summary>
/// <remarks>
/// <para>
/// A method with no buffers is left as it is, and so tests nothing; its
/// scalars are ordinary locals in either case. So is a method that has no
/// place, one on a chain of calls that comes back to itself or beneath
/// one, which keeps the stack for all of them, the large ones too, and
/// says why. What a statement function
/// takes is left on the stack too: it is a local function, a few bytes for
/// a value on its way.
/// </para>
/// <para>
/// A method that has buffers and a place is written as three. Its entry,
/// public and of its own name, is what the program and other projects call:
/// it tests whether a copy of the arena is open, which is not so while
/// nothing translated runs, and calls the core, or calls it through the
/// opener, which opens a copy and closes it however the call ends. The core,
/// <c>_NAME_core</c>, takes the buffers and does the work, with the one test
/// of the stack, and calls the cores of the procedures of the project it
/// calls that have one, since a copy is open while it runs. A call from
/// inside a project so tests once, as before copies were opened, and only
/// one from outside a second time; no method that does the work has
/// exception handling, so the compiler treats it as before.
/// </para>
/// <para>
/// <c>DESIGN.md</c>, <em>Where a method keeps its local buffers is the
/// context's to say</em>, has the measurements behind the shape: the test
/// costs nothing that can be measured in a method that works, and one
/// piece costs what several do.
/// </para>
/// </remarks>
internal static class LocalBuffersPass
{
    /// <summary>The field of a library that holds its project's region.</summary>
    public const string RegionField = "_region";

    private const string Piece = "_locals";
    private const string LargePiece = "_large";
    private const string OnStack = "_onStack";
    private const string LargeOnStack = "_largeOnStack";
    private const string Mark = "_mark";
    private const string Result = "_result";
    private const string FrameArena = "_context.DynamicLayoutArena";
    private const string StackLeft = "_stackLeft";

    /// <summary>Gives the bytes a method's piece takes: what its buffers take together, up to a multiple of 8.</summary>
    /// <param name="stackBytes">What the method takes from the stack as it is written before the pass.</param>
    public static long PieceBytes(long stackBytes) => (stackBytes + 7) / 8 * 8;

    /// <summary>Gives the methods of a file that the pass splits into an entry and a core: each that has buffers and a place.</summary>
    /// <param name="file">The file as the emitter made it.</param>
    /// <param name="placeOf">Where a procedure's piece starts in its project's region, by the procedure's name; nothing for one that has no place.</param>
    /// <returns>Each such method's procedure, and the name it is called by.</returns>
    public static IEnumerable<(string Procedure, string Name)> FindSplit(TreeFile file, Func<string, long?> placeOf) => file.Members
        .OfType<TreeMethod>()
        .Where(method => method.Procedure is { } procedure && CollectBuffers(method).Count > 0 && placeOf(procedure) is not null)
        .Select(method => (method.Procedure ?? method.Name, method.Name));

    /// <summary>
    /// Rewrites the methods of a file that have buffers and a place into an
    /// entry, a core and an opener, and says why those that have buffers and
    /// no place keep the stack.
    /// </summary>
    /// <param name="file">The file as the emitter made it.</param>
    /// <param name="placeOf">Where a procedure's piece starts in its project's region, by the procedure's name; nothing for one that has no place.</param>
    /// <param name="whyOnStack">Why a procedure that has no place keeps the stack, as lines of a comment, by the procedure's name; nothing where nothing is to be said.</param>
    /// <param name="hasCore">
    /// Whether a call, by what it calls as written, <c>NAME</c> or
    /// <c>_Class.NAME</c>, reaches a procedure of the project that has a
    /// core; a core calls the core of such a one, and not its entry.
    /// </param>
    public static TreeFile Apply(TreeFile file, Func<string, long?> placeOf, Func<string, IReadOnlyList<string>?> whyOnStack, Func<string, bool> hasCore)
    {
        var members = new List<TreeMember>();
        foreach (var member in file.Members)
        {
            if (member is not TreeMethod { Procedure: { } procedure } method || (CollectBuffers(method).Count == 0 && !TakesFrames(method)))
            {
                members.Add(member);
            }
            else if (CollectBuffers(method).Count > 0 && placeOf(procedure) is { } place)
            {
                members.Add(MakeEnterMethod(method));
                var core = BudgetFrames(Apply(method, place, hasCore), GetStackLeft(method));
                if (TakesFrames(method))
                {
                    // A place for what has a size, and frames for what has
                    // none until the call begins: the core lets go of the
                    // frames its body takes.
                    members.Add(MakeFrameEnterMethod(core, ToBodyName(method.Name), ToGuardName(method.Name), FrameArena + ".IsStackOnly"));
                    members.Add(core with { Name = ToBodyName(method.Name), Comments = [new TreeStatement.Comment($"What {method.Name} does, reached from its core, which lets go of the frames it takes.")] });
                    members.Add(MakeFrameGuard(core, ToGuardName(method.Name), ToBodyName(method.Name)));
                }
                else
                {
                    members.Add(core);
                }

                members.Add(MakeArenaOpener(method));
            }
            else if (TakesFrames(method) || HasLarge(method) || whyOnStack(procedure) is not null)
            {
                // No place: each call takes frames for what is too large
                // for the stack or of a size the call learns as it
                // begins, and for the rest too in a context that keeps
                // nothing on the stack.
                members.Add(MakeFrameEnterMethod(method, ToCoreName(method.Name), ToGuardName(method.Name), GetKeepsStackCondition(method)));
                members.Add(BudgetFrames(ApplyFrame(method, whyOnStack(procedure) ?? []), GetStackLeft(method)));
                members.Add(MakeFrameGuard(method, ToGuardName(method.Name), ToCoreName(method.Name)));
            }
            else
            {
                members.Add(member);
            }
        }

        return file with { Members = members };
    }

    // What the buffers of a known size that keep the stack leave of what
    // one call may take of it, for its buffers sized as it begins: the
    // budget less those that count, and no more than the ceiling less
    // all of them.
    private static long GetStackLeft(TreeMethod method)
    {
        var onStack = CollectBuffers(method)
            .Where(buffer => !((TreeExpression.StackAllocation)buffer.Value).IsLarge)
            .Select(GetBufferBytes)
            .ToList();
        var counted = onStack.Where(bytes => bytes > UnitEmitter.StackExemptBytes).Sum();
        return Math.Max(0, Math.Min(UnitEmitter.StackBudget - counted, UnitEmitter.StackCeiling - onStack.Sum()));
    }

    /// <summary>Gives the bytes of a buffer a method takes from the stack as it is written before the pass.</summary>
    /// <param name="buffer">The declaration of the buffer.</param>
    internal static long GetBufferBytes(TreeStatement.Declare buffer) => ElementBytes(buffer) * ((TreeExpression.StackAllocation)buffer.Value).Count;

    // Writes each buffer of a size the call works out as one that is on
    // the stack where the context and what the call has left of it say
    // so, and a frame otherwise. A pointer may be given what is taken
    // from the stack only where it is declared, so the stack's is a
    // local of the branch that takes it. Whichever is taken, the entry
    // sets the arena back as it does for any frame, and the stack gives
    // its own back as the method returns.
    private static TreeMethod BudgetFrames(TreeMethod method, long stackLeft)
    {
        if (!TakesFrames(method))
        {
            return method;
        }

        var declarations = new List<TreeStatement>();
        var isFirst = true;
        foreach (var declaration in method.Declarations)
        {
            if (declaration is not TreeStatement.Declare { Value: TreeExpression.FrameAllocation taken } buffer)
            {
                declarations.Add(declaration);
                continue;
            }

            if (isFirst)
            {
                declarations.Add(new TreeStatement.Declare("long", StackLeft, new TreeExpression.Integer(stackLeft)));
                isFirst = false;
            }

            var bytes = new TreeExpression.Local($"{buffer.Name}_bytes");
            var onStack = $"{buffer.Name}_onStack";
            var pointer = new TreeExpression.Local(buffer.Name);
            declarations.Add(new TreeStatement.Declare("long", bytes.Name, new TreeExpression.Product([taken.Count, new TreeExpression.Integer(taken.ElementBytes)])));
            declarations.Add(new TreeStatement.Declare(buffer.Type, buffer.Name, new TreeExpression.Local("null")));
            declarations.Add(new TreeStatement.If(
            [
                new TreeStatement.Branch(
                    new TreeExpression.Call(FrameArena + ".TryTakeFromStack", [bytes, new TreeExpression.Local("ref " + StackLeft)]),
                    [
                        new TreeStatement.Declare("byte*", onStack, new TreeExpression.Local($"stackalloc byte[(int){bytes.Name}]")),
                        new TreeStatement.Assign(pointer, new TreeExpression.Converted(buffer.Type, new TreeExpression.Local(onStack))),
                    ]),
                new TreeStatement.Branch(
                    null,
                    [new TreeStatement.Assign(pointer, new TreeExpression.Converted(buffer.Type, new TreeExpression.Call(FrameArena + ".Take", [bytes])))]),
            ]));
        }

        return method with { Declarations = declarations };
    }

    // What holds where a method without a place takes no frame: the
    // region says the stack of its buffers of a known size, of the first
    // to ask for the arenas among them, since a context that keeps those
    // on the stack keeps the rest there; and the arena of frames says it
    // of those sized as the call begins, which the context chooses apart.
    private static string GetKeepsStackCondition(TreeMethod method)
    {
        var conditions = new List<string>();
        if (CollectBuffers(method).Count > 0)
        {
            conditions.Add($"{RegionField}.{(HasLarge(method) ? "LargeSource" : "SmallSource")} == BufferSource.Stack");
        }

        if (TakesFrames(method))
        {
            conditions.Add(FrameArena + ".IsStackOnly");
        }

        return string.Join(" && ", conditions);
    }

    private static bool HasLarge(TreeMethod method) => CollectBuffers(method).Any(buffer => ((TreeExpression.StackAllocation)buffer.Value).IsLarge);

    // Whether a method takes a frame of a size it works out: a local
    // array whose size an argument gives.
    private static bool TakesFrames(TreeMethod method) =>
        method.Declarations.Any(declared => declared is TreeStatement.Declare { Value: TreeExpression.FrameAllocation });

    private static List<TreeStatement.Declare> CollectBuffers(TreeMethod method) =>
    [
        .. method.Declarations
            .OfType<TreeStatement.Declare>()
            .Where(declared => declared.Value is TreeExpression.StackAllocation),
    ];

    // The names of the methods written beside a procedure's entry: a name
    // no FORTRAN procedure can have under any convention, starting with an
    // underscore. A name that starts with one already, a variant's, is not
    // given a second: C# keeps names with two in a row for itself.
    private static string ToCoreName(string name) => $"{Underscored(name)}_core";

    private static string ToOpenerName(string name) => $"{Underscored(name)}_with_arena";

    private static string ToGuardName(string name) => $"{Underscored(name)}_with_frames";

    private static string ToBodyName(string name) => $"{Underscored(name)}_body";

    private static string Underscored(string name) => name.StartsWith('_') ? name : "_" + name;

    // The procedure as the program calls it: where no copy of the arena is
    // open, nothing translated running, it calls the core through the
    // opener; otherwise the core itself. It is small enough to be compiled
    // into its callers, and only calls from outside a core reach it.
    private static TreeMethod MakeEnterMethod(TreeMethod method) => new(
        method.Comments,
        method.ReturnType,
        method.Name,
        method.Parameters,
        [],
        [],
        [
            new TreeStatement.If(
            [
                new TreeStatement.Branch(
                    new TreeExpression.Local($"{RegionField}.CurrentSource == BufferSource.None"),
                    method.ForwardTo(ToOpenerName(method.Name))),
            ]),
            .. method.ForwardTo(ToCoreName(method.Name), isLast: true),
        ])
    {
        IsInlined = true,
        IsPublic = method.IsPublic,
        IsInternal = method.IsInternal,
    };

    // The entry of a procedure that has no place and takes a frame. In a
    // context that chose the stack for everything it calls the core and
    // no more. Where no frame is taken yet, this call is the first to
    // take one, and it calls the core through the guard, which lets go of
    // every frame however the call ends. Otherwise it notes where the
    // arena of frames stands, calls the core, which takes the frame, and
    // sets the arena back: a throw is then the business of the call that
    // found the arena empty, which no procedure between has to see to.
    private static TreeMethod MakeFrameEnterMethod(TreeMethod method, string body, string guard, string keepsStack)
    {
        var mark = new TreeExpression.Local(Mark);
        var core = method.MakeCallOf(body);
        var release = new TreeStatement.Evaluate(new TreeExpression.Call(FrameArena + ".Release", [mark]));
        List<TreeStatement> framed = method.ReturnType == "void"
            ? [new TreeStatement.Evaluate(core), release]
            : [new TreeStatement.Declare("var", Result, core), release, new TreeStatement.Return(new TreeExpression.Local(Result))];

        // Where the context keeps on the stack all the method would take
        // a frame for, it takes none and goes straight on.
        var statements = new List<TreeStatement>();
        statements.Add(new TreeStatement.If(
        [
            new TreeStatement.Branch(
                new TreeExpression.Local(keepsStack),
                method.ForwardTo(body)),
        ]));

        statements.Add(new TreeStatement.If(
        [
            new TreeStatement.Branch(
                new TreeExpression.Local(FrameArena + ".IsEmpty"),
                method.ForwardTo(guard)),
        ]));
        statements.Add(new TreeStatement.Declare("var", Mark, new TreeExpression.Call(FrameArena + ".GetMark", [])));
        statements.AddRange(framed);

        return new(
            method.Comments,
            method.ReturnType,
            method.Name,
            method.Parameters,
            [],
            [],
            statements)
        {
            IsPublic = method.IsPublic,
            IsInternal = method.IsInternal,
        };
    }

    // The core of a procedure that has no place. Its buffers that are too
    // large for the stack are one frame, taken as the call begins, or one
    // piece of the stack in a context that chose the stack for all. Those
    // that fit the stack are one piece of it, and a frame in a context
    // that chose the arenas for all, which is then kept to.
    private static TreeMethod ApplyFrame(TreeMethod method, IReadOnlyList<string> why)
    {
        var buffers = CollectBuffers(method);
        var offsets = new Dictionary<TreeStatement.Declare, long>();
        long size = 0;
        long largeSize = 0;
        foreach (var buffer in buffers.OrderByDescending(ElementBytes))
        {
            if (((TreeExpression.StackAllocation)buffer.Value).IsLarge)
            {
                offsets[buffer] = largeSize;
                largeSize += GetBufferBytes(buffer);
            }
            else
            {
                offsets[buffer] = size;
                size += GetBufferBytes(buffer);
            }
        }

        var declarations = new List<TreeStatement>([.. why.Select(line => new TreeStatement.Comment(line))]);
        foreach (var declaration in method.Declarations)
        {
            if (declaration is not TreeStatement.Declare { Value: TreeExpression.StackAllocation taken } buffer)
            {
                declarations.Add(declaration);
                continue;
            }

            if (buffer == buffers[0])
            {
                // A pointer may be given what is taken from the stack only
                // where it is declared, so the frame is not taken where
                // the region says the stack, and the stack is.
                if (size > 0)
                {
                    declarations.AddRange(TakeStackOrFrame(Piece, OnStack, "SmallSource", PieceBytes(size)));
                }

                if (largeSize > 0)
                {
                    declarations.AddRange(TakeStackOrFrame(LargePiece, LargeOnStack, "LargeSource", PieceBytes(largeSize)));
                }
            }

            var address = At(new TreeExpression.Local(taken.IsLarge ? LargePiece : Piece), offsets[buffer]);
            declarations.Add(buffer with
            {
                Value = taken.Type == "byte" ? address : new TreeExpression.Converted(buffer.Type, Group(address)),
            });

            // What was to be zero when taken is set so, since neither the
            // piece nor a frame is.
            if (taken.IsZeroed)
            {
                for (long element = 0; element < taken.Count; element++)
                {
                    declarations.Add(new TreeStatement.Assign(
                        new TreeExpression.Indexed(new TreeExpression.Local(buffer.Name), new TreeExpression.Integer(element)),
                        new TreeExpression.Integer(0)));
                }
            }
        }

        return method with
        {
            Comments = [new TreeStatement.Comment($"What {method.Name} does, reached from its entry, which lets go of the frame it takes.")],
            Name = ToCoreName(method.Name),
            IsPublic = false,
            IsInternal = true,
            Declarations = declarations,
        };
    }

    // A piece of so many bytes: of the stack where the region says so of
    // such buffers, and a frame otherwise.
    private static TreeStatement[] TakeStackOrFrame(string piece, string onStack, string source, long bytes) =>
    [
        new TreeStatement.Declare("byte*", piece, new TreeExpression.Local("null")),
        new TreeStatement.If(
        [
            new TreeStatement.Branch(
                new TreeExpression.Local($"{RegionField}.{source} == BufferSource.Stack"),
                [
                    new TreeStatement.Declare("byte*", onStack, new TreeExpression.StackAllocation("byte", bytes)),
                    new TreeStatement.Assign(new TreeExpression.Local(piece), new TreeExpression.Local(onStack)),
                ]),
            new TreeStatement.Branch(
                null,
                [new TreeStatement.Assign(new TreeExpression.Local(piece), new TreeExpression.Call(FrameArena + ".Take", [new TreeExpression.Integer(bytes)]))]),
        ]),
    ];

    private static TreeMethod Apply(TreeMethod method, long place, Func<string, bool> hasCore)
    {
        var buffers = CollectBuffers(method);

        // The widest elements first, so that each lies at a multiple of
        // its own size with nothing left empty between them; what is too
        // large for the stack in a piece of its own.
        var offsets = new Dictionary<TreeStatement.Declare, long>();
        long size = 0;
        long largeSize = 0;
        foreach (var buffer in buffers.OrderByDescending(ElementBytes))
        {
            var taken = (TreeExpression.StackAllocation)buffer.Value;
            if (taken.IsLarge)
            {
                offsets[buffer] = largeSize;
                largeSize += ElementBytes(buffer) * taken.Count;
            }
            else
            {
                offsets[buffer] = size;
                size += ElementBytes(buffer) * taken.Count;
            }
        }

        var piece = new TreeExpression.Local(Piece);
        var largePiece = new TreeExpression.Local(LargePiece);
        var onStack = new TreeExpression.Local(OnStack);
        var region = new TreeExpression.Local(RegionField + ".Start");
        var declarations = new List<TreeStatement>();
        foreach (var declaration in method.Declarations)
        {
            if (declaration is not TreeStatement.Declare { Value: TreeExpression.StackAllocation taken } buffer)
            {
                declarations.Add(declaration);
                continue;
            }

            if (buffer == buffers[0])
            {
                if (size > 0)
                {
                    // The place in the open copy of the arena first, and
                    // the stack in its stead where the region says so: a
                    // pointer may be given what is taken from the stack
                    // only where it is declared. A core is reached only
                    // with a copy open or the stack chosen, its entry
                    // having seen to it.
                    declarations.Add(new TreeStatement.Declare("byte*", Piece, At(region, place)));
                    declarations.Add(new TreeStatement.If(
                    [
                        new TreeStatement.Branch(
                            new TreeExpression.Local($"{RegionField}.CurrentSource == BufferSource.Stack"),
                            [
                                new TreeStatement.Declare("byte*", OnStack, new TreeExpression.StackAllocation("byte", PieceBytes(size))),
                                new TreeStatement.Assign(piece, onStack),
                            ]),
                    ]));
                }

                if (largeSize > 0)
                {
                    // What is too large for the stack, after the place of
                    // the rest in the arena, which has it for a context
                    // that places nothing itself too.
                    declarations.Add(new TreeStatement.Declare("byte*", LargePiece, At(region, place + PieceBytes(size))));

                    // And the stack for it too in a context that chose
                    // the stack for everything, which the region says.
                    declarations.Add(new TreeStatement.If(
                    [
                        new TreeStatement.Branch(
                            new TreeExpression.Local($"{RegionField}.LargeSource == BufferSource.Stack"),
                            [
                                new TreeStatement.Declare("byte*", LargeOnStack, new TreeExpression.StackAllocation("byte", PieceBytes(largeSize))),
                                new TreeStatement.Assign(largePiece, new TreeExpression.Local(LargeOnStack)),
                            ]),
                    ]));
                }
            }

            var address = At(taken.IsLarge ? largePiece : piece, offsets[buffer]);
            declarations.Add(buffer with
            {
                Value = taken.Type == "byte" ? address : new TreeExpression.Converted(buffer.Type, Group(address)),
            });

            // What was to be zero when taken is set so, since neither the
            // piece nor the arena is.
            if (taken.IsZeroed)
            {
                for (long element = 0; element < taken.Count; element++)
                {
                    declarations.Add(new TreeStatement.Assign(
                        new TreeExpression.Indexed(new TreeExpression.Local(buffer.Name), new TreeExpression.Integer(element)),
                        new TreeExpression.Integer(0)));
                }
            }
        }

        // A call of a procedure of the project that has a core reaches the
        // core: this one runs, so a copy is open or the stack chosen.
        TreeExpression CallCore(TreeExpression expression)
        {
            if (expression is not TreeExpression.Call call || !hasCore(call.Method))
            {
                return expression;
            }

            var dot = call.Method.LastIndexOf('.');
            return call with { Method = call.Method[..(dot + 1)] + ToCoreName(call.Method[(dot + 1)..]) };
        }

        return method with
        {
            Comments = [new TreeStatement.Comment($"What {method.Name} does, reached from its entry and from the cores of the project that call it.")],
            Name = ToCoreName(method.Name),
            IsPublic = false,
            IsInternal = true,
            Declarations = TreeRewriter.Rewrite(declarations, CallCore),
            Body = TreeRewriter.Rewrite(method.Body, CallCore),
        };
    }

    // The method beside an entry, for a call from outside while nothing
    // translated runs: it opens a copy of the arena, calls the core, and
    // closes the copy however the call ends.
    private static TreeMethod MakeArenaOpener(TreeMethod method) => new(
        [],
        method.ReturnType,
        ToOpenerName(method.Name),
        method.Parameters,
        [],
        [],
        [
            new TreeStatement.Comment($"{method.Name} called from outside, with a copy of the arena open for it, closed however the call ends."),
            new TreeStatement.Evaluate(new TreeExpression.Call("_context.StaticLayoutArena.Push", [])),
            new TreeStatement.TryFinally(
                method.ForwardTo(ToCoreName(method.Name), isLast: true),
                [new TreeStatement.Evaluate(new TreeExpression.Call("_context.StaticLayoutArena.Pop", []))]),
        ])
    {
        IsPublic = false,
    };

    // The method beside the entry of a procedure that takes a frame, for
    // the call that finds no frame taken: it calls the core, and lets go
    // of every frame however the call ends.
    private static TreeMethod MakeFrameGuard(TreeMethod method, string guard, string body) => new(
        [],
        method.ReturnType,
        guard,
        method.Parameters,
        [],
        [],
        [
            new TreeStatement.Comment($"{method.Name} called while no frame is taken: every frame taken beneath it is let go of however the call ends."),
            new TreeStatement.TryFinally(
                method.ForwardTo(body, isLast: true),
                [new TreeStatement.Evaluate(new TreeExpression.Call(FrameArena + ".Clear", []))]),
        ])
    {
        IsPublic = false,
    };

    private static TreeExpression At(TreeExpression start, long offset) => offset == 0
        ? start
        : new TreeExpression.Sum([new(start), new(new TreeExpression.Integer(offset))]);

    private static TreeExpression Group(TreeExpression address) => address is TreeExpression.Sum ? new TreeExpression.Grouped(address) : address;

    // The bytes of one element, by the type it is declared with: a complex
    // value is twice its parts, and what is left is double precision.
    private static long ElementBytes(TreeStatement.Declare buffer) => ((TreeExpression.StackAllocation)buffer.Value).Type switch
    {
        "byte" => 1,
        "int" or "float" => 4,
        "FortranDoubleComplex" => 16,
        _ => 8,
    };
}
