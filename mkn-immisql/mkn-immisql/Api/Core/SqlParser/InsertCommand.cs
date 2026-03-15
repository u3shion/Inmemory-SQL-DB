using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using MknImmiSql.Core.Storage;

namespace MknImmiSql.Core.SqlParser;

public class InsertCommand : ISqlCommand
{
    private readonly String _query;

    public InsertCommand(String query)
    {
        _query = query;
    }

    public (TableSchema Schema, List<List<String>> Result) Execute(Database database)
    {
        var match = Regex.Match(_query, @"INSERT\s+INTO\s+(""?\w+""?)\s*\(([^)]+)\)\s*VALUES\s*(.+?)(?:\s+RETURNING\s+(.+))?$", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        if (!match.Success)
            throw new ParsingErrorException("Invalid INSERT INTO syntax.");

        var tableName = match.Groups[1].Value.Trim('"').ToLower();
        var columnsPart = match.Groups[2].Value;
        var valuesPart = match.Groups[3].Value;
        var returningPart = match.Groups[4].Success ? match.Groups[4].Value : null;

        var table = database.GetTable(tableName);
        if (table == null)
            throw new DoesNotExistException($"Table {tableName} does not exist.");

        var columnNames = columnsPart.Split(',').Select(c => c.Trim().Trim('"').ToLower()).ToList();
        var valueMatches = Regex.Matches(valuesPart, @"\(([^)]+)\)");
        var rowsToInsert = new List<List<Object>>();

        foreach (Match valueMatch in valueMatches)
        {
            var values = Regex.Split(valueMatch.Groups[1].Value, @",(?![^()]*\))").Select(v => v.Trim()).ToList();
            if (values.Count != columnNames.Count)
                throw new ParsingErrorException("Column count does not match value count.");

            var row = new Object[table.Schema.Columns.Count];
            for (Int32 i = 0; i < columnNames.Count; i++)
            {
                var colName = columnNames[i];
                var colIndex = table.Schema.Columns.FindIndex(c => c.Name == colName);
                if (colIndex == -1)
                    throw new ParsingErrorException($"Column {colName} does not exist.");

                var column = table.Schema.Columns[colIndex];
                var value = values[i];

                if (column.Type == "serial")
                    throw new ParsingErrorException("Cannot insert value into SERIAL column.");

                if (value.Equals("DEFAULT", StringComparison.OrdinalIgnoreCase))
                {
                    if (column.HasDefault)
                    {
                        row[colIndex] = column.IsDefaultNull ? null : ParseValue(column.Type, column.DefaultValue, true);
                    }
                    else
                    {
                        row[colIndex] = column.IsNullable ? null : throw new ParsingErrorException($"Column '{colName}' cannot be null.");
                    }
                }
                else
                {
                    var parsedValue = ParseValue(column.Type, value);
                    if (parsedValue == null && !column.IsNullable)
                        throw new ParsingErrorException($"Column '{colName}' cannot be null.");
                    row[colIndex] = parsedValue;
                }
            }

            for (Int32 i = 0; i < table.Schema.Columns.Count; i++)
            {
                var column = table.Schema.Columns[i];
                if (column.Type == "serial")
                {
                    column.SerialCounter++;
                    row[i] = column.SerialCounter;
                }
                else if (!columnNames.Contains(column.Name))
                {
                    if (column.HasDefault)
                    {
                        row[i] = column.IsDefaultNull ? null : ParseValue(column.Type, column.DefaultValue, true);
                    }
                    else
                    {
                        row[i] = column.IsNullable ? null : throw new ParsingErrorException($"Column '{column.Name}' cannot be null.");
                    }
                }
            }

            if (table.Schema.Columns.Any(c => c.IsPrimaryKey))
            {
                var pkIndices = table.Schema.Columns.Select((c, idx) => new { c, idx })
                    .Where(ci => ci.c.IsPrimaryKey)
                    .Select(ci => ci.idx)
                    .ToList();

                foreach (var existingRow in table.Rows)
                {
                    Boolean conflict = pkIndices.All(idx => Equals(existingRow[idx], row[idx]));
                    if (conflict)
                        throw new ConflictException("Primary key constraint violation.");
                }
            }

            table.Rows.Add(row.ToList());
            rowsToInsert.Add(row.ToList());
        }

        if (returningPart != null)
        {
            var returningColumns = returningPart.Split(',').Select(c => c.Trim().Trim('"').ToLower()).ToList();
            var resultSchema = new TableSchema
            {
                Name = "result",
                Columns = table.Schema.Columns.Where(c => returningColumns.Contains(c.Name)).ToList()
            };

            var resultRows = rowsToInsert.Select(row =>
                returningColumns.Select(colName =>
                {
                    var idx = table.Schema.Columns.FindIndex(c => c.Name == colName);
                    return row[idx]?.ToString().ToLower() ?? "null";
                }).ToList()
            ).ToList();

            return (resultSchema, resultRows);
        }
        else
        {
            return (new TableSchema { Name = "result", Columns = new List<TableColumn>() }, new List<List<String>>());
        }
    }

    private Object? ParseValue(String type, String value, Boolean isDefault = false)
    {
        value = value.Trim();

        if (value.Equals("null", StringComparison.OrdinalIgnoreCase))
            return null;

        if (type == "boolean")
        {
            if (value.Equals("true", StringComparison.OrdinalIgnoreCase))
                return true;
            if (value.Equals("false", StringComparison.OrdinalIgnoreCase))
                return false;
            throw new ParsingErrorException($"Invalid boolean literal: {value}");
        }

        if (type == "string")
        {
            if (isDefault)
                return value;

            if (value.StartsWith("'") && value.EndsWith("'"))
                return value.Substring(1, value.Length - 2);
            throw new ParsingErrorException("String literals must be enclosed in single quotes.");
        }

        if (type == "integer")
            return int.Parse(value, System.Globalization.CultureInfo.InvariantCulture);

        if (type == "float")
            return float.Parse(value, System.Globalization.CultureInfo.InvariantCulture);

        throw new ParsingErrorException($"Unsupported column type: {type}");
    }
}

