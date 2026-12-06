using System.Globalization;

namespace DualMod.AllTheCommands.Client.GmCommands;

/// <summary>Turns edited parameter values into the argument string of a chat command.</summary>
public static class CommandLineBuilder
{
    /// <summary>The arguments for <paramref name="entry"/> from one value per parameter (choice values are tokens),
    /// or an error message.</summary>
    public static (string? Arguments, string? Error) Build(CommandEntry entry, IReadOnlyList<string> values)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(values);
        if (values.Count != entry.Params.Count)
            return (null, "The parameters do not match the command.");
        if (entry.FillDefaults is { } fill)
        {
            values = fill([.. values.Select(Normalize)]);
            if (values.Count != entry.Params.Count)
                return (null, "The parameters do not match the command.");
        }

        var tokens = new List<string>();
        for (int i = 0; i < entry.Params.Count; i++)
        {
            ParamSpec spec = entry.Params[i];
            string value = Normalize(values[i]);

            if (value.Length == 0)
            {
                if (!spec.Optional)
                    return (null, $"{spec.Label} is required.");
                continue;
            }

            if (spec.Kind == ParamKind.Number && NumberError(spec, value) is { } numberError)
                return (null, numberError);

            if (spec.JoinWithPrevious is { } glue)
            {
                if (tokens.Count == 0)
                    return (null, $"{spec.Label} needs {entry.Params[Math.Max(0, i - 1)].Label} first.");
                tokens[^1] += glue + value;
            }
            else
            {
                tokens.Add(value);
            }
        }

        if (entry.Validate?.Invoke([.. values.Select(Normalize)]) is { } error)
            return (null, error);

        return (string.Join(' ', tokens), null);
    }

    /// <summary>The full line as typed in chat, for display.</summary>
    public static string ChatLine(CommandEntry entry, string arguments) =>
        arguments.Length == 0 ? $"/{entry.Name}" : $"/{entry.Name} {arguments}";

    /// <summary>Trims and collapses whitespace; line breaks are not allowed in a chat line.</summary>
    public static string Normalize(string? value) =>
        string.Join(' ', (value ?? string.Empty).Split((char[])[' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries));

    private static string? NumberError(ParamSpec spec, string value)
    {
        if (!int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int n))
            return $"{spec.Label} must be a whole number.";
        if (spec.Min is { } min && n < min)
            return $"{spec.Label} must be at least {min}.";
        if (spec.Max is { } max && n > max)
            return $"{spec.Label} must be at most {max}.";
        return null;
    }
}
