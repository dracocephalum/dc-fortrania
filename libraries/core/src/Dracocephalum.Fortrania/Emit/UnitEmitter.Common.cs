using Dracocephalum.Fortrania.Analysis;
using Dracocephalum.Fortrania.Syntax;

namespace Dracocephalum.Fortrania.Emit;

/// <content>
/// Writes the variables a unit puts in common blocks. A block is storage
/// the program's units share by its name, and each unit lays it out with
/// its own variables, one after another with nothing between them, which
/// is the order and the place the language gives them. The storage is the
/// context's, held by an object the library is given for the block when it
/// is made; a method that names a variable of a block asks that object for
/// the block's address, and has each variable as a pointer into it, as it
/// has a variable the unit keeps between calls.
/// </content>
internal sealed partial class UnitEmitter
{
    // Where each variable of a common block lies, by its name: the block
    // and the byte, counted from the block's first.
    private readonly Dictionary<string, (string Block, long Offset)> _commonPlaces = new(StringComparer.Ordinal);
    private readonly List<EmittedCommonBlock> _commonBlocks = [];

    private bool IsInCommon(Symbol symbol) => _commonPlaces.ContainsKey(symbol.Name);

    // The local a method has a block's address in. An underscore begins no
    // FORTRAN name, and a block's name has no small letter, so neither
    // meets a variable, another block or blank common.
    private static string CommonLocal(string block) => block.Length == 0 ? "_cBlank" : "_c_" + block.ToLowerInvariant();

    // Places the variables of each block one after another, and with them
    // those EQUIVALENCE lays over one of them, which may make the block
    // longer at its end and never at its start.
    private void LayOutCommons()
    {
        foreach (var block in _table.CommonBlocks)
        {
            long size = 0;
            foreach (var name in block.Members)
            {
                var member = _table.Find(name)!;
                _line = member.Line;
                _commonPlaces[name] = (block.Name, size);
                NoteAlignment(member, size);
                size += ElementCount(member) * ElementSize(member);
            }

            foreach (var overlay in _overlays)
            {
                var anchors = overlay.Starts.Keys.Where(member => member.CommonBlock is not null).ToList();
                if (anchors.Count == 0 || anchors[0].CommonBlock != block.Name)
                {
                    continue;
                }

                var anchor = anchors[0];
                var at = new SourceLocation(anchor.Line, anchor.IncludeFile);
                if (anchors.Count > 1)
                {
                    throw at.Error($"EQUIVALENCE joins {anchor.Name} and {anchors[1].Name}, and both are in common blocks.");
                }

                var shift = _commonPlaces[anchor.Name].Offset - overlay.Starts[anchor];
                if (shift < 0)
                {
                    throw at.Error($"EQUIVALENCE puts a variable before the first of {Describe(block.Name)}, and a block grows at its end alone.");
                }

                overlay.IsInCommon = true;
                foreach (var (member, start) in overlay.Starts)
                {
                    if (member == anchor)
                    {
                        continue;
                    }

                    _commonPlaces[member.Name] = (block.Name, shift + start);
                    NoteAlignment(member, shift + start);
                    size = Math.Max(size, shift + start + (ElementCount(member) * ElementSize(member)));
                }
            }

            _commonBlocks.Add(new EmittedCommonBlock(block.Name, size));
        }
    }

    // The language puts a variable straight after the one before it, so a
    // number of eight bytes may follow one of four and lie off a multiple
    // of its size. Character data has none to be off.
    private void NoteAlignment(Symbol member, long offset)
    {
        if (member.Type!.Type != DataType.Character && offset % member.Type.Type.GetNumberSize() != 0)
        {
            _unaligned.Add(new UnalignedVariable(member.Name, offset, member.Type.Type.GetStorageSize(), member.Line));
        }
    }

    private static string Describe(string block) => block.Length == 0 ? "blank common" : $"the common block {block}";

    // A block data subprogram is no procedure: it is the first values of
    // named common blocks, and becomes one method for each block it has
    // values for, which the library hands the block when it is made and
    // the block runs when its storage is taken. A value of zero is not
    // stored, the storage being zero, so a block given zeros alone has no
    // method.
    private EmittedUnit EmitBlockData()
    {
        var members = new List<TreeMember>();
        for (var index = 0; index < _commonBlocks.Count; index++)
        {
            var block = _commonBlocks[index];
            var data = new List<TreeStatement>();
            var named = new List<Symbol>();
            WriteData(data, named, symbol => _commonPlaces[symbol.Name].Block == block.Name);
            if (data.Count == 0)
            {
                continue;
            }

            if (block.Name.Length == 0)
            {
                throw new SourceLocation(_line, null).Error("A block data subprogram gives blank common its first values, and the language gives them to named blocks alone.");
            }

            var name = $"_blockData_{UnitName}_{block.Name}";
            var address = CommonLocal(block.Name);
            List<TreeStatement> body =
            [
                new TreeStatement.Declare("byte*", address, new TreeExpression.Local($"{CSharpEmitter.GetCommonField(block.Name)}.Address")),
                .. named.Select(symbol => PlacedDeclaration(symbol, address, _commonPlaces[symbol.Name].Offset)),
                .. data,
            ];
            members.Add(new TreeMethod([], "void", name, [], [], [], body) { IsPublic = false, IsKeptOutOfLine = true });
            _commonBlocks[index] = block with { Initializer = name };
        }

        var trailing = new StatementBuilder();
        WriteComments(trailing, WithoutTrailingBlanks(_table.Unit.TrailingComments));
        var file = new TreeFile(
            UnitName,
            _sourceFile,
            _options.Namespace,
            _options.ClassName,
            RuntimeClass,
            _usesAlias ? _options.RuntimeAlias : null,
            [.. Suppressed()],
            members,
            trailing.Statements)
        {
            EnclosingClasses = _options.EnclosingClasses,
        };
        return new EmittedUnit(CSharpFileWriter.Write(file), [], _unaligned, []) { File = file, CommonBlocks = _commonBlocks };
    }

    // The lines that open a method that names variables of common blocks:
    // for each block it names one of, the block's address, taken on the
    // first use of the block by any procedure, and a pointer for each
    // variable named.
    private void WriteCommonAccess(List<TreeStatement> file)
    {
        foreach (var block in _table.CommonBlocks)
        {
            var named = _table.Symbols
                .Where(symbol => _commonPlaces.TryGetValue(symbol.Name, out var place) && place.Block == block.Name && _named.Contains(symbol))
                .ToList();
            if (named.Count == 0)
            {
                continue;
            }

            var field = CSharpEmitter.GetCommonField(block.Name);
            var address = new TreeExpression.Local(CommonLocal(block.Name));
            file.Add(new TreeStatement.Declare("byte*", address.Name, new TreeExpression.Local($"{field}.Address")));
            file.Add(new TreeStatement.If(
            [
                new TreeStatement.Branch(
                    new TreeExpression.Binary(TreeExpression.Operation.Equal, address, new TreeExpression.Null()),
                    [new TreeStatement.Assign(address, new TreeExpression.Call($"{field}.Allocate", []))]),
            ]));

            file.AddRange(named.Select(symbol => PlacedDeclaration(symbol, address.Name, _commonPlaces[symbol.Name].Offset)));
        }
    }
}
