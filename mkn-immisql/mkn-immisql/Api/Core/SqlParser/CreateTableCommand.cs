using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using MknImmiSql.Core.Storage;
using System.Globalization;


namespace MknImmiSql.Core.SqlParser;

public class CreateTableCommand : ISqlCommand
{
    private readonly String _query;

    public CreateTableCommand(String query)
    {
        _query = query;
    }

    public (TableSchema Schema, List<List<String>> Result) Execute(Database database)
    {
        var match = Regex.Match(_query, @"CREATE\s+TABLE\s+(IF\s+NOT\s+EXISTS\s+)?(""?\w+""?)\s*(?:\((.*)\))?", RegexOptions.IgnoreCase | RegexOptions.Singleline);

        if (!match.Success)
            throw new ParsingErrorException("Invalid CREATE TABLE syntax.");

        var tableName = match.Groups[2].Value.Trim('"').ToLower();
        var columnsRaw = match.Groups[3].Success ? match.Groups[3].Value : null;

        var schema = new TableSchema
        {
            Name = tableName,
            Columns = new List<TableColumn>()
        };
        Boolean primaryKeyDefined = false;

        if (string.IsNullOrWhiteSpace(columnsRaw))
        {
            if (!database.CreateTable(schema))
            {
                if (match.Groups[1].Success)
                    return (CreateResultSchema(), new() { new() { "false" } });

                throw new ConflictException("Table already exists.");
            }

            return (CreateResultSchema(), new() { new() { "true" } });
        }

        var columnsDefs = Regex.Split(columnsRaw, @",(?![^()]*\))");

        foreach (var colDefRaw in columnsDefs)
        {
            var colDef = colDefRaw.Trim();
            var tokens = Regex.Matches(colDef, @"(""[^""]+""|\S+)")
            .Cast<Match>()
            .Select(m => m.Value)
            .ToList();

            if (tokens.Count < 2)
                throw new ParsingErrorException("Invalid column definition.");

            var column = new TableColumn
            {
                Name = tokens[0].Trim('"').ToLower(),
                Type = tokens[1].ToLower(),
                IsPrimaryKey = false,
                IsNullable = true,
                HasDefault = false,
                DefaultValue = "",
                IsDefaultNull = false
            };

            for (Int32 i = 2; i < tokens.Count; i++)
            {
                var keyword = tokens[i].ToUpper();

                switch (keyword)
                {
                    case "PRIMARY":
                        if (i + 1 < tokens.Count && tokens[i + 1].ToUpper() == "KEY")
                        {
                            if (primaryKeyDefined)
                                throw new ParsingErrorException("Only one PRIMARY KEY is allowed.");

                            column.IsPrimaryKey = true;
                            column.IsNullable = false;
                            primaryKeyDefined = true;
                            i++;
                        }
                        break;
                    case "NOT":
                        if (i + 1 < tokens.Count && tokens[i + 1].ToUpper() == "NULL")
                        {
                            column.IsNullable = false;
                            i++;
                        }
                        else
                        {
                            throw new ParsingErrorException("Expected NULL after NOT.");
                        }
                        break;
                    case "DEFAULT":
                        if (i + 1 >= tokens.Count)
                            throw new ParsingErrorException("Missing DEFAULT value.");

                        column.HasDefault = true;
                        var defVal = tokens[i + 1].ToLower();

                        if (defVal.ToUpper() == "NULL")
                        {
                            column.IsDefaultNull = true;
                            column.DefaultValue = "";
                        }
                        else
                        {
                            var isQuoted = defVal.StartsWith("'") && defVal.EndsWith("'");
                            var unquoted = defVal.Trim('\'');

                            column.DefaultValue = unquoted;

                            switch (column.Type)
                            {
                                case "integer":
                                    if (isQuoted)
                                        throw new ParsingErrorException("DEFAULT value for INTEGER cannot be quoted.");

                                    if (!Int32.TryParse(unquoted, out _))
                                        throw new ParsingErrorException("DEFAULT value is not a valid INTEGER.");
                                    break;
                                case "serial":
                                    if (isQuoted)
                                        throw new ParsingErrorException("DEFAULT value for INTEGER cannot be quoted.");
                                    if (!Int32.TryParse(unquoted, out _))
                                        throw new ParsingErrorException("DEFAULT value is not a valid INTEGER.");
                                    break;

                                case "float":
                                    if (isQuoted)
                                        throw new ParsingErrorException("DEFAULT value for FLOAT cannot be quoted.");
                                    if (!Double.TryParse(unquoted, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
                                        throw new ParsingErrorException("DEFAULT value is not a valid FLOAT.");
                                    break;

                                case "boolean":
                                    if (isQuoted)
                                        throw new ParsingErrorException("DEFAULT value for BOOLEAN cannot be quoted.");
                                    if (unquoted.ToLower() != "true" && unquoted.ToLower() != "false")
                                        throw new ParsingErrorException("DEFAULT value is not a valid BOOLEAN.");
                                    break;

                                case "string":
                                    if (!isQuoted)
                                        throw new ParsingErrorException("DEFAULT value for STRING must be quoted.");
                                    break;
                            }
                        }

                        i++;
                        break;

                }
            }

            if (!new[] { "string", "boolean", "integer", "serial", "float" }.Contains(column.Type))
                throw new ParsingErrorException($"Unknown column type: {column.Type}");

            if (column.Type == "serial")
            {
                if (!column.IsPrimaryKey)
                    throw new ParsingErrorException("SERIAL must be PRIMARY KEY.");

                if (column.HasDefault)
                    throw new ParsingErrorException("SERIAL column cannot have a DEFAULT value.");
            }


            if (column.IsDefaultNull && !column.IsNullable)
                throw new ParsingErrorException("NULL default not allowed for NOT NULL column.");

            if (schema.Columns.Any(c => c.Name == column.Name))
                throw new ParsingErrorException($"Duplicate column name: {column.Name}");

            schema.Columns.Add(column);
        }

        if (!database.CreateTable(schema))
        {
            if (match.Groups[1].Success)
                return (CreateResultSchema(), new() { new() { "false" } });

            throw new ConflictException("Table already exists.");
        }

        return (CreateResultSchema(), new() { new() { "true" } });
    }

    public static TableSchema CreateResultSchema() => new()
    {
        Name = "result",
        Columns = new List<TableColumn>
        {
            new()
            {
                Name = "result",
                Type = "boolean",
                IsNullable = false,
                IsPrimaryKey = false,
                HasDefault = false,
                IsDefaultNull = false,
                DefaultValue = ""
            }
        }
    };
}