using System.Text.RegularExpressions;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Modules.Redemption.Features.Credentials;

namespace ClubLibertador.UnitTests.Modules.Redemption;

public sealed partial class CredentialWordsTests
{
    /// <summary>Offensive, sexual, violent or otherwise sensitive words (folded), including Rioplatense slang; none may be in the lists.</summary>
    private static readonly HashSet<string> Denylist =
    [
        "ano", "arma", "bala", "bolas", "bolita", "bomba", "boludo", "boluda", "cadaver", "cagada", "chota", "choto", "coger", "concha", "conchuda",
        "culo", "droga", "esclavo", "esclava", "facho", "forro", "forra", "garca", "gorda", "gordo", "groncho", "huevo", "mierda", "mogolico",
        "muerte", "muerto", "muerta", "nazi", "negro", "negra", "ojete", "orto", "paja", "pelotudo", "pelotuda", "pene", "perra", "pija", "pistola",
        "pito", "porro", "poronga", "puta", "puto", "sangre", "sexo", "teta", "tortillera", "trolo", "turro", "vaca", "verga", "villero", "zorra",
        "cerda", "chancho", "rata", "burro", "cuchillo", "veneno", "cocaina", "marihuana", "cerveza", "vino", "whisky", "cigarrillo", "papa",
        "mamada", "caliente", "mojado", "mojada", "desnudo", "desnuda", "chorro", "chorra", "trucho", "cornudo", "gil", "salame", "tarado",
    ];

    private static readonly CredentialWords Words = new();

    [Fact]
    public void Lists_HaveTheRequiredSizes()
    {
        Assert.True(Words.Nouns.Count >= 1000, $"{Words.Nouns.Count} nouns");
        Assert.True(Words.Adjectives.Count >= 500, $"{Words.Adjectives.Count} adjectives");
        Assert.True(Words.Combinations >= 500_000, $"{Words.Combinations} pairs");
    }

    [Fact]
    public void Nouns_AreUniqueWithoutAccentsOrCase()
    {
        var duplicates = Words.Nouns.GroupBy(n => SearchKey.Normalize(n.Word)).Where(g => g.Count() > 1).Select(g => g.Key).ToList();

        Assert.Empty(duplicates);
    }

    [Fact]
    public void Adjectives_AreUniqueWithoutAccentsOrCase_InEachGender()
    {
        Assert.Empty(Words.Adjectives.GroupBy(a => SearchKey.Normalize(a.Masculine)).Where(g => g.Count() > 1).Select(g => g.Key));
        Assert.Empty(Words.Adjectives.GroupBy(a => SearchKey.Normalize(a.Feminine)).Where(g => g.Count() > 1).Select(g => g.Key));
    }

    [Fact]
    public void Words_AreSingleLowercaseWordsOfAtLeastThreeLetters()
    {
        var all = Words.Nouns.Select(n => n.Word).Concat(Words.Adjectives.SelectMany(a => new[] { a.Masculine, a.Feminine }));

        Assert.DoesNotContain(all, word => !SingleWord().IsMatch(word));
    }

    [Fact]
    public void Adjectives_AgreeInGender()
    {
        var wrong = Words.Adjectives.Where(a => a.Feminine != a.Masculine && a.Feminine != Feminine(a.Masculine)).ToList();

        Assert.Empty(wrong);
    }

    [Fact]
    public void Lists_ContainNoDenylistedWord()
    {
        var all = Words.Nouns.Select(n => n.Word).Concat(Words.Adjectives.SelectMany(a => new[] { a.Masculine, a.Feminine }));

        Assert.DoesNotContain(all, word => Denylist.Contains(SearchKey.Normalize(word)));
    }

    [Fact]
    public void Pick_UsesTheAdjectiveFormOfTheNounsGender()
    {
        var feminine = new CredentialWords(["manzana,f"], ["dorado,dorada"]);
        var masculine = new CredentialWords(["# comment", "", "limón,m"], ["dorado,dorada"]);

        Assert.Equal(new CredentialWordPair("manzana", "dorada"), feminine.Pick());
        Assert.Equal(new CredentialWordPair("limón", "dorado"), masculine.Pick());
        Assert.Equal("limon dorado", masculine.Pick().Key);
    }

    [Fact]
    public void Pick_DrawsAcrossTheLists()
    {
        var pairs = Enumerable.Range(0, 200).Select(_ => Words.Pick().Key).ToHashSet(StringComparer.Ordinal);

        Assert.True(pairs.Count > 190, $"{pairs.Count} distinct pairs in 200 draws");
    }

    [Theory]
    [InlineData("Manzana", " DORADA ", "manzana dorada")]
    [InlineData("ñandú", "Azul", "nandu azul")]
    [InlineData("limon", "dorado", "limon dorado")]
    public void KeyOf_IgnoresCaseAccentsAndSurroundingSpaces(string noun, string adjective, string expected) =>
        Assert.Equal(expected, CredentialWords.KeyOf(noun, adjective));

    [Theory]
    [InlineData("manzana,x")]
    [InlineData("manzana")]
    [InlineData(",f")]
    public void Constructor_MalformedNounLine_Throws(string line) =>
        Assert.Throws<FormatException>(() => new CredentialWords([line], ["dorado,dorada"]));

    [Fact]
    public void Constructor_EmptyLists_Throw() =>
        Assert.Throws<InvalidOperationException>(() => new CredentialWords(["# only comments"], ["dorado,dorada"]));

    [Fact]
    public void ReadResource_MissingList_Throws() =>
        Assert.Throws<InvalidOperationException>(() => CredentialWords.ReadResource("credential-words/missing.txt"));

    /// <summary>The regular feminine: <c>-o → -a</c>, otherwise <c>+a</c> without the last syllable's accent (<c>-ón → -ona</c>, <c>-és → -esa</c>).</summary>
    private static string Feminine(string masculine)
    {
        if (masculine.EndsWith('o'))
        {
            return masculine[..^1] + "a";
        }

        var chars = masculine.ToCharArray();
        for (var i = chars.Length - 1; i >= 0; i--)
        {
            var plain = SearchKey.Normalize(chars[i].ToString());
            if (plain != chars[i].ToString() && "aeiou".Contains(plain, StringComparison.Ordinal))
            {
                chars[i] = plain[0];
                break;
            }
        }

        return new string(chars) + "a";
    }

    [GeneratedRegex("^[a-záéíóúüñ]{3,}$")]
    private static partial Regex SingleWord();
}
