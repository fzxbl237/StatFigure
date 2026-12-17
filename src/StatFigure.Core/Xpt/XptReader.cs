using System.Globalization;
using System.Text;

namespace StatFigure.Core.Xpt;

/// <summary>
/// Reader for SAS XPORT transport files (V5 "XPORT" engine, and V8/V9 members with 216-byte NAMESTR records).
/// Supports multiple members per file through <see cref="ReadAll(byte[])"/>.
/// </summary>
public static class XptReader
{
    private const int RecordLength = 80;
    private const string LibraryHeaderPrefix = "HEADER RECORD*******LIBRARY HEADER RECORD";
    private const string MemberHeaderPrefix = "HEADER RECORD*******MEMBER  HEADER RECORD";
    private const string DescriptorHeaderPrefix = "HEADER RECORD*******DSCRPTR HEADER RECORD";
    private const string NamestrHeaderPrefix = "HEADER RECORD*******NAMESTR HEADER RECORD";
    private const string ObservationHeaderPrefix = "HEADER RECORD*******OBS     HEADER RECORD";

    private static readonly Encoding s_latin1 = Encoding.Latin1;

    /// <summary>Reads the first member of an XPORT file from disk.</summary>
    public static XptTable Read(string path) => Read(File.ReadAllBytes(path));

    /// <summary>Reads the first member of an XPORT file from a stream.</summary>
    public static XptTable Read(Stream stream)
    {
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return Read(buffer.ToArray());
    }

    /// <summary>Reads the first member of an XPORT file held in memory.</summary>
    public static XptTable Read(byte[] data)
    {
        var tables = ReadAll(data);
        if (tables.Count == 0)
        {
            throw new XptFormatException("文件中没有找到 SAS 数据集成员（MEMBER）。");
        }

        return tables[0];
    }

    /// <summary>Reads every member stored in an XPORT file held in memory.</summary>
    public static IReadOnlyList<XptTable> ReadAll(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.Length < RecordLength * 4 || !StartsWith(data, 0, LibraryHeaderPrefix))
        {
            throw new XptFormatException("不是有效的 SAS XPORT 文件：缺少 LIBRARY HEADER 记录。");
        }

        var library = Text(data, RecordLength + 16, 8);
        var created = Text(data, RecordLength + 64, 16);
        var modified = Text(data, RecordLength * 2, 16);

        var tables = new List<XptTable>();
        var position = RecordLength * 3;
        while (position + RecordLength <= data.Length)
        {
            if (!StartsWith(data, position, MemberHeaderPrefix))
            {
                break;
            }

            var memberHeader = position;
            var namestrSize = ParseInt(data, memberHeader + 72, 6, 140);
            if (namestrSize < 140)
            {
                namestrSize = 140;
            }

            position += RecordLength;
            if (position + RecordLength > data.Length || !StartsWith(data, position, DescriptorHeaderPrefix))
            {
                throw new XptFormatException("XPORT 成员头不完整：缺少 DSCRPTR HEADER 记录。");
            }

            position += RecordLength;
            if (position + RecordLength * 4 > data.Length)
            {
                throw new XptFormatException("XPORT 成员描述信息不完整。");
            }

            var memberName = Text(data, position + 8, 8);
            var memberCreated = Text(data, position + 64, 16);
            position += RecordLength;

            var memberModified = Text(data, position, 16);
            var label = Text(data, position + 32, 40);
            position += RecordLength;

            if (!StartsWith(data, position, NamestrHeaderPrefix))
            {
                throw new XptFormatException("XPORT 成员不完整：缺少 NAMESTR HEADER 记录。");
            }

            var variableCount = ParseInt(data, position + 48, 10, -1);
            if (variableCount <= 0)
            {
                throw new XptFormatException("XPORT 成员的变量数量无效。");
            }

            position += RecordLength;
            var namestrStart = position;
            var namestrBytes = checked(variableCount * namestrSize);
            if (namestrStart + namestrBytes > data.Length)
            {
                throw new XptFormatException("XPORT 变量描述区（NAMESTR）长度超出文件范围。");
            }

            var variables = new XptVariable[variableCount];
            var rowLength = 0;
            for (var i = 0; i < variableCount; i++)
            {
                var entry = namestrStart + i * namestrSize;
                var type = ReadInt16(data, entry);
                if (type != 1 && type != 2)
                {
                    throw new XptFormatException($"第 {i + 1} 个变量的存储类型无效（{type}）。");
                }

                var length = ReadInt16(data, entry + 4);
                var name = Text(data, entry + 8, 8);
                var variableLabel = Text(data, entry + 16, 40);
                var format = ComposeFormat(Text(data, entry + 56, 8), ReadInt16(data, entry + 64), ReadInt16(data, entry + 66));
                var informat = ComposeFormat(Text(data, entry + 72, 8), ReadInt16(data, entry + 80), ReadInt16(data, entry + 82));
                var offset = ReadInt32(data, entry + 84);
                if (length <= 0 || offset < 0)
                {
                    throw new XptFormatException($"变量 {name} 的长度或偏移无效。");
                }

                if (string.IsNullOrEmpty(name))
                {
                    name = $"VAR{i + 1}";
                }

                variables[i] = new XptVariable
                {
                    Name = name,
                    Label = variableLabel,
                    Type = (XptVariableType)type,
                    Length = length,
                    Position = offset,
                    Format = format,
                    Informat = informat,
                };

                rowLength = Math.Max(rowLength, offset + length);
            }

            if (rowLength <= 0)
            {
                throw new XptFormatException("XPORT 观测记录长度无效。");
            }

            position = Align80(namestrStart + namestrBytes);
            if (position + RecordLength > data.Length || !StartsWith(data, position, ObservationHeaderPrefix))
            {
                throw new XptFormatException("XPORT 成员不完整：缺少 OBS HEADER 记录。");
            }

            var dataStart = position + RecordLength;
            var available = data.Length - dataStart;
            var rowCount = available <= 0 ? 0 : available / rowLength;

            // Trailing padding is spaces up to the next 80-byte boundary. When a record is shorter than
            // the padding, the padding alone can look like an extra all-blank record: drop those.
            while (rowCount > 0)
            {
                var lastRowStart = dataStart + (rowCount - 1) * rowLength;
                var allPadding = true;
                for (var i = lastRowStart; i < data.Length; i++)
                {
                    if (data[i] != 0x20)
                    {
                        allPadding = false;
                        break;
                    }
                }

                if (!allPadding)
                {
                    break;
                }

                rowCount--;
            }

            var columns = ReadColumns(data, dataStart, rowLength, rowCount, variables);
            tables.Add(new XptTable(
                memberName,
                label,
                library,
                memberCreated.Length > 0 ? memberCreated : created,
                memberModified.Length > 0 ? memberModified : modified,
                variables,
                columns,
                rowCount));

            position = Align80(dataStart + rowCount * rowLength);
        }

        return tables;
    }

    private static IReadOnlyList<XptColumn> ReadColumns(byte[] data, int dataStart, int rowLength, int rowCount, XptVariable[] variables)
    {
        var columns = new XptColumn[variables.Length];
        for (var c = 0; c < variables.Length; c++)
        {
            var variable = variables[c];
            if (variable.IsCharacter)
            {
                var values = new string?[rowCount];
                for (var r = 0; r < rowCount; r++)
                {
                    var start = dataStart + r * rowLength + variable.Position;
                    var text = s_latin1.GetString(data, start, variable.Length).TrimEnd(' ', '\0');
                    values[r] = text.Length == 0 ? null : text;
                }

                columns[c] = new XptColumn(variable, values);
            }
            else
            {
                var values = new double?[rowCount];
                for (var r = 0; r < rowCount; r++)
                {
                    var start = dataStart + r * rowLength + variable.Position;
                    values[r] = IbmFloat.Decode(data.AsSpan(start, 8));
                }

                columns[c] = new XptColumn(variable, values);
            }
        }

        return columns;
    }

    private static string ComposeFormat(string name, int width, int decimals)
    {
        if (string.IsNullOrEmpty(name))
        {
            return string.Empty;
        }

        if (width <= 0)
        {
            return name;
        }

        return decimals > 0
            ? $"{name}{width}.{decimals}"
            : $"{name}{width}.";
    }

    private static bool StartsWith(byte[] data, int offset, string prefix)
    {
        if (offset < 0 || offset + prefix.Length > data.Length)
        {
            return false;
        }

        for (var i = 0; i < prefix.Length; i++)
        {
            if (data[offset + i] != (byte)prefix[i])
            {
                return false;
            }
        }

        return true;
    }

    private static string Text(byte[] data, int offset, int length)
    {
        if (offset < 0 || offset >= data.Length)
        {
            return string.Empty;
        }

        var count = Math.Min(length, data.Length - offset);
        return s_latin1.GetString(data, offset, count).Trim(' ', '\0');
    }

    private static int ParseInt(byte[] data, int offset, int length, int fallback)
    {
        var text = Text(data, offset, length);
        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : fallback;
    }

    private static short ReadInt16(byte[] data, int offset)
        => (short)((data[offset] << 8) | data[offset + 1]);

    private static int ReadInt32(byte[] data, int offset)
        => (data[offset] << 24) | (data[offset + 1] << 16) | (data[offset + 2] << 8) | data[offset + 3];

    private static int Align80(int value) => (value + RecordLength - 1) / RecordLength * RecordLength;
}
