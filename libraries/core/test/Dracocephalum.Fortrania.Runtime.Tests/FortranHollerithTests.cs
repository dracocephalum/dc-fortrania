using System.Buffers.Binary;
using Shouldly;

namespace Dracocephalum.Fortrania.Runtime.Tests;

public class FortranHollerithTests
{
    [Fact]
    public void Hollerith_WhenGivenTheCharactersOfANumber_ShouldGiveTheNumberThoseBytesAreOnThisMachine()
    {
        // Arrange: the bytes as a machine of either order reads them.
        var expected = BitConverter.IsLittleEndian
            ? BinaryPrimitives.ReadInt32LittleEndian("ABCD"u8)
            : BinaryPrimitives.ReadInt32BigEndian("ABCD"u8);

        // Act
        var number = Fortran.Hollerith<int>("ABCD"u8);

        // Assert: stored again, the number is the characters again.
        number.ShouldBe(expected);
        BitConverter.GetBytes(number).ShouldBe("ABCD"u8.ToArray());
    }

    [Fact]
    public void Hollerith_WhenTheNumberIsOfEightBytesOrTwoNumbers_ShouldReadAsManyCharacters()
    {
        // Act
        var wide = Fortran.Hollerith<double>("12345678"u8);
        var pair = Fortran.Hollerith<FortranComplex>("REALIMAG"u8);

        // Assert
        BitConverter.GetBytes(wide).ShouldBe("12345678"u8.ToArray());
        BitConverter.GetBytes(pair.Real).ShouldBe("REAL"u8.ToArray());
        BitConverter.GetBytes(pair.Imaginary).ShouldBe("IMAG"u8.ToArray());
    }

    [Fact]
    public void Hollerith_WhenGivenMoreCharactersThanTheNumberHasBytes_ShouldReadTheFirst()
    {
        // Act & Assert
        BitConverter.GetBytes(Fortran.Hollerith<int>("TOOLONG"u8)).ShouldBe("TOOL"u8.ToArray());
    }

    [Fact]
    public void Hollerith_WhenGivenFewerCharactersThanTheNumberHasBytes_ShouldThrow()
    {
        // Act & Assert
        Should.Throw<ArgumentException>(() => Fortran.Hollerith<int>("AB"u8)).ParamName.ShouldBe("characters");
    }
}
