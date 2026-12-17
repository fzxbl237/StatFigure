using StatFigure.Core.Xpt;

namespace StatFigure.Core.Charts.Km;

/// <summary>
/// Turns an ADaM time-to-event dataset into Kaplan-Meier curves: one step function per treatment group with
/// Greenwood 95% confidence intervals, censoring marks, median survival, a number-at-risk table and a log-rank test.
/// </summary>
public static class KmBuilder
{
    /// <summary>Variables that must exist for a Kaplan-Meier curve.</summary>
    public static readonly IReadOnlyList<string> RequiredColumns = ["USUBJID", "PARAMCD", "AVAL", "CNSR"];

    /// <summary>True when the table carries the variables a Kaplan-Meier curve needs.</summary>
    public static bool CanBuild(XptTable table) => table.HasColumns("USUBJID", "PARAMCD", "AVAL", "CNSR");

    /// <summary>Builds the Kaplan-Meier data for one PARAMCD value.</summary>
    public static KmBuildResult Build(XptTable table, KmRequest request)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(request);

        var missing = table.MissingColumns(RequiredColumns);
        if (missing.Count > 0)
        {
            return KmBuildResult.Failure(
                $"Kaplan-Meier 曲线需要 ADTTE 数据集（包含 {string.Join("、", RequiredColumns)}），当前数据集缺少：{string.Join("、", missing)}。");
        }

        var uniqueColumn = table.FindColumn("USUBJID")!;
        var codeColumn = table.FindColumn("PARAMCD")!;
        var avalColumn = table.FindColumn("AVAL")!;
        var cnsrColumn = table.FindColumn("CNSR")!;
        var paramColumn = table.FindColumn("PARAM");
        var groupColumn = AdtteSupport.FindGroupColumn(table, out var groupVariable, request.GroupVariable);
        var groupNumberColumn = AdtteSupport.FindGroupNumberColumn(table, groupColumn, request.GroupVariable);

        var code = request.ParamCode.Trim();
        string? firstParamText = null;
        var groupOrder = new List<string>();
        var groupCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var groupNumbers = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        var rows = new List<(string Group, double Time, bool Censored)>(table.RowCount);
        var excluded = 0;

        for (var row = 0; row < table.RowCount; row++)
        {
            var rowCode = codeColumn.GetString(row)?.Trim();
            if (!string.Equals(rowCode, code, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            firstParamText ??= paramColumn?.GetString(row)?.Trim();
            var time = avalColumn.GetNumber(row);
            if (time is null || double.IsNaN(time.Value) || double.IsInfinity(time.Value) || time.Value < 0d)
            {
                excluded++;
                continue;
            }

            var groupName = AdtteSupport.ReadGroup(groupColumn, row);
            if (string.IsNullOrEmpty(groupName))
            {
                groupName = "未分组";
            }

            if (!groupCounts.TryAdd(groupName, 0))
            {
                groupCounts[groupName]++;
            }
            else
            {
                groupOrder.Add(groupName);
                groupCounts[groupName] = 1;
                var number = groupNumberColumn?.GetNumber(row);
                if (number is not null)
                {
                    groupNumbers[groupName] = number.Value;
                }
            }

            // CNSR = 1 means censored; 0 (or a missing flag) is treated as an event.
            var censorFlag = cnsrColumn.GetNumber(row);
            var isCensored = censorFlag is not null && Math.Abs(censorFlag.Value - 1d) < 1e-9;
            rows.Add((groupName, time.Value, isCensored));
        }

        if (string.IsNullOrEmpty(firstParamText))
        {
            firstParamText = PoolPlot.PoolPlotBuilder.ListParameters(table)
                .FirstOrDefault(p => string.Equals(p.Code, code, StringComparison.OrdinalIgnoreCase))?.Name;
        }

        var parameterName = string.IsNullOrEmpty(firstParamText) ? code : firstParamText!;

        if (rows.Count == 0)
        {
            var reason = excluded > 0 ? $"（{excluded} 条记录的 AVAL 缺失或为负）" : string.Empty;
            return KmBuildResult.Failure($"PARAMCD = {code} 没有可用于生存分析的记录{reason}。");
        }

        AdtteSupport.OrderGroups(groupOrder, groupCounts, groupNumbers, groupColumn);

        var maxTime = rows.Max(r => r.Time);
        var riskTimes = BuildRiskTimes(maxTime);

        var curves = new List<KmGroupCurve>(groupOrder.Count);
        for (var i = 0; i < groupOrder.Count; i++)
        {
            var name = groupOrder[i];
            var subjects = rows
                .Where(r => string.Equals(r.Group, name, StringComparison.OrdinalIgnoreCase))
                .Select(r => new Subject(r.Time, r.Censored))
                .ToList();
            curves.Add(BuildCurve(name, i, subjects, riskTimes));
        }

        double? chiSquare = null;
        double? pValue = null;
        var degreesOfFreedom = 0;
        if (curves.Count >= 2)
        {
            var logRank = ComputeLogRank(curves, rows);
            if (logRank is { } result)
            {
                chiSquare = result.ChiSquare;
                pValue = result.PValue;
                degreesOfFreedom = result.DegreesOfFreedom;
            }
        }

        var data = new KmPlotData
        {
            DatasetName = table.Name,
            ParameterCode = code.ToUpperInvariant(),
            ParameterName = parameterName,
            TimeUnit = AdtteSupport.ResolveTimeUnit(parameterName),
            GroupVariable = groupVariable,
            Groups = curves,
            RiskTimes = riskTimes,
            EventCount = rows.Count(r => !r.Censored),
            CensoredCount = rows.Count(r => r.Censored),
            ExcludedCount = excluded,
            MaxTime = maxTime,
            LogRankChiSquare = chiSquare,
            LogRankPValue = pValue,
            LogRankDegreesOfFreedom = degreesOfFreedom,
        };

        return KmBuildResult.Success(data);
    }

    /// <summary>Picks readable x-axis / risk-table ticks (0 ... rounded maximum) for the observed time range.</summary>
    internal static double[] BuildRiskTimes(double maxTime)
    {
        if (double.IsNaN(maxTime) || maxTime <= 0d)
        {
            return [0d, 1d];
        }

        var target = maxTime * 1.08d;
        double[] steps = [0.5d, 1d, 2d, 2.5d, 5d, 10d, 20d, 25d, 50d, 100d, 200d, 250d, 500d, 1000d];
        var step = 0d;
        foreach (var candidate in steps)
        {
            if (target / candidate <= 8d)
            {
                step = candidate;
                break;
            }
        }

        if (step == 0d)
        {
            var magnitude = Math.Pow(10d, Math.Floor(Math.Log10(target / 8d)));
            step = Math.Max(1d, magnitude);
            while (target / step > 8d)
            {
                step *= 2d;
            }
        }

        var max = Math.Ceiling(target / step - 1e-9d) * step;
        if (max <= maxTime)
        {
            max += step;
        }

        var count = (int)Math.Round(max / step) + 1;
        var ticks = new double[count];
        for (var i = 0; i < count; i++)
        {
            ticks[i] = i * step;
        }

        return ticks;
    }

    private static KmGroupCurve BuildCurve(string name, int colorIndex, List<Subject> subjects, IReadOnlyList<double> riskTimes)
    {
        subjects.Sort((a, b) => a.Time.CompareTo(b.Time));

        var points = new List<KmStepPoint> { new(0d, 1d, 1d, 1d) };
        var censorMarks = new List<KmCensorMark>();
        var survival = 1d;
        var greenwood = 0d;

        var index = 0;
        while (index < subjects.Count)
        {
            var time = subjects[index].Time;
            var events = 0;
            var censored = 0;
            var end = index;
            while (end < subjects.Count && subjects[end].Time == time)
            {
                if (subjects[end].Censored)
                {
                    censored++;
                }
                else
                {
                    events++;
                }

                end++;
            }

            // Everyone with time >= t is still at risk just before t.
            var atRisk = subjects.Count - index;

            if (events > 0)
            {
                survival *= 1d - (double)events / atRisk;
                if (atRisk > events)
                {
                    greenwood += events / ((double)atRisk * (atRisk - events));
                }
                else
                {
                    greenwood = double.PositiveInfinity;
                }

                var (lower, upper) = ConfidenceInterval(survival, greenwood);
                points.Add(new KmStepPoint(time, survival, lower, upper));
            }

            if (censored > 0)
            {
                censorMarks.Add(new KmCensorMark(time, survival));
            }

            index = end;
        }

        // Median: first time S(t) <= 0.5. Its 95% CI (Brookmeyer-Crowley) is the set of times where the pointwise
        // interval covers 0.5: from the first time the lower bound reaches 0.5 to the first time the upper bound
        // drops below 0.5 (or "not reached" when it never does).
        double? median = null;
        double? medianCiLower = null;
        double? medianCiUpper = null;
        foreach (var point in points)
        {
            if (point.Survival <= 0.5d + 1e-12d)
            {
                median = point.Time;
                break;
            }
        }

        if (median is not null)
        {
            foreach (var point in points)
            {
                if (point.Lower <= 0.5d + 1e-12d)
                {
                    medianCiLower = point.Time;
                    break;
                }
            }

            foreach (var point in points)
            {
                if (point.Upper < 0.5d - 1e-12d)
                {
                    medianCiUpper = point.Time;
                    break;
                }
            }
        }

        var atRiskRow = new int[riskTimes.Count];
        for (var i = 0; i < riskTimes.Count; i++)
        {
            var t = riskTimes[i];
            var count = 0;
            foreach (var subject in subjects)
            {
                if (subject.Time >= t - 1e-9d)
                {
                    count++;
                }
            }

            atRiskRow[i] = count;
        }

        return new KmGroupCurve
        {
            Name = name,
            ColorIndex = colorIndex,
            SubjectCount = subjects.Count,
            EventCount = subjects.Count(s => !s.Censored),
            CensoredCount = subjects.Count(s => s.Censored),
            Points = points,
            CensorMarks = censorMarks,
            MedianSurvival = median,
            MedianCiLower = medianCiLower,
            MedianCiUpper = medianCiUpper,
            AtRisk = atRiskRow,
            ObservationTimes = subjects.Select(s => s.Time).ToArray(),
        };
    }

    /// <summary>Greenwood variance with a log-log transformed 95% confidence interval, clamped to [0, 1].</summary>
    private static (double Lower, double Upper) ConfidenceInterval(double survival, double greenwood)
    {
        if (survival <= 0d)
        {
            return (0d, 0d);
        }

        if (survival >= 1d || double.IsInfinity(greenwood))
        {
            return (survival, survival);
        }

        const double z = 1.959963984540054d;
        var standardError = Math.Sqrt(greenwood) / Math.Abs(Math.Log(survival));
        var lower = Math.Pow(survival, Math.Exp(z * standardError));
        var upper = Math.Pow(survival, Math.Exp(-z * standardError));
        lower = Math.Clamp(lower, 0d, survival);
        upper = Math.Clamp(upper, survival, 1d);
        return (lower, upper);
    }

    private static (double ChiSquare, double PValue, int DegreesOfFreedom)? ComputeLogRank(
        IReadOnlyList<KmGroupCurve> curves,
        IReadOnlyList<(string Group, double Time, bool Censored)> rows)
    {
        var k = curves.Count;
        var groupIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < k; i++)
        {
            groupIndex[curves[i].Name] = i;
        }

        var eventTimes = rows.Where(r => !r.Censored).Select(r => r.Time).Distinct().OrderBy(t => t).ToArray();
        if (eventTimes.Length == 0)
        {
            return null;
        }

        var observed = new double[k];
        var expected = new double[k];
        var variance = new double[k, k];

        foreach (var time in eventTimes)
        {
            var atRisk = new int[k];
            var events = new int[k];
            foreach (var row in rows)
            {
                if (row.Time < time - 1e-12d)
                {
                    continue;
                }

                var g = groupIndex[row.Group];
                atRisk[g]++;
                if (!row.Censored && Math.Abs(row.Time - time) < 1e-12d)
                {
                    events[g]++;
                }
            }

            var totalAtRisk = atRisk.Sum();
            var totalEvents = events.Sum();
            if (totalAtRisk == 0 || totalEvents == 0)
            {
                continue;
            }

            // Hypergeometric variance with the finite-sample correction (N - D) / (N - 1).
            var correction = totalAtRisk > 1 ? (double)(totalAtRisk - totalEvents) / (totalAtRisk - 1) : 0d;
            for (var i = 0; i < k; i++)
            {
                var shareI = (double)atRisk[i] / totalAtRisk;
                observed[i] += events[i];
                expected[i] += totalEvents * shareI;
                for (var j = 0; j < k; j++)
                {
                    var shareJ = (double)atRisk[j] / totalAtRisk;
                    variance[i, j] += (i == j
                        ? totalEvents * shareI * (1d - shareI)
                        : -totalEvents * shareI * shareJ) * correction;
                }
            }
        }

        var dimensions = k - 1;
        var difference = new double[dimensions];
        var reduced = new double[dimensions, dimensions];
        for (var i = 0; i < dimensions; i++)
        {
            difference[i] = observed[i] - expected[i];
            for (var j = 0; j < dimensions; j++)
            {
                reduced[i, j] = variance[i, j];
            }
        }

        var inverse = Invert(reduced);
        if (inverse is null)
        {
            return null;
        }

        var chiSquare = 0d;
        for (var i = 0; i < dimensions; i++)
        {
            for (var j = 0; j < dimensions; j++)
            {
                chiSquare += difference[i] * inverse[i, j] * difference[j];
            }
        }

        chiSquare = Math.Max(0d, chiSquare);
        return (chiSquare, ChiSquarePValue(chiSquare, dimensions), dimensions);
    }

    /// <summary>Gauss-Jordan inverse with partial pivoting; <see langword="null"/> when the matrix is singular.</summary>
    private static double[,]? Invert(double[,] matrix)
    {
        var n = matrix.GetLength(0);
        var augmented = new double[n, n * 2];
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < n; j++)
            {
                augmented[i, j] = matrix[i, j];
            }

            augmented[i, n + i] = 1d;
        }

        for (var column = 0; column < n; column++)
        {
            var pivot = column;
            for (var row = column + 1; row < n; row++)
            {
                if (Math.Abs(augmented[row, column]) > Math.Abs(augmented[pivot, column]))
                {
                    pivot = row;
                }
            }

            if (Math.Abs(augmented[pivot, column]) < 1e-12d)
            {
                return null;
            }

            if (pivot != column)
            {
                for (var j = 0; j < n * 2; j++)
                {
                    (augmented[column, j], augmented[pivot, j]) = (augmented[pivot, j], augmented[column, j]);
                }
            }

            var divisor = augmented[column, column];
            for (var j = 0; j < n * 2; j++)
            {
                augmented[column, j] /= divisor;
            }

            for (var row = 0; row < n; row++)
            {
                if (row == column)
                {
                    continue;
                }

                var factor = augmented[row, column];
                if (factor == 0d)
                {
                    continue;
                }

                for (var j = 0; j < n * 2; j++)
                {
                    augmented[row, j] -= factor * augmented[column, j];
                }
            }
        }

        var inverse = new double[n, n];
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < n; j++)
            {
                inverse[i, j] = augmented[i, n + j];
            }
        }

        return inverse;
    }

    /// <summary>Upper tail probability P(X &gt; x) of a chi-square distribution with <paramref name="degreesOfFreedom"/> df.</summary>
    public static double ChiSquarePValue(double chiSquare, int degreesOfFreedom)
    {
        if (degreesOfFreedom <= 0)
        {
            return 1d;
        }

        if (chiSquare <= 0d)
        {
            return 1d;
        }

        return GammaQ(degreesOfFreedom / 2d, chiSquare / 2d);
    }

    private static double GammaQ(double a, double x)
    {
        if (x < a + 1d)
        {
            return 1d - GammaSeries(a, x);
        }

        return GammaContinuedFraction(a, x);
    }

    private static double GammaSeries(double a, double x)
    {
        var sum = 1d / a;
        var term = sum;
        var ap = a;
        for (var n = 1; n <= 200; n++)
        {
            ap += 1d;
            term *= x / ap;
            sum += term;
            if (Math.Abs(term) < Math.Abs(sum) * 1e-15d)
            {
                break;
            }
        }

        return sum * Math.Exp(-x + a * Math.Log(x) - LogGamma(a));
    }

    private static double GammaContinuedFraction(double a, double x)
    {
        const double tiny = 1e-300d;
        var b = x + 1d - a;
        var c = 1d / tiny;
        var d = 1d / b;
        var h = d;
        for (var i = 1; i <= 200; i++)
        {
            var an = -i * (i - a);
            b += 2d;
            d = an * d + b;
            if (Math.Abs(d) < tiny)
            {
                d = tiny;
            }

            c = b + an / c;
            if (Math.Abs(c) < tiny)
            {
                c = tiny;
            }

            d = 1d / d;
            var delta = d * c;
            h *= delta;
            if (Math.Abs(delta - 1d) < 1e-15d)
            {
                break;
            }
        }

        return Math.Exp(-x + a * Math.Log(x) - LogGamma(a)) * h;
    }

    /// <summary>Lanczos approximation of ln Γ(x).</summary>
    private static double LogGamma(double x)
    {
        double[] coefficients =
        [
            0.99999999999980993d,
            676.5203681218851d,
            -1259.1392167224028d,
            771.32342877765313d,
            -176.61502916214059d,
            12.507343278686905d,
            -0.13857109526572012d,
            9.9843695780195716e-6d,
            1.5056327351493116e-7d,
        ];

        if (x < 0.5d)
        {
            return Math.Log(Math.PI / Math.Sin(Math.PI * x)) - LogGamma(1d - x);
        }

        x -= 1d;
        var accumulator = coefficients[0];
        var t = x + 7.5d;
        for (var i = 1; i < coefficients.Length; i++)
        {
            accumulator += coefficients[i] / (x + i);
        }

        return 0.5d * Math.Log(2d * Math.PI) + (x + 0.5d) * Math.Log(t) - t + Math.Log(accumulator);
    }

    private sealed record Subject(double Time, bool Censored);
}
