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

    // The powers of (0.7, -0.3) the reference compiler's program gave: the
    // exponent, the two parts in double precision and the two in single.
    private static readonly string[] Powers =
    [
        "-7 C019A8605A09811C 400049B69FE2B5C6 C0CD4305 40024DAF",
        "-6 C00F08D01AE2E49D 400ACBD33F8ACCB3 C0784686 40565E98",
        "-5 BFFB5ED7CC50C53D 400C11524E253A45 BFDAF6C5 40608A92",
        "-4 BFC28CC701119F40 4007C0C062262CC5 BE146658 403E0604",
        "-3 3FE941DDA2645373 4000F990CCB973EC 3F4A0EEA 4007CC87",
        "-2 3FF3066473ABFC5B 3FF3F9E9797495C5 3F983323 3F9FCF4D",
        "-1 3FF34F72C234F72D 3FE08D3DCB08D3DD 3F9A7B96 3F0469EF",
        "0 3FF0000000000000 0000000000000000 3F800000 00000000",
        "1 3FE6666666666666 BFD3333333333333 3F333333 BE99999A",
        "2 3FD9999999999998 BFDAE147AE147AE1 3ECCCCCC BED70A3E",
        "3 3FC3B645A1CAC080 BFDA7EF9DB22D0E4 3E1DB22A BED3F7CF",
        "4 BF90CB295E9E1B18 BFD5810624DD2F19 BC865960 BEAC0831",
        "5 BFBCBE61CFFEB075 BFCD79D0A67620EB BDE5F312 BE6BCE84",
        "6 BFC2E72DA122FAD6 BFC052502EEC7C92 BE17396E BE029280",
        "7 BFC220EB3212A1C2 BFA704435B9F62FE BE11075A BD382212",
        "8 BFBCD5202D71FE1B 3F869212BC9B2675 BDE6A901 3C3490B2",
        "9 BFB3561C38BD2D3B 3FA53FD695DF8BFE BD9AB0E0 3D29FEB9",
        "10 BFA4B233EF45C885 3FAA79F3F15AC9EF BD25919B 3D53CFA2",
        "11 BF8A2D6CAF89A588 3FA8BE0723EE164E BC516B54 3D45F039",
        "12 3F76BBAC2D4780FF 3FA3486D2650FC07 3BB5DD7E 3D1A4368",
        "13 3F8F1898D76D6862 3F994A857F0C03F7 3C78C4D0 3CCA5429",
    ];

    [Fact]
    public void Pow_WhenTheExponentIsAnInteger_ShouldGiveTheReferenceCompilersBits()
    {
        // Arrange
        var wide = new FortranDoubleComplex(0.7, -0.3);
        var single = (FortranComplex)wide;

        foreach (var row in Powers)
        {
            var parts = row.Split(' ');
            var exponent = int.Parse(parts[0], CultureInfo.InvariantCulture);

            // Act
            var power = Fortran.Pow(wide, exponent);
            var singlePower = Fortran.Pow(single, exponent);

            // Assert
            (Bits(power.Real), Bits(power.Imaginary)).ShouldBe((parts[1], parts[2]), row);
            (Bits(singlePower.Real), Bits(singlePower.Imaginary)).ShouldBe((parts[3], parts[4]), row);
        }
    }

    // For values over the whole range of each precision, the largest and
    // the smallest numbers included: the two parts and the size the
    // reference compiler's program gave, in double and then in single
    // precision, each as the hexadecimal of its bits.
    private static readonly string[] Sizes =
    [
        "16F3DC167E000000 1576651C2C000000 16F3DC167E00000C 4B1EE0B4 483328E1 4B1EE704",
        "4E7C20CDD7000000 502F43CE6E000000 502F43CE6E000000 34E1066F 2EFA1E73 34E10670",
        "FED2E44C88000000 7D277664C6000000 7ED2E44C88000000 B8972264 403BB326 403BB326",
        "0A003F8507000000 09F9BF4478000000 0A04BADD2DB5C149 7A81FC28 7F800000 7F800000",
        "3B9C1E799F000000 BCEE536450000000 3CEE536450000342 00000000 80000008 00000008",
        "D6A8362BC9000000 570E2D2BCE000000 570E2DC7347CA81D 8BC1B15E 0471695E 0BC1B15E",
        "21502B14CF000000 A23C7CBB40000000 223C7CBB40496980 4B0158A6 C463E5DA 4B0158A6",
        "B03F744499000000 AEF1B04304000000 303F7444990004F9 8001F744 820D8218 020D8226",
        "F9A56AB801000000 F9D0A81CA8000000 79D0DED5ECD3767C 800156AC 800042A0 00015D17",
        "640E513A97000000 E54FD05B48000000 654FD05B48000E72 3E7289D5 BA7E82DA 3E728A5B",
        "FF5DD6ECD1000000 FFDBF0D07A000000 7FDBF0E06904B36D 98EEB767 9E5F8684 1E5F8686",
        "AD8519AE39000000 2F4D854BDE000000 2F4D854BDE000000 CFA8CD72 56EC2A5F 56EC2A5F",
        "7513B2765F000000 F351883940000000 7513B2765F000000 369D93B3 B20C41CA 369D93C3",
        "9633D1FE12000000 9606FFE5C8000000 16340717A8B2B93D B11E8FF1 AF37FF2E 311EFA8F",
        "618FD718F0000000 E364505B1A000000 6364505B1A000000 6D7EB8C8 E82282D9 6D7EB8CB",
        "1C95AF4827000000 9AC22FCD84000000 1C95AF4827000000 02AD7A41 80048BF3 02AD7A50",
        "000000000015D605 0000000000E3771D 0000000000E482D0 1D2EB026 23E3771D 23E3771D",
        "7CF5EC9D5C000000 7B922983EE000000 7CF5EC9D5C000078 4DAF64EB 53914C1F 53914C1F",
        "50DE082FEF000000 4FBB5D7A46000000 50DE082FEF00C77B 33F0417F 3A5AEBD2 3A5AEBD2",
        "A8C8B96179000000 A98F4FB962000000 298F4FB96BC2E796 E9C5CB0C EB7A7DCB 6B7BB566",
        "055EBFE63E000000 06604ED1EC000000 06604ED1EC073F5F 5BF5FF32 6282768F 6282768F",
        "6E66ED6DB8000000 6EDA50C29C000000 6EDA50EA8F681925 36B76B6E 3D528615 3D528615",
        "6202A5393C000000 63C878AFA6000000 63C878AFA6000000 00000000 00000062 00000062",
        "2F8831539C000000 2E483DD3FE000000 2F8831539C000C25 63418A9D 6BC1EEA0 6BC1EEA0",
        "94B4FBE810000000 1647FD4E56000000 1647FD4E56000002 9F27DF40 1A3FEA73 1F27DF47",
        "30C27A505C000000 31189C9EAE000000 31189E5A8A652FD3 0693D283 0144E4F5 0693D285",
        "D45BBF3351000000 D4979EBAFA000000 5497AF017F16C85B FBDDF99B FCBCF5D8 7CC4F0C5",
        "9F6E7E52E4000000 9FE43CFA88000000 1FE43D1180F37749 FAF3F297 F721E7D4 7AF3F36E",
        "53C1377EF8000000 5475093B60000000 5475093B7C2E8D82 5389BBF8 5A2849DB 5A2849DB",
        "7341DDA770000000 747E63C0E0000000 747E63C0E0001502 4B0EED3C 4FF31E07 4FF31E12",
        "46265D561E000000 C69F118B34000000 469F11AB66AB7AEC 3532EAB1 B8788C5A 38789060",
        "D01B5D1E59000000 4F48A43AF8000000 501B5D1E5BC61575 8ADAE8F3 0AC521D8 0B134B64",
        "0F4823FE3F000000 0EA9813916000000 0F4823FF16917CB3 74C11FF2 71CC09C9 74C126AE",
        "6CBD7701AE000000 EAE3358D24000000 6CBD7701AE000000 0000001D 8000004D 00000052",
        "AA482D1691000000 AA63CAE074000000 2A64B1DB71C32C5D 974168B5 931E5704 174168F6",
        "729133B807000000 729746BC1E000000 729CF1674D5449B6 76099DC0 78BA35E1 78BA4297",
        "7DEF076C9F000000 7EB5EF3E76000000 7EB5EF3E7B7C9D1C 61783B65 66AF79F4 66AF79F7",
        "C8DC2878C9000000 4A8BCCB670000000 4A8BCCB670000000 A3E143C6 255E65B4 25602C3A",
        "28711B0F9E000000 29EEAB4526000000 29EEAB4526000013 4508D87D 45755A29 458C77AC",
        "DB6B8D1199000000 DB14563682000000 5B6B8EF1E75449AE 80371A23 80145636 003ABC37",
        "5705313AFF000000 5837F547AC000000 5837F547AC00257E 00A989D8 00005FD5 00A989F3",
        "0796D1ED97000000 073683542E000000 0796D29F429845C8 0F368F6D 12341AA1 12342069",
        "337BBE862F000000 B1C076A57A000000 337BBE862F000000 0FDDF431 8E03B52C 0FDE904A",
        "FC2B3F7B39000000 FB2F4DC922000000 7C2B3F7B3911FB53 C9D9FBDA C2FA6E49 49D9FBDA",
        "578901695F000000 D81DF92D94000000 581DF9302F8DA5E5 5F480B4B D96FC96D 5F480B4C",
        "4F5E0AB3F7000000 D0E8EC7390000000 50E8EC7390000004 38F055A0 B047639C 38F055A0",
        "E9E03A1B71000000 69FC299FCC000000 69FD4EDADFEE7F30 9581D0DC 14614CFE 1584D5E8",
        "A5CE0E1364000000 A4D87FF784000000 25CE0E136427F16B A170709B 9DC3FFBC 217071DB",
        "C667280841000000 453A698E96000000 4667280841003C41 DB394042 57D34C75 5B394224",
        "227FC3B4AE000000 A25C091112000000 228043A737E9CC38 7BFE1DA5 F5E04889 7BFE1DA5",
        "8719F8BA22000000 880496AE80000000 080496AE80418623 864FC5D1 85A4B574 065F7FB7",
        "99B9F92E79000000 1A11998CF0000000 1A119ABF8B2A98BD F34FC974 790CCC68 790CCC69",
        "CADCEB19E1000000 CA33976050000000 4ADCEB1A4B2E1E32 D16758CF CC9CBB02 516758DC",
        "E48D489F49000000 64D920CC4E000000 64D9250FFD6899C9 FCEA44FA 79490662 7CEA4653",
        "A768507D62000000 A7364C255A000000 276879407BEA6365 F14283EB EC32612B 714283F0",
        "5FD3BF87E7000000 6072D77DFC000000 6072D77EA195D86A 369DFC3F 3216BBF0 369DFC51",
        "7B2860D1FC000000 FA503206AA000000 7B2860D1FD584BDC 0BC30690 92819035 12819035",
        "97C314B8E9000000 161380135C000000 17C314B8E9000000 9618A5C7 0F1C009B 1618A5C7",
        "CC6F5DC051000000 4DA1877006000000 4DA1877006001C10 BBFAEE03 368C3B80 3BFAEE05",
        "6C600D3C8E000000 ECD93653A2000000 6CD93668125F57A3 070069E4 8DC9B29D 0DC9B29D",
    ];

    [Fact]
    public void Abs_WhenValuesRunOverTheWholeRange_ShouldGiveTheReferenceCompilersBits()
    {
        foreach (var row in Sizes)
        {
            // Arrange
            var parts = row.Split(' ');
            var wide = new FortranDoubleComplex(ToDouble(parts[0]), ToDouble(parts[1]));
            var single = new FortranComplex(ToSingle(parts[3]), ToSingle(parts[4]));

            // Act & Assert
            Bits(Fortran.Abs(wide)).ShouldBe(parts[2], row);
            Bits(Fortran.Abs(single)).ShouldBe(parts[5], row);
        }
    }

    [Fact]
    public void Abs_WhenAPartIsInfiniteZeroOrNoNumber_ShouldGiveWhatTheCLibraryGives()
    {
        // Act & Assert
        Fortran.Abs(new FortranDoubleComplex(0.0, -0.0)).ShouldBe(0.0);
        Fortran.Abs(new FortranDoubleComplex(double.NegativeInfinity, 1.0)).ShouldBe(double.PositiveInfinity);
        Fortran.Abs(new FortranDoubleComplex(double.NaN, double.PositiveInfinity)).ShouldBe(double.PositiveInfinity);
        Fortran.Abs(new FortranDoubleComplex(double.NaN, 1.0)).ShouldBe(double.NaN);
        Fortran.Abs(new FortranDoubleComplex(3e200, 4e200)).ShouldBe(5e200, 1e186);
        Fortran.Abs(new FortranDoubleComplex(3e-200, 4e-200)).ShouldBe(5e-200, 1e-214);
        Fortran.Abs(new FortranComplex(3e30f, 4e30f)).ShouldBe(5e30f, 1e24f);
    }

    [Fact]
    public void AimagAndConjg_WhenGivenAValue_ShouldGiveItsImaginaryPartAndItsConjugate()
    {
        // Act & Assert
        Fortran.Aimag(new FortranComplex(1f, -2f)).ShouldBe(-2f);
        Fortran.Aimag(new FortranDoubleComplex(1.0, -2.0)).ShouldBe(-2.0);
        Fortran.Conjg(new FortranComplex(1f, -2f)).ShouldBe(new FortranComplex(1f, 2f));
        Fortran.Conjg(new FortranDoubleComplex(1.0, -2.0)).ShouldBe(new FortranDoubleComplex(1.0, 2.0));
    }

    private static double ToDouble(string bits) => BitConverter.UInt64BitsToDouble(ulong.Parse(bits, NumberStyles.HexNumber, CultureInfo.InvariantCulture));

    private static float ToSingle(string bits) => BitConverter.UInt32BitsToSingle(uint.Parse(bits, NumberStyles.HexNumber, CultureInfo.InvariantCulture));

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
