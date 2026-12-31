namespace GameOfLife3D.NET.Engine;

public sealed class PatternLoader
{
    private readonly Dictionary<string, PatternInfo> _builtIn = new();

    public PatternLoader()
    {
        InitializeBuiltInPatterns();
    }

    private void InitializeBuiltInPatterns()
    {
        _builtIn["r-pentomino"] = new PatternInfo("R-pentomino",
            "A methuselah that evolves for 1103 generations",
            new bool[,]
            {
                { false, true, true },
                { true, true, false },
                { false, true, false },
            });

        _builtIn["glider"] = new PatternInfo("Glider",
            "A simple spaceship that travels diagonally",
            new bool[,]
            {
                { false, true, false },
                { false, false, true },
                { true, true, true },
            });

        _builtIn["blinker"] = new PatternInfo("Blinker",
            "A simple oscillator with period 2",
            new bool[,]
            {
                { true, true, true },
            });

        _builtIn["pulsar"] = new PatternInfo("Pulsar",
            "A period 3 oscillator",
            new bool[,]
            {
                { false, false, true, true, true, false, false, false, true, true, true, false, false },
                { false, false, false, false, false, false, false, false, false, false, false, false, false },
                { true, false, false, false, false, true, false, true, false, false, false, false, true },
                { true, false, false, false, false, true, false, true, false, false, false, false, true },
                { true, false, false, false, false, true, false, true, false, false, false, false, true },
                { false, false, true, true, true, false, false, false, true, true, true, false, false },
                { false, false, false, false, false, false, false, false, false, false, false, false, false },
                { false, false, true, true, true, false, false, false, true, true, true, false, false },
                { true, false, false, false, false, true, false, true, false, false, false, false, true },
                { true, false, false, false, false, true, false, true, false, false, false, false, true },
                { true, false, false, false, false, true, false, true, false, false, false, false, true },
                { false, false, false, false, false, false, false, false, false, false, false, false, false },
                { false, false, true, true, true, false, false, false, true, true, true, false, false },
            });

        _builtIn["glider-gun"] = new PatternInfo("Gosper Glider Gun",
            "The first known finite pattern with unbounded growth",
            new bool[,]
            {
                { false, false, false, false, false, false, false, false, false, false, false, false, false, false, false, false, false, false, false, false, false, false, false, false, true, false, false, false, false, false, false, false, false, false, false, false },
                { false, false, false, false, false, false, false, false, false, false, false, false, false, false, false, false, false, false, false, false, false, false, true, false, true, false, false, false, false, false, false, false, false, false, false, false },
                { false, false, false, false, false, false, false, false, false, false, false, false, true, true, false, false, false, false, false, false, true, true, false, false, false, false, false, false, false, false, false, false, false, false, true, true },
                { false, false, false, false, false, false, false, false, false, false, false, true, false, false, false, true, false, false, false, false, true, true, false, false, false, false, false, false, false, false, false, false, false, false, true, true },
                { true, true, false, false, false, false, false, false, false, false, true, false, false, false, false, false, true, false, false, false, true, true, false, false, false, false, false, false, false, false, false, false, false, false, false, false },
                { true, true, false, false, false, false, false, false, false, false, true, false, false, false, true, false, true, true, false, false, false, false, true, false, true, false, false, false, false, false, false, false, false, false, false, false },
                { false, false, false, false, false, false, false, false, false, false, true, false, false, false, false, false, true, false, false, false, false, false, false, false, true, false, false, false, false, false, false, false, false, false, false, false },
                { false, false, false, false, false, false, false, false, false, false, false, true, false, false, false, true, false, false, false, false, false, false, false, false, false, false, false, false, false, false, false, false, false, false, false, false },
                { false, false, false, false, false, false, false, false, false, false, false, false, true, true, false, false, false, false, false, false, false, false, false, false, false, false, false, false, false, false, false, false, false, false, false, false },
            },
            "Bill Gosper");

        _builtIn["lwss"] = new PatternInfo("LWSS",
            "A lightweight spaceship that travels horizontally",
            new bool[,]
            {
                { false, true, false, false, true },
                { true, false, false, false, false },
                { true, false, false, false, true },
                { true, true, true, true, false },
            });

        _builtIn["pentadecathlon"] = new PatternInfo("Pentadecathlon",
            "A period 15 oscillator that appears to breathe",
            new bool[,]
            {
                { true, true, true, true, true, true, true, true, true, true },
            });

        _builtIn["acorn"] = new PatternInfo("Acorn",
            "A methuselah that takes 5206 generations to stabilize",
            new bool[,]
            {
                { false, true, false, false, false, false, false },
                { false, false, false, true, false, false, false },
                { true, true, false, false, true, true, true },
            });

        _builtIn["diehard"] = new PatternInfo("Diehard",
            "A methuselah that vanishes after 130 generations",
            new bool[,]
            {
                { false, false, false, false, false, false, true, false },
                { true, true, false, false, false, false, false, false },
                { false, true, false, false, false, true, true, true },
            });

        _builtIn["koks-galaxy"] = new PatternInfo("Kok's Galaxy",
            "A period 8 oscillator with rotating spiral arms",
            new bool[,]
            {
                { true, true, false, true, true, true, true, true, true },
                { true, true, false, true, true, true, true, true, true },
                { true, true, false, false, false, false, false, false, false },
                { true, true, false, false, false, false, false, true, true },
                { false, false, false, false, false, false, false, false, false },
                { true, true, false, false, false, false, false, true, true },
                { false, false, false, false, false, false, false, true, true },
                { true, true, true, true, true, true, false, true, true },
                { true, true, true, true, true, true, false, true, true },
            });

        _builtIn["thunderbird"] = new PatternInfo("Thunderbird",
            "A symmetric methuselah that stabilizes after 243 generations",
            new bool[,]
            {
                { true, true, true },
                { false, false, false },
                { false, true, false },
                { false, true, false },
                { false, true, false },
            });

        _builtIn["figure-eight"] = new PatternInfo("Figure Eight",
            "A period 8 oscillator made of two offset blocks",
            new bool[,]
            {
                { true, true, true, false, false, false },
                { true, true, true, false, false, false },
                { true, true, true, false, false, false },
                { false, false, false, true, true, true },
                { false, false, false, true, true, true },
                { false, false, false, true, true, true },
            });
    }

    public bool[,]? GetBuiltInPattern(string name) =>
        _builtIn.TryGetValue(name, out var info) ? info.Pattern : null;

    public PatternInfo? GetBuiltInPatternInfo(string name) =>
        _builtIn.TryGetValue(name, out var info) ? info : null;

    public IReadOnlyList<PatternInfo> GetAllBuiltInPatterns() => [.. _builtIn.Values];

    public IReadOnlyDictionary<string, PatternInfo> GetBuiltInPatternMap() => _builtIn;

    public static bool[,] ParseRLE(string rleContent)
    {
        var result = ParseRLEWithHeader(rleContent);
        return result.Pattern;
    }

    /// <summary>
    /// Header information captured from an RLE file. All fields are best-effort
    /// and may be null when the source file omits the corresponding comment line.
    /// </summary>
    public sealed record RleHeader(
        int Width,
        int Height,
        string? Name,
        string? Author,
        string? Category,
        int? Period,
        string? Description,
        Rule? Rule);

    /// <summary>
    /// Parses an RLE file into a cell grid plus the metadata recovered from its
    /// header comments. Recognizes #N (name), #O (author), and #C (comment).
    /// Two special #C conventions are supported:
    ///   "#C category: X"  → categorizes the pattern (oscillators, spaceships, etc.)
    ///   "#C period: N"    → records the oscillator/spaceship period
    /// Any other #C lines are concatenated into the description.
    /// </summary>
    public static (bool[,] Pattern, RleHeader Header) ParseRLEWithHeader(string rleContent)
    {
        var lines = rleContent.Split('\n').Select(l => l.Trim()).ToList();

        int width = 0, height = 0;
        string? name = null;
        string? author = null;
        string? category = null;
        int? period = null;
        Rule? rule = null;
        var descriptionLines = new List<string>();

        foreach (var line in lines)
        {
            if (line.StartsWith("#N ", StringComparison.Ordinal) || line == "#N")
            {
                name = line.Length > 3 ? line[3..].Trim() : null;
            }
            else if (line.StartsWith("#O ", StringComparison.Ordinal) || line == "#O")
            {
                author = line.Length > 3 ? line[3..].Trim() : null;
            }
            else if (line.StartsWith("#C ", StringComparison.Ordinal) || line == "#C")
            {
                string content = line.Length > 3 ? line[3..].Trim() : "";
                if (content.StartsWith("category:", StringComparison.OrdinalIgnoreCase))
                {
                    category = content["category:".Length..].Trim().ToLowerInvariant();
                }
                else if (content.StartsWith("period:", StringComparison.OrdinalIgnoreCase))
                {
                    if (int.TryParse(content["period:".Length..].Trim(), out int p))
                        period = p;
                }
                else if (!string.IsNullOrEmpty(content))
                {
                    descriptionLines.Add(content);
                }
            }
            else if (line.StartsWith("x ", StringComparison.OrdinalIgnoreCase)
                  || line.StartsWith("x=", StringComparison.OrdinalIgnoreCase))
            {
                var match = System.Text.RegularExpressions.Regex.Match(line,
                    @"x\s*=\s*(\d+),\s*y\s*=\s*(\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (match.Success)
                {
                    width = int.Parse(match.Groups[1].Value);
                    height = int.Parse(match.Groups[2].Value);
                }
                rule = ParseRule(line);
                break;
            }
        }

        if (width == 0 || height == 0)
            throw new FormatException("Invalid RLE format: missing dimensions");

        var rleData = string.Concat(lines.Where(l =>
            !l.StartsWith('#') &&
            !l.StartsWith("x ", StringComparison.OrdinalIgnoreCase) &&
            !l.StartsWith("x=", StringComparison.OrdinalIgnoreCase) &&
            l.Length > 0));

        var pattern = new bool[height, width];
        int x = 0, y = 0;
        string countStr = "";

        foreach (char c in rleData)
        {
            if (c >= '0' && c <= '9')
            {
                countStr += c;
                continue;
            }

            int repeat = countStr.Length == 0 ? 1 : int.Parse(countStr);
            countStr = "";

            switch (c)
            {
                case 'b':
                    x += repeat;
                    break;
                case 'o':
                    for (int j = 0; j < repeat; j++)
                    {
                        if (x < width && y < height)
                            pattern[y, x] = true;
                        x++;
                    }
                    break;
                case '$':
                    y += repeat;
                    x = 0;
                    break;
                case '!':
                    goto done;
            }
        }

        done:
        string? description = descriptionLines.Count > 0 ? string.Join(" ", descriptionLines) : null;
        return (pattern, new RleHeader(width, height, name, author, category, period, description, rule));
    }

    /// <summary>
    /// Reads the rule from an RLE "x = …" header line, in B/S ("B36/S23") or
    /// S/B ("23/36") notation. Returns null if it is absent or isn't a plain
    /// totalistic rule, in which case the caller keeps the current one.
    /// </summary>
    private static Rule? ParseRule(string headerLine)
    {
        const System.Text.RegularExpressions.RegexOptions options = System.Text.RegularExpressions.RegexOptions.IgnoreCase;
        // An optional ":T100,100"-style suffix describes a bounded grid.
        var bs = System.Text.RegularExpressions.Regex.Match(headerLine, @"rule\s*=\s*B([0-8]*)/?S([0-8]*)\s*(?::.*)?$", options);
        var sb = System.Text.RegularExpressions.Regex.Match(headerLine, @"rule\s*=\s*([0-8]*)/([0-8]*)\s*(?::.*)?$", options);

        string birth, survival;
        if (bs.Success) (birth, survival) = (bs.Groups[1].Value, bs.Groups[2].Value);
        else if (sb.Success) (birth, survival) = (sb.Groups[2].Value, sb.Groups[1].Value);
        else return null;

        static int[] Digits(string s) => [.. s.Select(c => c - '0').Distinct()];
        return new Rule($"B{birth}/S{survival}", Digits(birth), Digits(survival));
    }

    /// <summary>
    /// Parses only the header of an RLE file without decoding the cell grid.
    /// Used by PatternLibrary to build the index cheaply at startup.
    /// </summary>
    public static RleHeader ParseRleHeaderOnly(string rleContent)
    {
        var lines = rleContent.Split('\n').Select(l => l.Trim()).ToList();

        int width = 0, height = 0;
        string? name = null;
        string? author = null;
        string? category = null;
        int? period = null;
        Rule? rule = null;
        var descriptionLines = new List<string>();

        foreach (var line in lines)
        {
            if (line.StartsWith("#N ", StringComparison.Ordinal))
            {
                name = line[3..].Trim();
            }
            else if (line.StartsWith("#O ", StringComparison.Ordinal))
            {
                author = line[3..].Trim();
            }
            else if (line.StartsWith("#C ", StringComparison.Ordinal))
            {
                string content = line[3..].Trim();
                if (content.StartsWith("category:", StringComparison.OrdinalIgnoreCase))
                    category = content["category:".Length..].Trim().ToLowerInvariant();
                else if (content.StartsWith("period:", StringComparison.OrdinalIgnoreCase))
                {
                    if (int.TryParse(content["period:".Length..].Trim(), out int p))
                        period = p;
                }
                else if (!string.IsNullOrEmpty(content))
                    descriptionLines.Add(content);
            }
            else if (line.StartsWith("x ", StringComparison.OrdinalIgnoreCase)
                  || line.StartsWith("x=", StringComparison.OrdinalIgnoreCase))
            {
                var match = System.Text.RegularExpressions.Regex.Match(line,
                    @"x\s*=\s*(\d+),\s*y\s*=\s*(\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (match.Success)
                {
                    width = int.Parse(match.Groups[1].Value);
                    height = int.Parse(match.Groups[2].Value);
                }
                rule = ParseRule(line);
                break;
            }
        }

        string? description = descriptionLines.Count > 0 ? string.Join(" ", descriptionLines) : null;
        return new RleHeader(width, height, name, author, category, period, description, rule);
    }

    public static string ExportRLE(bool[,] grid, string ruleString)
    {
        int rows = grid.GetLength(0);
        int cols = grid.GetLength(1);

        // Find bounding box of live cells
        int minRow = rows, maxRow = -1, minCol = cols, maxCol = -1;
        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < cols; c++)
            {
                if (grid[r, c])
                {
                    if (r < minRow) minRow = r;
                    if (r > maxRow) maxRow = r;
                    if (c < minCol) minCol = c;
                    if (c > maxCol) maxCol = c;
                }
            }
        }

        // No live cells — produce minimal valid RLE
        if (maxRow < 0)
            return $"#C Exported from GameOfLife3D.NET\nx = 0, y = 0, rule = {ruleString}\n!\n";

        int width = maxCol - minCol + 1;
        int height = maxRow - minRow + 1;

        var sb = new System.Text.StringBuilder();
        sb.AppendLine("#C Exported from GameOfLife3D.NET");
        sb.AppendLine($"x = {width}, y = {height}, rule = {ruleString}");

        // Encode pattern data with run-length encoding
        var line = new System.Text.StringBuilder();
        int pendingNewlines = 0;

        for (int r = minRow; r <= maxRow; r++)
        {
            // Flush pending empty rows as counted $
            if (pendingNewlines > 0)
            {
                AppendRun(line, '$', pendingNewlines, sb);
                pendingNewlines = 0;
            }

            // Run-length encode this row within the bounding box columns
            int c = minCol;
            while (c <= maxCol)
            {
                bool state = grid[r, c];
                int count = 0;
                while (c <= maxCol && grid[r, c] == state)
                {
                    count++;
                    c++;
                }

                // Skip trailing dead cells at end of row
                if (!state && c > maxCol)
                    break;

                AppendRun(line, state ? 'o' : 'b', count, sb);
            }

            // End of row (except last row, which ends with !)
            if (r < maxRow)
                pendingNewlines = 1;
        }

        // Flush remaining line content and terminate
        if (line.Length > 0)
            sb.Append(line);
        sb.AppendLine("!");

        return sb.ToString();
    }

    private static void AppendRun(System.Text.StringBuilder line, char tag, int count, System.Text.StringBuilder output)
    {
        string token = count > 1 ? $"{count}{tag}" : $"{tag}";

        // Wrap lines at 70 characters
        if (line.Length + token.Length > 70)
        {
            output.AppendLine(line.ToString());
            line.Clear();
        }

        line.Append(token);
    }

    public static bool ValidatePattern(bool[,]? pattern)
    {
        return pattern != null && pattern.GetLength(0) > 0 && pattern.GetLength(1) > 0;
    }
}
