using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using MknImmiSql.Core.Storage;

namespace MknImmiSql.Core.SqlParser;

public class SelectCommand : ISqlCommand
{
    private readonly String _query;

    public SelectCommand(String query)
    {
        _query = query;
    }

    public (TableSchema Schema, List<List<String>> Result) Execute(Database database)
    {
        var normalized = Regex.Replace(_query, @"\s+", " ");
        var subqueryMatch = Regex.Match(normalized,
        @"SELECT\s+(?<columns>.+?)\s+FROM\s+(?:\(?\s*SELECT\s+(?<subcolumns>.+?)\s+FROM\s+(?<subtable>\w+)(?:\s+WHERE\s+(?<subwhere>.+?))?\s*\)?(?:\s+WHERE\s+(?<where>.+?))?(?:\s+ORDER\s+BY\s+(?<order>.+?)(?:\s+(?<direction>ASC|DESC))?)?(?:\s+LIMIT\s+(?<limit>\d+))?$)",
        RegexOptions.IgnoreCase);

        TableSchema tableSchema;
        List<List<Object>> tableRows;
        String selectedColumnsRaw;
        String whereClause;
        String orderByColumn;
        String orderDirection;
        Int32 limit;

        if (subqueryMatch.Success)
        {
            var subqueryText = $"SELECT {subqueryMatch.Groups["subcolumns"].Value} FROM {subqueryMatch.Groups["subtable"].Value}";

            if (subqueryMatch.Groups["subwhere"].Success)
            {
                subqueryText += $" WHERE {subqueryMatch.Groups["subwhere"].Value}";
            }

            var subquery = new SelectCommand(subqueryText);
            var (subSchema, subResult) = subquery.Execute(database);

            tableSchema = subSchema;
            tableRows = subResult.Select(row => row.Select(x => (Object)x).ToList()).ToList();
            selectedColumnsRaw = subqueryMatch.Groups["columns"].Value.Trim();

            whereClause = subqueryMatch.Groups["where"].Success ? subqueryMatch.Groups["where"].Value.Trim() : null;
            orderByColumn = subqueryMatch.Groups["order"].Success ? subqueryMatch.Groups["order"].Value.Trim().ToLower() : null;
            orderDirection = subqueryMatch.Groups["direction"].Success ? subqueryMatch.Groups["direction"].Value.Trim().ToUpper() : "ASC";
            limit = subqueryMatch.Groups["limit"].Success ? Int32.Parse(subqueryMatch.Groups["limit"].Value) : Int32.MaxValue;
        }
        else
        {
            var match = Regex.Match(normalized,
                @"SELECT\s+(?<columns>.+?)\s+FROM\s+(?<table>\w+)(?:\s+WHERE\s+(?<where>.+?))?(?:\s+ORDER\s+BY\s+(?<order>\w+)(?:\s+(?<direction>ASC|DESC))?)?(?:\s+LIMIT\s+(?<limit>\d+))?$",
                RegexOptions.IgnoreCase);

            if (!match.Success)
                throw new ParsingErrorException("Invalid SELECT syntax.");

            var tableName = match.Groups["table"].Value.Trim('"').ToLower();
            var table = database.GetTable(tableName);
            if (table == null)
                throw new DoesNotExistException($"Table {tableName} does not exist.");

            selectedColumnsRaw = match.Groups["columns"].Value.Trim();

            tableSchema = table.Schema;
            tableRows = table.Rows;

            whereClause = match.Groups["where"].Success ? match.Groups["where"].Value.Trim() : null;
            orderByColumn = match.Groups["order"].Success ? match.Groups["order"].Value.Trim().ToLower() : null;
            orderDirection = match.Groups["direction"].Success ? match.Groups["direction"].Value.Trim().ToUpper() : "ASC";
            limit = match.Groups["limit"].Success ? Int32.Parse(match.Groups["limit"].Value) : Int32.MaxValue;
        }


        List<(String original, String alias)> columns;
        if (selectedColumnsRaw == "*" || string.IsNullOrEmpty(selectedColumnsRaw))
        {
            columns = tableSchema.Columns.Select(c => (c.Name, c.Name)).ToList();
        }
        else
        {
            columns = selectedColumnsRaw.Split(',')
                .Select(part =>
                {
                    var tokens = Regex.Match(part.Trim(), @"(?<orig>""?\w+""?)\s+(AS\s+)?(?<alias>""?\w+""?)$", RegexOptions.IgnoreCase);
                    if (tokens.Success)
                    {
                        var original = tokens.Groups["orig"].Value.Trim('"').ToLower();
                        var alias = tokens.Groups["alias"].Value.Trim('"').ToLower();
                        return (original, alias);
                    }
                    else
                    {
                        var plain = part.Trim().Trim('"').ToLower();
                        return (plain, plain);
                    }
                })
                .ToList();

            var aliases = columns.Select(c => c.alias).ToList();
            var duplicate = aliases.GroupBy(a => a).FirstOrDefault(g => g.Count() > 1);
            if (duplicate != null)
            {
                var duplicateColumns = columns.Where(col => col.alias == duplicate.Key).ToList();
                var areOriginalsDifferent = duplicateColumns.Select(col => col.original).Distinct().Count() > 1;

                if (areOriginalsDifferent)
                {
                    throw new ParsingErrorException($"Duplicate alias '{duplicate.Key}' in SELECT clause for different columns.");
                }
            }
        }

        var filteredRows = tableRows.Where(row =>
        {
            if (String.IsNullOrEmpty(whereClause))
                return true;

            var wherePattern = @"(?<column>\w+)\s*(?<op><=|>=|!=|=|<|>)\s*(?<value>.+)";
            var whereMatch = Regex.Match(whereClause, wherePattern);
            if (!whereMatch.Success)
                throw new ParsingErrorException("Invalid WHERE clause.");

            var column = whereMatch.Groups["column"].Value.Trim().ToLower();
            var value = whereMatch.Groups["value"].Value.Trim('\'', '"').Trim();
            var op = whereMatch.Groups["op"].Value;

            var columnIndex = tableSchema.Columns.FindIndex(c => c.Name.Equals(column, StringComparison.OrdinalIgnoreCase));
            if (columnIndex == -1)
                throw new DoesNotExistException($"Column {column} does not exist.");

            var cellValue = row[columnIndex];

            Int32 comparison;
            if (cellValue is Int32 intVal && Int32.TryParse(value, out Int32 intComp))
                comparison = intVal.CompareTo(intComp);
            else if (cellValue is float floatVal && float.TryParse(value, out float floatComp))
                comparison = floatVal.CompareTo(floatComp);
            else if (cellValue is String stringVal)
                comparison = String.Compare(stringVal, value, StringComparison.Ordinal);
            else if (cellValue is Boolean boolVal && Boolean.TryParse(value, out Boolean boolComp))
                comparison = boolVal.CompareTo(boolComp);
            else
                throw new ParsingErrorException("Invalid WHERE clause.");

            return op switch
            {
                "=" => comparison == 0,
                "!=" => comparison != 0,
                ">" => comparison > 0,
                "<" => comparison < 0,
                ">=" => comparison >= 0,
                "<=" => comparison <= 0,
                _ => throw new ParsingErrorException("Invalid operator in WHERE clause.")
            };
        });

        if (!String.IsNullOrEmpty(orderByColumn))
        {
            var orderIndex = tableSchema.Columns.FindIndex(c => c.Name == orderByColumn);
            if (orderIndex == -1)
                throw new DoesNotExistException($"Column {orderByColumn} does not exist.");

            filteredRows = orderDirection == "ASC"
                ? filteredRows.OrderBy(row => row[orderIndex])
                : filteredRows.OrderByDescending(row => row[orderIndex]);
        }

        var limitedRows = filteredRows.Take(limit);

        var result = limitedRows.Select(row =>
        {
            return columns.Select(col =>
            {
                var colIndex = tableSchema.Columns.FindIndex(c => c.Name == col.original);
                if (colIndex == -1)
                    throw new DoesNotExistException($"Column {col} does not exist.");
                return row[colIndex]?.ToString() ?? null;
            }).ToList();
        }).ToList();

        var resultSchema = new TableSchema
        {
            Name = "result",
            Columns = columns.Select(col =>
            {
                var colDef = tableSchema.Columns.First(c => c.Name == col.original);
                return new TableColumn
                {
                    Name = col.alias,
                    Type = colDef.Type,
                    IsPrimaryKey = colDef.IsPrimaryKey,
                    IsNullable = colDef.IsNullable,
                    HasDefault = colDef.HasDefault,
                    IsDefaultNull = colDef.IsDefaultNull,
                    DefaultValue = colDef.DefaultValue
                };
            }).ToList()
        };

        return (resultSchema, result);
    }
}