namespace Axlis.Migration.Converting;

/// <summary>Writes what comes after the name of a converted property. The code works with C# 7.3.</summary>
internal static class PropertyBody
{
    /// <summary>Writes the body.</summary>
    /// <param name="type">The type of the property, as the code has it.</param>
    /// <param name="reader">The code that reads the field.</param>
    /// <param name="setter">The setter with its modifiers, for example <c>private set</c>, or <c>null</c> without one.</param>
    /// <param name="indent">The indentation of the property.</param>
    /// <param name="step">One more level of indentation.</param>
    /// <param name="newLine">The line ending of the file.</param>
    public static string Write(string type, FieldReader reader, string? setter, string indent, string step, string newLine)
    {
        if (setter == null && !reader.KeepsObject)
        {
            return $" => {reader.Expression};";
        }

        var inner = indent + step;
        List<string> lines = ["", indent + "{"];
        if (reader.KeepsObject)
        {
            lines.AddRange(
            [
                $"{inner}get",
                $"{inner}{{",
                $"{inner}{step}if (!TryGetOverride(out {type} value))",
                $"{inner}{step}{{",
                $"{inner}{step}{step}SetOverride(value = {reader.Expression});",
                $"{inner}{step}}}",
                "",
                $"{inner}{step}return value;",
                $"{inner}}}",
            ]);
        }
        else
        {
            lines.Add($"{inner}get => TryGetOverride(out {type} value) ? value : {reader.Expression};");
        }

        if (setter != null)
        {
            lines.Add($"{inner}{setter} => SetOverride(value);");
        }

        lines.Add(indent + "}");
        return string.Join(newLine, lines);
    }
}
