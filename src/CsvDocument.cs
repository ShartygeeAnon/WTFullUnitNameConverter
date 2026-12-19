using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace WTFullUnitNameConverter
{
    // Keep source ranges so even unusual rows can pass through without serialization.
    internal sealed class CsvDocument
    {
        internal static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        internal readonly string Text;
        internal readonly List<Field[]> Rows = new List<Field[]>();
        internal readonly List<int> Languages = new List<int>();

        internal readonly struct Field
        {
            internal readonly int Start, Length;
            internal readonly string Value;

            internal Field(string text, int start, int end, bool quoted)
            {
                Start = start;
                Length = end - start;
                Value = quoted
                    ? text.Substring(start + 1, Length - 2).Replace("\"\"", "\"")
                    : text.Substring(start, Length);
            }
        }

        internal CsvDocument(byte[] bytes)
        {
            // Decoding the BOM as U+FEFF keeps it in the source, outside the first field.
            Text = Utf8.GetString(bytes);
            int i = Text.Length > 0 && Text[0] == '\uFEFF' ? 1 : 0;
            var fields = new List<Field>();
            while (i < Text.Length)
            {
                fields.Clear();
                while (true)
                {
                    int start = i;
                    bool quoted = i < Text.Length && Text[i] == '"';
                    if (quoted)
                    {
                        i++;
                        while (true)
                        {
                            int close = Text.IndexOf('"', i);
                            if (close < 0)
                                throw Error("Unterminated quoted field");
                            i = close + 1;
                            if (i == Text.Length || Text[i] != '"') break;
                            i++; // Doubled quote inside the field.
                        }
                        if (i < Text.Length && !Separator(Text[i]))
                            throw Error("Unexpected text after a closing quote");
                    }
                    else
                    {
                        // Editor notes sometimes include literal quotes mid-line.
                        while (i < Text.Length && !Separator(Text[i])) i++;
                    }
                    fields.Add(new Field(Text, start, i, quoted));
                    if (i == Text.Length || Text[i] != ';') break;
                    i++;
                }
                Rows.Add(fields.ToArray());
                if (i < Text.Length && Text[i++] == '\r' && i < Text.Length && Text[i] == '\n')
                    i++;
            }

            if (Rows.Count == 0 || !IsId(Rows[0][0].Value))
                throw new InvalidDataException("Expected a War Thunder ID header and semicolon-separated languages.");

            for (int col = 1; col < Rows[0].Length; col++)
            {
                string name = Rows[0][col].Value.Trim();
                if (name.Length <= 2 || name[0] != '<' || name[name.Length - 1] != '>') continue;
                string label = name.Substring(1, name.Length - 2).Split('|')[0];
                if (label.Length == 0 || label.Equals("Comments", StringComparison.OrdinalIgnoreCase)
                    || label.Equals("max_chars", StringComparison.OrdinalIgnoreCase)) continue;
                Languages.Add(col);
            }
            if (Languages.Count == 0)
                throw new InvalidDataException("No localization columns such as <English> found.");
        }

        private static bool IsId(string id) =>
            id == "<ID>" || (id.StartsWith("<ID|", StringComparison.Ordinal) && id.EndsWith(">", StringComparison.Ordinal));

        private static bool Separator(char c) => c == ';' || c == '\r' || c == '\n';

        private InvalidDataException Error(string reason) =>
            new InvalidDataException($"{reason} in CSV record {Rows.Count + 1}.");
    }
}
