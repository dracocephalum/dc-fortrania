// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Collections.Generic;
using System.IO;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// The pattern of a rule's <see cref="FortranFileRule.Path"/>, taken apart
/// once when the <see cref="FortranIO"/> is made and matched against a
/// file's name at every <c>OPEN</c> the rule is asked about.
/// </summary>
/// <remarks>
/// It is the runtime's own and refers to no package: <c>*</c> within a
/// folder's name, <c>**</c> for any number of folders, <c>?</c> for one
/// character, <c>/</c> and <c>\</c> alike. Empty names of folders and
/// <c>.</c> are dropped from both sides, so <c>./data//x</c> is
/// <c>data/x</c>; <c>..</c> is left as it is, and only a name made full
/// has none.
/// </remarks>
internal sealed class FortranFilePathPattern
{
    // Two spellings that differ in case are one name where the file
    // system does not tell them apart, as DiskFileProvider has it.
    private static readonly StringComparison Comparison =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private readonly string[] _segments;
    private readonly bool _isRooted;

    public FortranFilePathPattern(string pattern)
    {
        ArgumentException.ThrowIfNullOrEmpty(pattern);
        _isRooted = Path.IsPathRooted(pattern);
        _segments = Split(pattern);
    }

    public bool IsMatch(string name)
    {
        if (name.Length == 0)
        {
            return false;
        }

        // A pattern from the root says where a file is, which a name the
        // program gave from the working directory says too once it is made
        // full. Nothing is read from the disk for it.
        var segments = Split(_isRooted ? Path.GetFullPath(name) : name);
        return IsMatch(_segments, 0, segments, 0);
    }

    private static string[] Split(string path)
    {
        var segments = new List<string>();
        foreach (var segment in path.Split('/', '\\'))
        {
            if (segment.Length > 0 && segment != ".")
            {
                segments.Add(segment);
            }
        }

        return [.. segments];
    }

    private static bool IsMatch(string[] pattern, int at, string[] name, int from)
    {
        while (at < pattern.Length)
        {
            if (pattern[at] == "**")
            {
                // Any number of folders, none included: the rest of the
                // pattern is tried at every place that is left.
                for (var skipped = from; skipped <= name.Length; skipped++)
                {
                    if (IsMatch(pattern, at + 1, name, skipped))
                    {
                        return true;
                    }
                }

                return false;
            }

            if (from == name.Length || !IsSegmentMatch(pattern[at], name[from]))
            {
                return false;
            }

            at++;
            from++;
        }

        return from == name.Length;
    }

    // One folder's name against one part of the pattern. A star is taken
    // as short as it can be, and made one longer each time what follows
    // it fails, which never looks at a character more than twice for a
    // star.
    private static bool IsSegmentMatch(string pattern, string name)
    {
        int at = 0, from = 0, star = -1, resume = 0;
        while (from < name.Length)
        {
            if (at < pattern.Length && pattern[at] == '*')
            {
                star = at++;
                resume = from;
            }
            else if (at < pattern.Length && (pattern[at] == '?' || string.Compare(pattern, at, name, from, 1, Comparison) == 0))
            {
                at++;
                from++;
            }
            else if (star >= 0)
            {
                at = star + 1;
                from = ++resume;
            }
            else
            {
                return false;
            }
        }

        while (at < pattern.Length && pattern[at] == '*')
        {
            at++;
        }

        return at == pattern.Length;
    }
}
