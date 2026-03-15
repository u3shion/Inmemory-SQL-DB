using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Linq;
using MknImmiSql.Core.Storage;

namespace MknImmiSql.Core.SqlParser;

public class DeleteCommand : ISqlCommand
{
    private readonly string _query;

    public DeleteCommand(string query)
    {
        _query = query;
    }

    public (TableSchema Schema, List<List<string>> Result) Execute(Database database)
    {
        var normalized = Regex.Replace(_query, @"\s+", " ");
        var match = Regex.Match(normalized,
            @"DELETE\s+FROM\s+(?<table>\w+)(?:\s+WHERE\s+(?<where>.+?))?(?:\s+RETURNING\s+(?<returning>.+))?$",
            RegexOptions.IgnoreCase);

        if (!match.Success)
            throw new ParsingErrorException("Invalid DELETE syntax.");

        var tableName = match.Groups["table"].Value.Trim('"').ToLower();
        var table = database.GetTable(tableName);
        if (table == null)
            throw new DoesNotExistException($"Table {tableName} does not exist.");

        var whereClause = match.Groups["where"].Success ? match.Groups["where"].Value.Trim() : null;
        var returningText = match.Groups["returning"].Success ? match.Groups["returning"].Value.Trim() : null;

        List<string> returningColumns = returningText != null
            ? returningText.Split(',').Select(s => s.Trim().Trim('"').ToLower()).ToList()
            : null;

        var rowsToDelete = new List<(int Index, List<object> Row)>();

        for (int i = 0; i < table.Rows.Count; i++)
        {
            var row = table.Rows[i];

            if (whereClause != null)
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

            rowsToDelete.Add((i, row));
        }

        var resultRows = new List<List<string>>();

        if (returningColumns != null)
        {
            foreach (var (_, row) in rowsToDelete)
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

        foreach (var (index, _) in rowsToDelete.OrderByDescending(x => x.Index))
        {
            table.Rows.RemoveAt(index);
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
            var resultSchema = new TableSchema
            {
                Name = "result",
                Columns = new List<TableColumn>
                {
                    new TableColumn
                    {
                        Name = "rows_deleted",
                        Type = "int",
                        IsPrimaryKey = false,
                        IsNullable = false,
                        HasDefault = false,
                        IsDefaultNull = false,
                        DefaultValue = ""
                    }
                }
            };
            return (resultSchema, new List<List<string>> { new() { rowsToDelete.Count.ToString() } });
        }
    }
}
