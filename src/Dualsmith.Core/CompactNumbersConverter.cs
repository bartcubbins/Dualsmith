// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Dualsmith.Core;

/// <summary>Writes number arrays on a single line in otherwise indented JSON.</summary>
internal sealed class CompactNumbersConverter : JsonConverter<double[]>
{
    public override double[] Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartArray) throw new JsonException();

        var numbers = new List<double>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (reader.TokenType != JsonTokenType.Number) throw new JsonException();

            numbers.Add(reader.GetDouble());
        }

        return [.. numbers];
    }

    public override void Write(Utf8JsonWriter writer, double[] numbers, JsonSerializerOptions options) =>
        writer.WriteRawValue(
            $"[{string.Join(',', numbers.Select(n => n.ToString("R", CultureInfo.InvariantCulture)))}]");
}
