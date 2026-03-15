using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Microsoft.Extensions.FileProviders;

using MknImmiSql.Core.Storage;

namespace MknImmiSql.Core.SqlParser;

public class DropTableCommand : ISqlCommand
{
    private readonly String _query;

    public DropTableCommand(String query)
    {
        _query = query;
    }

    public (TableSchema Schema, List<List<String>> Result) Execute(Database database)
    {
        var match = Regex.Match(_query, @"DROP\s+TABLE\s+(IF\s+EXISTS\s+)?(""?\w+""?)", RegexOptions.IgnoreCase);
        if (!match.Success)
            throw new ParsingErrorException("Invalid DROP TABLE syntax.");

        var tableName = match.Groups[2].Value.Trim('"').ToLower();

        if (database.GetTable(tableName) == null && !match.Groups[1].Success)
            throw new DoesNotExistException($"Table {tableName} does not exist.");

        Boolean dropped = database.DropTable(tableName);

        if (!dropped && !match.Groups[1].Success)
            throw new DoesNotExistException($"Table {tableName} does not exist.");

        return (CreateTableCommand.CreateResultSchema(), new() { new() { dropped.ToString().ToLower() } });
    }
}