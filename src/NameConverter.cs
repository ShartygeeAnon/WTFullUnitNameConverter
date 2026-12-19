using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace WTFullUnitNameConverter
{
    internal sealed class Change
    {
        internal string File, Id, Language, Before, After;
        internal CsvDocument.Field Source, Target;
    }

    internal sealed class Conversion
    {
        internal readonly List<Change> Changes = new List<Change>();
        internal byte[] Output;
    }

    internal static class NameConverter
    {
        // Each group belongs to one document. Another mod file may redefine the
        // same ID in a different language or provide its own display name.
        private sealed class Group
        {
            internal CsvDocument.Field[] Plain, Zero, One, Two, Shop;
            internal bool HasThird;
            internal bool HasNumberedTarget => One != null || Two != null;
            internal bool Triplet => Zero != null && One != null && Two != null;

            internal void Add(string suffix, CsvDocument.Field[] row)
            {
                switch (suffix)
                {
                    case "_0": Zero ??= row; break;
                    case "_1": One ??= row; break;
                    case "_2": Two ??= row; break;
                    case "_3": HasThird = true; break;
                    case "_shop": Shop ??= row; break;
                    default: Plain ??= row; break;
                }
            }
        }

        // A shop name with a distance variant is distinctive even without _0.
        // For shopless AI tables, require triplets to dominate the table. UI
        // enumerations (radar bands, damage messages, decals) also have _3.
        private static bool IsUnitTable(IEnumerable<Group> groups, int idCount)
        {
            int triplets = 0;
            foreach (var group in groups)
            {
                if (group.Shop != null && group.HasNumberedTarget) return true;
                if (group.Triplet && !group.HasThird) triplets++;
            }
            return triplets > 0 && triplets * 3 >= idCount / 2.0;
        }

        // Null means that an automatic scan found no unit table.
        internal static Conversion Analyze(byte[] bytes, bool discover)
        {
            var csv = new CsvDocument(bytes);
            var groups = new Dictionary<string, Group>(StringComparer.Ordinal);
            int ids = 0;
            for (int i = 1; i < csv.Rows.Count; i++)
            {
                var row = csv.Rows[i];
                string id = row[0].Value;
                if (id.Length == 0 || id.StartsWith("--", StringComparison.Ordinal)) continue;
                ids++;
                int split = id.LastIndexOf('_');
                string suffix = split > 0 ? id.Substring(split) : "";
                bool variant = suffix == "_shop" || suffix == "_0" || suffix == "_1" || suffix == "_2";
                string key = variant ? id.Substring(0, split) : id;
                if (!groups.TryGetValue(key, out var group)) groups.Add(key, group = new Group());
                group.Add(variant ? suffix : "", row);
                // _3 may itself be a valid plain ID. Only use it as evidence
                // of a longer numbered series when detecting unrelated data.
                if (suffix == "_3")
                {
                    string parent = id.Substring(0, split);
                    if (!groups.TryGetValue(parent, out var series)) groups.Add(parent, series = new Group());
                    series.Add(suffix, row);
                }
            }
            if (discover && !IsUnitTable(groups.Values, ids)) return null;

            var result = new Conversion();
            int pairs = 0;
            void Copy(CsvDocument.Field[] source, CsvDocument.Field[] target)
            {
                if (target == null) return;
                pairs++;
                foreach (int col in csv.Languages)
                {
                    if (col >= source.Length && col >= target.Length) continue;
                    if (col >= source.Length || col >= target.Length)
                        throw new InvalidDataException($"Missing language field for {source[0].Value} or {target[0].Value}.");
                    if (source[col].Value == target[col].Value) continue;
                    result.Changes.Add(new Change {
                        Id = target[0].Value, Language = csv.Rows[0][col].Value.Trim('<', '>'),
                        Before = target[col].Value, After = source[col].Value,
                        Source = source[col], Target = target[col]
                    });
                }
            }

            foreach (var group in groups.Values)
            {
                if (group.Shop != null)
                {
                    Copy(group.Shop, group.Plain);
                    Copy(group.Shop, group.One);
                    Copy(group.Shop, group.Two);
                }
                else if (discover && group.HasThird) continue;
                else if (group.Plain != null && (group.Triplet || group.Zero == null))
                {
                    Copy(group.Plain, group.One);
                    Copy(group.Plain, group.Two);
                }
                else if (group.Triplet) Copy(group.One, group.Two);
            }
            if (pairs == 0) throw new InvalidDataException("No matching unit name variants found.");
            if (result.Changes.Count == 0)
            {
                result.Output = bytes;
                return result;
            }

            // Copy complete raw source fields, including their original quoting.
            result.Changes.Sort((a, b) => a.Target.Start.CompareTo(b.Target.Start));
            var output = new StringBuilder(csv.Text.Length);
            int next = 0;
            foreach (var edit in result.Changes)
            {
                output.Append(csv.Text, next, edit.Target.Start - next);
                output.Append(csv.Text, edit.Source.Start, edit.Source.Length);
                next = edit.Target.Start + edit.Target.Length;
            }
            output.Append(csv.Text, next, csv.Text.Length - next);
            result.Output = CsvDocument.Utf8.GetBytes(output.ToString());
            return result;
        }
    }
}
