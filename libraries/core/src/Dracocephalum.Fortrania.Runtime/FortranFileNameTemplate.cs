// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Dracocephalum.Fortrania.Runtime;

/// <summary>
/// The name of the file a unit is given when a statement uses it and no
/// <c>OPEN</c> connected it, as a context's options write it:
/// <c>fort.{unit}</c>. It is taken apart once, when the context is made,
/// and a name is then its pieces with the unit's number between them.
/// </summary>
/// <remarks>
/// <c>{unit}</c> is the unit's number, and <c>{unit:000}</c> the number
/// as that format of the platform's writes it. <c>{env:NAME}</c> is the
/// value of an environment variable when the template is taken apart, so
/// a variable changed afterwards changes nothing. A brace that begins
/// neither is refused, and so is a template with no <c>{unit}</c>, which
/// would give every unit the same file.
/// </remarks>
internal sealed class FortranFileNameTemplate
{
    private const string Unit = "unit";
    private const string Environment = "env:";

    // The text before each unit number with the format of that number,
    // and the text after the last.
    private readonly List<(string Before, string? Format)> _pieces = [];
    private readonly string _last;

    private FortranFileNameTemplate(string last) => _last = last;

    /// <summary>Takes a template apart.</summary>
    /// <param name="template">The template.</param>
    /// <param name="getEnvironmentVariable">Gives the value of an environment variable by its name, or <see langword="null"/> where there is none.</param>
    /// <returns>The template, ready to give names.</returns>
    /// <exception cref="FormatException">The template has a placeholder that is not known, names a variable that is not set, or has no <c>{unit}</c>.</exception>
    public static FortranFileNameTemplate Parse(string template, Func<string, string?> getEnvironmentVariable)
    {
        ArgumentException.ThrowIfNullOrEmpty(template);
        ArgumentNullException.ThrowIfNull(getEnvironmentVariable);

        var pieces = new List<(string Before, string? Format)>();
        var text = new StringBuilder();
        for (var index = 0; index < template.Length; index++)
        {
            if (template[index] != '{')
            {
                text.Append(template[index]);
                continue;
            }

            var close = template.IndexOf('}', index);
            var placeholder = close < 0 ? template[index..] : template[(index + 1)..close];
            if (close < 0)
            {
                throw new FormatException($"The template \"{template}\" has a brace that is not closed.");
            }

            if (placeholder == Unit || placeholder.StartsWith(Unit + ":", StringComparison.Ordinal))
            {
                var format = placeholder.Length > Unit.Length + 1 ? placeholder[(Unit.Length + 1)..] : null;

                // Written once here, so that a format the platform does
                // not know is said now and not at the first WRITE.
                _ = 0.ToString(format, CultureInfo.InvariantCulture);
                pieces.Add((text.ToString(), format));
                text.Clear();
            }
            else if (placeholder.StartsWith(Environment, StringComparison.Ordinal) && placeholder.Length > Environment.Length)
            {
                var name = placeholder[Environment.Length..];
                text.Append(getEnvironmentVariable(name)
                    ?? throw new FormatException($"The template \"{template}\" names the environment variable {name}, which is not set."));
            }
            else
            {
                throw new FormatException($"The template \"{template}\" has the placeholder {{{placeholder}}}, and the placeholders are {{unit}}, {{unit:format}} and {{env:NAME}}.");
            }

            index = close;
        }

        if (pieces.Count == 0)
        {
            throw new FormatException($"The template \"{template}\" has no {{unit}}, and would give every unit the same file.");
        }

        var parsed = new FortranFileNameTemplate(text.ToString());
        parsed._pieces.AddRange(pieces);
        return parsed;
    }

    /// <summary>Gives the name of the file of a unit.</summary>
    /// <param name="unit">The unit's number.</param>
    /// <returns>The name.</returns>
    public string GetName(int unit)
    {
        if (_pieces.Count == 1)
        {
            return _pieces[0].Before + unit.ToString(_pieces[0].Format, CultureInfo.InvariantCulture) + _last;
        }

        var name = new StringBuilder();
        foreach (var (before, format) in _pieces)
        {
            name.Append(before).Append(unit.ToString(format, CultureInfo.InvariantCulture));
        }

        return name.Append(_last).ToString();
    }
}
