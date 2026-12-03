using System.Text.Json;
using System.Text.Json.Serialization;

namespace ClubLibertador.Api.Common;

public static class JsonDefaults
{
    /// <summary>
    /// camelCase properties, enums as UPPER_SNAKE_CASE strings, numbers only as JSON numbers, and nulls written
    /// (a nullable field is part of the contract; omit one only with <c>[JsonIgnore]</c> where a contract requires it).
    /// </summary>
    public static void Apply(JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.NumberHandling = JsonNumberHandling.Strict;
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseUpper));
    }
}
