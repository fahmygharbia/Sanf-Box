using System.Text;

namespace SanfBox.Tests.Database;

/// <summary>
/// One line of evidence from a test, in a shape the CI reporter can find wherever it sits in the log.
///
/// The reporter prints the tail of a run's output, so a diagnostic in the middle of a long log - or inside a long assertion message - never
/// reaches the annotation, which is the only part of a red run that can be read without a token. Two rounds of added evidence produced
/// nothing for exactly that reason. So a test writes its facts here, and the line is prefixed with a marker the reporter looks for by name.
///
/// The file is used as well as the console: xUnit's capture of console output is its own business, and a file the workflow names explicitly
/// is not. When <c>SANF_DIAG_FILE</c> is not set - a local run - nothing is written and the console line is all there is.
/// </summary>
internal static class Diagnostics
{
    internal const string Marker = "SANF-DIAG:";

    internal static void Line(string message)
    {
        var one = Collapse(message);
        if (one.Length > 900)
        {
            one = one[..900] + "…";
        }

        Console.WriteLine(Marker + " " + one);

        var path = Environment.GetEnvironmentVariable("SANF_DIAG_FILE");
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            File.AppendAllText(path, Marker + " " + one + Environment.NewLine);
        }
        catch (IOException)
        {
            // A diagnostic that cannot be written is not worth failing a test over; the console line is already out.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    /// <summary>One line, whatever the caller pasted in: newlines and runs of spaces become single spaces.</summary>
    internal static string Collapse(string value)
    {
        var builder = new StringBuilder(value.Length);
        var spaced = false;
        foreach (var character in value)
        {
            if (char.IsWhiteSpace(character))
            {
                spaced = true;
                continue;
            }

            if (spaced && builder.Length > 0)
            {
                builder.Append(' ');
            }

            spaced = false;
            builder.Append(character);
        }

        return builder.ToString();
    }
}
