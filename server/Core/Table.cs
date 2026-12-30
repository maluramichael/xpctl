using System;
using System.Collections.Generic;
using System.Text;

namespace XpServer
{
    public class Column
    {
        public string Title;
        public int Width;       // 0 = a part of what is left, as large as Share says
        public int Share = 1;
        public bool Right;
        public bool Button;     // the text is a button of the row
    }

    public class Column<T> : Column
    {
        public Func<T, string> Text;
        public Comparison<T> Order;     // null = by the text
        public bool Down;               // the first click starts with the largest
    }

    /// <summary>Rows of a list without a window: filter, order, jump by letters, texts for the clipboard. Tested by server/tests/tables.</summary>
    public class Table<T> where T : class
    {
        public readonly List<Column<T>> Columns;
        public List<T> All = new List<T>(), Rows = new List<T>();
        /// <summary>null = all.</summary>
        public Predicate<T> Only;
        public int SortBy;
        public bool Down;
        /// <summary>The column that typed letters look into.</summary>
        public int NameColumn;

        public Table(params Column<T>[] columns) { Columns = new List<Column<T>>(columns); }

        public string Cell(T row, int column) { return Columns[column].Text(row) ?? ""; }

        /// <summary>A click on a column header: other column, or the other direction.</summary>
        public void SortClick(int column)
        {
            if (Columns[column].Button) return;
            if (column == SortBy) Down = !Down;
            else { SortBy = column; Down = Columns[column].Down; }
        }

        public void Build()
        {
            var at = new Dictionary<T, int>();
            var keys = new Dictionary<T, string>();
            var rows = new List<T>();
            var col = Columns[SortBy];
            for (int i = 0; i < All.Count; i++)
            {
                var r = All[i];
                if (Only != null && !Only(r)) continue;
                at[r] = i;
                if (col.Order == null) keys[r] = Cell(r, SortBy);
                rows.Add(r);
            }
            rows.Sort((a, b) =>
            {
                int c;
                if (col.Order != null) c = col.Order(a, b);
                else if ((keys[a].Length == 0) != (keys[b].Length == 0)) return keys[a].Length == 0 ? 1 : -1;     // rows without a value always last
                else c = string.Compare(keys[a], keys[b], StringComparison.CurrentCultureIgnoreCase);
                if (Down) c = -c;
                return c != 0 ? c : at[a].CompareTo(at[b]);     // same value: as it came
            });
            Rows = rows;
        }

        /// <summary>First row from start on, then from the top, whose name begins with the text. -1 = none.</summary>
        public int Find(string text, int start)
        {
            if (string.IsNullOrEmpty(text)) return -1;
            if (start < 0 || start >= Rows.Count) start = 0;
            for (int i = 0; i < Rows.Count; i++)
            {
                int k = (start + i) % Rows.Count;
                if (Cell(Rows[k], NameColumn).StartsWith(text, StringComparison.CurrentCultureIgnoreCase)) return k;
            }
            return -1;
        }

        /// <summary>For the clipboard: one line per row, columns apart by tabs.</summary>
        public string Copy(IEnumerable<T> rows)
        {
            var sb = new StringBuilder();
            foreach (var r in rows)
            {
                if (sb.Length > 0) sb.Append("\r\n");
                bool first = true;
                for (int c = 0; c < Columns.Count; c++)
                {
                    if (Columns[c].Button) continue;
                    if (!first) sb.Append('\t');
                    first = false;
                    sb.Append(Cell(r, c).Replace('\t', ' ').Replace("\r", "").Replace('\n', ' '));
                }
            }
            return sb.ToString();
        }
    }
}
