using System.Globalization;
using Shouldly;

namespace Dracocephalum.Fortrania.Runtime.Tests;

/// <summary>
/// The two complex types against the reference compiler: the products and
/// quotients below are what its program printed, as the bits of each part,
/// for operands made by the same rule the test makes them by.
/// </summary>
public class FortranComplexTests
{
    // For each pair of operands: the product's two parts and the quotient's
    // two parts in double precision, then the same four in single
    // precision, each as the hexadecimal of its bits.
    private static readonly string[] Expected =
    [
        "BFCA2F3D69F0CD09 418047D23C517FDD 3EA193DC52EB8B15 C04839CA1362400A BE5179EC 4C023E92 350C9EE2 C241CE50",
        "4057AE5564986FDD C0A20BAC295E931E 3F13D9E1E69EB6C5 3F5AD411CB44A9AC 42BD72AB C5105D62 389ECF0F 3AD6A08D",
        "C1533CB654CF203E BFB1E33EEC048770 BFD33C64D987288B BE360BFB24A51973 CA99E5B3 BD8F19F8 BE99E327 B1B05FDA",
        "40651B8040421E54 C098DF9AEEBDC749 3FCBBD7056635695 3FF2DC3892034209 4328DC03 C4C6FCD8 3E5DEB82 3F96E1C5",
        "C000E0A10CC4F5E9 401D1FE46F05910E 3F38C1E9413B17BE BF555C81DE3CC959 C0070509 40E8FF24 39C60F4A BAAAE40F",
        "BF7475EB07881671 3E9B21BEA29B2FC0 C05E778476F5DA6B 3FA5136ECC038ABC BBA3AF58 34D90DF6 C2F3BC24 3D289B77",
        "3FA80A929ECED7A0 C0F90526A16ABC6A 3EEB39DE24CB7865 C03BDB439830885D 3D405495 C7C82935 3759CEF1 C1DEDA1C",
        "BF809800FD6B7C74 C012B29EDB96E575 BF8AAF5FD39C46BF 402972F4F0E6F383 BC04C008 C09594F7 BC557AFF 414B97A8",
        "BF94B73870787D60 40579D9349101026 BEFE462983077934 3FC54023FA48533C BCA5B9C4 42BCEC9A B7F2314C 3E2A011F",
        "BDD702CDC0B68013 3DAB5F66C0277049 4027DB1175881021 400365F115E25860 AEB8166E 2D5AFB36 413ED88C 401B2F89",
        "BE31B84DB7432034 3E5F675B07A265CB 3F18E3D16B042470 BF401F01BE139883 B18DC26D 32FB3AD8 38C71E8B BA00F80E",
        "3F767AFFF465A0BD BF77631B7CE7EA9B 3E7503CDF7DF000D BE75DCC7E42E5BF0 3BB3D800 BBBB18DD 33A81E70 B3AEE63F",
        "BFC19660E3268BD7 BF1EEAE73CC6D221 BF1BDCF53F40898A BE7842CF48EF11F9 BE0CB307 B8F7573A B8DEE7A9 B3C2167A",
        "C026DD79E918317E 3FD4ABA5DD1F2226 C04884647435672C BFF629FC189AAAF5 C136EBCF 3EA55D30 C2442323 BFB14FE1",
        "BDE0E88ED2B7BED8 BE11D6FAE2FE0E06 BF4CB3EC3DA6047C BF809E55290EAEE6 AF074477 B08EB7D7 BA659F61 BC04F2A9",
        "402151250C829CC3 3FF2F542173231F1 413B8E548FFCBD27 C10E27C174017BC8 410A8929 3F97AA11 49DC72A5 C8713E0E",
        "C030A15930C50A53 403265E8E9CB9DD2 3F70C55589DC00FA BF728DB886586479 C1850AC9 41932F47 3B862AAC BB946DC4",
        "40C1F86634C53172 412519CA99A26E24 40B0C0D566430460 4113AC1A80B097DC 460FC332 4928CE55 458606AB 489D60D4",
        "40836B2CDA9CFC07 40C3A2CD9B5A04AC 40A0FAC5C3709866 C0C11D47B0F54F59 441B5968 461D166D 4507D62E C608EA3D",
        "BE1FCB78BBB34978 BE3D32391CB1ADC6 BFFB007C00391940 3FEF2E9F6253D9BD B0FE5BCA B1E991C9 BFD803E0 3F7974FA",
        "C071873433B7EE16 BFE0639CD4ECE379 41388F47F8B3DBD7 C0A6FAC7D4372D95 C38C39A2 BF031CE6 49C47A40 C537D63D",
        "4071CF66E52785FC 40D59B94D17042F7 3E6318D84AD19D4E 3EC7127C1C117889 438E7B37 46ACDCA6 3318C6C2 363893E1",
        "4026529B634224F6 403D173B4B426DDE BEC78B7E5DC6B0FD BEE09E18F2CFC263 413294DB 41E8B9DA B63C5BF3 B704F0C8",
        "C0550C58A4BA3407 C08916D2C1A87C86 3FB6C2119229D826 3FF650C4F12D0C49 C2A862C6 C448B696 3DB6108E 3FB28628",
        "3F8CB75FAB1CA7EB 3FF30B5658754CC7 40FD7A93947B2300 C1638CCE26DA61E8 3C65BAFD 3F985AB2 47EBD49C CB1C6671",
        "C0E57B23F3B9E35F 3FFA5E9881AB6098 3F9046BFDA9C8DD7 BEA3FBE5791BBE70 C72BD920 3FD2F4C3 3C8235FF B51FDF2B",
        "C0B9CBD38BB5E1C1 C010357E45789573 3F08E0EC3171DDAB 3E5F43E2851E6B9F C5CE5E9D C081ABF3 38470762 32FA1F14",
        "4088119CA21D1CDD 40E35738DB1E9A19 BFB1F72A6A6749FB C00CB7155CFB1AB8 44408CE5 471AB9C7 BD8FB954 C065B8AB",
        "C07C2F7BDD076E67 40778B14BD7B2E5F BE91B8382CB24C7F BE8D98B6D7F1C2C5 C3E17BDF 43BC58A6 B48DC1C2 B46CC5B7",
        "C0003FEF038129EE BF4A3BCDE25046DB BEF16FF36FC28DE5 BE3C2514EE0CDC35 C001FF78 BA51DE6F B78B7F9B B1E128A7",
        "BF9E8136DFF11349 40203E6F5BA59FD6 3E37D6A59F6A7798 3EBA20F75984064F BCF409B8 4101F37B 31BEB52D 35D107BB",
        "40B3C0B1213DD0A7 4134EFC186971DA9 3ED288965E198B50 BF53A54A9DAD7887 459E0589 49A77E0C 369444B2 BA9D2A54",
        "4071A9FB50ACADAC 3F57E979E8AD26BF 402B439201B8D56C BF125BF82C28BFC5 438D4FDA 3ABF4BCF 415A1C91 B892DFC3",
        "3FD46CBEAA060AC6 C01EBED2D2E35B0F 40715B6FD88AA3FA 40B60D35D8535ED7 3EA365F6 C0F5F697 438ADB7E 45B069AE",
        "BE12762B005B209A BE1AF352CD1742B1 C08A7FD5B9310C9C 40A2306F6EF3824E B093B158 B0D79A97 C453FEAF 4511837C",
        "C134AFFEF1D5AB52 C05C3B0B86EFFA88 C048866156800544 3F70BBE67E1D7AEE C9A57FF7 C2E1D85D C244330B 3B85DF34",
        "BFB595E7F699115D BF1110DCEA6B6B68 4042FC32CE6EA6E7 BFA157B3B2C30FE8 BDACAF40 B88886E7 4217E196 BD0ABD9E",
        "4028BA21305C314F C0988D9C8B77DF37 BF1AAA0F6CF34E6B 3F8A79060B44B882 4145D10A C4C46CE5 B8D5507C 3C53C830",
        "3F2CD2EF161382CB BEEA6C6CDD710599 415087202CED6C86 410E566849D6042F 39669779 B7536367 4A843902 4872B343",
        "3FD577F221A80015 3F2B9F91C901FF57 C0510D0FC8EB4426 BFA771888CC6FC60 3EABBF91 395CFC8E C288687E BD3B8C45",
        "BF7FAAB905381D1D BFBAC58964A358B8 BF80B3F610492530 3FBC19809DCD1CEB BBFD55C8 BDD62C4B BC059FB2 3DE0CC06",
        "C0BC97ED9CC61105 C0DBA37E47BBBECD 3EF34F0204A53BA9 BF12A4C6E757E36D C5E4BF6C C6DD1BF2 379A7810 B8952637",
        "40535F0046230AFF 40CFE3821152AB74 C0A4D9D04E4855F0 4121297A994CAE84 429AF802 467F1C11 C526CE82 49094BD5",
        "C071D0356C96BE20 C180EF3FB64082B3 BF72689AF20211F4 C081811FF63D6FE4 C38E81AB CC0779FE BB9344D7 C40C0900",
        "4050A27D94558425 C10D1368917D7A69 3FC3D4E2055EB69F 408154EF82B91157 428513EC C8689B45 3E1EA710 440AA77C",
        "4072B704CA89C64B C14310DEAC8DF7DF 3ED0DF5A805E844D 3FA1290B381F8D63 4395B826 CA1886F4 3686FAD4 3D09485A",
        "40BF19B6154105C1 C0A44AE18F95492B C1743FB918ABB969 C15A899323439B23 45F8CDB1 C522570C CBA1FDC9 CAD44C98",
        "3F17349B92CF3C92 3F467ECC4CDA3F24 3F582742B7F21C1F BF86230DA65C87AB 38B9A4DC 3A33F662 3AC13A16 BC31186D",
        "C10CDD61A6DE7C85 40E357399280E921 409CFD18CCC4B54C 4073CAC078BE83F6 C866EB0D 471AB9CC 44E7E8C7 439E5605",
        "C022E62E93879D61 C0A494CB5EB7088B 405E4B236F3BE33D C0E07E9F3B05DE54 C1173175 C524A65B 42F25918 C703F4F9",
        "3F39E771C3F04DD0 3F21A94DEE7064E8 C120E49E2D98A087 41072AFAB9CE0526 39CF3B8E 390D4A70 C90724F1 483957D5",
        "416BCDA005CCFAE4 40DC47B3A6AEA7ED 4008E1AEA4CB5EE5 3F77BBC0DA4A1F4D 4B5E6CFF 46E23D9C 40470D76 3BBDDE08",
        "BF9261C7B23B2664 4083956D9D1E6B8D BE4358F8C1470AD7 3F419DEF03B13BA9 BC930E3D 441CAB6D B21AC7C6 3A0CEF79",
        "3FE119B5DDD0DD47 BF9AF6AF83085E94 C1FC164C4978A6F5 C1B5D3A0F625C46A 3F08CDAF BCD7B57C CFE0B262 CDAE9D08",
        "C00757F6CBFD2982 4110F2427AAE8792 BE8800A516283640 3F915910DADACEBE C03ABFB6 48879214 B4400529 3C8AC887",
        "3F2CD41AB55483B6 3F77839DA479112D 3E38266657E2E0FF 3E83B79E5E4F111A 3966A0D6 3BBC1CED 31C13333 341DBCF2",
        "C06C59F8FEA3ADE0 4013B2C0CD995EC0 BFB10CE4DF04D56E 3F66DDDE8DEC7E51 C362CFC7 409D9606 BD886727 3B36EEF5",
        "C112251B8CD11EC2 C18BCC2AF3A75E63 3FE2EACE6AF22063 405CFB087A0BCDC8 C89128DC CC5E6158 3F175674 42E7D845",
        "40872E566FF9FD74 40CA247365813438 3F153AADD1CADFAA BF57D7D92E9117DB 443972B4 4651239C 38A9D56F BABEBEC9",
        "40A051D8A9C3CAB2 40DC11171FF73F34 40423103E2DFD621 C07F492B24AD7229 45028EC5 46E088BA 4211881F C3FA4958",
    ];

    [Fact]
    public void MultiplyAndDivide_WhenOperandsAreOfDoublePrecision_ShouldGiveTheReferenceCompilersBits()
    {
        // Arrange
        var operands = MakeOperands(Expected.Length);

        for (var index = 0; index < Expected.Length; index++)
        {
            var expected = Expected[index].Split(' ');
            var (left, right) = (new FortranDoubleComplex(operands[index][0], operands[index][1]), new FortranDoubleComplex(operands[index][2], operands[index][3]));

            // Act
            var product = left * right;
            var quotient = left / right;

            // Assert
            Bits(product.Real).ShouldBe(expected[0], $"the product's real part, pair {index}");
            Bits(product.Imaginary).ShouldBe(expected[1], $"the product's imaginary part, pair {index}");
            Bits(quotient.Real).ShouldBe(expected[2], $"the quotient's real part, pair {index}");
            Bits(quotient.Imaginary).ShouldBe(expected[3], $"the quotient's imaginary part, pair {index}");
        }
    }

    [Fact]
    public void MultiplyAndDivide_WhenOperandsAreOfSinglePrecision_ShouldGiveTheReferenceCompilersBits()
    {
        // Arrange
        var operands = MakeOperands(Expected.Length);

        for (var index = 0; index < Expected.Length; index++)
        {
            var expected = Expected[index].Split(' ');
            var left = new FortranComplex((float)operands[index][0], (float)operands[index][1]);
            var right = new FortranComplex((float)operands[index][2], (float)operands[index][3]);

            // Act
            var product = left * right;
            var quotient = left / right;

            // Assert
            Bits(product.Real).ShouldBe(expected[4], $"the product's real part, pair {index}");
            Bits(product.Imaginary).ShouldBe(expected[5], $"the product's imaginary part, pair {index}");
            Bits(quotient.Real).ShouldBe(expected[6], $"the quotient's real part, pair {index}");
            Bits(quotient.Imaginary).ShouldBe(expected[7], $"the quotient's imaginary part, pair {index}");
        }
    }

    [Fact]
    public void Divide_WhenEitherPartOfTheDivisorIsTheLarger_ShouldScaleByThatPart()
    {
        // Arrange: a square of the larger part would overflow, so the plain
        // formula gives no number where the scaled one gives the quotient.
        var dividend = new FortranDoubleComplex(1e300, 1e300);

        // Act
        var byLargerReal = dividend / new FortranDoubleComplex(1e300, 1.0);
        var byLargerImaginary = dividend / new FortranDoubleComplex(1.0, 1e300);

        // Assert
        byLargerReal.Real.ShouldBe(1.0, 1e-12);
        byLargerReal.Imaginary.ShouldBe(1.0, 1e-12);
        byLargerImaginary.Real.ShouldBe(1.0, 1e-12);
        byLargerImaginary.Imaginary.ShouldBe(-1.0, 1e-12);
    }

    [Fact]
    public unsafe void Layout_WhenReadAsItsParts_ShouldBeTheTwoSideBySideTheRealOneFirst()
    {
        // Arrange
        var single = new FortranComplex(1.5f, -2.5f);
        var doubled = new FortranDoubleComplex(1.5, -2.5);

        // Act
        var singleParts = (float*)&single;
        var doubledParts = (double*)&doubled;

        // Assert
        sizeof(FortranComplex).ShouldBe(8);
        sizeof(FortranDoubleComplex).ShouldBe(16);
        (singleParts[0], singleParts[1]).ShouldBe((1.5f, -2.5f));
        (doubledParts[0], doubledParts[1]).ShouldBe((1.5, -2.5));
    }

    [Fact]
    public void AddSubtractAndNegate_WhenGivenTwoValues_ShouldWorkPartByPart()
    {
        // Arrange
        var left = new FortranDoubleComplex(1.0, 2.0);
        var right = new FortranDoubleComplex(0.5, -4.0);

        // Act & Assert
        (left + right).ShouldBe(new FortranDoubleComplex(1.5, -2.0));
        (left - right).ShouldBe(new FortranDoubleComplex(0.5, 6.0));
        (-left).ShouldBe(new FortranDoubleComplex(-1.0, -2.0));
        (+left).ShouldBe(left);
        (new FortranComplex(1f, 2f) + new FortranComplex(0.5f, -4f)).ShouldBe(new FortranComplex(1.5f, -2f));
    }

    [Fact]
    public void Equality_WhenAPartIsNoNumber_ShouldDifferByOperatorAndAgreeByEquals()
    {
        // Arrange
        var value = new FortranDoubleComplex(double.NaN, 1.0);
        var same = value;

        // Act & Assert: as numbers a value that is no number equals nothing,
        // and as a key it equals itself.
        (value == same).ShouldBeFalse();
        (value != same).ShouldBeTrue();
        value.Equals(same).ShouldBeTrue();
        value.GetHashCode().ShouldBe(same.GetHashCode());
        (new FortranComplex(1f, 2f) == new FortranComplex(1f, 2f)).ShouldBeTrue();
        (new FortranComplex(1f, 2f) != new FortranComplex(1f, 3f)).ShouldBeTrue();
    }

    [Fact]
    public void Convert_WhenToOrFromANumber_ShouldKeepTheRealPartAndSetNoImaginaryOne()
    {
        // Arrange
        var value = new FortranDoubleComplex(-9.99, 0.1);

        // Act & Assert: a number becomes the real part, and a complex value
        // gives its real part, cut off toward zero for an integer.
        ((FortranDoubleComplex)0.7).ShouldBe(new FortranDoubleComplex(0.7, 0.0));
        ((FortranDoubleComplex)0.3f).ShouldBe(new FortranDoubleComplex(0.3f, 0.0));
        ((FortranDoubleComplex)(-7)).ShouldBe(new FortranDoubleComplex(-7.0, 0.0));
        ((FortranComplex)0.7).ShouldBe(new FortranComplex(0.7f, 0f));
        ((FortranComplex)(-7)).ShouldBe(new FortranComplex(-7f, 0f));
        ((double)value).ShouldBe(-9.99);
        ((float)value).ShouldBe(-9.99f);
        ((int)value).ShouldBe(-9);
        ((int)new FortranComplex(2.6f, 3.2f)).ShouldBe(2);
    }

    [Fact]
    public void Convert_WhenBetweenThePrecisions_ShouldConvertEachPart()
    {
        // Act & Assert
        ((FortranComplex)new FortranDoubleComplex(0.1, 0.7)).ShouldBe(new FortranComplex(0.1f, 0.7f));
        ((FortranDoubleComplex)new FortranComplex(0.1f, 0.7f)).ShouldBe(new FortranDoubleComplex(0.1f, 0.7f));
    }

    // The operands the reference compiler's program made: four numbers a
    // pair, each a fraction between a half below and a half above zero
    // times a power of two from twenty below to twenty above.
    private static double[][] MakeOperands(int pairs)
    {
        var operands = new double[pairs][];
        long seed = 12345;
        for (var pair = 0; pair < pairs; pair++)
        {
            operands[pair] = new double[4];
            for (var part = 0; part < 4; part++)
            {
                seed = ((seed * 1103515245L) + 12345L) % 2147483648L;
                var fraction = (seed / 2147483648.0) - 0.5;
                seed = ((seed * 1103515245L) + 12345L) % 2147483648L;
                operands[pair][part] = fraction * Math.Pow(2.0, (int)(seed % 41) - 20);
            }
        }

        return operands;
    }

    private static string Bits(double value) => BitConverter.DoubleToUInt64Bits(value).ToString("X16", CultureInfo.InvariantCulture);

    private static string Bits(float value) => BitConverter.SingleToUInt32Bits(value).ToString("X8", CultureInfo.InvariantCulture);
}
