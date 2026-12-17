using StatFigure.Core.Xpt;
using Xunit;

namespace StatFigure.Core.Tests;

public class CohortFilterTests
{
    private static XptTable Primary() => TestTables.Create(
        "ADTTE",
        ("USUBJID", false, ["S1", "S1", "S2", "S2", "S3", "S3"]),
        ("PARAMCD", false, ["OS", "PFS", "OS", "PFS", "OS", "PFS"]),
        ("AVAL", true, [10d, 5d, 20d, 8d, 30d, 12d]),
        ("CNSR", true, [0d, 1d, 0d, 1d, 1d, 1d]),
        ("TRTP", false, ["A", "A", "B", "B", "A", "A"]),
        ("SEX", false, ["F", "F", "M", "M", "F", "F"]));

    private static XptTable Adsl() => TestTables.Create(
        "ADSL",
        ("USUBJID", false, ["S1", "S2", "S3"]),
        ("AGE", true, [45d, 62d, 70d]),
        ("SEX", false, ["F", "M", "F"]));

    private static List<string> ColumnValues(XptTable table, string column)
    {
        var col = table.FindColumn(column)!;
        var values = new List<string>();
        for (var row = 0; row < table.RowCount; row++)
        {
            values.Add(col.GetString(row) ?? string.Empty);
        }

        return values;
    }

    [Fact]
    public void SelectRows_CopiesMetadataAndSelectedValues()
    {
        var subset = Primary().SelectRows([4, 0]);

        Assert.Equal("ADTTE", subset.Name);
        Assert.Equal("ADTTE", subset.Label);
        Assert.Equal("TEST", subset.Library);
        Assert.Equal(2, subset.RowCount);
        Assert.Equal(6, subset.Variables.Count);
        Assert.Equal(["S3", "S1"], ColumnValues(subset, "USUBJID"));
        Assert.Equal(["OS", "OS"], ColumnValues(subset, "PARAMCD"));
        Assert.Equal(30d, subset.FindColumn("AVAL")!.GetNumber(0));
        Assert.Equal(10d, subset.FindColumn("AVAL")!.GetNumber(1));
        Assert.Equal("A", subset.FindColumn("TRTP")!.GetString(1));
    }

    [Fact]
    public void Apply_TextIn_FiltersEveryTableBySubject()
    {
        var primary = Primary();
        var adsl = Adsl();
        var filter = new CohortFilter().Add(CohortCondition.IsIn("SEX", ["F"]));

        var selection = filter.Apply([primary, adsl]);

        Assert.True(selection.IsFiltered);
        Assert.Equal(6, selection.TotalRows);
        Assert.Equal(4, selection.MatchedRows);
        Assert.Equal(3, selection.TotalSubjects);
        Assert.Equal(2, selection.MatchedSubjects);
        Assert.Equal(4, selection.Tables[0]!.RowCount);
        Assert.Equal(["S1", "S1", "S3", "S3"], ColumnValues(selection.Tables[0]!, "USUBJID"));
        Assert.Equal(2, selection.Tables[1]!.RowCount);
        Assert.Equal(["S1", "S3"], ColumnValues(selection.Tables[1]!, "USUBJID"));
    }

    [Fact]
    public void Apply_NumericBetween_OnAdslColumn_FiltersPrimaryBySubject()
    {
        var primary = Primary();
        var adsl = Adsl();
        var filter = new CohortFilter().Add(CohortCondition.Range("AGE", "60", "75"));

        var selection = filter.Apply([primary, adsl]);

        Assert.True(selection.IsFiltered);
        Assert.Equal(4, selection.MatchedRows);
        Assert.Equal(2, selection.MatchedSubjects);
        Assert.Equal(["S2", "S2", "S3", "S3"], ColumnValues(selection.Tables[0]!, "USUBJID"));
        Assert.Equal(2, selection.Tables[1]!.RowCount);
        Assert.Equal(["S2", "S3"], ColumnValues(selection.Tables[1]!, "USUBJID"));
    }

    [Fact]
    public void Apply_MultipleConditions_AreCombinedWithAnd()
    {
        var primary = Primary();
        var adsl = Adsl();
        var filter = new CohortFilter()
            .Add(CohortCondition.IsIn("TRTP", ["A"]))
            .Add(CohortCondition.Compare("AGE", FilterOperator.GreaterOrEqual, "60"));

        var selection = filter.Apply([primary, adsl]);

        Assert.Equal(2, selection.MatchedRows);
        Assert.Equal(1, selection.MatchedSubjects);
        Assert.Equal(["S3", "S3"], ColumnValues(selection.Tables[0]!, "USUBJID"));
        Assert.Equal(["S3"], ColumnValues(selection.Tables[1]!, "USUBJID"));
    }

    [Fact]
    public void Apply_UnresolvedCondition_IsIgnored()
    {
        var primary = Primary();
        var adsl = Adsl();
        var filter = new CohortFilter().Add(CohortCondition.Compare("NO_SUCH", FilterOperator.Equals, "x"));

        var selection = filter.Apply([primary, adsl]);

        Assert.False(selection.IsFiltered);
        Assert.Same(primary, selection.Tables[0]);
        Assert.Same(adsl, selection.Tables[1]);
        Assert.Equal(6, selection.MatchedRows);
        Assert.Equal(3, selection.MatchedSubjects);
    }

    [Fact]
    public void Apply_EmptyResult_ReportsZeroMatched()
    {
        var primary = Primary();
        var adsl = Adsl();
        var filter = new CohortFilter().Add(CohortCondition.Compare("AGE", FilterOperator.GreaterOrEqual, "100"));

        var selection = filter.Apply([primary, adsl]);

        Assert.True(selection.IsFiltered);
        Assert.Equal(0, selection.MatchedRows);
        Assert.Equal(0, selection.MatchedSubjects);
        Assert.Equal(0, selection.Tables[0]!.RowCount);
        Assert.Equal(0, selection.Tables[1]!.RowCount);
    }

    [Fact]
    public void Apply_TableWithoutUid_UsesDirectRowIndices()
    {
        var table = TestTables.Create(
            "T",
            ("GRP", false, ["A", "B", "A"]),
            ("VAL", true, [1d, 2d, 3d]));
        var filter = new CohortFilter().Add(CohortCondition.IsIn("GRP", ["A"]));

        var selection = filter.Apply([table]);

        Assert.True(selection.IsFiltered);
        Assert.Equal(2, selection.MatchedRows);
        Assert.Equal(2, selection.MatchedSubjects);
        Assert.Equal([1d, 3d], [selection.Tables[0]!.FindColumn("VAL")!.GetNumber(0)!.Value, selection.Tables[0]!.FindColumn("VAL")!.GetNumber(1)!.Value]);
    }

    [Fact]
    public void Matches_TextOperators()
    {
        var table = TestTables.Create(
            "T",
            ("TXT", false, ["Alpha", "beta", null, "Gamma"]));
        var column = table.FindColumn("TXT")!;

        bool Match(int row, CohortCondition condition) => CohortFilter.Matches(column, row, condition);

        Assert.True(Match(0, CohortCondition.Compare("TXT", FilterOperator.Contains, "ph")));
        Assert.False(Match(1, CohortCondition.Compare("TXT", FilterOperator.Contains, "ph")));
        Assert.True(Match(1, CohortCondition.Compare("TXT", FilterOperator.NotContains, "ph")));
        Assert.True(Match(3, CohortCondition.Compare("TXT", FilterOperator.NotContains, "ph")));
        Assert.False(Match(2, CohortCondition.Compare("TXT", FilterOperator.NotContains, "ph")));
        Assert.True(Match(0, CohortCondition.Compare("TXT", FilterOperator.Equals, "alpha")));
        Assert.False(Match(0, CohortCondition.Compare("TXT", FilterOperator.NotEquals, "Alpha")));
        Assert.True(Match(1, CohortCondition.Compare("TXT", FilterOperator.NotEquals, "Alpha")));
        Assert.False(Match(2, CohortCondition.Compare("TXT", FilterOperator.NotEquals, "Alpha")));
        Assert.True(Match(2, CohortCondition.IsBlank("TXT")));
        Assert.True(Match(0, CohortCondition.IsNotBlank("TXT")));
        Assert.False(Match(2, CohortCondition.IsNotBlank("TXT")));
        Assert.True(Match(0, CohortCondition.IsIn("TXT", ["ALPHA", "gamma"])));
        Assert.True(Match(3, CohortCondition.IsIn("TXT", ["ALPHA", "gamma"])));
        Assert.False(Match(1, CohortCondition.IsIn("TXT", ["ALPHA", "gamma"])));
        Assert.True(Match(1, CohortCondition.IsNotIn("TXT", ["ALPHA"])));
        Assert.False(Match(0, CohortCondition.IsNotIn("TXT", ["ALPHA"])));
    }

    [Fact]
    public void Matches_NumericOperators()
    {
        var table = TestTables.Create(
            "T",
            ("NUM", true, [10d, 20.5, null, 30d]));
        var column = table.FindColumn("NUM")!;

        bool Match(int row, CohortCondition condition) => CohortFilter.Matches(column, row, condition);

        Assert.True(Match(1, CohortCondition.Range("NUM", "15", "30")));
        Assert.True(Match(3, CohortCondition.Range("NUM", "15", "30")));
        Assert.False(Match(0, CohortCondition.Range("NUM", "15", "30")));
        Assert.False(Match(2, CohortCondition.Range("NUM", "15", "30")));
        // Bounds are inclusive and may be entered in either order.
        Assert.True(Match(3, CohortCondition.Range("NUM", "30", "20.5")));
        Assert.True(Match(1, CohortCondition.Compare("NUM", FilterOperator.GreaterOrEqual, "20.5")));
        Assert.False(Match(0, CohortCondition.Compare("NUM", FilterOperator.GreaterOrEqual, "20.5")));
        Assert.True(Match(1, CohortCondition.Compare("NUM", FilterOperator.Equals, "20.5")));
        Assert.True(Match(0, CohortCondition.Compare("NUM", FilterOperator.LessThan, "20.5")));
        Assert.True(Match(3, CohortCondition.Compare("NUM", FilterOperator.GreaterThan, "20.5")));
        Assert.True(Match(2, CohortCondition.IsBlank("NUM")));
        Assert.False(Match(0, CohortCondition.IsBlank("NUM")));
        Assert.True(Match(0, CohortCondition.IsNotBlank("NUM")));
        Assert.True(Match(1, CohortCondition.IsIn("NUM", ["20.5", "30"])));
        Assert.True(Match(3, CohortCondition.IsIn("NUM", ["20.5", "30"])));
        Assert.False(Match(0, CohortCondition.IsIn("NUM", ["20.5", "30"])));
        Assert.True(Match(1, CohortCondition.Compare("NUM", FilterOperator.Contains, "20")));
        Assert.False(Match(0, CohortCondition.Compare("NUM", FilterOperator.Contains, "20")));
    }

    [Fact]
    public void Evaluate_ReturnsMatchingRowIndicesForConditionsPresentInTable()
    {
        var table = Primary();
        var filter = new CohortFilter()
            .Add(CohortCondition.IsIn("TRTP", ["A"]))
            .Add(CohortCondition.Compare("AGE", FilterOperator.GreaterOrEqual, "60"));

        // AGE is not in the primary table, so only TRTP restricts the evaluated rows.
        Assert.Equal([0, 1, 4, 5], filter.Evaluate(table));
    }

    [Fact]
    public void CohortColumns_ListColumns_UsesLabelsAndSourceNames()
    {
        var options = CohortColumns.ListColumns(Adsl(), "ADSL");

        Assert.Equal(["USUBJID", "AGE", "SEX"], options.Select(o => o.Name));
        Assert.Equal("SEX（ADSL）", options.Single(o => o.Name == "SEX").DisplayLabel);
        Assert.True(options.Single(o => o.Name == "AGE").IsNumeric);
        Assert.True(options.Single(o => o.Name == "SEX").IsCharacter);
    }

    [Fact]
    public void CohortColumns_ListGroupVariables_PrioritizesTreatmentThenCharacterThenLowCardinalityNumeric()
    {
        var table = TestTables.Create(
            "ADTTE",
            ("USUBJID", false, ["S1", "S2", "S3", "S4"]),
            ("TRTP", false, ["A", "A", "B", "B"]),
            ("SEX", false, ["F", "M", "F", "M"]),
            ("TRTPN", true, [1d, 1d, 2d, 2d]),
            ("AGE", true, [45d, 62d, 70d, 55d]),
            ("AVAL", true, [1d, 2d, 3d, 4d]),
            ("CONST", true, [1d, 1d, 1d, 1d]));

        var options = CohortColumns.ListGroupVariables(table);

        Assert.Equal(["TRTP", "SEX", "TRTPN", "AGE", "AVAL"], options.Select(o => o.Name));
        Assert.DoesNotContain(options, o => o.Name == "USUBJID" || o.Name == "CONST");
    }

    [Fact]
    public void CohortColumns_ListDistinctValues_CountsAndOrdersValues()
    {
        var table = TestTables.Create(
            "T",
            ("SEX", false, ["F", "M", "F", null, "F"]),
            ("AGE", true, [62d, 45d, 62d, null, 70d]));

        var sex = CohortColumns.ListDistinctValues(table, "SEX");
        Assert.Equal([("F", 3), ("M", 1)], sex.Select(v => (v.Value, v.Count)));

        var age = CohortColumns.ListDistinctValues(table, "AGE");
        Assert.Equal([("45", 1), ("62", 2), ("70", 1)], age.Select(v => (v.Value, v.Count)));

        Assert.True(CohortColumns.TryGetNumericRange(table, "AGE", out var min, out var max));
        Assert.Equal(45d, min);
        Assert.Equal(70d, max);
        Assert.False(CohortColumns.TryGetNumericRange(table, "SEX", out _, out _));
    }
}
