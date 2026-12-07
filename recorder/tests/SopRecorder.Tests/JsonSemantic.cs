using System.Globalization;
using System.Text.Json;

namespace SopRecorder.Tests;

/// <summary>
/// Compares JSON by value: property order ignored, numbers compared numerically,
/// ISO-8601 timestamps compared as instants.
/// </summary>
internal static class JsonSemantic
{
    public static void Equal(string expectedJson, string actualJson)
    {
        using var expected = JsonDocument.Parse(expectedJson);
        using var actual = JsonDocument.Parse(actualJson);
        Equal(expected.RootElement, actual.RootElement, "$");
    }

    private static void Equal(JsonElement expected, JsonElement actual, string path)
    {
        if (expected.ValueKind == JsonValueKind.Number && actual.ValueKind == JsonValueKind.Number)
        {
            var expectedNumber = expected.GetDecimal();
            var actualNumber = actual.GetDecimal();
            Assert.True(expectedNumber == actualNumber, $"{path}: expected {expectedNumber} but was {actualNumber}");
            return;
        }

        if (expected.ValueKind == JsonValueKind.String && actual.ValueKind == JsonValueKind.String)
        {
            var expectedText = expected.GetString();
            var actualText = actual.GetString();
            if (expectedText is not null && actualText is not null && IsTimestamp(expectedText) && IsTimestamp(actualText))
            {
                var expectedInstant = DateTimeOffset.Parse(expectedText, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
                var actualInstant = DateTimeOffset.Parse(actualText, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
                Assert.True(expectedInstant == actualInstant, $"{path}: expected {expectedText} but was {actualText}");
                return;
            }

            Assert.True(expectedText == actualText, $"{path}: expected \"{expectedText}\" but was \"{actualText}\"");
            return;
        }

        Assert.True(expected.ValueKind == actual.ValueKind, $"{path}: expected {expected.ValueKind} but was {actual.ValueKind}");

        switch (expected.ValueKind)
        {
            case JsonValueKind.Object:
                var expectedNames = expected.EnumerateObject().Select(property => property.Name).OrderBy(name => name, StringComparer.Ordinal).ToArray();
                var actualNames = actual.EnumerateObject().Select(property => property.Name).OrderBy(name => name, StringComparer.Ordinal).ToArray();
                Assert.True(
                    expectedNames.SequenceEqual(actualNames),
                    $"{path}: properties [{string.Join(", ", expectedNames)}] vs [{string.Join(", ", actualNames)}]");
                foreach (var name in expectedNames)
                    Equal(expected.GetProperty(name), actual.GetProperty(name), path + "." + name);
                break;

            case JsonValueKind.Array:
                var expectedItems = expected.EnumerateArray().ToArray();
                var actualItems = actual.EnumerateArray().ToArray();
                Assert.True(expectedItems.Length == actualItems.Length, $"{path}: array length {expectedItems.Length} vs {actualItems.Length}");
                for (var i = 0; i < expectedItems.Length; i++)
                    Equal(expectedItems[i], actualItems[i], path + "[" + i + "]");
                break;
        }
    }

    private static bool IsTimestamp(string value) =>
        value.Length >= 20 && value[4] == '-' && value[10] == 'T';
}
