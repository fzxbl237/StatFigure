namespace StatFigure.Core.Xpt;

/// <summary>An in-memory XPORT member: metadata plus column-oriented data.</summary>
public sealed class XptTable
{
    private readonly Dictionary<string, XptColumn> _columnsByName;

    internal XptTable(
        string name,
        string label,
        string library,
        string created,
        string modified,
        IReadOnlyList<XptVariable> variables,
        IReadOnlyList<XptColumn> columns,
        int rowCount)
    {
        Name = name;
        Label = label;
        Library = library;
        Created = created;
        Modified = modified;
        Variables = variables;
        Columns = columns;
        RowCount = rowCount;
        _columnsByName = new Dictionary<string, XptColumn>(StringComparer.OrdinalIgnoreCase);
        foreach (var column in columns)
        {
            _columnsByName[column.Variable.Name] = column;
        }
    }

    /// <summary>Member (dataset) name, for example <c>ADTTE</c>.</summary>
    public string Name { get; }

    /// <summary>Dataset label stored in the member descriptor.</summary>
    public string Label { get; }

    /// <summary>Library name stored in the library header.</summary>
    public string Library { get; }

    /// <summary>Creation timestamp text as written by SAS.</summary>
    public string Created { get; }

    /// <summary>Last modification timestamp text as written by SAS.</summary>
    public string Modified { get; }

    public IReadOnlyList<XptVariable> Variables { get; }

    public IReadOnlyList<XptColumn> Columns { get; }

    public int RowCount { get; }

    /// <summary>Finds a column by name (case-insensitive), or <see langword="null"/>.</summary>
    public XptColumn? FindColumn(string name)
        => _columnsByName.TryGetValue(name, out var column) ? column : null;

    /// <summary>True when every named column exists (case-insensitive).</summary>
    public bool HasColumns(params string[] names)
    {
        foreach (var name in names)
        {
            if (!_columnsByName.ContainsKey(name))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Returns the names from <paramref name="names"/> that are missing from this table.</summary>
    public IReadOnlyList<string> MissingColumns(IEnumerable<string> names)
    {
        var missing = new List<string>();
        foreach (var name in names)
        {
            if (!_columnsByName.ContainsKey(name))
            {
                missing.Add(name);
            }
        }

        return missing;
    }

    /// <summary>
    /// Creates a new table with the same metadata and columns but only the rows at <paramref name="rows"/>
    /// (in the given order). Used by cohort filtering to rebuild charts on a filtered population.
    /// </summary>
    public XptTable SelectRows(IReadOnlyList<int> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        var columns = new XptColumn[Columns.Count];
        for (var i = 0; i < columns.Length; i++)
        {
            columns[i] = Columns[i].SelectRows(rows);
        }

        return new XptTable(Name, Label, Library, Created, Modified, Variables, columns, rows.Count);
    }
}
