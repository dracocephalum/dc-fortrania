// SPDX-License-Identifier: Apache-2.0
// Part of the Fortrania runtime, which code translated from FORTRAN 77 calls.

#nullable enable

using System.Numerics;

namespace Dracocephalum.Fortrania.Runtime;

/// <content>
/// One value from all the elements of a section of an array, as the
/// functions of Fortran 90 give it: the largest or the smallest, or where
/// it stands. A section is its first element, how many it has, and how
/// many elements of the array lie from one of them to the next, which is
/// below nothing for a section that runs backwards.
/// </content>
/// <remarks>
/// What each gives where the language leaves a choice is what the
/// reference compiler's gives, measured: of several that are the largest
/// the first; nothing, the place none, for a section of no elements, and
/// for its largest the least number the type has; and a value that is no
/// number passed over, unless every one is such, when the place is the
/// first and the value is no number.
/// </remarks>
#if FORTRANIA_RUNTIME_INTERNAL
internal
#else
public
#endif
static unsafe partial class Fortran
{
    /// <summary>Gives the place of the largest element of a section, as <c>MAXLOC</c> does for one dimension.</summary>
    /// <typeparam name="T">The type of an element.</typeparam>
    /// <param name="first">The first element of the section.</param>
    /// <param name="count">How many elements the section has; none where it is below one.</param>
    /// <param name="stride">How many elements of the array lie from one of the section to the next.</param>
    /// <returns>The place of the first of the largest, counted from one within the section, or zero for a section of no elements.</returns>
    public static int MaxLocation<T>(T* first, int count, int stride)
        where T : unmanaged, INumber<T>
    {
        var place = FindNumber(first, count, stride);
        if (place >= count)
        {
            return count > 0 ? 1 : 0;
        }

        var largest = first[(nint)place * stride];
        for (var index = place + 1; index < count; index++)
        {
            var value = first[(nint)index * stride];
            if (value > largest)
            {
                largest = value;
                place = index;
            }
        }

        return place + 1;
    }

    /// <summary>Gives the place of the smallest element of a section, as <c>MINLOC</c> does for one dimension.</summary>
    /// <typeparam name="T">The type of an element.</typeparam>
    /// <param name="first">The first element of the section.</param>
    /// <param name="count">How many elements the section has; none where it is below one.</param>
    /// <param name="stride">How many elements of the array lie from one of the section to the next.</param>
    /// <returns>The place of the first of the smallest, counted from one within the section, or zero for a section of no elements.</returns>
    public static int MinLocation<T>(T* first, int count, int stride)
        where T : unmanaged, INumber<T>
    {
        var place = FindNumber(first, count, stride);
        if (place >= count)
        {
            return count > 0 ? 1 : 0;
        }

        var smallest = first[(nint)place * stride];
        for (var index = place + 1; index < count; index++)
        {
            var value = first[(nint)index * stride];
            if (value < smallest)
            {
                smallest = value;
                place = index;
            }
        }

        return place + 1;
    }

    /// <summary>Gives the largest element of a section, as <c>MAXVAL</c> does.</summary>
    /// <typeparam name="T">The type of an element.</typeparam>
    /// <param name="first">The first element of the section.</param>
    /// <param name="count">How many elements the section has; none where it is below one.</param>
    /// <param name="stride">How many elements of the array lie from one of the section to the next.</param>
    /// <returns>The largest, or the least number of the type for a section of no elements.</returns>
    public static T MaxValue<T>(T* first, int count, int stride)
        where T : unmanaged, INumber<T>, IMinMaxValue<T>
    {
        if (count <= 0)
        {
            return T.MinValue;
        }

        var place = MaxLocation(first, count, stride);
        return first[(nint)(place - 1) * stride];
    }

    /// <summary>Gives the smallest element of a section, as <c>MINVAL</c> does.</summary>
    /// <typeparam name="T">The type of an element.</typeparam>
    /// <param name="first">The first element of the section.</param>
    /// <param name="count">How many elements the section has; none where it is below one.</param>
    /// <param name="stride">How many elements of the array lie from one of the section to the next.</param>
    /// <returns>The smallest, or the greatest number of the type for a section of no elements.</returns>
    public static T MinValue<T>(T* first, int count, int stride)
        where T : unmanaged, INumber<T>, IMinMaxValue<T>
    {
        if (count <= 0)
        {
            return T.MaxValue;
        }

        var place = MinLocation(first, count, stride);
        return first[(nint)(place - 1) * stride];
    }

    // The place of the first element that is a number, counted from
    // none, or the count where there is no such element.
    private static int FindNumber<T>(T* first, int count, int stride)
        where T : unmanaged, INumber<T>
    {
        var place = 0;
        while (place < count && T.IsNaN(first[(nint)place * stride]))
        {
            place++;
        }

        return place;
    }
}
