using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Linq;
using MknImmiSql.Core.Storage;

namespace MknImmiSql.Core.SqlParser;

public class UpdateCommand : ISqlCommand
{
    private readonly String _query;

    public UpdateCommand(String query)
    {
        _query = query;
    }

    public (TableSchema Schema, List<List<String>> Result) Execute(Database database)
    {
        var normalized = Regex.Replace(_query, @"\s+", " ");
        var match = Regex.Match(normalized,
            @"UPDATE\s+(?<table>\w+)\s+SET\s+(?<assignments>.+?)(?:\s+WHERE\s+(?<where>.+?))?(?:\s+RETURNING\s+(?<returning>.+))?$",
            RegexOptions.IgnoreCase);

        if (!match.Success)
            throw new ParsingErrorException("Invalid UPDATE syntax.");

        var tableName = match.Groups["table"].Value.Trim('"').ToLower();
        var table = database.GetTable(tableName);
        if (table == null)
            throw new DoesNotExistException($"Table {tableName} does not exist.");

        var assignmentText = match.Groups["assignments"].Value;
        var assignments = assignmentText.Split(',')
            .Select(pair =>
            {
                var parts = pair.Split('=');
                if (parts.Length != 2)
                    throw new ParsingErrorException("Invalid assignment in SET clause.");

                var column = parts[0].Trim().Trim('"').ToLower();
                var value = parts[1].Trim().Trim('\'', '"');
                return (Column: column, Value: value);
            }).ToList();

        var whereClause = match.Groups["where"].Success ? match.Groups["where"].Value.Trim() : null;
        var returningText = match.Groups["returning"].Success ? match.Groups["returning"].Value.Trim() : null;
        List<String> returningColumns = returningText != null
            ? returningText.Split(',').Select(s => s.Trim().Trim('"').ToLower()).ToList()
            : null;

        var resultRows = new List<List<String>>();
        int affectedCount = 0;

        foreach (var row in table.Rows)
        {
            if (!String.IsNullOrEmpty(whereClause))
            {
                var wherePattern = @"(?<column>\w+)\s*(?<op><=|>=|!=|=|<|>)\s*(?<value>.+)";
                var whereMatch = Regex.Match(whereClause, wherePattern);
                if (!whereMatch.Success)
                    throw new ParsingErrorException("Invalid WHERE clause.");

                var column = whereMatch.Groups["column"].Value.Trim().ToLower();
                var value = whereMatch.Groups["value"].Value.Trim('\'', '"');
                var op = whereMatch.Groups["op"].Value;

                var colIndex = table.Schema.Columns.FindIndex(c => c.Name.Equals(column, StringComparison.OrdinalIgnoreCase));
                if (colIndex == -1)
                    throw new DoesNotExistException($"Column {column} does not exist.");

                var cellValue = row[colIndex];
                var cellStr = cellValue?.ToString() ?? "";

                int comparison;

                if (int.TryParse(cellStr, out var intCell) && int.TryParse(value, out var intValue))
                    comparison = intCell.CompareTo(intValue);
                else if (float.TryParse(cellStr, out var floatCell) && float.TryParse(value, out var floatValue))
                    comparison = floatCell.CompareTo(floatValue);
                else if (bool.TryParse(cellStr, out var boolCell) && bool.TryParse(value, out var boolValue))
                    comparison = boolCell.CompareTo(boolValue);
                else
                    comparison = string.Compare(cellStr, value, StringComparison.Ordinal);

                var matches = op switch
                {
                    "=" => comparison == 0,
                    "!=" => comparison != 0,
                    ">" => comparison > 0,
                    "<" => comparison < 0,
                    ">=" => comparison >= 0,
                    "<=" => comparison <= 0,
                    _ => throw new ParsingErrorException("Invalid operator in WHERE clause.")
                };

                if (!matches)
                    continue;
            }

            foreach (var (column, rawValue) in assignments)
            {
                var index = table.Schema.Columns.FindIndex(c => c.Name == column);
                if (index == -1)
                    throw new DoesNotExistException($"Column {column} does not exist.");

                var columnDef = table.Schema.Columns[index];

                Object newValue;

                if (rawValue.Equals("DEFAULT", StringComparison.OrdinalIgnoreCase))
                {
                    if (columnDef.HasDefault)
                        newValue = columnDef.DefaultValue switch
                        {
                            "" when columnDef.IsDefaultNull => null,
                            String s when columnDef.Type == "int" && int.TryParse(s, out var i) => i,
                            String s when columnDef.Type == "float" && float.TryParse(s, out var f) => f,
                            String s when columnDef.Type == "bool" && bool.TryParse(s, out var b) => b,
                            String s => s,
                            _ => throw new ParsingErrorException($"Cannot parse DEFAULT value for column {column}.")
                        };
                    else if (columnDef.IsDefaultNull)
                        newValue = null;
                    else
                        throw new ParsingErrorException($"Column {column} has no default value.");
                }
                else
                {
                    var valueStr = rawValue.Trim('\'', '"');
                    newValue = columnDef.Type.ToLower() switch
                    {
                        "integer" => int.TryParse(valueStr, out var i) ? i : throw new ParsingErrorException($"Invalid int value for column {column}."),
                        "float" => float.TryParse(valueStr, out var f) ? f : throw new ParsingErrorException($"Invalid float value for column {column}."),
                        "boolean" => bool.TryParse(valueStr, out var b) ? b : throw new ParsingErrorException($"Invalid bool value for column {column}."),
                        "string" => valueStr,
                        _ => throw new ParsingErrorException($"Unsupported type {columnDef.Type} for column {column}.")
                    };
                }

                if (columnDef.IsPrimaryKey && !Equals(row[index], newValue))
                {
                    bool pkConflict = table.Rows.Any(existingRow =>
                    {
                        int pkIndex = table.Schema.Columns.FindIndex(c => c.IsPrimaryKey);
                        return pkIndex != -1 && Equals(existingRow[pkIndex], newValue);
                    });

                    if (pkConflict)
                        throw new ConflictException($"Primary key violation: value '{newValue}' already exists.");
                }

                row[index] = newValue;
            }

            affectedCount++;

            if (returningColumns != null)
            {
                var resultRow = returningColumns.Select(col =>
                {
                    var colIndex = table.Schema.Columns.FindIndex(c => c.Name == col);
                    if (colIndex == -1)
                        throw new DoesNotExistException($"Column {col} does not exist.");
                    return row[colIndex]?.ToString() ?? "null";
                }).ToList();

                resultRows.Add(resultRow);
            }
        }

        if (returningColumns != null)
        {
            var resultSchema = new TableSchema
            {
                Name = "result",
                Columns = returningColumns.Select(col =>
                {
                    var def = table.Schema.Columns.First(c => c.Name == col);
                    return new TableColumn
                    {
                        Name = def.Name,
                        Type = def.Type,
                        IsPrimaryKey = def.IsPrimaryKey,
                        IsNullable = def.IsNullable,
                        HasDefault = def.HasDefault,
                        IsDefaultNull = def.IsDefaultNull,
                        DefaultValue = def.DefaultValue
                    };
                }).ToList()
            };

            return (resultSchema, resultRows);
        }
        else
        {
            return (new TableSchema
            {
                Name = "result",
                Columns = new List<TableColumn>()
            }, new List<List<string>>());
        }
    }
}
