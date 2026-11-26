using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Saga.UI
{
    // what the credits roll says; the game owns the asset, so Saga never needs to know any names
    [CreateAssetMenu(menuName = "Saga/UI/Credits", fileName = "Credits")]
    public class Credits : ScriptableObject
    {
        [Serializable]
        public struct Section
        {
            public string heading;
            public string[] names;
        }

        [Tooltip("A sheet saved from Excel as CSV UTF-8: a header row, then columns Section, Name. A blank Section continues the one above. Replaces the list below when set.")]
        [SerializeField] TextAsset source;
        [SerializeField] Section[] sections = Array.Empty<Section>();

        // parsed on every read: a few hundred rows is well under a millisecond, and the roll can't go stale against the file
        public IReadOnlyList<Section> Sections => source != null ? Parse(source.text) : sections;

        static Section[] Parse(string csv)
        {
            var parsed = new List<Section>();
            var names = new List<string>();
            string heading = null;
            bool isHeaderRow = true;

            foreach (var row in ReadRows(csv))
            {
                if (isHeaderRow)
                {
                    isHeaderRow = false;
                    continue;
                }
                string sectionCell = Cell(row, 0);
                string name = Cell(row, 1);
                if (sectionCell.Length > 0)
                {
                    FinishSection();
                    heading = sectionCell;
                }
                // blank lines, and a heading row with no one on it yet
                if (name.Length == 0) continue;
                names.Add(name);
            }
            FinishSection();
            return parsed.ToArray();

            void FinishSection()
            {
                if (heading == null && names.Count == 0) return;
                parsed.Add(new Section { heading = heading, names = names.ToArray() });
                names.Clear();
            }
        }

        static string Cell(List<string> row, int column) => column < row.Count ? row[column].Trim() : string.Empty;

        // character by character, because splitting on commas would cut "Smith, Jr." in two
        static IEnumerable<List<string>> ReadRows(string csv)
        {
            var row = new List<string>();
            var cell = new StringBuilder();
            bool quoted = false;
            // Excel's CSV UTF-8 starts with a byte-order mark, which would otherwise become part of the first header cell
            int start = csv.Length > 0 && csv[0] == '﻿' ? 1 : 0;

            for (int i = start; i < csv.Length; i++)
            {
                char character = csv[i];
                if (quoted)
                {
                    // inside quotes, commas and line breaks are text; only a quote can end the cell
                    if (character != '"') cell.Append(character);
                    // a doubled quote inside a quoted cell is one literal quote
                    else if (i + 1 < csv.Length && csv[i + 1] == '"')
                    {
                        cell.Append('"');
                        i++;
                    }
                    else quoted = false;
                }
                else if (character == '"') quoted = true;
                else if (character == ',')
                {
                    row.Add(cell.ToString());
                    cell.Clear();
                }
                else if (character == '\n' || character == '\r')
                {
                    // Windows ends lines with \r\n; that's one break, not an empty row between two
                    if (character == '\r' && i + 1 < csv.Length && csv[i + 1] == '\n') i++;
                    row.Add(cell.ToString());
                    cell.Clear();
                    yield return row;
                    row = new List<string>();
                }
                else cell.Append(character);
            }

            // the last line often has no trailing line break
            if (cell.Length > 0 || row.Count > 0)
            {
                row.Add(cell.ToString());
                yield return row;
            }
        }
    }
}
