using Colorly.Core;

namespace Colorly.Api.Tests.Core;

public class BrandCodesTests
{
    [Theory]
    [InlineData("70.951", "70951")]
    [InlineData("ak 11-001", "AK11001")]
    [InlineData("  xf-20 ", "XF20")]
    public void Normalize_uppercases_and_drops_spaces_dots_and_dashes(string code, string expected) =>
        Assert.Equal(expected, BrandCodes.Normalize(code));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(".-.")]
    public void Normalize_returns_null_when_nothing_is_left_to_match(string? code) =>
        Assert.Null(BrandCodes.Normalize(code));

    [Fact]
    public void Normalize_returns_null_above_the_maximum_length() =>
        Assert.Null(BrandCodes.Normalize(new string('A', BrandCodes.MaxLength + 1)));

    [Fact]
    public void Normalize_accepts_the_maximum_length() =>
        Assert.NotNull(BrandCodes.Normalize(new string('A', BrandCodes.MaxLength)));

    [Fact]
    public void Candidates_has_every_word_and_every_pair_of_adjacent_words()
    {
        var candidates = BrandCodes.Candidates(["Model Color 70.951,"]);

        Assert.Equal(["MODEL", "COLOR", "70951", "MODELCOLOR", "COLOR70951"], candidates);
    }

    [Fact]
    public void Candidates_trims_punctuation_around_a_word_but_not_inside_it() =>
        Assert.Contains("AK11001", BrandCodes.Candidates(["(AK-11.001)"]));

    [Fact]
    public void Candidates_drops_tokens_shorter_than_three_characters_and_repeats()
    {
        var candidates = BrandCodes.Candidates(["AB", "XYZ", "XYZ"]);

        Assert.Equal(["XYZ"], candidates);
    }

    [Fact]
    public void Candidates_does_not_pair_words_across_lines() =>
        Assert.DoesNotContain("AAABBB", BrandCodes.Candidates(["AAA", "BBB"]));

    [Fact]
    public void Candidates_stops_at_the_maximum()
    {
        var lines = Enumerable.Range(0, 500).Select(i => $"CODE{i:000}");

        Assert.Equal(300, BrandCodes.Candidates(lines).Count);
    }

    // A real pot photo reads the importer's sticker and the price sticker as well as the label, in any order.
    private static readonly string[] NoisyLabel =
    [
        "Importado por: ACCION Y JUEGO DISTRIBUCIONES S.L.",
        "C/ de la Industria 24, Pol. Ind. Norte, 28108 Alcobendas",
        "Madrid, Espana. CIF B-12345678. Tel. 916 543 210",
        "Contiene: agua, pigmentos, resina acrilica, aditivos.",
        "No ingerir. Mantener fuera del alcance de los ninos.",
        "Lote 2024-118 Caducidad 36 meses EAN 8429551975970",
        "WATERBASED",
        "RETARDER MEDIUM",
        "70.597",
        "RETARDANTE DE SECADO",
        "TROCKNUNGSVERZOGERER",
        "vallejo",
        "17 ml 0.57 fl.oz",
        "4,95 EUR",
    ];

    [Fact]
    public void Candidates_keep_the_code_when_the_label_is_surrounded_by_other_text() =>
        Assert.Contains("70597", BrandCodes.Candidates(NoisyLabel));

    [Fact]
    public void Candidates_keep_the_code_when_the_importer_sticker_is_read_first_and_is_long() =>
        Assert.Contains("70597", BrandCodes.Candidates(NoisyLabel.Prepend(string.Join(' ', Enumerable.Range(1, 40).Select(n => $"texto{n}")))));
}
