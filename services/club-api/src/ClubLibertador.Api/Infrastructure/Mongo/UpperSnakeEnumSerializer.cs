using System.Text.Json;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Serializers;

namespace ClubLibertador.Api.Infrastructure.Mongo;

/// <summary>
/// Stores an enum as its UPPER_SNAKE_CASE name (<c>PastDue</c> → <c>PAST_DUE</c>), the same value the API returns.
/// Apply with <c>[BsonSerializer(typeof(UpperSnakeEnumSerializer&lt;T&gt;))]</c> on the document property.
/// </summary>
public sealed class UpperSnakeEnumSerializer<TEnum> : StructSerializerBase<TEnum>
    where TEnum : struct, Enum
{
    private static readonly Dictionary<TEnum, string> Names =
        Enum.GetValues<TEnum>().ToDictionary(value => value, UpperSnakeNames.Of);

    private static readonly Dictionary<string, TEnum> Values =
        Names.ToDictionary(pair => pair.Value, pair => pair.Key, StringComparer.Ordinal);


    public override TEnum Deserialize(BsonDeserializationContext context, BsonDeserializationArgs args)
    {
        ArgumentNullException.ThrowIfNull(context);
        var name = context.Reader.ReadString();
        return Values.TryGetValue(name, out var value)
            ? value
            : throw new FormatException($"'{name}' is not a {typeof(TEnum).Name} value.");
    }

    public override void Serialize(BsonSerializationContext context, BsonSerializationArgs args, TEnum value)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Writer.WriteString(Names[value]);
    }
}

public static class UpperSnakeNames
{
    /// <summary>The UPPER_SNAKE_CASE name of an enum value, as stored and as the API returns it.</summary>
    public static string Of<TEnum>(TEnum value)
        where TEnum : struct, Enum =>
        JsonNamingPolicy.SnakeCaseUpper.ConvertName(value.ToString());

    public static bool TryParse<TEnum>(string? name, out TEnum value)
        where TEnum : struct, Enum
    {
        foreach (var candidate in Enum.GetValues<TEnum>())
        {
            if (string.Equals(Of(candidate), name, StringComparison.Ordinal))
            {
                value = candidate;
                return true;
            }
        }

        value = default;
        return false;
    }
}
