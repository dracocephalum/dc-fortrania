using Shouldly;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// The largest and the smallest of a section and where they stand, as
/// the runtime gives them: what the reference compiler's library gives
/// where the language leaves a choice.
/// </summary>
public unsafe class FortranSectionTests
{
    [Theory]
    [InlineData(new[] { 1.0, 5.0, 3.0, 5.0, -2.0, -2.0 }, 6, 1, 2, 5)]
    [InlineData(new[] { 1.0, 5.0, 3.0, 5.0, -2.0, -2.0 }, 3, 2, 2, 3)]
    [InlineData(new[] { 1.0, double.NaN, 3.0, 5.0, -2.0, -2.0 }, 6, 1, 4, 5)]
    [InlineData(new[] { double.NaN, double.NaN, 3.0 }, 3, 1, 3, 3)]
    [InlineData(new[] { double.NaN, double.NaN }, 2, 1, 1, 1)]
    [InlineData(new[] { -0.0, 0.0 }, 2, 1, 1, 1)]
    [InlineData(new[] { 7.0 }, 0, 1, 0, 0)]
    [InlineData(new[] { 7.0 }, -3, 1, 0, 0)]
    public void MaxLocation_WhenASectionHasSeveralOfTheLargestOrNoneOrNoNumbers_ShouldGiveThePlaceTheReferenceCompilerGives(double[] values, int count, int stride, int largest, int smallest)
    {
        // Arrange
        var section = values;

        // Act
        fixed (double* first = section)
        {
            // Assert
            Fortran.MaxLocation(first, count, stride).ShouldBe(largest);
            Fortran.MinLocation(first, count, stride).ShouldBe(smallest);
        }
    }

    [Fact]
    public void MaxLocation_WhenTheSectionRunsBackwards_ShouldCountFromItsFirstElement()
    {
        // Arrange
        double[] values = [1.0, 5.0, 3.0, 5.0, -2.0, -2.0];

        // Act
        fixed (double* first = values)
        {
            // Assert: the first of the section is the last of the array.
            Fortran.MaxLocation(first + 5, 6, -1).ShouldBe(3);
            Fortran.MinLocation(first + 5, 6, -1).ShouldBe(1);
            Fortran.MaxValue(first + 5, 6, -1).ShouldBe(5.0);
        }
    }

    [Fact]
    public void MaxValue_WhenTheSectionHasNoElements_ShouldGiveTheLeastNumberOfTheTypeAndMinValueTheGreatest()
    {
        // Arrange
        double number = 1;
        float single = 1;
        var whole = 1;

        // Act & Assert
        Fortran.MaxValue(&number, 0, 1).ShouldBe(-double.MaxValue);
        Fortran.MinValue(&number, 0, 1).ShouldBe(double.MaxValue);
        Fortran.MaxValue(&single, 0, 1).ShouldBe(-float.MaxValue);
        Fortran.MinValue(&single, 0, 1).ShouldBe(float.MaxValue);
        Fortran.MaxValue(&whole, 0, 1).ShouldBe(int.MinValue);
        Fortran.MinValue(&whole, 0, 1).ShouldBe(int.MaxValue);
    }

    [Fact]
    public void MaxValue_WhenEveryElementIsNoNumber_ShouldGiveNoNumberAndOtherwisePassSuchOver()
    {
        // Arrange
        double[] none = [double.NaN, double.NaN];
        double[] some = [double.NaN, 4.0, double.NaN, 9.0, -1.0];
        double[] zeros = [-0.0, 0.0];

        // Act
        fixed (double* nothing = none, mixed = some, zero = zeros)
        {
            // Assert: of a zero of each sign the first is given, which
            // has the sign below nothing.
            double.IsNaN(Fortran.MaxValue(nothing, 2, 1)).ShouldBeTrue();
            double.IsNaN(Fortran.MinValue(nothing, 2, 1)).ShouldBeTrue();
            Fortran.MaxValue(mixed, 5, 1).ShouldBe(9.0);
            Fortran.MinValue(mixed, 5, 1).ShouldBe(-1.0);
            double.IsNegative(Fortran.MaxValue(zero, 2, 1)).ShouldBeTrue();
        }
    }
}
