using System.Security.Cryptography;
using System.Text;
using ClubLibertador.Api.Common;

namespace ClubLibertador.Api.Modules.Redemption.Features.Credentials;

internal enum Gender
{
    Masculine,
    Feminine,
}

internal sealed record CredentialNoun(string Word, Gender Gender);

internal sealed record CredentialAdjective(string Masculine, string Feminine)
{
    public string For(Gender gender) => gender == Gender.Feminine ? Feminine : Masculine;
}

/// <summary>Two words shown with accents (<c>"manzana dorada"</c>) and their key, matched without accents or case.</summary>
internal sealed record CredentialWordPair(string Noun, string Adjective)
{
    public string Key => CredentialWords.KeyOf(Noun, Adjective);
}

/// <summary>
/// The two-word code's word lists (spec 17): embedded <c>nouns.es-AR.txt</c> (<c>word,m|f</c>) and <c>adjectives.es-AR.txt</c>
/// (<c>masculine,feminine</c>); a pair is a random noun and a random adjective in the noun's gender, picked with a CSPRNG.
/// </summary>
internal sealed class CredentialWords
{
    public const string NounsResource = "credential-words/nouns.es-AR.txt";
    public const string AdjectivesResource = "credential-words/adjectives.es-AR.txt";

    public CredentialWords()
        : this(ReadResource(NounsResource), ReadResource(AdjectivesResource))
    {
    }

    internal CredentialWords(IEnumerable<string> nounLines, IEnumerable<string> adjectiveLines)
    {
        Nouns = [.. Entries(nounLines).Select(ParseNoun)];
        Adjectives = [.. Entries(adjectiveLines).Select(ParseAdjective)];
        if (Nouns.Count == 0 || Adjectives.Count == 0)
        {
            throw new InvalidOperationException("The credential word lists are empty.");
        }
    }

    public IReadOnlyList<CredentialNoun> Nouns { get; }

    public IReadOnlyList<CredentialAdjective> Adjectives { get; }

    /// <summary>How many different pairs can be issued.</summary>
    public long Combinations => (long)Nouns.Count * Adjectives.Count;

    /// <summary>The normalized key of typed or shown words: trimmed, lowercase, without accents (ñ → n), one space between them.</summary>
    public static string KeyOf(string? noun, string? adjective) => $"{SearchKey.Normalize(noun)} {SearchKey.Normalize(adjective)}";

    public CredentialWordPair Pick()
    {
        var noun = Nouns[RandomNumberGenerator.GetInt32(Nouns.Count)];
        var adjective = Adjectives[RandomNumberGenerator.GetInt32(Adjectives.Count)];
        return new CredentialWordPair(noun.Word, adjective.For(noun.Gender));
    }

    internal static IReadOnlyList<string> ReadResource(string name)
    {
        using var stream = typeof(CredentialWords).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"The embedded word list '{name}' is missing.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var lines = new List<string>();
        while (reader.ReadLine() is { } line)
        {
            lines.Add(line);
        }

        return lines;
    }

    private static IEnumerable<string> Entries(IEnumerable<string> lines) =>
        lines.Select(line => line.Trim()).Where(line => line.Length > 0 && !line.StartsWith('#'));

    private static CredentialNoun ParseNoun(string line)
    {
        var parts = Split(line);
        return parts[1] switch
        {
            "m" => new CredentialNoun(parts[0], Gender.Masculine),
            "f" => new CredentialNoun(parts[0], Gender.Feminine),
            _ => throw new FormatException($"The noun line '{line}' must be 'word,m' or 'word,f'."),
        };
    }

    private static CredentialAdjective ParseAdjective(string line)
    {
        var parts = Split(line);
        return new CredentialAdjective(parts[0], parts[1]);
    }

    private static string[] Split(string line)
    {
        var parts = line.Split(',', StringSplitOptions.TrimEntries);
        return parts.Length == 2 && parts[0].Length > 0 && parts[1].Length > 0
            ? parts
            : throw new FormatException($"The word line '{line}' must have two comma-separated values.");
    }
}
